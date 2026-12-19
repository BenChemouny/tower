using System;
using System.IO;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Playback;

internal static class GekkoReplay
{
    private static ReadOnlySpan<byte> RecordingMagic => "TOWERCOOP2"u8;

    public static (ArenaDefinition Arena, int PlayerCount, byte[] Data, GameplayTuning Tuning, int WeaponMask) Decode(byte[] recording)
    {
        ArenaDefinition arena = null;
        int playerCount = 2, weaponMask = 0;
        var tuning = GameplayConfiguration.LegacyReplayTuning;
        if (recording.AsSpan().StartsWith("TOWERCOOP1"u8))
            throw new InvalidDataException("This replay requires the previous build.");
        if (recording.AsSpan().StartsWith(RecordingMagic))
        {
            using var reader = new BinaryReader(new MemoryStream(recording));
            reader.BaseStream.Position = RecordingMagic.Length;
            string fingerprint = reader.ReadString();
            tuning = GameplayConfiguration.ReplayTuning(fingerprint);
            if (ReplayProfiles.HasMatchRules(fingerprint))
            {
                var rules = new MatchRules(reader.ReadByte(), reader.ReadByte());
                if (!rules.Valid) throw new InvalidDataException("Invalid replay rules.");
                tuning = tuning with { Rules = rules };
            }
            int roster = reader.ReadByte();
            playerCount = roster & 7;
            weaponMask = roster >> 4;
            // Bit 3 extends the old count + spear-mask byte only for parties carrying rings.
            if ((roster & 8) != 0)
            {
                int chakrams = reader.ReadByte();
                if ((chakrams >> playerCount) != 0 || (chakrams & weaponMask) != 0)
                    throw new InvalidDataException("Invalid replay weapon slots.");
                weaponMask |= chakrams << 4;
            }
            if (playerCount is < 2 or > CoopWorld.PlayerCapacity)
                throw new InvalidDataException("Invalid replay roster size.");
            arena = LevelFiles.Decode(reader.ReadString());
            recording = reader.ReadBytes(checked((int)(reader.BaseStream.Length - reader.BaseStream.Position)));
        }
        return (arena, playerCount, recording, tuning, weaponMask);
    }

    public static byte[] Encode(ArenaDefinition arena, int playerCount, byte[] recording, int weaponMask = 0, MatchRules? rules = null)
    {
        using var result = new MemoryStream();
        using var writer = new BinaryWriter(result);
        writer.Write(RecordingMagic);
        writer.Write(ReplayProfiles.RecordingId(GameplayConfiguration.Current.Boss));
        var settings = rules ?? MatchRules.Default;
        writer.Write((byte)settings.Respawns);
        writer.Write((byte)settings.Rounds);
        int chakrams = weaponMask >> 4;
        int spears = weaponMask & 15;
        writer.Write((byte)(playerCount | (chakrams != 0 ? 8 : 0) | (spears << 4)));
        if (chakrams != 0) writer.Write((byte)chakrams);
        writer.Write(LevelFiles.Encode(arena));
        writer.Write(recording);
        return result.ToArray();
    }
}
