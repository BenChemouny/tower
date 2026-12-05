using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public static readonly int StateSize = sizeof(int) + Unsafe.SizeOf<Counters>() + Unsafe.SizeOf<Actor>() * ActorCount
        + Unsafe.SizeOf<Arrow>() * ArrowCapacity + Unsafe.SizeOf<Bullet>() * BulletCapacity
        + Unsafe.SizeOf<Tile>() * DynamicTileCount + sizeof(int) * (2 * PlayerCapacity + FeatherWords);
    public const int StateVersion = 42;

    public byte[] InitialSnapshot()
    {
        var bytes = new byte[StateSize];
        Save(bytes);
        return bytes;
    }

    public void Save(Span<byte> destination)
    {
        if (destination.Length < StateSize)
            throw new ArgumentException("The destination is too small for a co-op snapshot.", nameof(destination));

        // The v42 wire layout is an ordered list of little-endian 32-bit words.
        BinaryPrimitives.WriteInt32LittleEndian(destination, StateVersion);
        destination = destination[sizeof(int)..];
        Write(MemoryMarshal.CreateReadOnlySpan(in counters, 1), ref destination);
        Write(actors.AsSpan(), ref destination);
        Write(arrows.AsSpan(), ref destination);
        Write(bullets.AsSpan(), ref destination);
        Write(tiles.AsSpan(), ref destination);
        Write(previousSpawnInputs.AsSpan(), ref destination);
        Write(introInputs.AsSpan(), ref destination);
        Write(collectedWings.AsSpan(), ref destination);
    }

    public void Load(ReadOnlySpan<byte> source)
    {
        if (source.Length != StateSize || BinaryPrimitives.ReadInt32LittleEndian(source) != StateVersion)
            throw new InvalidOperationException("Incompatible co-op snapshot.");
        source = source[sizeof(int)..];
        Read(MemoryMarshal.CreateSpan(ref counters, 1), ref source);
        Read(actors.AsSpan(), ref source);
        Read(arrows.AsSpan(), ref source);
        Read(bullets.AsSpan(), ref source);
        Read(tiles.AsSpan(), ref source);
        Read(previousSpawnInputs.AsSpan(), ref source);
        Read(introInputs.AsSpan(), ref source);
        Read(collectedWings.AsSpan(), ref source);
        SoloMovement = MovementAction.None;
    }

    private static void Write<T>(ReadOnlySpan<T> data, ref Span<byte> destination) where T : unmanaged
    {
        foreach (int value in MemoryMarshal.Cast<T, int>(data))
        {
            BinaryPrimitives.WriteInt32LittleEndian(destination, value);
            destination = destination[sizeof(int)..];
        }
    }

    private static void Read<T>(Span<T> data, ref ReadOnlySpan<byte> source) where T : unmanaged
    {
        foreach (ref int value in MemoryMarshal.Cast<T, int>(data))
        {
            value = BinaryPrimitives.ReadInt32LittleEndian(source);
            source = source[sizeof(int)..];
        }
    }
}
