using System;
using System.Collections.Generic;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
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
