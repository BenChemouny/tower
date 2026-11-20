using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Tower;

internal sealed partial class Arena
{
    private static GameplayTuning Tuning => GameplayConfiguration.Current;
    private static float LaunchBurstTime => Tuning.ArrowBurstTicks / 60f;
    private static float ShooterGraceTime => Tuning.ShooterGraceTicks / 60f;

    private sealed class Arrow
    {
        public Player Owner;
        public Vector2 Position;
        public Vector2 Velocity;
        public Vector2 Direction;
        public bool ClearedOwner;
        public bool HasWrapped;
        public float BurstRemaining = LaunchBurstTime;
        public bool Deflected;
        public float DistanceFallen;
        public bool Removed;
        public float FlightTime;
        public float RestTime;
        public bool Flying = true;
    }

    private readonly List<Arrow> arrows = new();
    private bool darkness;
    private bool seeking = true;
    private bool pauseHeld;

    public override void Update()
    {
        bool pause = MInput.Keyboard.Check(Keys.Enter)
            || GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start);
        if (pause && !pauseHeld)
            Paused = !Paused;
        pauseHeld = pause;
        if (!Paused)
            UpdateMatch();
    }

    private void UpdateMatch()
    {
        if (MInput.Keyboard.Pressed(Keys.R))
        {
            arrows.Clear();
            SimulationTick = 0;
            flyer.Reset();
            walker.ResetPatrol();
            player.Reset();
            player.Score = 0;
        }
        if (MInput.Keyboard.Pressed(Keys.H))
            seeking = !seeking;
        if (MInput.Keyboard.Pressed(Keys.F))
            darkness = !darkness;

        SimulationTick++;
        flyer.Step(SimulationTick, this);
        base.Update();
        UpdateArrows();
    }

    public bool CanDrop(Player player) => (int)player.Y == Ghost.Top &&
        player.Right > Ghost.Left && player.Left < Ghost.Right;

    public int WallAt(Player player)
    {
        foreach (int side in new[] { -1, 1 })
            if (Blocked(player, Wrap(player.Position + new Vector2(side * 3, 0)), false))
                return side;
        return 0;
    }

    public int LedgeAt(Player player)
    {
        foreach (int side in new[] { -1, 1 })
        {
            Vector2 beside = player.Position + new Vector2(side, 0);
            if (Blocked(player, Wrap(beside), false) &&
                !Blocked(player, Wrap(beside - Vector2.UnitY * 6), false))
                return side;
        }
        return 0;
    }

    public int EdgeAt(Player player)
    {
        foreach (int side in new[] { -1, 1 })
            if (!Blocked(player, Wrap(player.Position + new Vector2(side * 8, 1))))
                return side;
        return 0;
    }

    public CombatTarget BodyAt(CombatTarget mover, Vector2 position)
    {
        Vector2 movement = Difference(mover.Position, position);
        foreach (CombatTarget body in targets)
        {
            if (body == mover || !body.Alive)
                continue;
            Vector2 offset = Difference(position, body.Position) + position - body.Position;
            if (mover.Right + movement.X > body.Left + offset.X &&
                mover.Left + movement.X < body.Right + offset.X &&
                mover.Bottom + movement.Y > body.Top + offset.Y &&
                mover.Top + movement.Y < body.Bottom + offset.Y)
                return body;
        }
        return null;
    }

    public bool TryStomp(Player attacker, CombatTarget body)
    {
        float imageY = attacker.Y + Difference(attacker.Position, body.Position).Y;
        float top = body.Top + imageY - body.Y;
        if (!attacker.Enemies.Contains(body) || attacker.Bottom > top)
            return false;

        body.Hit(attacker);
        return true;
    }

    private static Vector2 Difference(Vector2 from, Vector2 to) =>
        Wrap(to - from + new Vector2(Width / 2, Height / 2)) - new Vector2(Width / 2, Height / 2);

    public void Shoot(Player owner, Vector2 aim) =>
        arrows.Add(new Arrow { Owner = owner, Direction = aim, Velocity = aim * Tuning.ArrowLaunchSpeed,
            Position = Wrap(owner.CenterPoint) });

    public void DropAmmo(Player player)
    {
        for (int i = 0; player.SpendArrow(); i++)
            arrows.Add(new Arrow { Owner = player, Flying = false,
                Position = Wrap(player.CenterPoint + new Vector2((i % 7 - 3) * 3, 3)) });
    }

    private void UpdateArrows()
    {
        float dt = Engine.DeltaTime;
        int steps = 1;
        foreach (Arrow arrow in arrows)
        {
            if (!arrow.Flying)
            {
                arrow.RestTime += dt;
                TryCollect(arrow);
                continue;
            }

            float maxSpeedThisFrame = Math.Max(55f, arrow.Velocity.Length() + Tuning.ArrowGravity * dt);
            steps = Math.Max(steps, (int)MathF.Ceiling(maxSpeedThisFrame * dt));
        }

        // Use the same substeps for all arrows so head-on shots cannot pass
        // through one another between frames.
        float stepTime = dt / steps;
        for (int step = 0; step < steps; step++)
        {
            foreach (Arrow arrow in arrows)
                if (arrow.Flying && !arrow.Removed)
                    MoveArrow(arrow, stepTime);

            DeflectCollidingArrows();
            // A knockout can append dropped ammo. Newly dropped arrows are at rest.
            for (int i = 0; i < arrows.Count; i++)
                if (arrows[i].Flying && !arrows[i].Removed)
                    ResolveArrowHit(arrows[i]);
        }

        arrows.RemoveAll(arrow => arrow.Removed);
    }

    private void TryCollect(Arrow arrow)
    {
        if (arrow.RestTime >= .25f && player.Alive &&
            Difference(arrow.Position, player.CenterPoint).LengthSquared() <= 64)
        {
            player.CollectArrow();
            arrow.Removed = true;
        }
    }

    private void UpdateVelocity(Arrow arrow, float dt)
    {
        if (seeking && !arrow.Deflected)
        {
            float speed = arrow.Velocity.Length();
            float bestDistance = Tuning.ArrowSeekingRange * Tuning.ArrowSeekingRange;
            Vector2 direction = arrow.Direction;
            uint bestId = uint.MaxValue;
            foreach (CombatTarget target in arrow.Owner.Enemies)
            {
                if (!target.Alive || target == arrow.Owner)
                    continue;
                Vector2 toTarget = Difference(arrow.Position, target.CenterPoint);
                float distance = toTarget.LengthSquared();
                if (distance <= 1 || distance > bestDistance ||
                    (distance == bestDistance && target.SimulationId >= bestId))
                    continue;
                var toward = toTarget / MathF.Sqrt(distance);
                if (Vector2.Dot(arrow.Direction, toward) <= .8f)
                    continue;
                bestDistance = distance;
                bestId = target.SimulationId;
                direction = toward;
            }

            if (speed > 0 && direction != arrow.Direction)
                arrow.Velocity = Vector2.Normalize(Vector2.Lerp(arrow.Direction, direction, dt * 3)) * speed;
        }

        arrow.Velocity.Y = Math.Min(Tuning.ArrowTerminalSpeed, arrow.Velocity.Y + Tuning.ArrowGravity * dt);
        if (arrow.Velocity.LengthSquared() > .001f)
            arrow.Direction = Vector2.Normalize(arrow.Velocity);
    }

    private void MoveArrow(Arrow arrow, float dt)
    {
        arrow.FlightTime = Math.Min(ShooterGraceTime, arrow.FlightTime + dt);

        // Split the transition step so the whole burst travels on the launch vector.
        float burst = Math.Min(dt, arrow.BurstRemaining);
        if (burst > 0)
        {
            arrow.BurstRemaining -= burst;
            MoveArrowTip(arrow, burst);
        }

        float arc = dt - burst;
        if (arc > 0 && arrow.Flying)
        {
            UpdateVelocity(arrow, arc);
            MoveArrowTip(arrow, arc);
        }
    }

    private static void MoveArrowTip(Arrow arrow, float dt)
    {
        Vector2 delta = arrow.Velocity * dt;
        Vector2 next = arrow.Position + new Vector2(delta.X, 0);
        bool wrappedX = next.X < 0 || next.X >= Width;
        next = Wrap(next);
        if (HitsTerrain(next))
        {
            arrow.Flying = false;
            return;
        }
        arrow.Position = next;
        arrow.HasWrapped |= wrappedX;

        next = arrow.Position + new Vector2(0, delta.Y);
        bool wrappedY = next.Y < 0 || next.Y >= Height;
        next = Wrap(next);
        if (HitsTerrain(next))
        {
            arrow.Flying = false;
            return;
        }
        arrow.Position = next;
        arrow.HasWrapped |= wrappedY;

        if (arrow.Deflected && delta.Y > 0)
        {
            arrow.DistanceFallen += delta.Y;
            if (arrow.DistanceFallen >= Tuning.DeflectedFallDistance)
                arrow.Deflected = false;
        }
    }

    private void DeflectCollidingArrows()
    {
        for (int i = 0; i < arrows.Count; i++)
        {
            Arrow a = arrows[i];
            if (!a.Flying || a.Removed || a.Deflected)
                continue;
            for (int j = i + 1; j < arrows.Count; j++)
            {
                Arrow b = arrows[j];
                if (!b.Flying || b.Removed || b.Deflected ||
                    (a.Velocity - b.Velocity).LengthSquared() < 1 ||
                    Difference(a.Position, b.Position).LengthSquared() > 4)
                    continue;

                Vector2 incoming = a.Velocity;
                Deflect(a, b.Velocity);
                Deflect(b, incoming);
                break;
            }
        }
    }

    private static void Deflect(Arrow arrow, Vector2 incoming)
    {
        arrow.Velocity = new Vector2(incoming.X * .55f, Math.Min(-55, incoming.Y * .55f));
        arrow.Direction = Vector2.Normalize(arrow.Velocity);
        arrow.BurstRemaining = 0;
        arrow.Deflected = true;
        arrow.DistanceFallen = 0;
    }

    private void ResolveArrowHit(Arrow arrow)
    {
        if (!arrow.ClearedOwner && !Overlaps(arrow.Owner, arrow.Position))
            arrow.ClearedOwner = true;

        bool shooterProtected = !arrow.ClearedOwner ||
            (!arrow.HasWrapped && arrow.FlightTime < ShooterGraceTime);
        foreach (CombatTarget target in targets)
        {
            if (!target.Alive || (target == arrow.Owner && shooterProtected) ||
                !Overlaps(target, arrow.Position))
                continue;
            if (target is Player catcher && catcher.Dodging)
            {
                catcher.CatchArrow();
                arrow.Removed = true;
                return;
            }
            if (!arrow.Deflected && arrow.Owner.CanHit(target))
            {
                target.Hit(arrow.Owner);
                arrow.Flying = false;
                return;
            }
        }
    }

    private static bool Overlaps(CombatTarget target, Vector2 point)
    {
        // An arrow tip occupies one pixel. Test the nearest wrapped image
        // against the target's collider bounds.
        Vector2 nearby = target.Position + Difference(target.Position, point);
        float x = MathF.Floor(nearby.X), y = MathF.Floor(nearby.Y);
        return x >= target.Left && x < target.Right && y >= target.Top && y < target.Bottom;
    }

    private static bool HitsTerrain(Vector2 point)
    {
        foreach (Rectangle platform in Platforms)
            if (platform.Contains((int)point.X, (int)point.Y))
                return true;
        return false;
    }

    private void DrawCombat()
    {
        if (darkness)
            Paint(0, 0, Width, Height, Color.Black * .90f);
        foreach (Arrow arrow in arrows)
        {
            for (int i = 0; i < 5; i++)
            {
                Vector2 p = Wrap(arrow.Position - arrow.Direction * i);
                Paint((int)p.X, (int)p.Y, 1, 1, arrow.Deflected && arrow.Flying ? Color.LightGray : Color.Khaki);
            }
        }

    }
}
