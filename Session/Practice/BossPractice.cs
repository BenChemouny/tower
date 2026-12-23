using System;
using System.Collections.Generic;
using System.Diagnostics;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Session.Practice;

internal sealed class BossPractice : IPlaygroundDrill
{
    private const int Interval = 60, History = 7200;
    private readonly List<byte[]> checkpoints = [];
    private readonly List<CoopInput> inputs = [];
    private readonly byte[] initial;
    private readonly int loopTicks;
    private readonly bool guardian;
    private bool StrokeFinished => guardian && World.Parts.Length >= 3 &&
        World.Parts[1].Step == PartStep.Idle && World.Parts[2].Step == PartStep.Idle;
    public CoopWorld World { get; }
    public LevelFile Room { get; }
    public int Position { get; private set; }
    public int Earliest { get; private set; }
    public int Latest => Earliest + inputs.Count;
    public double LastSeekMicros { get; private set; }
    public bool Loop { get; set; }
    public int SpeedDivisor { get; set; } = 1;
    private int subframe;
    private CoopInput buffered;

    public PlaygroundTools Tools { get; } = new();
    public bool Paused { get; set; } = true;
    public int Wave { get; }
    public bool Serpent { get; }
    public BossMoment? Rehearsal { get; }
    public bool FullTest { get; }
    public int Slot { get; private set; }
    public int LoopTicks => loopTicks;
    public readonly record struct StrokeWindow(int Hand, PartStep Step, int Start, int End);
    private List<StrokeWindow> windows;
    public int StrokeLength { get; private set; }

    // Plan once per draft in a separate world. Wall contacts can shorten a stroke.
    // Actual player inputs always take precedence when scrubbing recorded frames.
    public IReadOnlyList<StrokeWindow> FirstStroke()
    {
        if (windows != null) return windows;
        windows = [];
        if (!guardian || FullTest || Rehearsal.HasValue) return windows;
        var forecast = new CoopWorld(World.Tuning, arena: Room.Arena, playerCount: World.PlayerCount);
        forecast.Load(initial);
        Span<PartStep> previous = stackalloc PartStep[2] { PartStep.Idle, PartStep.Idle };
        Span<int> starts = stackalloc int[2] { 0, 0 };
        for (int tick = 0; tick <= History; tick++)
        {
            if (forecast.Parts.Length >= 3)
            {
                for (int hand = 0; hand < 2; hand++)
                {
                    PartStep step = tick == History ? PartStep.Idle : forecast.Parts[hand + 1].Step;
                    if (previous[hand] == step) continue;
                    if (previous[hand] != PartStep.Idle) windows.Add(new(hand, previous[hand], starts[hand], tick));
                    previous[hand] = step;
                    starts[hand] = tick;
                }
                if (windows.Count > 0 && previous[0] == PartStep.Idle && previous[1] == PartStep.Idle)
                {
                    StrokeLength = tick;
                    break;
                }
            }
            Advance(forecast, 0);
        }
        return windows;
    }
    private CoopInput held;

    // Build the preview from the same validated document as Save and Playtest.
    // Only the editor can supply the local controls and starting wave.
    public BossPractice(LevelFile room, BossDraft draft, int wave, bool fullTest = false, BossMoment? rehearsal = null, bool serpent = false)
    {
        if (!room.IsBossLevel || room.Arena.BossSettings != draft.Settings)
            throw new ArgumentException("Preview settings must match the boss level.");
        if (serpent && !fullTest)
        {
            Serpent = true;
            var arena = new ArenaDefinition([new(ArenaPieceKind.Player1Spawn, 389, 214, 1, 1),
                new(ArenaPieceKind.Player2Spawn, 130, 80, 1, 1)], wavesEnabled: false);
            Room = new LevelFile(room.World, "ouroboros", arena) { BackgroundOverride = ArenaBackdrop.CrescentDrift };
            World = new CoopWorld(GameplayConfiguration.Current with { PracticeSafe = true }, solo: true, arena: arena);
            World.FixtureStartSegmentRoute(combat: true);
            initial = World.InitialSnapshot();
            checkpoints.Add(initial);
            loopTicks = 460;
            Slot = CoopWorld.BellEye;
            return;
        }
        Room = room;
        Wave = wave;
        FullTest = fullTest;
        Rehearsal = fullTest ? null : rehearsal;
        if (Rehearsal.HasValue)
            draft = draft with { Shield = false, Safe = true, Beat = 1, Sample = BossPreviewMode.Level,
                Phase = rehearsal == BossMoment.Phase ? Math.Min(2, draft.Phase) : rehearsal == BossMoment.Entrance ? 1 : draft.Phase,
                Storage = StoragePreview.Empty };
        if (fullTest) draft = new BossDraft(room.Arena.BossSettings)
        {
            Safe = false, Weapon = draft.Weapon, Players = draft.Players,
            Partner2 = draft.Partner2, Partner3 = draft.Partner3, Partner4 = draft.Partner4
        };
        bool found = false, hand = false, bell = false, pendulum = false;
        int delay = 0;
        foreach (var piece in room.Arena.Enemies)
        {
            if (piece.Wave != wave || piece.Boss == BossMode.Classic) continue;
            found = true;
            guardian |= piece.Boss == BossMode.Colossus;
            hand |= room.Arena.HandSlot(piece.BossLink) != 0;
            bell |= piece.Boss is BossMode.Trial or BossMode.Bell;
            pendulum |= piece.Boss == BossMode.Bell;
            delay = Math.Max(delay, piece.SpawnDelayTicks);
        }
        if (!found) throw new ArgumentException("Choose a wave containing a boss.");
        if (!hand && draft.Sample == BossPreviewMode.Hand)
            throw new ArgumentException("Hand preview needs a vertical platform linked to a boss in this wave.");
        var settings = draft.Settings;
        bool collector = settings.Collector != null;
        if (collector && !fullTest)
        {
            draft = draft.Storage switch
            {
                StoragePreview.Mixed => draft with { Players = Math.Min(room.Arena.PlayerSpawnCapacity, Math.Max(3, draft.Players)), Phase = 2, Weapon = PracticeWeapon.Bow },
                StoragePreview.Survivor => draft with { Players = room.Arena.PlayerSpawnCapacity, Phase = 2 },
                StoragePreview.Bank => draft with { Weapon = PracticeWeapon.Chakram, Phase = 2, Beat = 1 },
                StoragePreview.Wrapped => draft with { Phase = 3, Beat = 1 },
                StoragePreview.Full => draft with { Phase = 2, Weapon = PracticeWeapon.Bow },
                StoragePreview.Spear => draft with { Weapon = PracticeWeapon.Peltast },
                StoragePreview.Chakram => draft with { Weapon = PracticeWeapon.Chakram },
                _ => draft
            };
        }
        bool scenario = !fullTest && !Rehearsal.HasValue;
        var (phase, health, mask) = scenario && (guardian || pendulum)
            ? draft.Scenario(guardian) : (draft.Phase, 0, -1);
        int spears = 0, rings = 0;
        for (int slot = 0; slot < draft.Players; slot++)
        {
            if (draft.Loadout(slot) == PracticeWeapon.Peltast) spears |= 1 << slot;
            if (draft.Loadout(slot) == PracticeWeapon.Chakram) rings |= 1 << slot;
        }
        var tuning = GameplayConfiguration.Current with
        {
            PreviewBeat = draft.Beat - 1, BossInvincible = draft.Shield, ForceAttack = draft.Attack, PreviewWave = fullTest ? 0 : wave,
            PracticeSafe = draft.Safe, StartBossPhase = phase, BossPreview = draft.Sample,
            PreviewHP = health, PreviewArmor = mask, PreviewSwing = scenario ? draft.SwingStart : 0
        };
        World = new CoopWorld(tuning, arena: Room.Arena, playerCount: draft.Players,
            peltastMask: draft.Storage == StoragePreview.Mixed ? 2 : spears,
            chakramMask: draft.Storage == StoragePreview.Mixed ? 4 : rings, playRun: fullTest);
        if (!fullTest && Rehearsal != BossMoment.Entrance)
        {
            while (World.WaveIntroRemaining > 0) Advance(World, 0);
            if (Rehearsal.HasValue)
                for (int i = 0; i < delay && World.Boss(FirstBossSlot()).Stage == EncounterStage.Introduction; i++)
                    Advance(World, 0);
        }
        if (!fullTest && rehearsal != BossMoment.Entrance && collector && draft.Storage != StoragePreview.Empty)
        {
            for (int i = 0; i < delay && World.Boss(FirstBossSlot()).Stage == EncounterStage.Introduction; i++) Advance(World, 0);
            World.FixtureCollectorPreview(FirstBossSlot(), draft.Storage);
        }
        initial = World.InitialSnapshot();
        checkpoints.Add(initial);
        Slot = FirstBossSlot();
        if (Rehearsal is { } sample)
        {
            loopTicks = sample == BossMoment.Entrance ? delay + CoopWorld.WaveIntroTicks + 15 :
                BossDirection.Duration(sample, settings, draft.Phase + 1) + 15;
            return;
        }
        var h = settings.Hand;
        var v = settings.Volley;
        int handTime = h.Raise + h.Track + h.Warning + h.Slam + h.Rest + h.Return;
        int recovery = pendulum && phase == 3 ? Math.Max(1, draft.Party.Recovery * 6 / 10) : draft.Party.Recovery;
        int volleyTime = v.TrackTicks + v.WarningTicks + (v.Pulses - 1) * v.IntervalTicks + 1 + recovery;
        if (pendulum && phase == 2) volleyTime = CoopWorld.SwingCycle(settings.Toll);
        if (collector)
        {
            var c = settings.Collector;
            var exchange = c.Duel();
            int last = 0;
            foreach (var socket in World.Sockets)
                if (socket.Occupied) last = Math.Max(last, socket.Deadline - World.ActionTick);
            int opening = Math.Max(exchange.RecoilTicks, draft.Party.Recovery + exchange.OverloadBonus);
            loopTicks = delay + Math.Max(c.Deadline, last) + opening + exchange.ExtraTicks * Math.Max(0, World.Boss(Slot).VolleySize - 1);
            return;
        }
        if (guardian)
        {
            var c = settings.Colossus;
            var attack = c.Sequence(phase).Attack(draft.Beat - 1);
            var impact = draft.Stroke;
            int prep = h.Warning + impact.PullTicks + impact.HoldTicks;
            int rest = impact.ImpactTicks * 2 + impact.RecoilTicks + h.Rest;
            int finish = rest + h.Raise + h.Return;
            int hammer = h.Track + prep + h.Slam;
            int sweep = 2 * prep + h.Slam + c.SweepTicks;
            loopTicks = delay + finish + (attack switch
            {
                HandAttack.Sweep => sweep,
                HandAttack.Clap => sweep - c.SweepTicks + c.ClapTicks,
                HandAttack.Alternating => hammer + c.OffsetTicks,
                HandAttack.Crossing => hammer + rest + sweep,
                HandAttack.Ascension => hammer + rest - Math.Min(h.Rest - 1, h.Track) + hammer,
                _ => hammer
            });
            return;
        }
        loopTicks = delay + (draft.Sample switch
        {
            BossPreviewMode.Hand => handTime,
            BossPreviewMode.Bell => volleyTime,
            BossPreviewMode.Classic => CoopWorld.BellEyeLastPulse + tuning.Enemies.BellEye.CooldownTicks,
            _ => Math.Max(hand ? handTime : 0, bell ? volleyTime : 0)
        });
    }

    private int FirstBossSlot()
    {
        foreach (var boss in World.Bosses)
            if (boss.Pending && boss.Mode != BossMode.Classic) return boss.ActorSlot;
        return CoopWorld.BellEye;
    }

    public void NextBoss()
    {
        for (int i = 1; i <= CoopWorld.EnemyCapacity; i++)
        {
            int slot = CoopWorld.PlayerCapacity + (Slot - CoopWorld.PlayerCapacity + i) % CoopWorld.EnemyCapacity;
            if (World.Boss(slot).Stage == EncounterStage.Inactive) continue;
            Slot = slot;
            break;
        }
    }

    public bool Update(CoopInput input, bool step = false)
    {
        held = input;
        if (Paused && !step || !TakeFrame(ref input, step)) return false;
        Step(Tools, input);
        if (FullTest && World.RunEnded) Paused = true;
        return true;
    }

    public CoopWorld Forecast() => Tools.Predict(World, held, true, this);

    public CoopInput Controls(CoopInput sampled) =>
        sampled & ~(CoopInput.SpawnArcher | CoopInput.SpawnFlyingEye | CoopInput.SpawnBellEye);

    public void Advance(CoopWorld world, CoopInput input)
    {
        world.Step([input, 0, 0, 0]);
        if (world == World && initial != null && Position == 0 && Rehearsal is { } moment && moment != BossMoment.Entrance)
            world.FixtureRehearse(Slot, moment);
    }

    private bool TakeFrame(ref CoopInput sampled, bool single)
    {
        buffered |= sampled;
        if (!single && ++subframe < SpeedDivisor) return false;
        sampled = buffered;
        buffered = 0;
        subframe = 0;
        return true;
    }

    public bool CanForecast(int frames) => !Loop || Position + frames <= loopTicks;

    public void Step(PlaygroundTools tools, CoopInput sampled)
    {
        if (Loop && (guardian && !Rehearsal.HasValue ? StrokeFinished : Position >= loopTicks))
        {
            World.Load(initial);
            inputs.Clear();
            checkpoints.Clear();
            checkpoints.Add(initial);
            Position = Earliest = 0;
            tools.ResetInputs();
        }
        int cursor = Position - Earliest;
        if (Position < Latest)
        {
            inputs.RemoveRange(cursor, inputs.Count - cursor);
            int keep = cursor / Interval + 1;
            checkpoints.RemoveRange(keep, checkpoints.Count - keep);
        }
        var input = tools.ApplyDelay(Controls(sampled));
        Advance(World, input);
        inputs.Add(input);
        Position++;
        if (Position % Interval != 0) return;
        checkpoints.Add(World.InitialSnapshot());
        if (inputs.Count <= History) return;
        inputs.RemoveRange(0, Interval);
        checkpoints.RemoveAt(0);
        Earliest += Interval;
    }

    // The timeline can be scrubbed ahead before pressing Run. Generate
    // only the missing frames of an isolated rehearsal with neutral inputs.
    public void SeekRehearsal(int frame, Action<BossCue> restore)
    {
        int end = StrokeLength == 0 ? loopTicks : Math.Max(StrokeLength, Latest);
        frame = Math.Clamp(frame, Earliest, end);
        if (frame > Latest && (Rehearsal.HasValue || Serpent || StrokeLength > 0))
        {
            bool repeat = Loop;
            Loop = false;
            if (Position != Latest) Seek(Latest);
            while (Position < frame) Step(Tools, 0);
            Loop = repeat;
        }
        Seek(frame, restore);
    }

    public void Seek(int frame, Action<BossCue> restore = null)
    {
        int target = Math.Clamp(frame, Earliest, Latest);
        int index = Math.Max(0, target - Earliest - (restore != null ? 240 : 0)) / Interval;
        long start = Stopwatch.GetTimestamp();
        World.Load(checkpoints[index]);
        Position = Earliest + index * Interval;
        while (Position < target)
        {
            Advance(World, inputs[Position - Earliest]);
            if (restore != null) foreach (var cue in World.BossCues) restore(cue);
            Position++;
        }
        LastSeekMicros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        Paused = true;
        Tools.ResetInputs();
        held = buffered = 0;
        subframe = 0;
    }
}
