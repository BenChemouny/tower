using System;
using System.Collections.Generic;
using System.Linq;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckArrowTuning()
    {
        var tuning = GameplayConfiguration.Current;
        var world = new CoopWorld(GameplayConfiguration.Current);
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1,
            Owner = 0,
            X = 130 * CoopWorld.Scale,
            Y = 225 * CoopWorld.Scale,
            Vx = 1
        };
        for (int i = 0; i < tuning.Arrows.ArrowBurstTicks; i++)
        {
            world.Step(0, 0);
            if (world.Arrows[0].Y != 225 * CoopWorld.Scale)
                throw new InvalidOperationException("Gravity started during the configured burst.");
        }
        world.Step(0, 0);
        if (world.Arrows[0].Vy <= 0)
            throw new InvalidOperationException("Gravity did not start after the burst.");

        world = new CoopWorld(GameplayConfiguration.Current);
        var archer = world.Actors[0];
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1,
            Owner = 2,
            X = archer.X + 5 * CoopWorld.Scale,
            Y = archer.Y - 6 * CoopWorld.Scale,
            Vx = tuning.Arrows.ArrowLaunchSpeed * CoopWorld.Scale / 60
        };
        world.Step(CoopInput.Right | CoopInput.Dodge, 0);
        archer = world.Actors[0];
        if (world.Stats.Catches != 1 || archer.Vx != 0 || archer.Vy != 0 ||
            archer.Ammo != tuning.Player.StartingArrows + 1 || archer.CatchStop != tuning.Player.CatchStopTicks)
            throw new InvalidOperationException("Catch did not stop both velocity components.");
        world.Step(CoopInput.Right, 0);
        if (world.Actors[0].X != archer.X || world.Actors[0].Y != archer.Y)
            throw new InvalidOperationException("Movement resumed during the catch stop.");
        CheckArrowHitboxes();
        foreach (bool solo in new[] { true, false })
        {
            var patrol = new CoopWorld(GameplayConfiguration.Current, solo);
            patrol.Step(CoopInput.SpawnArcher | CoopInput.SpawnFlyingEye, 0);
            patrol.Step(0, 0);
            patrol.Step(CoopInput.SpawnFlyingEye, 0);
            var first = patrol.Actors[CoopWorld.FirstFlyer];
            var second = patrol.Actors[CoopWorld.FirstFlyer + 1];
            while (patrol.Tick < 60)
            {
                patrol.Step(0, 0);
                foreach (var arrow in patrol.Arrows)
                    if (arrow.Mode != 0 && CoopWorld.IsFlyer(patrol.Actors[arrow.Owner].Kind))
                        throw new InvalidOperationException("A flyer used the arrow pool.");
            }
            if (patrol.Stats.EnemyShots != 1 ||
                (patrol.Actors[CoopWorld.FirstFlyer].X == first.X && patrol.Actors[CoopWorld.FirstFlyer].Y == first.Y) ||
                (patrol.Actors[CoopWorld.FirstFlyer + 1].X == second.X && patrol.Actors[CoopWorld.FirstFlyer + 1].Y == second.Y))
                throw new InvalidOperationException("Expected two moving flyers and one Archer shot during the first 60 ticks.");
        }
        Console.WriteLine("Configured arrow burst, catch stop, and enemy patrols passed in solo and co-op.");
    }

    private static void CheckArrowHitboxes()
    {
        const int scale = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        const int floor = 120;
        int halfBody = tuning.Player.ActorWidthPixels * scale / 2;
        int halfDamage = halfBody - tuning.Arrows.ArrowDamageInsetPixels * scale;
        int halfPickup = halfBody + tuning.Arrows.ArrowPickupPaddingPixels * scale;
        const int seamX = (CoopWorld.Width - 1) * scale;
        int y = (floor - tuning.Player.ActorHeightPixels / 2) * scale;

        static CoopWorld AtSeam()
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
            world.FixtureActors[0].X = seamX;
            world.FixtureActors[0].Y = floor * scale;
            for (int i = CoopWorld.GroundEnemy; i < world.Actors.Length; i++)
                world.FixtureActors[i].Respawn = int.MaxValue;
            return world;
        }

        void ArrowAt(CoopWorld world, int distance, int mode, int vx = 0, int vy = 0)
        {
            int x = (world.Actors[0].X + distance) % (CoopWorld.Width * scale);
            world.FixtureArrows[0] = new CoopWorld.Arrow { X = x, Y = y, Owner = 2, Mode = mode, Rest = 12, Vx = vx, Vy = vy };
        }

        var pickup = AtSeam();
        ArrowAt(pickup, halfPickup + tuning.Arrows.ArrowLengthPixels * scale / 2, 2);
        pickup.Step(0, 0);
        if (pickup.Stats.Pickups != 1 || pickup.Actors[0].Ammo != tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Pickup failed at its expanded wrap boundary.");
        if ((pickup.Sounds & WorldSound.Pickup) == 0)
            throw new InvalidOperationException("Arrow pickup did not emit its sound cue.");

        var outside = AtSeam();
        ArrowAt(outside, halfPickup + tuning.Arrows.ArrowLengthPixels * scale, 2);
        outside.Step(0, 0);
        if (outside.Stats.Pickups != 0)
            throw new InvalidOperationException("An arrow outside pickup range was collected.");

        var miss = AtSeam();
        int fast = tuning.Arrows.ArrowLaunchSpeed * scale / 60;
        ArrowAt(miss, halfDamage + scale, 1, vy: -fast);
        miss.Step(0, 0);
        if (miss.Arrows[0].Mode != 1 || miss.Stats.Hits != 0)
            throw new InvalidOperationException("Arrow near miss registered damage.");

        var hit = AtSeam();
        ArrowAt(hit, halfDamage + scale - 1, 1, vy: -fast);
        hit.Step(0, 0);
        if (hit.Arrows[0].Mode != 3)
            throw new InvalidOperationException("Arrow just inside the damage box did not register.");

        var dodge = AtSeam();
        ArrowAt(dodge, halfPickup + tuning.Arrows.ArrowLengthPixels * scale / 2, 1, vx: fast);
        // Hold an active stationary dodge to check the hitbox rather than travel distance.
        dodge.FixtureActors[0].Dash = tuning.Player.DodgeTicks;
        dodge.FixtureActors[0].DashStarted = 0;
        dodge.FixtureActors[0].Previous = (int)CoopInput.Dodge;
        dodge.Step(CoopInput.Dodge, 0);
        if (dodge.Stats.Catches != 1 || dodge.Stats.Hits != 0 || dodge.Actors[0].Ammo != tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Active dodge did not catch an arrow on the pickup boundary.");
        if ((dodge.Sounds & WorldSound.Catch) == 0)
            throw new InvalidOperationException("Arrow catch did not emit its sound cue.");
        if (dodge.Impacts.Count != 1 || dodge.Impacts[0].Kind != ImpactKind.Catch || dodge.Impacts[0].Vx != fast)
            throw new InvalidOperationException("Arrow catch did not report its impact direction.");

        if (tuning.Player.CatchStopTicks > 1)
        {
            ArrowAt(dodge, 0, 1, vx: fast);
            int shield = dodge.Actors[0].Shield;
            int ammo = dodge.Actors[0].Ammo;
            var restored = AtSeam();
            restored.Load(dodge.InitialSnapshot());
            dodge.Step(0, 0);
            restored.Step(0, 0);
            if (dodge.Arrows[0].Ricochet == 0 || dodge.Arrows[0].Vx >= 0 ||
                dodge.Actors[0].Shield != shield || dodge.Actors[0].Ammo != ammo ||
                dodge.Stats.Catches != 1 || dodge.Stats.Hits != 0 ||
                !dodge.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                throw new InvalidOperationException("An arrow during catch-stop did not ricochet safely after rollback.");
        }

        var fullDodge = AtSeam();
        fullDodge.FixtureActors[0].Ammo = tuning.Player.ArrowInventoryCapacity;
        fullDodge.FixtureActors[0].Dash = tuning.Player.DodgeTicks;
        ArrowAt(fullDodge, 0, 1, vx: fast);
        fullDodge.Step(0, 0);
        if (fullDodge.Arrows[0].Ricochet == 0 || fullDodge.Stats.Hits != 0 || fullDodge.Stats.Catches != 0)
            throw new InvalidOperationException("An arrow did not bounce off an active dash with a full quiver.");

        var volley = AtSeam();
        for (int i = 0; i < 2; i++)
            volley.FixtureArrows[i] = new CoopWorld.Arrow
            {
                Mode = 3,
                Owner = CoopWorld.GroundEnemy,
                X = seamX,
                Y = y,
                Vx = fast,
                PendingTarget = 0,
                PendingUntil = volley.Tick + tuning.Player.HitGraceTicks + 1
            };
        var volleyRestored = AtSeam();
        volleyRestored.Load(volley.InitialSnapshot());
        volley.Step(CoopInput.Dodge, 0);
        volleyRestored.Step(CoopInput.Dodge, 0);
        if (volley.Stats.Catches != 1 || volley.Stats.Hits != 0 || volley.Actors[0].Shield != 0 ||
            volley.Arrows[0].Mode != 0 || volley.Arrows[1].Ricochet != 1 ||
            !volley.InitialSnapshot().AsSpan().SequenceEqual(volleyRestored.InitialSnapshot()))
            throw new InvalidOperationException("A late catch did not safely resolve the rest of its pending volley.");

        var returning = AtSeam();
        returning.FixtureActors[0].X = 2 * scale;
        returning.FixtureArrows[0] = new CoopWorld.Arrow
        { Mode = 1, Owner = 0, Cleared = 1, X = CoopWorld.Width * scale - 1, Y = y, Vx = fast };
        returning.Step(0, 0);
        if (returning.Arrows[0].Wrapped != 1 || tuning.Arrows.ArrowSelfDamage && returning.Arrows[0].Mode != 3)
            throw new InvalidOperationException("A returning arrow did not cross the seam with the expected self-hit rules.");

        var dashPickup = AtSeam();
        ArrowAt(dashPickup, halfPickup - 1, 2);
        dashPickup.Step(CoopInput.Right | CoopInput.Dodge, 0);
        if (dashPickup.Stats.Pickups != 1 || dashPickup.Actors[0].Ammo != tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Dashing through a resting arrow did not pick it up.");
        var slow = AtSeam();
        ArrowAt(slow, halfPickup + tuning.Arrows.ArrowLengthPixels * scale / 2, 1, vx: 1);
        slow.Step(0, 0);
        if (slow.Stats.Pickups != 1 || slow.Stats.Hits != 0 || slow.Actors[0].Shield != 0)
            throw new InvalidOperationException("A slow arrow could not be collected by its shaft.");

        var ricochet = AtSeam();
        ricochet.FixtureActors[0].Shield = 1;
        ArrowAt(ricochet, 0, 1, vx: fast);
        for (int i = 0; i <= tuning.Player.HitGraceTicks; i++)
            ricochet.Step(0, 0);
        if (ricochet.Actors[0].Shield != 0 || ricochet.Actors[0].Respawn != 0 ||
            ricochet.Arrows[0].Mode != 1 || ricochet.Arrows[0].Vx >= 0 ||
            Math.Abs(ricochet.Arrows[0].Vx) >= fast / 2 ||
            ricochet.Arrows[0].Vy != -tuning.Arrows.ArrowShieldHopSpeed * scale / 60 ||
            ricochet.Actors[0].Vx != fast * tuning.Player.ShieldRecoilPercent / 100 ||
            ricochet.Actors[0].Vy != -tuning.Player.ShieldRecoilLiftSpeed * scale / 60)
            throw new InvalidOperationException("A shield did not produce a weak ricochet.");
        if ((ricochet.Sounds & WorldSound.Shield) == 0 || (ricochet.Sounds & WorldSound.Hit) != 0)
            throw new InvalidOperationException("Shield absorption emitted the wrong sound cue.");

        if (ricochet.Actors[0].ProtectedUntil > ricochet.Tick + 1)
        {
            int hits = ricochet.Stats.Hits;
            ArrowAt(ricochet, 0, 1, vx: fast);
            ricochet.Step(0, 0);
            if (ricochet.Arrows[0].Ricochet != 1 || ricochet.Stats.Hits != hits ||
                ricochet.Actors[0].Respawn != 0)
                throw new InvalidOperationException("An arrow during shield grace did not ricochet immediately.");
        }

        var kill = AtSeam();
        ArrowAt(kill, 0, 1, vx: fast);
        for (int i = 0; i <= tuning.Player.HitGraceTicks; i++)
            kill.Step(0, 0);
        if (kill.Actors[0].Respawn == 0 || kill.Arrows[0].Mode != 1 || kill.Arrows[0].Vx != fast)
            throw new InvalidOperationException("A lethal hit did not preserve arrow velocity.");
        Console.WriteLine("Full-body pickup and catch, tip damage, shield ricochet, and lethal pass-through passed.");
    }

    private static void CheckTeamDamageAndEnemyInteractions()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool teammateDamage in new[] { true, false })
        {
            var preset = GameplayConfiguration.Current;
            var tuning = preset with { Arrows = preset.Arrows with { TeammateDamage = teammateDamage } };

            CoopWorld WithArrow(int owner)
            {
                var arena = new CoopWorld(tuning);
                for (int i = CoopWorld.GroundEnemy; i < arena.Actors.Length; i++)
                    arena.FixtureActors[i].Respawn = int.MaxValue;
                arena.FixtureActors[1].Shield = 1;
                arena.FixtureActors[1].X = 215 * scale;
                arena.FixtureActors[1].Y = 100 * scale;
                arena.FixtureArrows[0] = new CoopWorld.Arrow
                {
                    Mode = 1,
                    Owner = owner,
                    X = 215 * scale,
                    Y = 92 * scale,
                    Vx = tuning.Arrows.ArrowLaunchSpeed * scale / 60,
                    Cleared = 1,
                    Wrapped = 1
                };
                return arena;
            }

            var hit = WithArrow(0);
            var self = WithArrow(1);
            for (int t = 0; t <= tuning.Player.HitGraceTicks; t++)
            {
                hit.Step(0, 0);
                self.Step(0, 0);
            }
            if ((hit.Actors[1].Shield == 0) != teammateDamage || self.Actors[1].Shield != 0)
                throw new InvalidOperationException("Teammate or self-damage did not follow the rules.");

            var catchWorld = WithArrow(0);
            catchWorld.Step(0, CoopInput.Dodge);
            if (catchWorld.Stats.Catches != 1 || catchWorld.Actors[1].Shield == 0)
                throw new InvalidOperationException("Teammate arrow could not be caught.");
        }

        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        world.Step(CoopInput.SpawnArcher, 0);
        for (int i = 0; i < world.Actors.Length; i++)
            if (i != CoopWorld.GroundEnemy)
                world.FixtureActors[i].Respawn = int.MaxValue;
        ref var enemy = ref world.FixtureActors[CoopWorld.GroundEnemy];
        enemy.SpawnUntil = 0;
        enemy.X = 46 * scale;
        enemy.Y = 99 * scale + 1;
        enemy.Vy = scale;
        world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 2, Owner = 0, X = enemy.X, Y = enemy.Y - 8 * scale, Rest = 12 };
        world.Step(0, 0);
        if (world.Tiles[0].Mode != 1 || world.Stats.Pickups != 1 || enemy.Ammo != world.Tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Ground enemy did not trigger terrain or pick up an arrow.");
        world.FixtureTiles[0].Mode = 2;
        world.FixtureTiles[0].Y = enemy.Y - (world.BodyHeight(CoopWorld.GroundEnemy, enemy) + CoopWorld.TileSize) * scale;
        world.FixtureTiles[0].Vy = 2 * scale;
        world.Step(0, 0);
        if (enemy.Respawn == 0)
            throw new InvalidOperationException("Falling terrain did not hurt the enemy.");
        Console.WriteLine("Teammate damage on/off, self-hits, teammate catches, and enemy interactions passed.");
    }

    private static void CheckArrowSupports()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool solo in new[] { true, false })
        {
            CoopWorld Arena()
            {
                var arena = new CoopWorld(GameplayConfiguration.Current, solo, MovementChecks.FixtureArena);
                for (int i = 0; i < arena.Actors.Length; i++)
                    arena.FixtureActors[i].Respawn = int.MaxValue;
                return arena;
            }

            var world = Arena();
            world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 45 * scale, Y = 97 * scale, Vy = 4 * scale };
            world.Step(0, 0, seeking: false);
            var attached = world.Arrows[0];
            if (attached.Mode != 2 || attached.SupportTile != 1)
                throw new InvalidOperationException("Arrow failed to attach to the falling platform.");

            world.FixtureTiles[0].Mode = 1;
            world.FixtureTiles[0].Timer = 1;
            var replay = Arena();
            replay.Load(world.InitialSnapshot());
            for (int i = 0; i < 120; i++)
            {
                world.Step(0, 0, seeking: false);
                replay.Step(0, 0, seeking: false);
                if (!world.InitialSnapshot().AsSpan().SequenceEqual(replay.InitialSnapshot()))
                    throw new InvalidOperationException("Restored arrow attachment diverged.");
                var tile = world.Tiles[0];
                var arrow = world.Arrows[0];
                if (tile.Mode == 3)
                {
                    if (arrow.Mode != 1 || arrow.SupportTile != 0 || arrow.Vx != 0 || arrow.Vy != 0)
                        throw new InvalidOperationException("Arrow failed to drop when its platform disappeared.");
                    world.Step(0, 0, seeking: false);
                    if (world.Arrows[0].Vy <= 0)
                        throw new InvalidOperationException("Released arrow did not resume falling.");
                    break;
                }
                if (i == 119 || arrow.Mode != 2 || arrow.Y != tile.Y + attached.SupportOffsetY)
                    throw new InvalidOperationException("Arrow failed to follow the falling platform.");
            }

            world = Arena();
            for (int hit = 0; hit < 3; hit++)
            {
                world.FixtureArrows[hit] = new CoopWorld.Arrow
                { Mode = 1, Owner = 0, X = 107 * scale, Y = (82 + hit * 6) * scale, Vx = 4 * scale };
                var restored = Arena();
                restored.Load(world.InitialSnapshot());
                world.Step(0, 0, seeking: false);
                restored.Step(0, 0, seeking: false);
                bool shatters = hit == 2;
                if (world.Tiles[1].BreakHits != hit + 1 || world.Tiles[1].Mode != (shatters ? 3 : 0) ||
                    world.Arrows[hit].Mode != (shatters ? 1 : 2) ||
                    world.Stats.BrokenTiles != (shatters ? 1 : 0) ||
                    world.Impacts.Count(e => e.Kind == ImpactKind.BreakableShatter) != (shatters ? 1 : 0) ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"Breakable block hit {hit + 1} failed: hits={world.Tiles[1].BreakHits}, block={world.Tiles[1].Mode}, arrow={world.Arrows[hit].Mode}, broken={world.Stats.BrokenTiles}.");
            }
            if (world.Arrows[2].Vx != 0)
                throw new InvalidOperationException("Arrow failed to drop when it broke terrain.");
            world.Step(0, 0, seeking: false);
            if (world.Arrows[0].SupportTile != 0 || world.Arrows[0].Mode != 1 || world.Arrows[2].Vy <= 0)
                throw new InvalidOperationException("Arrows did not fall after breaking terrain.");
        }
        Console.WriteLine("Solo and co-op platform attachment, three-hit breakable blocks, arrow drops, and rollback restore checks passed.");
    }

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
        Require(world.Arrows[0].DeflectUntil > world.Tick, "harmless grace after tink");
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
        Require(heldArrow.Vx > 0 && world.Arrows[0].Vx < 0 && tink.Particles.Count == 10,
            "tink holds the incoming sprite while physics deflects the live arrow and emits sparks");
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
        for (int tick = 0; tick < 60 && world.Arrows[0].Harmless > 0 && world.Arrows[0].Mode == 1; tick++)
            world.Step(0, 0, seeking: false);
        Require(world.Arrows[0].Mode == 1 && world.Arrows[0].Harmless == 0 &&
            world.Arrows[0].Vy * 60 >= tuning.Arrows.ArrowDeflectionLethalFallSpeed * s, $"gravity naturally rearms a high tink ({world.Arrows[0].Mode}, {world.Arrows[0].X / s}, {world.Arrows[0].Y / s}, {world.Arrows[0].Harmless}, {world.Arrows[0].Vy})");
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
        spent.DeflectUntil = falling.Tick;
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
        Require(world.Stats.Hits == 1 && world.IsTangible(CoopWorld.FirstFlyer + 1) &&
            world.Corpses[0].Target == CoopWorld.FirstFlyer && world.Corpses[0].Phase == CoopWorld.CorpsePhase.Attached &&
            world.Arrows[0].Mode == 1 && world.Arrows[0].Vx == 7 * s,
            "the arrow carries the first flyer past the second");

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

    private static void CheckArrowAssist()
    {
        var tuning = GameplayConfiguration.Current;
        const int scale = CoopWorld.Scale;
        const int flyer = CoopWorld.FirstFlyer;
        const CoopInput aim = CoopInput.Right | CoopInput.Shoot;
        void Require(bool value, string message)
        {
            if (!value)
                throw new InvalidOperationException("Arrow assist: " + message);
        }

        CoopWorld Arena(int startX, int targetX, int targetY, ArenaPiece? obstacle, int startY = 90)
        {
            var pieces = new List<ArenaPiece>
            {
                new(ArenaPieceKind.Player1Spawn, startX, startY, 1, 1),
                new(ArenaPieceKind.Player2Spawn, 250, 160, 1, 1)
            };
            if (obstacle is { } piece)
                pieces.Add(piece);
            var world = new CoopWorld(tuning, solo: true, arena: new ArenaDefinition(pieces));
            world.FixtureActors[flyer] = new CoopWorld.Actor
            { Kind = ArenaPieceKind.FlyingEye, X = targetX * scale, Y = targetY * scale, PatrolX = targetX * scale, PatrolY = targetY * scale };
            return world;
        }

        foreach (var (name, startX, startY, targetX, targetY, obstacle, expectedTurn) in new[]
        {
            ("open", 100, 90, 124, 97, (ArenaPiece?)null, 1),
            ("wide release", 100, 90, 124, 104, (ArenaPiece?)null, 1),
            ("solid wall", 100, 90, 124, 97, new ArenaPiece(ArenaPieceKind.SolidBlock, 113, 78, 2, 20), 0),
            ("one-way from above", 100, 90, 124, 98, new ArenaPiece(ArenaPieceKind.OneWayPlatform, 111, 85, 18, 3), 0),
            ("one-way from below", 100, 90, 124, 79, new ArenaPiece(ArenaPieceKind.OneWayPlatform, 111, 77, 18, 3), -1),
            ("horizontal wrap", CoopWorld.Width - 10, 90, 16, 97, (ArenaPiece?)null, 1),
            ("vertical wrap", 100, 6, 124, 10, (ArenaPiece?)null, 1)
        })
        {
            var enabled = Arena(startX, targetX, targetY, obstacle, startY);
            var disabled = Arena(startX, targetX, targetY, obstacle, startY);
            enabled.Step(aim, 0);
            disabled.Step(aim, 0, seeking: false);
            Require(enabled.Stats.Shots == 0, name + " fired while held");
            var restored = Arena(startX, targetX, targetY, obstacle, startY);
            restored.Load(enabled.InitialSnapshot());
            enabled.Step(CoopInput.Right, 0);
            restored.Step(CoopInput.Right, 0);
            disabled.Step(CoopInput.Right, 0, seeking: false);
            if (tuning.Arrows.ArrowLaunchAssistRange == 36 && tuning.Arrows.ArrowLaunchAssistTurn == 2196)
                Require(Math.Sign(enabled.Arrows[0].Vy) == expectedTurn, name + " launch correction");
            Require(enabled.Stats.Shots == 1 && disabled.Arrows[0].Vy == 0 &&
                enabled.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()),
                name + " release, toggle, or rollback");
            var flight = Arena(startX, targetX, targetY, obstacle, startY);
            flight.FixtureArrows[0] = new CoopWorld.Arrow
            {
                Mode = 1,
                Age = 1,
                Vx = 3 * scale,
                X = (startX + 5) * scale,
                Y = ((startY - 9 + CoopWorld.Height) % CoopWorld.Height) * scale
            };
            flight.Step(0, 0);
            if (tuning.Arrows.ArrowBurstTicks > 1 && tuning.Arrows.ArrowSeekTurn == 36 && tuning.Arrows.ArrowSeekingRange == 70)
                Require(Math.Sign(flight.Arrows[0].Vy) == (name == "wide release" ? 0 : expectedTurn), name + " early-flight steering");
            Console.WriteLine($"Assist {name}: release Vy {enabled.Arrows[0].Vy / (double)scale:0.000}, " +
                $"early-flight Vy {flight.Arrows[0].Vy / (double)scale:0.000} px/tick.");
        }

        foreach (int halfPixelsAbove in new[] { -2, 1, 3, 5 })
        {
            var graze = Arena(30, 160, 100, null);
            var patrol = Arena(30, 160, 100, null);
            patrol.Step(0, 0, seeking: false);
            var target = patrol.Actors[flyer];
            int top = target.Y - patrol.BodyHeight(flyer, target) * scale;
            graze.FixtureArrows[0] = new CoopWorld.Arrow
            {
                Mode = 1, Owner = 0, Cleared = 1, Vx = 3 * scale,
                X = target.X - 7 * scale, Y = top - halfPixelsAbove * scale / 2
            };
            graze.Step(0, 0, seeking: false);
            Require(graze.Stats.Hits == (halfPixelsAbove < 4 ? 1 : 0), "Flying Eye graze boundary");
            Console.WriteLine($"Flying Eye graze {halfPixelsAbove / 2.0:+0.0;-0.0} px above body: hits {graze.Stats.Hits}");
        }

        var versusPieces = new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 100, 90, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 124, 97, 1, 1)
        };
        var pvp = new ArenaDefinition(versusPieces, pvp: true);
        var pve = new ArenaDefinition(versusPieces);
        Require(LevelFiles.Decode(LevelFiles.Encode(pvp)).PvP &&
            !LevelFiles.Decode(LevelFiles.Encode(pve)).PvP &&
            !LevelFiles.Fingerprint(pvp).AsSpan().SequenceEqual(LevelFiles.Fingerprint(pve)),
            "level mode survives replay serialization and distinguishes peer fingerprints");
        foreach (var arena in new[] { pvp, pve })
        {
            var launch = new CoopWorld(tuning, arena: arena);
            launch.Step(aim, 0);
            launch.Step(CoopInput.Right, 0);
            if (tuning.Arrows.ArrowLaunchAssistRange == 36 && tuning.Arrows.ArrowLaunchAssistTurn == 2196)
                Require((launch.Arrows[0].Vy > 0) == arena.PvP, "launch assist against another player follows level mode");

            var flight = new CoopWorld(tuning, arena: arena);
            flight.FixtureArrows[0] = new CoopWorld.Arrow
            { Mode = 1, X = 105 * scale, Y = 81 * scale, Vx = 3 * scale, Age = 1 };
            flight.Step(0, 0);
            if (tuning.Arrows.ArrowBurstTicks > 1 && tuning.Arrows.ArrowSeekTurn == 36 && tuning.Arrows.ArrowSeekingRange == 70)
                Require((flight.Arrows[0].SeekTarget == 2 && flight.Arrows[0].Vy > 0) == arena.PvP,
                    "early seeking against another player follows level mode");
        }
        Console.WriteLine("PvP and PvE level fingerprints, replay mode, and player-to-player arrow assist passed.");

        var early = Arena(30, 156, 102, null);
        var off = Arena(30, 156, 102, null);
        foreach (var world in new[] { early, off })
            world.FixtureArrows[0] = new CoopWorld.Arrow
            { Mode = 1, X = 110 * scale, Y = 80 * scale, Vx = 3 * scale, Age = 1 };
        early.Step(0, 0);
        off.Step(0, 0, seeking: false);
        if (tuning.Arrows.ArrowBurstTicks > 1 && tuning.Arrows.ArrowSeekTurn >= 2 && tuning.Arrows.ArrowSeekingRange >= 50)
            Require(early.Arrows[0].SeekTarget == flyer + 1 && early.Arrows[0].Vy > 0 && off.Arrows[0].Vy == 0,
                "early steering should turn before gravity");
        Console.WriteLine($"Assist flight tick 2: Vy {early.Arrows[0].Vy / (double)scale:0.000} px/tick (off: {off.Arrows[0].Vy / (double)scale:0.000}).");

        foreach (var world in new[] { early, off })
        {
            world.FixtureArrows[0].Age = tuning.Arrows.ArrowBurstTicks;
            world.FixtureArrows[0].Vy = 0;
            world.Step(0, 0, seeking: world == early);
        }
        Require(early.Arrows[0].SeekTarget == 0 && early.Arrows[0].Vy == off.Arrows[0].Vy && off.Arrows[0].Vy > 0,
            "gravity starts without seeking");
        Console.WriteLine($"Assist gravity tick {tuning.Arrows.ArrowBurstTicks + 1}: Vy {early.Arrows[0].Vy / (double)scale:0.000} px/tick, seeking off.");
    }
}
