using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Monocle;

namespace Tower;

internal class Player : CombatTarget
{
    // Movement constants and the running, gravity and jump formulas come from
    // old-player-code/Player.cs. This arena supplies its own terrain and input.
    public const float MaxFall = 160f;
    private const float Gravity = 900f;
    private const float HalfGravThreshold = 40f;
    private const float FastMaxFall = 240f;
    private const float FastMaxAccel = 300f;
    public const float MaxRun = 90f;
    public const float RunAccel = 1000f;
    private const float RunReduce = 400f;
    private const float AirMult = .65f;
    private const float JumpGraceTime = 0.1f;
    private const float JumpSpeed = -105f;
    private const float JumpHBoost = 40f;
    private const float VarJumpTime = .2f;

    private const float DashSpeed = 240f;
    private const float EndDashSpeed = 160f;
    private const float DashTime = .15f;
    private const float DashCooldown = .2f;
    private const float WallJumpForceTime = .16f;
    private const float WallJumpHSpeed = MaxRun + JumpHBoost;

    private readonly Arena arena;
    private readonly Vector2 spawn;
    private readonly Hitbox standing = new(8, 11, -4, -11);
    private readonly Hitbox crouched = new(8, 6, -4, -6);
    private ArcherInput previous;
    private Vector2 Speed;
    private Vector2 remainder;
    private float jumpGraceTimer;
    private float varJumpTimer;
    private float varJumpSpeed;
    private float jumpBuffer;
    private float maxFall = MaxFall;
    private float dodgeTimer;
    private float dodgeCooldown;
    private float wallForce;
    private float edgeTimer;
    private float respawnTimer;
    private float catchStop;
    private bool slide;
    public int Facing { get; private set; }
    public bool Ducking => Collider == crouched;
    public bool Dodging => dodgeTimer > 0;
    public bool FastFalling { get; private set; }
    public override bool Alive => respawnTimer <= 0;
    public bool Shield { get; private set; }
    public bool Aiming { get; private set; }
    public float EmptyFlash { get; private set; }
    public Vector2 Aim { get; private set; }
    public override Vector2 CenterPoint => Position - Vector2.UnitY * (Ducking ? 3 : 6);
    public int Ammo { get; private set; }
    public HashSet<CombatTarget> Enemies { get; } = new();
    public bool SelfDamage { get; set; } = true;
    public bool FriendlyFire { get; set; }

    public bool CanHit(CombatTarget target) => target == this
        ? SelfDamage : FriendlyFire || Enemies.Contains(target);
    public int Score { get; set; }

    public Player(Arena arena, Vector2 spawn, uint id = 1) : base(id, spawn)
    {
        this.arena = arena;
        this.spawn = spawn;
        Reset();
    }

    public void Reset()
    {
        Position = spawn;
        Speed = remainder = Vector2.Zero;
        jumpGraceTimer = varJumpTimer = jumpBuffer = dodgeTimer = dodgeCooldown =
            wallForce = edgeTimer = respawnTimer = catchStop = EmptyFlash = 0;
        maxFall = MaxFall;
        previous = default;
        Facing = 1;
        Shield = true;
        Collider = standing;
        Aiming = slide = FastFalling = false;
        Ammo = 3;
    }

    public override void Update()
    {
        base.Update();
        var input = ReadInput();
        var before = previous;
        previous = input;
        float dt = Engine.DeltaTime;
        if (!Alive)
        {
            respawnTimer -= dt;
            if (Alive)
            {
                if (arena.BodyAt(this, spawn) == null)
                    Reset();
                else
                    respawnTimer = dt;
            }
            return;
        }

        EmptyFlash = Math.Max(0, EmptyFlash - dt);
        dodgeCooldown = Math.Max(0, dodgeCooldown - dt);
        wallForce = Math.Max(0, wallForce - dt);
        if (catchStop > 0)
        {
            catchStop -= dt;
            return;
        }
        bool onGround = Speed.Y >= 0 &&
            (arena.Blocked(this, Position + Vector2.UnitY) ||
             arena.BodyAt(this, Position + Vector2.UnitY) != null);
        int moveX = (int)input.Direction.X;
        bool dodgePressed = input.Dodge && !before.Dodge;
        if (moveX != 0 && !Aiming && !Dodging && wallForce == 0)
            Facing = moveX;

        bool wasAiming = Aiming;
        UpdateAim(input, before, dodgePressed);
        if (Dodging)
        {
            MoveBySpeed(Math.Min(dt, dodgeTimer));
            dodgeTimer = Math.Max(0, dodgeTimer - dt);
            if (!Dodging)
            {
                Speed.X = Calc.Approach(Speed.X, 0, DashSpeed - EndDashSpeed);
                if (slide)
                    Speed.Y = 0;
                slide = false;
            }
            return;
        }

        if (onGround && input.Down && !Aiming)
            Collider = crouched;
        else if (Ducking)
        {
            Collider = standing;
            if (arena.Blocked(this, Position))
                Collider = crouched;
        }

        if (dodgePressed && dodgeCooldown == 0)
        {
            slide = onGround && Ducking;
            var direction = slide || input.Direction == Vector2.Zero
                ? new Vector2(Facing, 0) : Vector2.Normalize(input.Direction);
            Speed = direction * (slide ? DashSpeed * 1.15f : DashSpeed);
            dodgeTimer = DashTime;
            dodgeCooldown = DashTime + DashCooldown;
            jumpGraceTimer = varJumpTimer = jumpBuffer = wallForce = 0;
            MoveBySpeed(dt);
            dodgeTimer -= dt;
            return;
        }

        bool jumpPressed = input.Jump && !before.Jump;
        jumpBuffer = jumpPressed ? .1f : Math.Max(0, jumpBuffer - dt);
        if (!Aiming && input.Down && jumpBuffer > 0 && arena.CanDrop(this))
        {
            Position = Arena.Wrap(Position + Vector2.UnitY);
            Speed.Y = Math.Max(Speed.Y, 12);
            jumpGraceTimer = jumpBuffer = 0;
            onGround = false;
        }
        jumpGraceTimer = onGround ? JumpGraceTime : Math.Max(0, jumpGraceTimer - dt);
        varJumpTimer = Math.Max(0, varJumpTimer - dt);

        int wall = arena.WallAt(this);
        int ledge = !onGround && Speed.Y >= 0 && !Aiming ? arena.LedgeAt(this) : 0;
        if (ledge != 0 && moveX == ledge && jumpBuffer == 0)
        {
            Speed = remainder = Vector2.Zero;
            return;
        }
        if (onGround && input.Down && !Aiming)
        {
            int edge = arena.EdgeAt(this);
            edgeTimer = edge == 0 ? 0 : edgeTimer + dt;
            if (edgeTimer > .25f)
                Move(1, new Vector2(edge, 0));
        }
        else
            edgeTimer = 0;

        bool aimControlsDirection = Aiming || wasAiming && !input.Shoot;
        if (aimControlsDirection || Ducking)
            moveX = 0;
        if (aimControlsDirection && onGround)
            Speed.X = remainder.X = 0;

        float mult = onGround ? 1 : AirMult;
        float max = MaxRun;
        if (wallForce == 0 && !aimControlsDirection)
        {
            if (Math.Abs(Speed.X) > max && Math.Sign(Speed.X) == moveX)
                Speed.X = Calc.Approach(Speed.X, max * moveX, RunReduce * mult * Engine.DeltaTime);
            else
                Speed.X = Calc.Approach(Speed.X, max * moveX, RunAccel * mult * Engine.DeltaTime);
        }

        bool fastFall = input.Down && !aimControlsDirection;
        maxFall = Calc.Approach(maxFall, fastFall && Speed.Y >= MaxFall ? FastMaxFall : MaxFall,
            FastMaxAccel * dt);
        if (!onGround)
        {
            mult = Math.Abs(Speed.Y) < HalfGravThreshold && input.Jump ? .5f : 1f;
            float fallLimit = wall != 0 && wall == moveX && !fastFall ? 20f : maxFall;
            Speed.Y = Calc.Approach(Speed.Y, fallLimit, Gravity * mult * Engine.DeltaTime);
        }

        if (varJumpTimer > 0)
        {
            if (input.Jump)
                Speed.Y = Math.Min(Speed.Y, varJumpSpeed);
            else
                varJumpTimer = 0;
        }

        if (!Aiming && jumpBuffer > 0 && jumpGraceTimer > 0)
            Jump(moveX);
        else if (!Aiming && jumpBuffer > 0 && !onGround && (ledge != 0 || wall != 0))
        {
            int side = ledge != 0 ? ledge : wall;
            Jump(0);
            Speed.X = ledge != 0 && input.Direction.X == side ? 0 : -side * WallJumpHSpeed;
            wallForce = WallJumpForceTime;
        }

        FastFalling = !onGround && fastFall && Speed.Y > MaxFall;
        MoveBySpeed(dt);
    }

    protected virtual ArcherInput ReadInput() => ArcherInput.Read();

    private void Bounce()
    {
        Jump(0);
        remainder.Y = 0;
        if (!previous.Jump)
        {
            varJumpTimer = 0;
            Speed.Y *= .65f;
        }
    }

    private void MoveBySpeed(float dt)
    {
        remainder += Speed * dt;
        int x = (int)Math.Round(remainder.X);
        int y = (int)Math.Round(remainder.Y);
        remainder -= new Vector2(x, y);
        if (Move(x, Vector2.UnitX))
            Speed.X = remainder.X = 0;
        if (Move(y, Vector2.UnitY))
        {
            if (y < 0)
                varJumpTimer = 0;
            Speed.Y = remainder.Y = 0;
        }
    }

    private void UpdateAim(ArcherInput input, ArcherInput before, bool dodgePressed)
    {
        if (input.Shoot && !before.Shoot && !Dodging)
        {
            Aim = new Vector2(Facing, 0);
            Aiming = Ammo > 0;
            if (!Aiming)
                EmptyFlash = .35f;
        }

        if (!Aiming)
            return;
        if (input.Direction != Vector2.Zero)
            Aim = Vector2.Normalize(input.Direction);
        if (dodgePressed && dodgeCooldown == 0)
        {
            Aiming = false;
            return;
        }
        if (!input.Shoot)
        {
            Aiming = false;
            if (SpendArrow())
                arena.Shoot(this, Aim);
        }
    }

    public void CatchArrow()
    {
        CollectArrow();
        Speed = remainder = Vector2.Zero;
        dodgeTimer = varJumpTimer = wallForce = 0;
        slide = false;
        catchStop = GameplayConfiguration.Current.CatchStopTicks / 60f;
    }

    public void CollectArrow() => Ammo++;

    public bool SpendArrow()
    {
        if (Ammo == 0)
            return false;
        Ammo--;
        return true;
    }

    public override void Hit(Player attacker)
    {
        if (Shield)
            Shield = false;
        else
        {
            arena.DropAmmo(this);
            respawnTimer = 1.1f;
            if (attacker != this && attacker.Enemies.Contains(this))
                attacker.Score++;
        }
    }

    private void Jump(int moveX)
    {
        jumpBuffer = 0;
        jumpGraceTimer = 0;
        varJumpTimer = VarJumpTime;
        Speed.X += JumpHBoost * moveX;
        Speed.Y = JumpSpeed;
        varJumpSpeed = Speed.Y;
    }

    private bool Move(int distance, Vector2 axis)
    {
        int direction = Math.Sign(distance);
        while (distance != 0)
        {
            Vector2 next = Arena.Wrap(Position + axis * direction);
            bool downward = axis.Y > 0 && direction > 0;
            bool dropping = downward && !Aiming && !Dodging && previous.Down && jumpBuffer > 0;
            if (arena.Blocked(this, next, downward, dropping))
                return true;
            CombatTarget body = arena.BodyAt(this, next);
            if (body != null)
            {
                if (downward && arena.TryStomp(this, body))
                {
                    Bounce();
                    return false;
                }

                return true;
            }
            if (dropping && arena.CanDrop(this))
                jumpGraceTimer = jumpBuffer = 0;
            Position = next;
            distance -= direction;
        }

        return false;
    }
}
