using System;
using Tower.Simulation;

namespace Tower.Session.Tools;

internal sealed record BossParameter(string Name, Func<BossDraft, int> Read, Func<BossDraft, int, BossDraft> Write,
    int Min = 1, int Max = 1800, int Step = 1, string[] Labels = null)
{
    internal string Format(BossDraft d) => Labels == null ? Read(d).ToString() : Labels[Read(d)];
    internal BossDraft Adjust(BossDraft d, int direction)
    {
        int value = Read(d) + direction * Step;
        return Write(d, Labels != null ? (value + Labels.Length) % Labels.Length : Math.Clamp(value, Min, Max));
    }

    private static readonly string[] Toggle = ["Off", "On"];

    // Typed accessors also work in trimmed Web builds. All groups share the same
    // validation, preview, history and reset operations.
    private static readonly BossParameter[] Volley =
    [
        new("Track", d => d.Settings.Volley.TrackTicks,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { TrackTicks = v } } }),
        new("Warning", d => d.Settings.Volley.WarningTicks,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { WarningTicks = v } } }),
        new("Pulses", d => d.Settings.Volley.Pulses,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { Pulses = v } } }, 1, 16),
        new("Interval", d => d.Settings.Volley.IntervalTicks,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { IntervalTicks = v } } }),
        new("Rays", d => d.Settings.Volley.Rays,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { Rays = v } } }, 1, 15),
        new("Spread", d => d.Settings.Volley.Spread,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { Spread = v } } }, 1, 384),
        new("Speed", d => d.Settings.Volley.Speed,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { Speed = v } } }, 1, 1200, 5),
    ];

    private static readonly BossParameter[] Targeting =
    [
        new("Select", d => (int)d.Settings.Targeting.Policy,
            (d, v) => d with { Settings = d.Settings with { Targeting = d.Settings.Targeting with { Policy = (TargetPolicy)v } } }, Labels: Enum.GetNames<TargetPolicy>()),
        new("Sight", d => d.Settings.Targeting.RequireSight ? 1 : 0,
            (d, v) => d with { Settings = d.Settings with { Targeting = d.Settings.Targeting with { RequireSight = v != 0 } } }, Labels: Toggle),
        new("Protected", d => d.Settings.Targeting.IncludeProtected ? 1 : 0,
            (d, v) => d with { Settings = d.Settings with { Targeting = d.Settings.Targeting with { IncludeProtected = v != 0 } } }, Labels: Toggle),
        new("Rotate", d => d.Settings.Targeting.AvoidRepeat ? 1 : 0,
            (d, v) => d with { Settings = d.Settings with { Targeting = d.Settings.Targeting with { AvoidRepeat = v != 0 } } }, Labels: Toggle),
        new("Lead", d => d.Settings.Targeting.LeadTicks,
            (d, v) => d with { Settings = d.Settings with { Targeting = d.Settings.Targeting with { LeadTicks = v } } }, 0, 60),
        new("Range", d => d.Settings.Volley.Range,
            (d, v) => d with { Settings = d.Settings with { Volley = d.Settings.Volley with { Range = v } } }, 1, 420, 5),
    ];

    private static readonly BossParameter[] Hover =
    [
        new("Duration", d => d.Settings.Hover.Duration,
            (d, v) => d with { Settings = d.Settings with { Hover = d.Settings.Hover with { Duration = v } } }),
        new("Easing", d => (int)d.Settings.Hover.Curve,
            (d, v) => d with { Settings = d.Settings with { Hover = d.Settings.Hover with { Curve = (Easing)v } } }, Labels: Enum.GetNames<Easing>()),
        new("Width", d => d.Settings.Hover.Amplitude,
            (d, v) => d with { Settings = d.Settings with { Hover = d.Settings.Hover with { Amplitude = v } } }, 0, 200),
        new("Lift", d => d.Settings.Hover.Lift,
            (d, v) => d with { Settings = d.Settings with { Hover = d.Settings.Hover with { Lift = v } } }, -100, 100),
    ];

    private static readonly BossParameter[] HandTiming =
    [
        new("Rise", d => d.Settings.Hand.Raise,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { Raise = v } } }),
        new("Track", d => d.Settings.Hand.Track,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { Track = v } } }),
        new("Warning", d => d.Settings.Hand.Warning,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { Warning = v } } }),
        new("Slam", d => d.Settings.Hand.Slam,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { Slam = v } } }),
        new("Rest", d => d.Settings.Hand.Rest,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { Rest = v } } }),
        new("Return", d => d.Settings.Hand.Return,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { Return = v } } }),
        new("Speed", d => d.Settings.Hand.TrackSpeed,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { TrackSpeed = v } } }, 1, 20),
    ];

    private static readonly BossParameter[] HandMotion =
    [
        new("Rise", d => (int)d.Settings.Hand.RiseCurve,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { RiseCurve = (Easing)v } } }, Labels: Enum.GetNames<Easing>()),
        new("Slam", d => (int)d.Settings.Hand.SlamCurve,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { SlamCurve = (Easing)v } } }, Labels: Enum.GetNames<Easing>()),
        new("Return", d => (int)d.Settings.Hand.ReturnCurve,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { ReturnCurve = (Easing)v } } }, Labels: Enum.GetNames<Easing>()),
        new("Damage", d => d.Settings.Hand.Dangerous ? 1 : 0,
            (d, v) => d with { Settings = d.Settings with { Hand = d.Settings.Hand with { Dangerous = v != 0 } } }, Labels: Toggle),
    ];

    private static readonly BossParameter[] WeakSpot =
    [
        new("Width", d => d.Settings.Defense.Width,
            (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { Width = v } } }, 2, 36, 2),
        new("Closing", d => d.Settings.Defense.Closing,
            (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { Closing = v } } }),
        new("Armored", d => d.Settings.Defense.Armored,
            (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { Armored = v } } }),
        new("Opening", d => d.Settings.Defense.Opening,
            (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { Opening = v } } }),
        new("Hit cap", d => d.Settings.Defense.HitLimit,
            (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { HitLimit = v } } }, 1, 99),
    ];

    private static readonly BossParameter[] PlayerOptions =
    [
        new("Weapon", d => (int)d.Weapon,
            (d, v) => d with { Weapon = (PracticeWeapon)v }, Labels: Enum.GetNames<PracticeWeapon>()),
        new("Safe hits", d => d.Safe ? 1 : 0,
            (d, v) => d with { Safe = v != 0 }, Labels: Toggle),
        new("Boss shield", d => d.Shield ? 1 : 0,
            (d, v) => d with { Shield = v != 0 }, Labels: Toggle),
    ];

    private static readonly BossParameter[] Pattern =
    [
        new("Order", d => (int)d.Settings.Order,
            (d, v) => d with { Settings = d.Settings with { Order = (BossOrder)v } }, Labels: Enum.GetNames<BossOrder>()),
        new("Split %", d => d.Settings.SplitPercent,
            (d, v) => d with { Settings = d.Settings with { SplitPercent = v } }, 0, 100),
    ];

    private static readonly BossParameter[] Party =
    [
        new("Recovery", d => d.Party.Recovery,
            (d, v) => d.WithParty(d.Party with { Recovery = v })),
        new("Targets", d => d.Party.Targets,
            (d, v) => d.WithParty(d.Party with { Targets = Math.Min(v, d.Players) }), 1, 2),
    ];

    private static readonly BossParameter[] Region =
    [
        new("Region X", d => d.Pattern.RegionX, (d, v) => d.WithPattern(d.Pattern with { RegionX = v }), 0, 419),
        new("Region Y", d => d.Pattern.RegionY, (d, v) => d.WithPattern(d.Pattern with { RegionY = v }), 0, 239),
    ];

    private static BossParameter[] ReturnOrder(int phase)
    {
        var fields = new BossParameter[4];
        for (int i = 0; i < fields.Length; i++)
        {
            int beat = i;
            fields[i] = new($"Shot {i + 1}", d => (int)d.Returns(phase).At(beat),
                (d, v) => d.WithReturn(phase, beat, (CollectorShot)v), Labels: Enum.GetNames<CollectorShot>());
        }
        return fields;
    }

    internal static readonly (string Name, BossParameter[] Rows)[] CollectorPages =
    [
        ("Preview",
        [
            new("Players", d => d.Players, (d, v) => d with { Players = v }, 1, 4),
            new("Phase", d => d.Phase, (d, v) => d with { Phase = v }, 1, 3),
            .. PlayerOptions,
            new("First shot", d => d.Beat, (d, v) => d with { Beat = v }, 1, 4),
            new("Scenario", d => (int)d.Storage, (d, v) => d with { Storage = (StoragePreview)v }, Labels: Enum.GetNames<StoragePreview>()),
        ]),
        ("Balance",
        [
            new("Health", d => d.Party.Health, (d, v) => d.WithParty(d.Party with { Health = v }), 3, 999),
            new("Overload", d => d.Party.Recovery, (d, v) => d.WithParty(d.Party with { Recovery = v })),
            new("Phase 2 %", d => d.Settings.PhaseTwoPercent,
                (d, v) => d with { Settings = d.Settings with { PhaseTwoPercent = Math.Max(v, d.Rack.LastPhasePercent + 1) } }, 2, 99),
            new("Phase 3 %", d => d.Rack.LastPhasePercent, (d, v) => d.WithRack(d.Rack with { LastPhasePercent = Math.Min(v, d.Settings.PhaseTwoPercent - 1) }), 1, 98),
        ]),
        ("Storage",
        [
            new("Slots 1P", d => d.Rack.Capacity, (d, v) => d.WithRack(d.Rack with { Capacity = v }), 1, 6),
            new("Charge 1P", d => d.Rack.Overload, (d, v) => d.WithRack(d.Rack with { Overload = v }), 1, 12),
            new("Hit cap", d => d.Rack.HitLimit, (d, v) => d.WithRack(d.Rack with { HitLimit = v }), 1, 12),
            new("Deadline", d => d.Rack.Deadline, (d, v) => d.WithRack(d.Rack with { Deadline = Math.Max(v, d.Rack.WarningTicks + d.Rack.SpearWindup + 1) }), 2, 600),
            new("Max wait", d => d.Rack.RecoveryTicks, (d, v) => d.WithRack(d.Rack with { RecoveryTicks = v }), 60, 1800),
        ]),
        ("Openings",
        [
            new("Recoil", d => d.Exchange.RecoilTicks, (d, v) => d.WithExchange(d.Exchange with { RecoilTicks = v }), 12, 360),
            new("Extra shot +", d => d.Exchange.ExtraTicks, (d, v) => d.WithExchange(d.Exchange with { ExtraTicks = v }), 0, 90),
            new("Overload +", d => d.Exchange.OverloadBonus, (d, v) => d.WithExchange(d.Exchange with { OverloadBonus = v }), 0, 180),
            new("Survivors", d => d.Exchange.AssistSurvivors ? 1 : 0,
                (d, v) => d.WithExchange(d.Exchange with { AssistSurvivors = v == 1 }), Labels: Toggle),
            new("Rescue", d => d.Exchange.RescueTicks, (d, v) => d.WithExchange(d.Exchange with { RescueTicks = v }), 30, 600),
        ]),
        ("Phase 2 shots", ReturnOrder(2)),
        ("Phase 3 shots", ReturnOrder(3)),
        ("Lantern",
        [
            new("Hover pause", d => d.Exchange.PauseTicks, (d, v) => d.WithExchange(d.Exchange with { PauseTicks = v }), 0, 180),
            new("Empty hold", d => d.Exchange.EmptyHold, (d, v) => d.WithExchange(d.Exchange with { EmptyHold = v }), 1, 90),
            new("Greed +", d => d.Exchange.GreedyTicks, (d, v) => d.WithExchange(d.Exchange with { GreedyTicks = v }), 0, 90),
            new("Delay +", d => d.Exchange.DelayedTicks, (d, v) => d.WithExchange(d.Exchange with { DelayedTicks = v }), 0, 60),
            new("Lock HP", d => d.Rack.LockHealth, (d, v) => d.WithRack(d.Rack with { LockHealth = v }), 1, 6),
            new("Repair", d => d.Rack.RepairTicks, (d, v) => d.WithRack(d.Rack with { RepairTicks = v }), 1, 1800),
        ]),
        ("Release",
        [
            new("Hold", d => d.Rack.HoldTicks, (d, v) => d.WithRack(d.Rack with { HoldTicks = v }), 1, 1800),
            new("Warning", d => d.Rack.WarningTicks, (d, v) => d.WithRack(d.Rack with { WarningTicks = Math.Min(v, d.Rack.Deadline - d.Rack.SpearWindup - 1) }), 1, 599),
            new("Spear +", d => d.Rack.SpearWindup, (d, v) => d.WithRack(d.Rack with { SpearWindup = Math.Min(v, d.Rack.Deadline - d.Rack.WarningTicks - 1) }), 0, 120),
            new("Min gap", d => d.Rack.ReleaseGap, (d, v) => d.WithRack(d.Rack with { ReleaseGap = v }), 1, 1800),
        ]),
        ("Speed",
        [
            new("Rebound", d => d.Exchange.ReturnSpeed, (d, v) => d.WithExchange(d.Exchange with { ReturnSpeed = v }), 90, 360),
            new("Arrow", d => d.Rack.ArrowSpeed, (d, v) => d.WithRack(d.Rack with { ArrowSpeed = v }), 90, 600),
            new("Spear", d => d.Rack.SpearSpeed, (d, v) => d.WithRack(d.Rack with { SpearSpeed = v }), 90, 600),
            new("Chakram", d => d.Rack.RingSpeed, (d, v) => d.WithRack(d.Rack with { RingSpeed = v }), 90, 600),
        ]),
        ("Hover", Hover),
        ("Targeting", [.. Targeting, .. Region]),
        ("Diagnostics", []),
    ];

    internal static readonly (string Name, BossParameter[] Rows)[] Pages =
    [
        ("Preview",
        [
            new("Players", d => d.Players,
                (d, v) => d with { Players = v }, 1, 4),
            new("Phase", d => d.Phase,
                (d, v) => d with { Phase = v }, 1, 3),
            .. PlayerOptions,
            new("HP (0 auto)", d => d.PreviewHP, (d, v) => d with { PreviewHP = Math.Min(v, d.Party.Health) }, 0, 999),
            new("Swing start", d => d.SwingStart, (d, v) => d with { SwingStart = v },
                Labels: ["Left", "Center", "Right", "Strike"])
        ]),
        ("Balance",
        [
            new("Health", d => d.Party.Health,
                (d, v) => d.WithParty(d.Party with { Health = v }), 3, 999),
            .. Party
        ]),
        ("Awakening", Volley),
        ("Formation",
        [
            new("Shape", d => (int)d.Pattern.Shape, (d, v) => d.WithPattern(d.Pattern with { Shape = (Formation)v }), Labels: Enum.GetNames<Formation>()),
            new("Turn deg", d => d.Pattern.TurnDegrees, (d, v) => d.WithPattern(d.Pattern with { TurnDegrees = v }), -180, 180),
            .. Region
        ]),
        ("Pendulum",
        [
            new("Health %", d => d.Settings.PhaseTwoPercent,
                (d, v) => d with { Settings = d.Settings with { PhaseTwoPercent = Math.Max(v, d.Settings.Toll.LastTollPercent + 1) } }, 2, 99),
            new("Break", d => d.Settings.TransitionTicks,
                (d, v) => d with { Settings = d.Settings with { TransitionTicks = v } }),
            new("Swing", d => d.Settings.Toll.SwingTicks,
                (d, v) => d with { Settings = d.Settings with { Toll = d.Settings.Toll with { SwingTicks = v } } }, 36, 600),
            new("Arc (deg)", d => d.Settings.Toll.ArcDegrees,
                (d, v) => d with { Settings = d.Settings with { Toll = d.Settings.Toll with { ArcDegrees = v } } }, 10, 70),
            new("Warning", d => d.Settings.Toll.StrikeWarning,
                (d, v) => d with { Settings = d.Settings with { Toll = d.Settings.Toll with { StrikeWarning = v } } }),
        ]),
        ("Last Toll",
        [
            new("Health %", d => d.Settings.Toll.LastTollPercent,
                (d, v) => d with { Settings = d.Settings with { Toll = d.Settings.Toll with { LastTollPercent = Math.Min(v, d.Settings.PhaseTwoPercent - 1) } } }, 1, 98),
            new("Crash", d => d.Settings.Toll.CrashTicks,
                (d, v) => d with { Settings = d.Settings with { Toll = d.Settings.Toll with { CrashTicks = v } } }, 12, 600),
            .. Pattern,
            new("Finale", d => d.Settings.FinaleTicks,
                (d, v) => d with { Settings = d.Settings with { FinaleTicks = v } }, 0, 1800),
        ]),
        ("Weak spot", WeakSpot),
        ("Hover", Hover),
        ("Targeting", Targeting),
        ("Diagnostics", []),
    ];

    // Linked encounters authored with the earlier prototype retain their own controls.
    internal static readonly (string Name, BossParameter[] Rows)[] PrototypePages =
    [
        ("Preview",
        [
            new("Preview", d => (int)d.Sample,
                (d, v) => d with { Sample = (BossPreviewMode)v }, Labels: Enum.GetNames<BossPreviewMode>()),
            new("Players", d => d.Players,
                (d, v) => d with { Players = v }, 1, 4),
            new("Phase", d => d.Phase,
                (d, v) => d with { Phase = v }, 1, 2),
            new("Attack", d => (int)d.Attack,
                (d, v) => d with { Attack = (BossAttack)v }, Labels: Enum.GetNames<BossAttack>()),
            .. PlayerOptions
        ]),
        ("Balance",
        [
            new("Health", d => d.Party.Health,
                (d, v) => d.WithParty(d.Party with { Health = v }), 2, 999),
            .. Party,
            new("Phase 2 %", d => d.Settings.PhaseTwoPercent,
                (d, v) => d with { Settings = d.Settings with { PhaseTwoPercent = v } }, 1, 99),
            new("Transition", d => d.Settings.TransitionTicks,
                (d, v) => d with { Settings = d.Settings with { TransitionTicks = v } }),
            .. Pattern
        ]),
        ("Volley", Volley),
        ("Targeting", Targeting),
        ("Hover", Hover),
        ("Hand timing", HandTiming),
        ("Hand motion", HandMotion),
        ("Weak spot", WeakSpot),
        ("Damage",
        [
            new("Response", d => (int)d.Settings.Defense.Interrupt,
                (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { Interrupt = (InterruptRule)v } } }, Labels: Enum.GetNames<InterruptRule>()),
            new("Stagger", d => d.Settings.Defense.StaggerHits,
                (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { StaggerHits = v } } }, 1, 99),
            new("Stun ticks", d => d.Settings.Defense.StaggerTicks,
                (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { StaggerTicks = v } } }),
            new("Gate", d => (int)d.Settings.Defense.Threshold,
                (d, v) => d with { Settings = d.Settings with { Defense = d.Settings.Defense with { Threshold = (ThresholdRule)v } } }, Labels: Enum.GetNames<ThresholdRule>()),
            new("Finale", d => d.Settings.FinaleTicks,
                (d, v) => d with { Settings = d.Settings with { FinaleTicks = v } }, 0, 1800),
        ]),
        ("Diagnostics", []),
    ];

    // Enum value 4 remains reserved for old recordings and cannot be authored.
    internal static readonly HandAttack[] Attacks = [HandAttack.Hammer, HandAttack.Sweep,
        HandAttack.Alternating, HandAttack.Clap, HandAttack.Crossing, HandAttack.Ascension];

    private static BossParameter[] SequenceFields(bool lead)
    {
        var labels = Array.ConvertAll(Attacks, a => a.ToString());
        var fields = new BossParameter[5];
        for (int i = 0; i < fields.Length; i++)
        {
            int beat = i;
            fields[i] = lead ? new($"Beat {i + 1}", d => (int)d.Sequence.Lead(beat),
                (d, v) => d.WithSequence(d.Sequence.SetLead(beat, (LeadHand)v)), Labels: Enum.GetNames<LeadHand>())
                : new($"Beat {i + 1}", d => Math.Max(0, Array.IndexOf(Attacks, d.Sequence.Attack(beat))),
                    (d, v) => d.WithSequence(d.Sequence.SetAttack(beat, Attacks[v])), Labels: labels);
        }
        return fields;
    }

    internal static readonly (string Name, BossParameter[] Rows)[] ColossusPages =
    [
        ("Preview",
        [
            new("Players", d => d.Players, (d, v) => d with { Players = v }, 1, 4),
            new("Phase", d => d.Phase, (d, v) => d with { Phase = v }, 1, 3),
            new("First beat", d => d.Beat, (d, v) => d with { Beat = v }, 1, 5),
            .. PlayerOptions,
            new("HP (0 auto)", d => d.PreviewHP, (d, v) => d with { PreviewHP = Math.Min(v, d.Party.Health) }, 0, 992),
            new("Plates", d => d.ArmorMask, (d, v) => d with { ArmorMask = v }, 0, 254)
        ]),
        ("Balance",
        [
            new("Cycles x8", d => d.Party.Health / 8, (d, v) => d.WithParty(d.Party with { Health = v * 8 }), 1, 124),
            Party[0],
            new("Shatter", d => d.Stroke.ShatterTicks, (d, v) => d.WithStroke(d.Stroke with { ShatterTicks = v }), 1, 1800),
            new("Phase 2 %", d => d.Settings.PhaseTwoPercent,
                (d, v) => d with { Settings = d.Settings with { PhaseTwoPercent = v } }, 34, 99),
            new("Finale", d => d.Settings.FinaleTicks,
                (d, v) => d with { Settings = d.Settings with { FinaleTicks = v } }, 0, 1800),
        ]),
        ("Impact",
        [
            new("Pull ticks", d => d.Stroke.PullTicks, (d, v) => d.WithStroke(d.Stroke with { PullTicks = v }), 1, 1800),
            new("Pull px", d => d.Stroke.PullPixels, (d, v) => d.WithStroke(d.Stroke with { PullPixels = v }), 1, 32),
            new("Hold", d => d.Stroke.HoldTicks, (d, v) => d.WithStroke(d.Stroke with { HoldTicks = v }), 1, 1800),
            new("Impact", d => d.Stroke.ImpactTicks, (d, v) => d.WithStroke(d.Stroke with { ImpactTicks = v }), 1, 1800),
            new("Recoil", d => d.Stroke.RecoilTicks, (d, v) => d.WithStroke(d.Stroke with { RecoilTicks = v }), 1, 1800),
        ]),
        ("Hand paths",
        [
            new("Left X", d => d.Settings.Colossus.LeftX,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { LeftX = v }), 0, 396),
            new("Right X", d => d.Settings.Colossus.RightX,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { RightX = v }), 24, 396),
            new("Raised Y", d => d.Settings.Colossus.HomeY,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { HomeY = v }), 0, 229),
            new("Impact Y", d => d.Settings.Colossus.FloorY,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { FloorY = v }), 11, 240),
            new("Width", d => d.Settings.Colossus.Width,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { Width = v }), 24, 96),
            new("Height", d => d.Settings.Colossus.Height,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { Height = v }), 10, 48),
        ]),
        ("Attack order", SequenceFields(false)),
        ("Lead hand", SequenceFields(true)),
        ("Hand timing", HandTiming),
        ("Motion",
        [
            .. HandMotion[..3],
            new("Sweep", d => d.Settings.Colossus.SweepTicks,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { SweepTicks = v }), 1, 1800),
            new("Clap", d => d.Settings.Colossus.ClapTicks,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { ClapTicks = v }), 1, 1800),
            new("Stagger", d => d.Settings.Colossus.OffsetTicks,
                (d, v) => d.WithGuardian(d.Settings.Colossus with { OffsetTicks = v }), 1, 1800),
        ]),
        ("Targeting", [Targeting[0], Targeting[2], Targeting[3], Targeting[4], .. Region]),
        ("Diagnostics", []),
    ];
}
