using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tower.Session.Netcode;

namespace Tower.Session.Configuration;

internal sealed record NetworkProfile(
    string Name, int? MaxRttMs, double MaxLossPercent,
    [property: JsonPropertyName("InputDelayTicks")] byte Delay,
    [property: JsonPropertyName("RollbackWindowTicks")] byte Window)
{
    internal sealed record Configuration(NetworkProfile[] Profiles);

    private static readonly Configuration Settings = Load();
    private static readonly byte[] Digest = SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(Settings, ConfigJson.Default.Configuration));
    public static ReadOnlySpan<byte> Fingerprint => Digest;
    public static int Count => Settings.Profiles.Length;

    public static int Select(int rtt, int lost)
    {
        // Each missing probe represents half a percent. The final band is the fallback.
        for (int i = 0; i < Count - 1; i++)
        {
            var profile = Get(i);
            if (rtt <= profile.MaxRttMs && lost <= profile.MaxLossPercent * 2)
                return i;
        }
        return Count - 1;
    }

    public static NetworkProfile Get(int index) => Settings.Profiles[index];

    private static Configuration Load()
    {
        var config = ConfigFile.Read("network.json", ConfigJson.Default.Configuration);
        if (config?.Profiles == null || config.Profiles.Length is < 1 or > ushort.MaxValue)
            throw new InvalidDataException("network.json must contain at least one profile.");

        int previousRtt = -1;
        double previousLoss = 0;
        for (int i = 0; i < config.Profiles.Length; i++)
        {
            var profile = config.Profiles[i];
            bool last = i == config.Profiles.Length - 1;
            if (profile == null || string.IsNullOrWhiteSpace(profile.Name) ||
                (last ? profile.MaxRttMs != null : profile.MaxRttMs == null ||
                    profile.MaxRttMs <= previousRtt || profile.MaxRttMs >= ushort.MaxValue) ||
                profile.MaxLossPercent < previousLoss || profile.MaxLossPercent > 100 ||
                !GekkoSession.SupportsSettings(profile.Delay, profile.Window))
                throw new InvalidDataException($"Invalid network.json profile at position {i + 1}. Check RTT and loss order, input delay, and rollback window.");

            previousRtt = profile.MaxRttMs ?? previousRtt;
            previousLoss = profile.MaxLossPercent;
        }
        return config;
    }
}
