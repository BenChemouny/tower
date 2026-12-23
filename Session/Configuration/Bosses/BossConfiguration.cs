using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tower.Simulation;

namespace Tower.Session.Configuration;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata, WriteIndented = true,
    UseStringEnumConverter = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(BossTuning))]
internal sealed partial class BossJson : JsonSerializerContext { }

internal static class BossConfiguration
{
    internal const string FileName = "Bosses/BellEye.json";

    internal static BossTuning Read(string name = FileName) =>
        Validate(ConfigFile.Read(name, BossJson.Default.BossTuning, new BossTuning()));

    internal static void Save(BossTuning settings, string name = FileName)
    {
        var path = Path.GetFullPath(ConfigFile.PathFor(name));
        var text = JsonSerializer.Serialize(Validate(settings), BossJson.Default.BossTuning);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text + Environment.NewLine);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    internal static BossTuning Validate(BossTuning value)
    {
        static void Require(bool condition, string section)
        {
            if (!condition) throw new InvalidDataException($"Invalid {section} in {FileName}.");
        }
        static bool Ticks(int n) => n is >= 1 and <= 1800;
        Require(value != null && Enum.IsDefined(value.Order) && value.SplitPercent is >= 0 and <= 100 &&
            value.PhaseTwoPercent is >= 1 and <= 99 &&
            Ticks(value.TransitionTicks) && value.FinaleTicks is >= 0 and <= 1800, "phase settings");
        var toll = value.Toll;
        Require(toll != null && toll.LastTollPercent is >= 1 and <= 98 && toll.SwingTicks is >= 36 and <= 600 &&
            toll.ArcDegrees is >= 10 and <= 70 && Ticks(toll.StrikeWarning) && toll.CrashTicks is >= 12 and <= 600,
            "Bell Eye swing and crash");
        for (int players = 1; players <= 4; players++)
        {
            var p = value.Party(players);
            Require(p != null && p.Health is >= 2 and <= 999 && Ticks(p.Recovery) &&
                p.Targets >= 1 && p.Targets <= Math.Min(2, players), $"party size {players}");
        }
        var v = value.Volley;
        Require(v != null && Ticks(v.TrackTicks) && Ticks(v.WarningTicks) && Ticks(v.IntervalTicks) &&
            v.Pulses is >= 1 and <= 16 && v.Rays is >= 1 and <= 15 && v.Speed is >= 1 and <= 1200 &&
            v.Range is >= 1 and <= 420 && v.Spread is >= 1 and <= 384, "volley");
        var t = value.Targeting;
        Require(t != null && Enum.IsDefined(t.Policy) && t.LeadTicks is >= 0 and <= 60, "targeting");
        var m = value.Hover;
        Require(m != null && Ticks(m.Duration) && m.Amplitude is >= 0 and <= 200 &&
            m.Lift is >= -100 and <= 100 && Enum.IsDefined(m.Curve), "hover");
        var d = value.Defense;
        Require(d != null && d.Width is >= 2 and <= 36 && d.Width % 2 == 0 && Ticks(d.Closing) &&
            Ticks(d.Armored) && Ticks(d.Opening) && Ticks(d.StaggerTicks) && d.HitLimit is >= 1 and <= 99 &&
            d.StaggerHits is >= 1 and <= 99 && Enum.IsDefined(d.Interrupt) && Enum.IsDefined(d.Threshold), "defense");
        var h = value.Hand;
        Require(h != null && Ticks(h.Raise) && Ticks(h.Track) && Ticks(h.Warning) && Ticks(h.Slam) &&
            Ticks(h.Rest) && Ticks(h.Return) && h.TrackSpeed is >= 1 and <= 20 && Enum.IsDefined(h.RiseCurve) &&
            Enum.IsDefined(h.SlamCurve) && Enum.IsDefined(h.ReturnCurve), "hand");
        if (value.Pattern is { } pattern)
            Require(Enum.IsDefined(pattern.Shape) && pattern.TurnDegrees is >= -180 and <= 180 &&
                pattern.RegionX is >= 0 and < CoopWorld.Width && pattern.RegionY is >= 0 and < CoopWorld.Height, "pattern");
        if (value.Collector is { } rack)
        {
            var exchange = rack.Duel();
            foreach (var sequence in new[] { exchange.Arsenal, exchange.Unbound })
                for (int beat = 0; beat < 4; beat++)
                    Require(sequence != null && Enum.IsDefined(sequence.At(beat)), "collector order");
            Require(exchange.RescueTicks is >= 30 and <= 600, "collector recovery");
            Require(exchange.RecoilTicks is >= 12 and <= 360 && exchange.ExtraTicks is >= 0 and <= 90 &&
                exchange.OverloadBonus is >= 0 and <= 180 && exchange.ReturnSpeed is >= 90 and <= 360 &&
                exchange.PauseTicks is >= 0 and <= 180 && exchange.EmptyHold is >= 1 and <= 90 &&
                exchange.DelayedTicks is >= 0 and <= 60 && exchange.GreedyTicks is >= 0 and <= 90, "lantern exchange");
            Require(value.Colossus == null && rack.Capacity is >= 1 and <= CoopWorld.SocketCapacity &&
                Ticks(rack.HoldTicks) && Ticks(rack.WarningTicks) && rack.SpearWindup is >= 0 and <= 120 &&
                rack.Deadline is >= 2 and <= 600 && rack.WarningTicks + rack.SpearWindup < rack.Deadline &&
                rack.RecoveryTicks is >= 60 and <= 1800 && Ticks(rack.ReleaseGap), "storage timings");
            Require(rack.RackOffset is >= 16 and <= 42 && rack.RackWidth is >= 10 and <= 24 &&
                rack.RackHeight is >= 16 and <= 40 && rack.LockHealth is >= 1 and <= 6 && Ticks(rack.RepairTicks) &&
                rack.ArrowSpeed is >= 90 and <= 600 && rack.SpearSpeed is >= 90 and <= 600 &&
                rack.RingSpeed is >= 90 and <= 600, "storage components");
            Require(rack.Overload is >= 1 and <= 12 && rack.HitLimit is >= 1 and <= 12 &&
                rack.LastPhasePercent > 0 && rack.LastPhasePercent < value.PhaseTwoPercent, "overload");
        }
        if (value.Colossus is { } c)
        {
            if (c.Stroke is { } stroke)
            {
                Require(Ticks(stroke.PullTicks) && stroke.PullPixels is >= 1 and <= 32 && Ticks(stroke.HoldTicks) &&
                    Ticks(stroke.ImpactTicks) && Ticks(stroke.RecoilTicks) && Ticks(stroke.ShatterTicks), "hand anticipation");
                for (int players = 1; players <= 4; players++)
                    Require(value.Party(players).Health % 8 == 0, "complete Colossus armor cycles");
            }
            Require(c.Width is >= 24 and <= 96 && c.Height is >= 10 and <= 48 &&
                c.LeftX >= 0 && c.RightX <= CoopWorld.Width - c.Width && c.LeftX <= c.RightX - c.Width &&
                c.HomeY >= 0 && c.FloorY <= CoopWorld.Height && c.HomeY < c.FloorY - c.Height,
                "Colossus hand bounds");
            Require(Ticks(c.SweepTicks) && Ticks(c.ClapTicks) && Ticks(c.OffsetTicks) &&
                c.ArmorMemory is >= 1 and <= 6, "Colossus timing or armor");
            for (int phase = 1; phase <= 3; phase++)
            {
                var score = c.Sequence(phase);
                for (int i = 0; i < 5; i++)
                    Require(Enum.IsDefined(score.Attack(i)) && Enum.IsDefined(score.Lead(i)), "Colossus sequence");
            }
        }
        return value;
    }
}
