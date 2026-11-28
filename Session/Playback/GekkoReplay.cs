using System;
using System.IO;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Playback;

internal static class GekkoReplay
{
    private static ReadOnlySpan<byte> RecordingMagic => "TOWERCOOP2"u8;

    public static (ArenaDefinition Arena, int PlayerCount, byte[] Data) Decode(byte[] recording)
    {
        ArenaDefinition arena = null;
        int playerCount = 2;
        if (recording.AsSpan().StartsWith("TOWERCOOP1"u8))
            throw new InvalidDataException("This replay requires the previous build.");
        if (recording.AsSpan().StartsWith(RecordingMagic))
        {
            using var reader = new BinaryReader(new MemoryStream(recording));
            reader.BaseStream.Position = RecordingMagic.Length;
            if (reader.ReadString() != GameplayConfiguration.Fingerprint)
                throw new InvalidDataException("This replay requires matching simulation settings in Config.");
            playerCount = reader.ReadByte();
            if (playerCount is < 2 or > CoopWorld.PlayerCapacity)
                throw new InvalidDataException("Invalid replay roster size.");
            arena = LevelFiles.Decode(reader.ReadString());
            recording = reader.ReadBytes(checked((int)(reader.BaseStream.Length - reader.BaseStream.Position)));
        }
        return (arena, playerCount, recording);
    }

    public static byte[] Encode(ArenaDefinition arena, int playerCount, byte[] recording)
    {
        using var result = new MemoryStream();
        using var writer = new BinaryWriter(result);
        writer.Write(RecordingMagic);
        writer.Write(GameplayConfiguration.Fingerprint);
        writer.Write((byte)playerCount);
        writer.Write(LevelFiles.Encode(arena));
        writer.Write(recording);
        return result.ToArray();
    }
}
