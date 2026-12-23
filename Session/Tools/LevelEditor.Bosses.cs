using System;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;

namespace Tower.Session.Tools;

internal sealed partial class LevelEditor
{
    public BossTuning BossSettings { get; private set; } = file.Arena.BossSettings;
    public bool IsBossLevel => BossSettings != null;
    public bool CanAuthorBoss => !File.PvP && !LevelFiles.IsStudyWorld(File.World) && WavesEnabled;
    public bool HasCollector => BossSettings?.Collector != null;
    public bool HasColossus => BossSettings?.Colossus != null;
    public bool HasPrototype => pieces.Exists(p => p.Boss is BossMode.Trial or BossMode.Hand);

    public static LevelFile NewBossLevel(string world, string name, BossMode type = BossMode.Bell)
    {
        if (LevelFiles.IsStudyWorld(world)) throw new ArgumentException("Choose a PvE world for a boss level.");
        if (type == BossMode.Collector)
        {
            var vault = new ArenaDefinition([
                new(Player1Spawn, 210, 200, 1, 1), new(Player2Spawn, 134, 200, 1, 1),
                new(Player3Spawn, 286, 200, 1, 1), new(Player4Spawn, 342, 200, 1, 1),
                new(SolidBlock, 0, 200, 420, 40) { GroundStyle = GroundStyle.RoseWindow },
                new(OneWayPlatform, 16, 145, 96, 6), new(OneWayPlatform, 308, 145, 96, 6),
                new(Collector, 210, 114, 1, 1) { Boss = BossMode.Collector }
            ], bossSettings: CollectorSettings.Production());
            return new LevelFile(world, name, vault) { BackgroundOverride = ArenaBackdrop.LancetChapel };
        }
        if (type == BossMode.Colossus)
        {
            var cathedral = new ArenaDefinition([
                new(Player1Spawn, 104, 200, 1, 1), new(Player2Spawn, 316, 200, 1, 1),
                new(Player3Spawn, 150, 200, 1, 1), new(Player4Spawn, 270, 200, 1, 1),
                new(SolidBlock, 0, 200, 420, 40) { GroundStyle = GroundStyle.RoseWindow },
                new(SolidBlock, 0, 150, 20, 50) { GroundStyle = GroundStyle.RoseWindow },
                new(SolidBlock, 400, 150, 20, 50) { GroundStyle = GroundStyle.RoseWindow },
                new(OneWayPlatform, 0, 76, 80, 6), new(OneWayPlatform, 340, 76, 80, 6),
                new(OneWayPlatform, 118, 40, 46, 5), new(OneWayPlatform, 256, 40, 46, 5),
                new(Colossus, 210, 90, 1, 1) { Boss = BossMode.Colossus }
            ], bossSettings: ColossusSettings.Defaults());
            return new LevelFile(world, name, cathedral) { BackgroundOverride = ArenaBackdrop.LancetChapel };
        }
        if (type != BossMode.Bell) throw new ArgumentException("Choose Bell Eye, Cathedral Colossus or The Collector.");
        var arena = new ArenaDefinition([
            new(Player1Spawn, 172, 184, 1, 1), new(Player2Spawn, 248, 184, 1, 1),
            new(Player3Spawn, 296, 212, 1, 1), new(Player4Spawn, 364, 212, 1, 1),
            new(SolidBlock, 0, 212, 420, 28),
            new(SolidBlock, 158, 184, 104, 28),
            new(BellEye, 210, 100, 1, 1) { Boss = BossMode.Bell },
            new(OneWayPlatform, 10, 144, 56, 6), new(OneWayPlatform, 354, 144, 56, 6)
        ], bossSettings: GameplayConfiguration.Current.Boss);
        return new LevelFile(world, name, arena) { BackgroundOverride = ArenaBackdrop.LancetChapel };
    }

    public void SetBossLevel(bool enabled)
    {
        if (enabled == IsBossLevel) return;
        if (!CanAuthorBoss) throw new ArgumentException("Boss levels belong in a PvE world.");
        if (enabled)
        {
            int index = pieces.FindIndex(p => p.Boss != BossMode.Classic);
            if (index < 0) index = pieces.FindLastIndex(p => p.Kind == BellEye);
            var marker = index < 0 ? NewBossMarker() : default;
            Remember();
            BossSettings = GameplayConfiguration.Current.Boss;
            if (index < 0)
            {
                index = pieces.Count;
                pieces.Add(marker);
            }
            else if (pieces[index].Boss == BossMode.Classic)
                pieces[index] = pieces[index] with { Boss = BossMode.Bell };
            Selection = index;
            Wave = pieces[index].Wave;
        }
        else
        {
            Remember();
            BossSettings = null;
            Presentation = null;
            for (int i = 0; i < pieces.Count; i++)
                pieces[i] = pieces[i] with
                {
                    Kind = pieces[i].Kind is Colossus or Collector ? BellEye : pieces[i].Kind,
                    Boss = BossMode.Classic, BossLink = 0
                };
        }
    }

    private ArenaPiece NewBossMarker()
    {
        if (pieces.Count >= ArenaDefinition.PieceCapacity ||
            pieces.Count(p => ArenaDefinition.IsEnemySpawn(p.Kind) && p.Wave == Wave) >= CoopWorld.EnemyCapacity)
            throw new ArgumentException("Make space in this wave or select another wave before adding a boss.");
        var (width, height) = ArenaDefinition.EnemySpawnSize(BellEye);
        bool Blocked(ArenaPoint at, ArenaPiece p)
        {
            if (ArenaDefinition.IsWavePiece(p.Kind) && p.Wave != Wave) return false;
            var bounds = p.StartBounds;
            if (ArenaDefinition.IsSpawn(p.Kind))
            {
                var (w, h) = ArenaDefinition.IsEnemySpawn(p.Kind) ? ArenaDefinition.EnemySpawnSize(p.Kind) : (9, 18);
                bounds = new ArenaRect(bounds.X - w / 2, bounds.Y - h, w, h);
            }
            return ArenaDefinition.SpawnOverlaps(at, bounds, width, height);
        }

        int best = int.MaxValue;
        ArenaPoint position = default;
        for (int y = height; y < CoopWorld.Height; y += CoopWorld.TileSize)
            for (int x = 20; x < CoopWorld.Width - 10; x += CoopWorld.TileSize)
            {
                var at = new ArenaPoint(x, y);
                int distance = (x - 210) * (x - 210) + (y - 100) * (y - 100);
                if (distance >= best || pieces.Exists(p => Blocked(at, p))) continue;
                best = distance;
                position = at;
            }
        if (best == int.MaxValue)
            throw new ArgumentException("Place a Bell Eye on the map before enabling a boss level.");
        return new ArenaPiece(BellEye, position.X, position.Y, 1, 1, wave: Wave) { Boss = BossMode.Bell };
    }

    public void SetBossSettings(BossTuning settings)
    {
        if (!IsBossLevel) throw new InvalidOperationException("Enable a boss level first.");
        if (settings == BossSettings) return;
        BossConfiguration.Validate(settings);
        Remember();
        BossSettings = settings;
    }

    public bool CanToggleBossPart => IsBossLevel &&
        (HasPrototype && Selected is { Kind: VerticalPlatform or FallingPlatform } ||
         HasColossus && Selected is { Kind: FallingPlatform }) &&
        pieces.Count(p => p.Boss != BossMode.Classic) == 1;

    // A one-boss room has an unambiguous owner. Change both ends of the
    // reference in one revision, keeping the tile, attachments and slot intact.
    public void ToggleBossPart()
    {
        if (!CanToggleBossPart) return;
        var part = pieces[Selection];
        var owner = pieces.FindIndex(p => p.Boss != BossMode.Classic);
        int link = pieces[owner].BossLink;
        if (part.BossLink == 0 && link != 0 && pieces.Exists(p => p.Kind == part.Kind && p.BossLink == link))
            throw new ArgumentException("Detach the existing platform of this type before linking a new one.");
        Remember();
        if (part.BossLink != 0)
        {
            DetachBossPiece(Selection);
            return;
        }
        if (link == 0)
        {
            link = Enumerable.Range(1, ArenaDefinition.MaxBossLink).First(id => !pieces.Exists(p => p.BossLink == id));
            pieces[owner] = pieces[owner] with { BossLink = link };
        }
        pieces[Selection] = part with { BossLink = link };
    }

    private void DetachBossPiece(int index)
    {
        var piece = pieces[index];
        int link = piece.BossLink;
        if (link == 0) return;
        pieces[index] = piece with { BossLink = 0 };
        if (piece.Kind is BellEye or Colossus or Collector)
        {
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i].BossLink == link && pieces[i].Kind is VerticalPlatform or FallingPlatform)
                    pieces[i] = pieces[i] with { BossLink = 0 };
            return;
        }
        int owner = pieces.FindIndex(p => p.Boss != BossMode.Classic && p.BossLink == link);
        if (owner < 0) return;
        var boss = pieces[owner];
        bool hasPart = pieces.Exists(p => p.BossLink == link && p.Kind is VerticalPlatform or FallingPlatform);
        pieces[owner] = boss with
        {
            BossLink = hasPart ? link : 0,
            Boss = piece.Kind == VerticalPlatform ? BossMode.Trial : boss.Boss
        };
    }

    public int[] BossWaves() => pieces.Where(p => p.Boss != BossMode.Classic)
        .Select(p => p.Wave).Distinct().Order().ToArray();
}
