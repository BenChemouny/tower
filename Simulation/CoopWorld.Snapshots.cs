using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Tower;

public sealed partial class CoopWorld
{
    public static readonly int StateSize = 4 + Marshal.SizeOf<Counters>() + Marshal.SizeOf<Actor>() * ActorCount
        + Marshal.SizeOf<Arrow>() * ArrowCapacity + Marshal.SizeOf<Bullet>() * BulletCapacity
        + Marshal.SizeOf<Tile>() * DynamicTileCount + sizeof(int) * (2 * PlayerCapacity + FeatherWords);
    private const int StateVersion = 25;

    public byte[] InitialSnapshot()
    {
        var bytes = new byte[StateSize];
        Save(bytes);
        return bytes;
    }

    public void Save(Span<byte> destination)
    {
        BinaryPrimitives.WriteInt32LittleEndian(destination, StateVersion);
        destination = destination[4..];
        Write(counters, ref destination);
        Write(Actors, ref destination);
        Write(Arrows, ref destination);
        Write(Bullets, ref destination);
        Write(Tiles, ref destination);
        Write(previousSpawnInputs, ref destination);
        Write(introInputs, ref destination);
        Write(collectedWings, ref destination);
    }

    public void Load(ReadOnlySpan<byte> source)
    {
        if (source.Length != StateSize || BinaryPrimitives.ReadInt32LittleEndian(source) != StateVersion)
            throw new InvalidOperationException("Incompatible co-op snapshot.");
        source = source[4..];
        Read(counters, ref source);
        Read(Actors, ref source);
        Read(Arrows, ref source);
        Read(Bullets, ref source);
        Read(Tiles, ref source);
        Read(previousSpawnInputs, ref source);
        Read(introInputs, ref source);
        Read(collectedWings, ref source);
    }

    private static void Write<T>(T[] data, ref Span<byte> destination) where T : unmanaged
    {
        foreach (int value in MemoryMarshal.Cast<T, int>(data.AsSpan()))
        {
            BinaryPrimitives.WriteInt32LittleEndian(destination, value);
            destination = destination[4..];
        }
    }

    private static void Read<T>(T[] data, ref ReadOnlySpan<byte> source) where T : unmanaged
    {
        foreach (ref int value in MemoryMarshal.Cast<T, int>(data.AsSpan()))
        {
            value = BinaryPrimitives.ReadInt32LittleEndian(source);
            source = source[4..];
        }
    }
}
