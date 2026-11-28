using System;
using System.Collections.Generic;
using Tower.Session.Configuration;

namespace Tower.Session.Steam;

internal static class SteamLevelSelection
{
    public static string Encode(LevelFile level) => level?.Arena is { } arena
        ? $"{level.Mode}/{level.World}/{level.Name}:{Convert.ToHexString(LevelFiles.Fingerprint(arena))}"
        : "";

    public static LevelFile Resolve(string value, IEnumerable<LevelFile> levels, out string error)
    {
        int separator = value.IndexOf(':');
        if (separator <= 0 || value.Length - separator != 65)
        {
            error = "WAITING FOR THE HOST TO SELECT A LEVEL";
            return null;
        }

        string key = value[..separator];
        foreach (var level in levels)
        {
            if (!string.Equals(key, $"{level.Mode}/{level.World}/{level.Name}", StringComparison.OrdinalIgnoreCase))
                continue;
            if (string.Equals(value, Encode(level), StringComparison.OrdinalIgnoreCase))
            {
                error = null;
                return level;
            }
            error = $"LEVEL FILE DIFFERS: {key}. USE THE HOST'S LEVEL FILE.";
            return null;
        }
        error = $"LEVEL MISSING: {key}. ADD THE HOST'S LEVEL FILE.";
        return null;
    }
}
