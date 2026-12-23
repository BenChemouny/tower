using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Diagnostics;

// Input-only film shared between the headless suite and the desktop capture.
// Each line holds a duration in ticks and one decimal mask per occupied slot.
internal sealed class EncounterRun
{
    public CoopWorld World { get; }
    public LevelFile Level { get; }
    private readonly List<CoopInput[]> inputs = [];
    public int Length => inputs.Count;
    public int Cursor { get; private set; }

    public EncounterRun(string folder, int room, string loadout)
    {
        int players = loadout switch
        {
            "bow" or "chakram" or "spear" => 1, "duo" => 2, "trio" => 3, "squad" => 4,
            _ => throw new ArgumentException(nameof(loadout))
        };
        Level = LevelFiles.List().Single(l => !l.PvP && l.Name == $"world1-{room}");
        World = new CoopWorld(GameplayConfiguration.Current with { PreviewWave = room == 4 ? 2 : 0 },
            arena: Level.Arena, playerCount: players, playRun: true,
            peltastMask: players > 1 ? 2 : loadout == "spear" ? 1 : 0,
            chakramMask: players > 2 ? 4 : loadout == "chakram" ? 1 : 0);
        foreach (string line in File.ReadLines(Path.Combine(folder, $"{room}-{loadout}.inputs")))
        {
            var fields = Array.ConvertAll(line.Split(' '), int.Parse);
            if (fields.Length != players + 1 || fields[0] is < 1 or > 3600 || fields[1..].Any(i => i is < 0 or > 511))
                throw new InvalidDataException($"Unexpected input in {room}-{loadout}.");
            var input = Array.ConvertAll(fields[1..], n => (CoopInput)n);
            for (int i = 0; i < fields[0]; i++) inputs.Add(input);
        }
    }

    public bool Advance()
    {
        if (Cursor == inputs.Count) return false;
        World.Step(inputs[Cursor++]);
        return true;
    }
}
