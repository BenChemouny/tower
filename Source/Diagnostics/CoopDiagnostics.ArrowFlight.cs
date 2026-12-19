using System;
using System.Linq;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckRegularArrowFlight()
    {
        const int s = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        CoopWorld Arena() => new(tuning, solo: true, arena: MovementChecks.FixtureArena);
        CoopWorld.Arrow Shot(int x, int y, int vx, int vy, int owner = 0) =>
            new() { Mode = 1, X = x * s, Y = y * s, Vx = vx * s, Vy = vy * s, Owner = owner, Cleared = 1 };
        static void Require(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException("Regular arrow check failed: " + description);
        }

        var skims = Arena();
        skims.FixtureArrows[0] = Shot(148, 59, 7, 1);
        skims.FixtureArrows[1] = Shot(79, 58, 1, -7, CoopWorld.GroundEnemy);
        skims.FixtureArrows[2] = Shot(163, 56, 0, 7);
        var restoredSkims = Arena();
        restoredSkims.Load(skims.InitialSnapshot());
        skims.Step(0, 0, seeking: false);
        restoredSkims.Step(0, 0, seeking: false);
        bool canSkim = tuning.Arrows.ArrowTerrainSkimPercent * 7 >= 100;
        Require(skims.Arrows[0].Mode == (canSkim ? 1 : 2) && skims.Arrows[1].Mode == (canSkim ? 1 : 2) &&
            skims.Arrows[2].Mode == 2, "shallow floor and wall shots skim, direct shot sticks");
        if (canSkim)
            Require(skims.Arrows[0].Vy == 0 && skims.Arrows[0].Vx == 7 * s &&
                skims.Arrows[1].Vx == 0 && skims.Arrows[1].Vy == -7 * s, "skim removes only the blocked component");
        Require(skims.InitialSnapshot().AsSpan().SequenceEqual(restoredSkims.InitialSnapshot()), "terrain skim survives restore");
        Require(skims.Impacts.SequenceEqual(restoredSkims.Impacts) &&
            skims.Impacts.Count(hit => hit.Kind == ImpactKind.ArrowTerrain) == (canSkim ? 1 : 3) &&
            skims.Impacts.Any(hit => hit is { Kind: ImpactKind.ArrowTerrain, SurfaceX: 0, SurfaceY: 1 }),
            "terrain feedback repeats after restore and skips grazing shots");

        var world = Arena();
        world.FixtureArrows[0] = Shot(160, 207, 0, 7, CoopWorld.GroundEnemy);
        world.FixtureArrows[1] = Shot(171, 213, 0, -7);
        world.Step(0, 0, seeking: false);
        Require(world.Arrows[0].Mode == 2 && world.Arrows[1].Mode == 1, "one-way terrain and enemy arrow persistence");
        Require((world.Sounds & WorldSound.Terrain) != 0, "terrain impact sound");
        world.FixtureActors[0].X = 160 * s;
        world.FixtureActors[0].Y = 205 * s;
        world.FixtureActors[0].Ammo = tuning.Player.ArrowInventoryCapacity;
        for (int tick = 0; tick < 15; tick++)
            world.Step(0, 0, seeking: false);
        Require(world.Arrows[0].Mode == 2, "full quiver leaves an embedded arrow in the world");
        world.FixtureActors[0].Ammo--;
        world.Step(0, 0, seeking: false);
        Require(world.Actors[0].Ammo == tuning.Player.ArrowInventoryCapacity && world.Arrows[0].Mode == 0,
            "recovering the embedded enemy arrow");

        world = Arena();
        world.FixtureArrows[0] = Shot(154, 25, 7, 0);
        world.FixtureArrows[1] = Shot(166, 25, -7, 0, CoopWorld.GroundEnemy);
        world.FixtureArrows[2] = Shot(144, 25, 7, 0);
        world.Step(0, 0, seeking: false);
        Require(world.Stats.Tinks == 1 && world.Arrows[0].Vx < 0 && world.Arrows[1].Vx > 0 &&
            world.Arrows[2].Ricochet == 0, "swept head-on tink and independent follow-up shot");
        Require((world.Sounds & WorldSound.Tink) != 0, "tink sound");
        Require(world.Arrows[0].PickupDelay > 0 && world.Arrows[0].DeflectUntil == 0, "tink delays pickup only");
        Require(world.Arrows[0].Vy == -tuning.Arrows.ArrowTinkHopSpeed * s / 60 &&
            world.Arrows[1].Vy == world.Arrows[0].Vy, "both tink arrows get the configured upward hop");
        var nearWall = Arena();
        nearWall.FixtureArrows[0] = Shot(85, 48, 7, 0);
        nearWall.FixtureArrows[1] = Shot(97, 48, -7, 0, CoopWorld.GroundEnemy);
        var wallRestored = Arena();
        wallRestored.Load(nearWall.InitialSnapshot());
        nearWall.Step(0, 0, seeking: false);
        wallRestored.Step(0, 0, seeking: false);
        Require(nearWall.Stats.Tinks == 1 && nearWall.InitialSnapshot().AsSpan().SequenceEqual(wallRestored.InitialSnapshot()),
            "head-on clash near terrain survives rollback");

        var parallel = Arena();
        parallel.FixtureArrows[0] = Shot(85, 48, 7, 0);
        parallel.FixtureArrows[1] = Shot(86, 48, 7, 0, CoopWorld.GroundEnemy);
        parallel.Step(0, 0, seeking: false);
        Require(parallel.Stats.Tinks == 0, "parallel arrows pass without deflecting");

        var separating = Arena();
        separating.FixtureArrows[0] = Shot(85, 48, -7, 0);
        separating.FixtureArrows[1] = Shot(86, 48, 7, 0, CoopWorld.GroundEnemy);
        separating.Step(0, 0, seeking: false);
        Require(separating.Stats.Tinks == 0, "arrows already moving apart do not deflect");
        var tink = new ArenaFeedback(new GameFeelTuning(), tuning);
        tink.Apply(FeedbackFrame.Capture(world));
        var heldArrow = tink.DrawnArrow(0, world.Arrows[0]);
        Require(heldArrow.Vx > 0 && world.Arrows[0].Vx < 0 && tink.Combat.Count == 1 &&
            tink.Combat[0] is { Sheet: CombatSheet.Crossfire, Row: 0 },
            "tink holds the incoming sprite while physics deflects the live arrow and shows one Crossfire clash");
        for (int frame = 0; frame < new GameFeelTuning().ClashHoldFrames; frame++)
            tink.Advance();
        Require(tink.DrawnArrow(0, world.Arrows[0]).Vx < 0, "tink pose hold expires");
        int leftBounce = world.Arrows[0].Vx, rightBounce = world.Arrows[1].Vx;
        int fallTick = 1 - world.Arrows[0].Vy / ((tuning.Arrows.ArrowGravity * s + 1800) / 3600);
        for (int tick = 0; tick < fallTick; tick++)
        {
            leftBounce = leftBounce * (100 - tuning.Arrows.ArrowBounceHorizontalDragPercent) / 100;
            rightBounce = rightBounce * (100 - tuning.Arrows.ArrowBounceHorizontalDragPercent) / 100;
            world.Step(0, 0, seeking: false);
        }
        Require(world.Arrows[0].Vx == leftBounce && world.Arrows[1].Vx == rightBounce &&
            world.Arrows[0].Vy > 0 && world.Arrows[1].Vy > 0, "both tink arrows lose horizontal speed and fall");
        for (int tick = 0; tick < 60 && world.Arrows[0].Vy * 60 < tuning.Arrows.ArrowLethalSpeed * s; tick++)
            world.Step(0, 0, seeking: false);
        Require(world.Arrows[0].Mode == 1 && world.Arrows[0].Vy * 60 >= tuning.Arrows.ArrowLethalSpeed * s,
            "a falling arrow regains lethal speed after a clash");
        // Use the same deflection state on a clear falling approach to a living target.
        var falling = Arena();
        falling.FixtureActors[0].Respawn = int.MaxValue;
        falling.Step(CoopInput.SpawnFlyingEye, 0, seeking: false);
        ref var flyer = ref falling.FixtureActors[CoopWorld.FirstFlyer];
        flyer.SpawnUntil = 0;
        flyer.X = flyer.PatrolX = 150 * s;
        flyer.Y = flyer.PatrolY = 202 * s;
        var spent = world.Arrows[0];
        spent.X = (150 + 7) * s;
        spent.Y = 174 * s;
        spent.Vx = -s;
        spent.Vy = 3 * s;
        falling.FixtureArrows[0] = spent;
        for (int tick = 0; tick < 10 && flyer.Respawn == 0; tick++)
            falling.Step(0, 0, seeking: false);
        Require(flyer.Respawn != 0, "a rearmed falling tink can kill");

        world = Arena();
        world.Step(CoopInput.SpawnFlyingEye, 0, seeking: false);
        world.Step(0, 0, seeking: false);
        world.Step(CoopInput.SpawnFlyingEye, 0, seeking: false);
        for (int id = CoopWorld.FirstFlyer; id < CoopWorld.BellEye; id++)
        {
            ref var light = ref world.FixtureActors[id];
            light.SpawnUntil = 0;
            light.X = light.PatrolX = (143 + (id - CoopWorld.FirstFlyer) * 20) * s;
            light.Y = light.PatrolY = 37 * s;
        }
        world.FixtureArrows[0] = Shot(133, 31, 7, 0);
        for (int tick = 0; tick < 6; tick++)
            world.Step(0, 0, seeking: false);
        Require(world.Stats.Hits == 2 && !world.IsTangible(CoopWorld.FirstFlyer + 1) &&
            world.Corpses[0].Target == CoopWorld.FirstFlyer + 1 && world.Corpses[0].Phase == CoopWorld.CorpsePhase.Attached &&
            world.Arrows[0].Mode == 1 && world.Arrows[0].Vx == 7 * s,
            "a fast arrow releases the first flyer and carries the second");

        world = Arena();
        foreach (var (direction, x, y) in new[]
        {
            (CoopInput.Up, 0, -1), (CoopInput.Down, 0, 1), (CoopInput.Left, -1, 0), (CoopInput.Right, 1, 0),
            (CoopInput.Up | CoopInput.Left, -1, -1), (CoopInput.Up | CoopInput.Right, 1, -1),
            (CoopInput.Down | CoopInput.Left, -1, 1), (CoopInput.Down | CoopInput.Right, 1, 1)
        })
        {
            foreach (int heldFrames in new[] { 1, 12 })
            {
                world = Arena();
                world.FixtureActors[0].X = 160 * s;
                world.FixtureActors[0].Y = 34 * s;
                for (int frame = 0; frame < heldFrames; frame++)
                    world.Step(direction | CoopInput.Shoot, 0, seeking: false);
                Require(world.Stats.Shots == 0, "holding aim does not fire");
                world.Step(0, 0, seeking: false);
                var launch = world.Arrows[0];
                int speed = tuning.Arrows.ArrowLaunchSpeed * s / 60;
                if (x != 0 && y != 0)
                    speed = speed * 181 / 256;
                Require(launch.Vx == speed * x && launch.Vy == speed * y &&
                    launch.Cleared != 0 && world.Stats.Shots == 1 &&
                    world.Actors[0].Ammo == tuning.Player.StartingArrows - 1, "eight-way, charge-independent muzzle launch");
                Require((world.Sounds & WorldSound.Bow) != 0, "bow release sound");
            }
        }

        Console.WriteLine("Regular arrow launch, seeking, terrain, full inventory, tinks, rearming, corpse carry passed.");
    }
}
