using System;
using System.Linq;
using Tower.Session.Configuration;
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
}
