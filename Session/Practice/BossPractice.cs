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
        if (fullTest) draft = new BossDraft(room.Arena.BossSettings) { Safe = false, Weapon = draft.Weapon, Players = draft.Players };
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
                StoragePreview.Full => draft with { Phase = 2, Weapon = PracticeWeapon.Bow },
                StoragePreview.Spear => draft with { Weapon = PracticeWeapon.Peltast },
                StoragePreview.Chakram => draft with { Weapon = PracticeWeapon.Chakram },
                _ => draft
            };
        }
        var tuning = GameplayConfiguration.Current with
        {
            PreviewBeat = draft.Beat - 1, BossInvincible = draft.Shield, ForceAttack = draft.Attack, PreviewWave = fullTest ? 0 : wave,
            PracticeSafe = draft.Safe, StartBossPhase = draft.Phase, BossPreview = draft.Sample
        };
        World = new CoopWorld(tuning, arena: Room.Arena, playerCount: draft.Players,
            peltastMask: draft.Storage == StoragePreview.Mixed ? 2 : draft.Weapon == PracticeWeapon.Peltast ? 1 : 0,
            chakramMask: draft.Storage == StoragePreview.Mixed ? 4 : draft.Weapon == PracticeWeapon.Chakram ? 1 : 0, playRun: fullTest);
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
        int recovery = pendulum && draft.Phase == 3 ? Math.Max(1, draft.Party.Recovery * 6 / 10) : draft.Party.Recovery;
        int volleyTime = v.TrackTicks + v.WarningTicks + (v.Pulses - 1) * v.IntervalTicks + 1 + recovery;
        if (pendulum && draft.Phase == 2) volleyTime = CoopWorld.SwingCycle(settings.Toll);
        if (collector)
        {
            loopTicks = delay + settings.Collector.Deadline + draft.Party.Recovery;
            return;
        }
        if (guardian)
        {
            var c = settings.Colossus;
            int stroke = c.At(draft.Beat - 1) switch
            {
                HandAttack.Sweep => h.Warning + c.SweepTicks,
                HandAttack.Clap => h.Warning + c.ClapTicks,
                HandAttack.Alternating => h.Track + c.OffsetTicks,
                HandAttack.Offering => h.Raise - h.Slam,
                _ => h.Track
            };
            var impact = draft.Stroke;
            bool horizontal = c.At(draft.Beat - 1) is HandAttack.Sweep or HandAttack.Clap;
            loopTicks = delay + handTime - h.Track + stroke + (c.At(draft.Beat - 1) == HandAttack.Offering ? 0 :
                (impact.PullTicks + impact.HoldTicks) * (horizontal ? 2 : 1) + impact.ImpactTicks * 2 + impact.RecoilTicks);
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
        frame = Math.Clamp(frame, Earliest, loopTicks);
        if (frame > Latest && (Rehearsal.HasValue || Serpent))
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
