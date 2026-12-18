using System;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Session.Practice;

// Goals observe real impacts and inventory changes. Only the current exercise's
// inputs reach the practice world, so early shots cannot strand a later lesson.
internal sealed class TutorialLesson
{
    internal enum Goal
    {
        Walk, Jump, Dodge, AimLeft, RecoverArrow, Rescue,
        BreakTarget, CollectVolley, CatchArrow,
        Guard, DoubleGuard, ThrowSpear, RecoverSpear,
        ThrowRing, Bank, Return, Diagonal, RecoverRing,
        Complete
    }

    private static readonly Goal[] Basics = [Goal.Walk, Goal.Jump, Goal.Dodge, Goal.AimLeft, Goal.RecoverArrow, Goal.Rescue];
    private static readonly Goal[] Bow = [Goal.BreakTarget, Goal.CollectVolley, Goal.CatchArrow];
    private static readonly Goal[] Peltast = [Goal.Guard, Goal.DoubleGuard, Goal.ThrowSpear, Goal.RecoverSpear];
    private static readonly Goal[] Chakram = [Goal.ThrowRing, Goal.Bank, Goal.Return, Goal.Diagonal, Goal.RecoverRing];
    private const CoopInput Aim = Shoot | ShootAlt;
    private const CoopInput Walk = Left | Right;
    private readonly Goal[] goals;
    private readonly LevelFile level;
    private int pickups, retryTicks;
    private bool incoming;

    public TutorialKind Kind => level.Tutorial;
    public CoopWorld World { get; private set; }
    public int Index { get; private set; }
    public int Count => goals.Length;
    public Goal Current => Index == Count ? Goal.Complete : goals[Index];
    public int WalkTarget => level.Arena.Spawn(0).X + 54;
    public bool Retrying => retryTicks > 0;
    public bool Aiming => World.Actors[0].Aiming != 0;
    public bool InRange
    {
        get
        {
            foreach (var body in World.Corpses)
                if (body.Target == 1 && World.CanReach(0, body)) return true;
            return false;
        }
    }

    public TutorialLesson(LevelFile level)
    {
        this.level = level;
        goals = Kind switch
        {
            TutorialKind.Basics => Basics,
            TutorialKind.Bow => Bow,
            TutorialKind.Peltast => Peltast,
            TutorialKind.Chakram => Chakram,
            _ => throw new ArgumentException("Unknown tutorial room.")
        };
        Restart();
    }

    public void Restart()
    {
        Index = pickups = retryTicks = 0;
        incoming = false;
        var tuning = GameplayConfiguration.Current;
        // The dormant Flying Eye in First Steps keeps the rescue wave open.
        World = Kind == TutorialKind.Basics
            ? CoopWorld.CreateRevivePractice(tuning, level.Arena, rescueOnly: true)
            : new CoopWorld(tuning, solo: true, arena: level.Arena,
                peltastMask: Kind == TutorialKind.Peltast ? 1 : 0,
                chakramMask: Kind == TutorialKind.Chakram ? 1 : 0);
    }

    public int TargetHits
    {
        get
        {
            for (int i = 0; i < World.Arena.Dynamic.Length; i++)
                if (World.Arena.Dynamic[i].Kind == ArenaPieceKind.BreakableBlock)
                    return World.Tiles[i].BreakHits;
            return 0;
        }
    }

    public ArenaPoint? Marker
    {
        get
        {
            switch (Current)
            {
                case Goal.Walk: return new(WalkTarget, level.Arena.Spawn(0).Y);
                case Goal.BreakTarget when !NeedsAmmo:
                    foreach (var piece in World.Arena.Dynamic)
                        if (piece.Kind == ArenaPieceKind.BreakableBlock)
                            return new(piece.Bounds.Center.X, piece.Bounds.Y);
                    break;
                case Goal.RecoverArrow or Goal.CollectVolley or Goal.RecoverSpear or Goal.BreakTarget:
                    foreach (var arrow in World.Arrows)
                        if (arrow.Mode != 0 && arrow.Owner == 0)
                            return new(arrow.X / CoopWorld.Scale, arrow.Y / CoopWorld.Scale);
                    break;
                case Goal.Rescue:
                    foreach (var body in World.Corpses)
                        if (body.Target == 1 && World.IsReturnBody(body))
                            return new(body.X / CoopWorld.Scale, body.Y / CoopWorld.Scale - 24);
                    break;
                case Goal.Bank or Goal.Return or Goal.RecoverRing:
                    var ring = World.Chakrams[0];
                    if (ring.Mode != CoopWorld.ChakramMode.Held)
                        return new(ring.X / CoopWorld.Scale, ring.Y / CoopWorld.Scale);
                    break;
            }
            return null;
        }
    }

    public bool NeedsAmmo => World.Actors[0].Ammo == 0 && Current == Goal.BreakTarget && !InFlight;
    private bool InFlight
    {
        get
        {
            foreach (var arrow in World.Arrows)
                if (arrow.Mode == 1 && arrow.Owner == 0) return true;
            return false;
        }
    }

    private bool Impact(ImpactKind kind)
    {
        foreach (var impact in World.Impacts)
            if (impact.Kind == kind && impact.Target == 0) return true;
        return false;
    }

    private void Next()
    {
        Index++;
        incoming = false;
    }

    private CoopInput Controls(CoopInput input)
    {
        // Once a shot is drawn, the simulation remembers its direction until
        // release. Accept direction and fire in either order.
        CoopInput Draw(CoopInput direction)
        {
            if (!Aiming && (input & direction) != direction) return 0;
            var buttons = input & Aim;
            if (buttons == 0) return 0;
            return (input & direction) == direction ? buttons | direction : buttons;
        }
        return Current switch
        {
            Goal.Walk => input & Walk,
            Goal.Jump => input & Jump,
            Goal.Dodge or Goal.CatchArrow => (input & Right) != 0 && (input & CoopWorld.DodgeButtons) != 0
                ? input & (Right | CoopWorld.DodgeButtons)
                : Current == Goal.Dodge && World.Actors[0].JumpHold > 0 ? input & Jump : 0,
            Goal.AimLeft => World.Actors[0].Dash == 0 && World.Actors[0].Vy == 0 ? Draw(Left) : 0,
            Goal.RecoverArrow or Goal.CollectVolley => input & Walk,
            Goal.RecoverSpear => input & (Walk | (CoopInput)World.Actors[0].Aiming),
            Goal.Rescue => input & (Walk | CoopWorld.Give),
            Goal.BreakTarget => NeedsAmmo ? input & Walk : Draw(Right),
            Goal.Guard or Goal.DoubleGuard or Goal.ThrowSpear or Goal.ThrowRing => Draw(Right),
            Goal.Diagonal => Draw(Up | Right),
            Goal.Return or Goal.RecoverRing => World.Chakrams[0].Mode == CoopWorld.ChakramMode.Exhausted ? input & Walk : 0,
            _ => 0
        };
    }

    public void Step(CoopInput sampled)
    {
        if (retryTicks > 0)
        {
            if (--retryTicks == 0) Restart();
            return;
        }
        var input = Controls(sampled);
        var before = World.Stats;
        World.Step(input, 0, seeking: false);
        if (Current == Goal.Complete) return;
        var player = World.Actors[0];
        bool shot = World.Stats.Shots > before.Shots;
        switch (Current)
        {
            case Goal.Walk:
                if (player.X >= WalkTarget * CoopWorld.Scale) Next();
                break;
            case Goal.Jump:
                if (Impact(ImpactKind.Jump)) Next();
                break;
            case Goal.Dodge:
                if (Impact(ImpactKind.DodgeStart) && player.DodgeDirX > 0) Next();
                break;
            case Goal.AimLeft:
                if (shot) Next();
                break;
            case Goal.BreakTarget:
                if (World.Stats.BrokenTiles > 0)
                {
                    pickups = World.Stats.Pickups;
                    Next();
                }
                break;
            case Goal.RecoverArrow or Goal.CollectVolley or Goal.RecoverSpear:
                if (World.Stats.Pickups > pickups) Next();
                break;
            case Goal.Rescue:
                if (World.Revives(0) > 0) Next();
                break;
            case Goal.CatchArrow:
                if (Impact(ImpactKind.DodgeStart) && player.DodgeDirX > 0)
                    World.LaunchPracticeArrow(player.X / CoopWorld.Scale + 36, player.Y / CoopWorld.Scale - 9, -1);
                if (World.Stats.Catches > before.Catches) Next();
                break;
            case Goal.Guard:
                if (Aiming && !incoming)
                {
                    World.LaunchPracticeArrow(player.X / CoopWorld.Scale + 58, player.Y / CoopWorld.Scale - 9, -1);
                    incoming = true;
                }
                if (shot || Impact(ImpactKind.Defeat)) retryTicks = 50;
                else if (Impact(ImpactKind.PeltastBlock) || Impact(ImpactKind.PerfectBlock)) Next();
                break;
            case Goal.DoubleGuard:
                if (shot) retryTicks = 50;
                else if (player.Aiming == (int)Aim) Next();
                break;
            case Goal.ThrowSpear:
                if (shot && Aiming) Next();
                else if (shot) retryTicks = 50;
                break;
            case Goal.ThrowRing or Goal.Diagonal:
                if (shot) Next();
                break;
            case Goal.Bank:
                if (World.Chakrams[0].BounceTick > World.Chakrams[0].LaunchTick) Next();
                break;
            case Goal.Return or Goal.RecoverRing:
                if (World.Stats.Catches > before.Catches) Next();
                break;
        }
    }
}
