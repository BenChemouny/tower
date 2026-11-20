using System;

namespace Tower;

internal readonly record struct SteamStart(Guid Token, ulong Host, ulong Guest)
{
    public override string ToString() => FormattableString.Invariant($"{Token:N}:{Host}:{Guest}");

    public static bool TryParse(string text, out SteamStart result)
    {
        result = default;
        var parts = text.Split(':');
        if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var token) || token == Guid.Empty ||
            !ulong.TryParse(parts[1], out ulong host) || !ulong.TryParse(parts[2], out ulong guest) ||
            host == 0 || guest == 0 || host == guest)
            return false;
        result = new(token, host, guest);
        return true;
    }

    public bool Matches(ulong host, ulong guest) => Host == host && Guest == guest;
}
