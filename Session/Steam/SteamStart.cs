using System;
using System.Globalization;
using System.Linq;

using Tower.Simulation;

namespace Tower.Session.Steam;

internal readonly record struct SteamStart(Guid Token, ulong[] Roster)
{
    public override string ToString() => Token.ToString("N") + ":" +
        string.Join(":", Roster.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    public static bool TryParse(string text, out SteamStart result)
    {
        result = default;
        var parts = text.Split(':');
        if (parts.Length is < 3 or > CoopWorld.PlayerCapacity + 1 ||
            !Guid.TryParseExact(parts[0], "N", out var token) || token == Guid.Empty)
            return false;
        var roster = new ulong[parts.Length - 1];
        for (int i = 0; i < roster.Length; i++)
            if (!ulong.TryParse(parts[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out roster[i]) ||
                roster[i] == 0 || Array.IndexOf(roster, roster[i], 0, i) >= 0)
                return false;
        result = new(token, roster);
        return true;
    }

    public bool Matches(ReadOnlySpan<ulong> roster) => Roster.AsSpan().SequenceEqual(roster);
}
