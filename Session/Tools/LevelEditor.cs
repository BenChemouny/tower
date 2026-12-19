using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Tools;

internal sealed partial class LevelEditor(LevelFile file, bool isNew = false)
{
    private readonly List<ArenaPiece> pieces = new(file.Arena.Pieces.ToArray());
    private sealed record Revision(ArenaPiece[] Pieces, int Selection, int Wave, bool Waves, ArenaBackdrop Background, LightingScene Lighting, BossTuning Boss, BossDirection Presentation);
    private bool unsavedFile = isNew;
    private Revision gesture;
    private bool gestureChanged;
    private readonly Stack<Revision> undo = new(), redo = new();
    public LevelFile File { get; private set; } = file;
    public IReadOnlyList<ArenaPiece> Pieces => pieces;
    public bool WavesEnabled { get; private set; } = file.Arena.WavesEnabled;
    public ArenaBackdrop Background { get; private set; } = file.Background;
    public LightingScene Lighting { get; private set; } = file.Lighting;

    public BossDirection Presentation { get; private set; } = file.Presentation;

    private static bool SameDirection(BossDirection a, BossDirection b)
    {
        if (ReferenceEquals(a, b)) return true;
        a ??= BossDirection.Standard;
        b ??= BossDirection.Standard;
        return a with { Edits = b.Edits } == b && a.Edits.Length == b.Edits.Length &&
            a.Edits.All(v => v == b.At(v.Event, v.Track));
    }

    public void SetPresentation(BossDirection settings)
    {
        if (!IsBossLevel) throw new InvalidOperationException("Choose a boss level to edit presentation.");
        settings?.Validate();
        if (SameDirection(settings, Presentation)) return;
        Remember();
        Presentation = SameDirection(settings, null) ? null : settings;
    }

    public void SetLighting(LightingScene scene)
    {
        if (Lighting == scene) return;
        Remember();
        Lighting = scene;
    }

    public int Wave { get; private set; }
    public bool Dirty => unsavedFile || !SameDirection(Presentation, File.Presentation) || BossSettings != File.Arena.BossSettings || !SameLighting(Lighting, File.Lighting) || Background != File.Background ||
        WavesEnabled != File.Arena.WavesEnabled || !CollectionsMarshal.AsSpan(pieces).SequenceEqual(File.Arena.Pieces);

    private static bool SameLighting(LightingScene a, LightingScene b) => a == b || a != null && b != null &&
        a.Ambient == b.Ambient && a.AmbientIntensity == b.AmbientIntensity && a.Directional == b.Directional &&
        a.GroundRim == b.GroundRim && a.BackdropShadows == b.BackdropShadows &&
        a.Lights.AsSpan().SequenceEqual(b.Lights.AsSpan());
    public int Selection { get; private set; } = -1;
    public ArenaPiece? Selected => Selection >= 0 ? pieces[Selection] : null;
    public bool IsVisible(ArenaPiece piece) => !ArenaDefinition.IsWavePiece(piece.Kind) || piece.Wave == Wave;

    public void BrowseWave(int delta)
    {
        Wave = Math.Clamp(Wave + delta, 0, WavesEnabled ? ArenaDefinition.MaxWaves - 1 : 0);
        if (Selected is { } selected && !IsVisible(selected))
            Selection = -1;
    }

    public void SetBackground(ArenaBackdrop background)
    {
        if (Background == background)
            return;
        Remember();
        Background = background;
    }

    public void ToggleWaves()
    {
        if (!File.PvP)
            return;
        Remember();
        WavesEnabled = !WavesEnabled;
        BrowseWave(0);
    }

    public void Place(ArenaPieceKind kind, ArenaPoint start, ArenaPoint end, int travel, int delay = 0, GroundStyle groundStyle = default)
    {
        var piece = PreviewPlacement(kind, start, end, travel, groundStyle) with { SpawnDelayTicks = delay };
        if (ArenaDefinition.PlayerSpawnSlot(kind) >= 0 && pieces.FindIndex(p => p.Kind == kind) is >= 0 and var existing)
        {
            ReplacePiece(existing, piece);
            Selection = existing;
            return;
        }
        Remember();
        pieces.Add(piece);
        Selection = pieces.Count - 1;
    }

    public ArenaPiece PreviewPlacement(ArenaPieceKind kind, ArenaPoint start, ArenaPoint end, int travel, GroundStyle groundStyle = default)
    {
        int x = Math.Min(start.X, end.X), y = Math.Min(start.Y, end.Y);
        int width = Math.Abs(start.X - end.X) + CoopWorld.TileSize;
        int height = Math.Abs(start.Y - end.Y) + CoopWorld.TileSize;
        if (ArenaDefinition.IsEnemySpawn(kind))
        {
            x = start.X;
            y = start.Y;
        }
        switch (kind)
        {
            case ArenaPieceKind.GateLantern: x = start.X + 5; y = start.Y; width = height = 1; break;
            case ArenaPieceKind.OneWayPlatform: height = CoopWorld.TileSize; break;
            case ArenaPieceKind.JumpPad: width = 20; height = 3; y -= height; break;
            case ArenaPieceKind.Barrier: width = height = 14; break;
            case ArenaPieceKind.Feather: width = 15; height = 14; break;
            case ArenaPieceKind.Player1Spawn:
            case ArenaPieceKind.Player2Spawn:
            case ArenaPieceKind.Player3Spawn:
            case ArenaPieceKind.Player4Spawn:
            case ArenaPieceKind.ArmorArcher:
            case ArenaPieceKind.Archer:
            case ArenaPieceKind.FlyingEye:
            case ArenaPieceKind.Collector:
            case ArenaPieceKind.Colossus:
            case ArenaPieceKind.BellEye: x += 5; width = height = 1; break;
        }

        bool horizontal = kind == ArenaPieceKind.HorizontalPlatform;
        bool vertical = ArenaDefinition.HasVerticalTravel(kind);
        bool moving = horizontal || vertical;
        int range = moving ? travel : 0;
        width = Math.Min(width, CoopWorld.Width - (horizontal ? range : 0));
        height = Math.Min(height, CoopWorld.Height - (vertical ? range : 0));
        x = Math.Clamp(x, 0, CoopWorld.Width - width - (horizontal ? range : 0));
        y = Math.Clamp(y, 0, CoopWorld.Height - height - (vertical ? range : 0));
        return new ArenaPiece(kind, x, y, width, height, range, ArenaDefinition.IsWavePiece(kind) ? Wave : 0)
        {
            GroundStyle = kind == ArenaPieceKind.SolidBlock ? groundStyle : default,
            Boss = kind == ArenaPieceKind.Collector ? BossMode.Collector :
                kind == ArenaPieceKind.Colossus ? BossMode.Colossus : kind == ArenaPieceKind.BellEye && IsBossLevel && !HasColossus ? BossMode.Bell : BossMode.Classic
        };
    }

    public void SetGroundStyle(GroundStyle style)
    {
        if (Selected is { Kind: ArenaPieceKind.SolidBlock } ground)
            ReplaceSelected(ground with { GroundStyle = style });
    }

    public int HitTest(ArenaPoint point, Predicate<ArenaPiece> visible = null)
    {
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            var p = pieces[i];
            if (!(visible?.Invoke(p) ?? IsVisible(p)))
                continue;
            var r = EditorGeometry.SelectionBounds(p);
            bool enemy = ArenaDefinition.IsEnemySpawn(p.Kind);
            bool marker = ArenaDefinition.PlayerSpawnSlot(p.Kind) >= 0 || enemy;
            var (width, height) = enemy ? ArenaDefinition.EnemySpawnSize(p.Kind) : (13, 8);
            if (marker ? Math.Abs(point.X - r.X) > width / 2 || point.Y < r.Y - height || point.Y > r.Y + 3
                : point.X < r.Left || point.X >= r.Right || point.Y < r.Top || point.Y >= r.Bottom)
                continue;
            return i;
        }
        return -1;
    }

    public void Select(ArenaPoint point, Predicate<ArenaPiece> visible = null) => Selection = HitTest(point, visible);
    public void Deselect() => Selection = -1;

    public void Erase(ArenaPoint point, Predicate<ArenaPiece> visible = null)
    {
        int index = HitTest(point, visible);
        if (index < 0)
            return;
        Remember();
        if (IsBossLevel) DetachBossPiece(index);
        if (ArenaDefinition.IsDynamic(pieces[index].Kind))
        {
            int removed = pieces.Take(index).Count(p => ArenaDefinition.IsDynamic(p.Kind));
            RemapAttachedLights(slot => slot == removed ? null : slot > removed ? slot - 1 : slot);
        }
        if (Lighting?.Lights is { } lights)
            Lighting = Lighting with { Lights = lights.Where(l => l.OwnerPiece != index).Select(l =>
                l.OwnerPiece > index ? l with { OwnerPiece = l.OwnerPiece - 1 } : l).ToArray() };
        pieces.RemoveAt(index);
        if (Selection == index)
            Selection = -1;
        else if (Selection > index)
            Selection--;
    }

    public void MoveSelected(ArenaPoint delta)
    {
        if (PreviewSelection(delta) is { } piece)
            ReplaceSelected(piece);
    }

    public ArenaPiece? PreviewSelection(ArenaPoint delta)
    {
        if (Selected is not { } p)
            return null;
        var r = p.Bounds;
        int maxX = CoopWorld.Width - (p.Kind == ArenaPieceKind.HorizontalPlatform ? p.Travel : 0);
        int maxY = CoopWorld.Height - (ArenaDefinition.HasVerticalTravel(p.Kind) ? p.Travel : 0);
        return p with { Bounds = new ArenaRect(Math.Clamp(r.X + delta.X, 0, maxX - r.Width),
            Math.Clamp(r.Y + delta.Y, 0, maxY - r.Height), r.Width, r.Height) };
    }

    public void AdjustWave(int delta)
    {
        if (!WavesEnabled || Selected is not { } p || !ArenaDefinition.IsWavePiece(p.Kind))
            return;
        int destination = Math.Clamp(p.Wave + delta, 0, ArenaDefinition.MaxWaves - 1);
        ReplaceSelected(p with { Wave = destination });
        Wave = destination;
    }

    public void AdjustTravel(int delta)
    {
        if (Selected is not { } p || !ArenaDefinition.HasTravel(p.Kind))
            return;
        var r = p.Bounds;
        int available = p.Kind == ArenaPieceKind.HorizontalPlatform ? CoopWorld.Width - r.Right : CoopWorld.Height - r.Bottom;
        ReplaceSelected(p with { Travel = Math.Clamp(p.Travel + delta, 1, available) });
    }

    public void CycleCrusherTrigger()
    {
        if (Selected is not { Kind: ArenaPieceKind.Crusher } crusher)
            return;
        var trigger = crusher.Trigger switch
        {
            CrusherTrigger.Both => CrusherTrigger.Bodies,
            CrusherTrigger.Bodies => CrusherTrigger.Arrows,
            _ => CrusherTrigger.Both
        };
        ReplaceSelected(crusher with { Trigger = trigger });
    }

    public void CycleBoss()
    {
        if (Selected is not { Kind: ArenaPieceKind.BellEye } p) return;
        if (p.Boss is BossMode.Classic or BossMode.Bell)
        {
            if (!IsBossLevel || p.Boss == BossMode.Bell && pieces.Count(b => b.Boss != BossMode.Classic) == 1) return;
            ReplaceSelected(p with { Boss = p.Boss == BossMode.Classic ? BossMode.Bell : BossMode.Classic });
            return;
        }
        var mode = p.Boss == BossMode.Trial ? BossMode.Hand : BossMode.Classic;
        if (IsBossLevel && mode == BossMode.Classic &&
            (p.BossLink != 0 || pieces.Count(b => b.Boss != BossMode.Classic) == 1))
            mode = BossMode.Trial;
        ReplaceSelected(p with { Boss = mode, BossLink = mode == BossMode.Classic ? 0 : p.BossLink });
    }

    public void SetBossLink(int link)
    {
        if (HasPrototype && Selected is { } p && (p.Boss is BossMode.Trial or BossMode.Hand ||
            p.Kind is ArenaPieceKind.VerticalPlatform or ArenaPieceKind.FallingPlatform))
            ReplaceSelected(p with { BossLink = Math.Clamp(link, 0, ArenaDefinition.MaxBossLink) });
    }

    public void SetSpawnDelay(int ticks)
    {
        if (Selected is { } p && ArenaDefinition.IsEnemySpawn(p.Kind))
            ReplaceSelected(p with { SpawnDelayTicks = Math.Clamp(ticks, 0, ArenaDefinition.MaxSpawnDelayTicks) });
    }

    public void ReorderWave(int delta)
    {
        int other = Wave + delta;
        if (!WavesEnabled || other < 0 || other >= ArenaDefinition.MaxWaves ||
            !pieces.Any(p => ArenaDefinition.IsWavePiece(p.Kind) && (p.Wave == Wave || p.Wave == other))) return;
        Remember();
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            if (ArenaDefinition.IsWavePiece(p.Kind) && (p.Wave == Wave || p.Wave == other))
                pieces[i] = p with { Wave = p.Wave == Wave ? other : Wave };
        }
        Wave = other;
    }

    public void ResizeSelected(int width, int height)
    {
        if (Selected is not { } p || !ArenaDefinition.IsTerrain(p.Kind)) return;
        var r = p.Bounds;
        width = Math.Clamp(width, 1, CoopWorld.Width - r.X - (p.Kind == ArenaPieceKind.HorizontalPlatform ? p.Travel : 0));
        height = p.Kind == ArenaPieceKind.OneWayPlatform ? r.Height :
            Math.Clamp(height, 1, CoopWorld.Height - r.Y - (ArenaDefinition.HasVerticalTravel(p.Kind) ? p.Travel : 0));
        ReplaceSelected(p with { Bounds = new ArenaRect(r.X, r.Y, width, height) });
    }

    public void SetLanternMount(int? slot)
    {
        if (Selected is { Kind: ArenaPieceKind.GateLantern } p)
            ReplaceSelected(p with { MountSlot = slot });
    }

    public int AttachLight(bool area)
    {
        if (Selected is not { } p) throw new InvalidOperationException("Select an object first.");
        var anchor = p.StartBounds.Center;
        var light = new LocalLight("#FFD39A", anchor.X, anchor.Y, 42, area ? 24 : 1, area ? 12 : 1, OwnerPiece: Selection);
        var scene = Lighting ?? new LightingScene("#101020");
        SetLighting(scene with { Lights = [.. scene.Lights ?? [], light] });
        return Lighting.Lights.Length - 1;
    }

    public void ClearAll()
    {
        if (pieces.Count == 0)
            return;
        Remember();
        if (Lighting?.Lights is { } lights)
            Lighting = Lighting with { Lights = lights.Where(l => l.OwnerPiece == null).ToArray() };
        pieces.Clear();
        RemapAttachedLights(_ => null);
        Selection = -1;
    }

    public void FlipSelected()
    {
        if (Selected is not { } p || !ArenaDefinition.CanFlip(p.Kind))
            return;
        ReplaceSelected(p with { Flipped = !p.Flipped });
    }

    public void MirrorTerrain(bool fromRight)
    {
        int mid = CoopWorld.Width / 2;
        int sourceLeft = fromRight ? mid : 0, sourceRight = sourceLeft + mid;
        var mirrored = new List<ArenaPiece>();
        var platformSlots = new List<int?>();
        int nextPlatform = 0;
        var mappedLights = Lighting?.Lights?.Where(l => l.OwnerPiece == null).ToList();
        for (int owner = 0; owner < pieces.Count; owner++)
        {
            var p = pieces[owner];
            void CopyLights(int index, bool reflected)
            {
                if (mappedLights == null) return;
                foreach (var l in Lighting.Lights)
                    if (l.OwnerPiece == owner)
                        mappedLights.Add(l with { OwnerPiece = index, X = reflected ? CoopWorld.Width - 1 - l.X : l.X });
            }
            // Mirroring must not duplicate a controlled tile or silently drop
            // its link. Keep the original and the mount as authored.
            if (p.BossLink != 0 && ArenaDefinition.IsDynamic(p.Kind))
                platformSlots.Add(nextPlatform++);
            if (!ArenaDefinition.IsTerrain(p.Kind) || p.BossLink != 0)
            {
                CopyLights(mirrored.Count, false);
                mirrored.Add(p);
                continue;
            }

            bool dynamic = ArenaDefinition.IsDynamic(p.Kind);
            if (dynamic) platformSlots.Add(null);
            var r = p.Bounds;
            bool horizontal = p.Kind == ArenaPieceKind.HorizontalPlatform;
            int left = Math.Max(r.Left, sourceLeft);
            int right = Math.Min(r.Right + (horizontal ? p.Travel : 0), sourceRight);
            int span = right - left;
            if (span <= (horizontal ? 1 : 0))
                continue;

            // Clip at the center seam. For horizontal movers the span includes the whole travel path.
            int width = horizontal ? Math.Min(r.Width, span - 1) : span;
            int travel = horizontal ? span - width : p.Travel;
            if (dynamic)
            {
                platformSlots[^1] = nextPlatform;
                nextPlatform += 2;
            }
            CopyLights(mirrored.Count, false);
            CopyLights(mirrored.Count + 1, true);
            mirrored.Add(new ArenaPiece(p.Kind, left, r.Y, width, r.Height, travel, flipped: p.Flipped, trigger: p.Trigger) { GroundStyle = p.GroundStyle });
            mirrored.Add(new ArenaPiece(p.Kind, CoopWorld.Width - right, r.Y, width, r.Height, travel,
                flipped: horizontal ? !p.Flipped : p.Flipped, trigger: p.Trigger) { GroundStyle = p.GroundStyle });
        }
        if (pieces.SequenceEqual(mirrored))
            return;
        if (mirrored.Count > ArenaDefinition.PieceCapacity ||
            mirrored.Count(p => ArenaDefinition.IsDynamic(p.Kind)) >
                ArenaDefinition.DynamicCapacity)
            throw new ArgumentException("Mirroring would exceed the arena’s platform limit.");
        Remember();
        pieces.Clear();
        pieces.AddRange(mirrored);
        if (mappedLights != null) Lighting = Lighting with { Lights = mappedLights.ToArray() };
        RemapAttachedLights(slot => slot < platformSlots.Count ? platformSlots[slot] : null);
        Selection = -1;
    }

    private void RemapAttachedLights(Func<int, int?> map)
    {
        for (int i = 0; i < pieces.Count; i++)
            if (pieces[i].MountSlot is int mount) pieces[i] = pieces[i] with { MountSlot = map(mount) };
        if (Lighting?.Lights is not { } lights) return;
        LocalLight[] updated = null;
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i].PlatformSlot is not int slot) continue;
            int? next = map(slot);
            if (next == slot) continue;
            updated ??= (LocalLight[])lights.Clone();
            updated[i] = lights[i] with { PlatformSlot = next };
        }
        if (updated != null) Lighting = Lighting with { Lights = updated };
    }

    private void ReplaceSelected(ArenaPiece piece) => ReplacePiece(Selection, piece);

    private void ReplacePiece(int index, ArenaPiece piece)
    {
        if (pieces[index].Equals(piece))
            return;
        Remember();
        var before = pieces[index].StartBounds.Center;
        var after = piece.StartBounds.Center;
        if (after != before && Lighting?.Lights is { } lights && lights.Any(l => l.OwnerPiece == index))
            Lighting = Lighting with { Lights = lights.Select(l => l.OwnerPiece == index ?
                l with { X = (l.X + after.X - before.X + CoopWorld.Width) % CoopWorld.Width,
                    Y = (l.Y + after.Y - before.Y + CoopWorld.Height) % CoopWorld.Height } : l).ToArray() };
        pieces[index] = piece;
    }

    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;

    public void Undo() => Restore(undo, redo);
    public void Redo() => Restore(redo, undo);

    private void Restore(Stack<Revision> from, Stack<Revision> to)
    {
        if (!from.TryPop(out var previous))
            return;
        to.Push(Capture());
        pieces.Clear();
        pieces.AddRange(previous.Pieces);
        Selection = previous.Selection;
        WavesEnabled = previous.Waves;
        Background = previous.Background;
        Lighting = previous.Lighting;
        BossSettings = previous.Boss;
        Presentation = previous.Presentation;
        Wave = previous.Wave;
        BrowseWave(0);
    }

    public ArenaDefinition Validate()
    {
        var arena = new ArenaDefinition(pieces, File.PvP, WavesEnabled, BossSettings);
        Lighting?.Validate(arena);
        return arena;
    }

    public LevelFile Draft() => File with
    {
        Arena = Validate(),
        Lighting = Lighting,
        Presentation = IsBossLevel ? Presentation?.Validate() : null,
        Problem = null,
        BackgroundOverride = Background == File.Background ? File.BackgroundOverride :
            Background == File.DefaultBackground ? null : Background
    };

    public string Save(string root = null)
    {
        var updated = Draft();
        string path = LevelFiles.Save(updated, root);
        File = updated;
        unsavedFile = false;
        return path;
    }

    private Revision Capture() => new(pieces.ToArray(), Selection, Wave, WavesEnabled, Background, Lighting, BossSettings, Presentation);

    // Scrubs and canvas handles can change every frame. Store one revision on release.
    public void BeginGesture()
    {
        gesture = Capture();
        gestureChanged = false;
    }

    public void EndGesture(bool cancel = false)
    {
        if (gesture != null && gestureChanged && (gesture.Wave != Wave || gesture.Waves != WavesEnabled ||
            !SameDirection(gesture.Presentation, Presentation) || gesture.Boss != BossSettings || gesture.Background != Background || !SameLighting(gesture.Lighting, Lighting) ||
            !CollectionsMarshal.AsSpan(pieces).SequenceEqual(gesture.Pieces)))
        {
            if (cancel)
            {
                pieces.Clear();
                pieces.AddRange(gesture.Pieces);
                Selection = gesture.Selection;
                Wave = gesture.Wave;
                Lighting = gesture.Lighting;
                BossSettings = gesture.Boss;
                Presentation = gesture.Presentation;
                Background = gesture.Background;
                WavesEnabled = gesture.Waves;
            }
            else
            {
                undo.Push(gesture);
                redo.Clear();
            }
        }
        gesture = null;
        gestureChanged = false;
    }

    private void Remember()
    {
        if (gesture != null)
        {
            gestureChanged = true;
            return;
        }
        undo.Push(Capture());
        redo.Clear();
    }
}
