using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // v42–44 omit the trailing ownership fields of each projectile.
    private static readonly int OldArrowBytes = Unsafe.SizeOf<Arrow>() - 2 * sizeof(int);
    private static readonly int OldBulletBytes = Unsafe.SizeOf<Bullet>() - 4 * sizeof(int);
    private static readonly int LegacySize = sizeof(int) + Unsafe.SizeOf<Counters>() + Unsafe.SizeOf<Actor>() * ActorCount
        + OldArrowBytes * ArrowCapacity + OldBulletBytes * BulletCapacity
        + Unsafe.SizeOf<Tile>() * DynamicTileCount + sizeof(int) * (2 * PlayerCapacity + PickupWords);
    public const int StateVersion = 47;
    private static readonly int CorpseStateSize = LegacySize + Unsafe.SizeOf<Corpse>() * CorpseCapacity;
    private static readonly int RingStateSize = CorpseStateSize + Unsafe.SizeOf<Chakram>() * PlayerCapacity;
    private static readonly int GuardStateSize = RingStateSize + sizeof(int) * (2 * ArrowCapacity + 4 * BulletCapacity)
        + Unsafe.SizeOf<GuardTiming>() * PlayerCapacity;
    public static readonly int StateSize = GuardStateSize + Unsafe.SizeOf<ChakramSupport>() * PlayerCapacity;
    public int SnapshotSize => SnapshotVersion switch
    {
        42 => LegacySize, 43 => CorpseStateSize, 44 => RingStateSize, 45 => GuardStateSize, _ => StateSize
    };
    private int SnapshotVersion => Tuning.LegacyCorpses ? 42 : Tuning.LegacyHalo ? 43 : Tuning.LegacyReflections ? 44 :
        Tuning.LegacyFreeChakrams ? 45 : Tuning.LegacyProjectileInteractions ? 46 : StateVersion;

    public byte[] InitialSnapshot()
    {
        var bytes = new byte[SnapshotSize];
        Save(bytes);
        return bytes;
    }

    public void Save(Span<byte> destination)
    {
        if (destination.Length < SnapshotSize)
            throw new ArgumentException("The destination is too small for a co-op snapshot.", nameof(destination));

        // The wire layout is an ordered list of little-endian 32-bit words.
        BinaryPrimitives.WriteInt32LittleEndian(destination, SnapshotVersion);
        destination = destination[sizeof(int)..];
        Write(MemoryMarshal.CreateReadOnlySpan(in counters, 1), ref destination);
        Write(actors.AsSpan(), ref destination);
        if (SnapshotVersion >= 45)
        {
            Write(arrows.AsSpan(), ref destination);
            Write(bullets.AsSpan(), ref destination);
        }
        else
        {
            foreach (ref var arrow in arrows.AsSpan())
                Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref arrow, 1))[..OldArrowBytes], ref destination);
            foreach (ref var bullet in bullets.AsSpan())
                Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref bullet, 1))[..OldBulletBytes], ref destination);
        }
        Write(tiles.AsSpan(), ref destination);
        Write(previousSpawnInputs.AsSpan(), ref destination);
        Write(introInputs.AsSpan(), ref destination);
        Write(collectedPickups.AsSpan(), ref destination);
        if (!Tuning.LegacyCorpses) Write(corpses.AsSpan(), ref destination);
        if (SnapshotVersion >= 44) Write(chakrams.AsSpan(), ref destination);
        if (SnapshotVersion >= 45) Write(guards.AsSpan(), ref destination);
        if (SnapshotVersion >= 46) Write(chakramSupports.AsSpan(), ref destination);
    }

    public void Load(ReadOnlySpan<byte> source)
    {
        if (source.Length != SnapshotSize || BinaryPrimitives.ReadInt32LittleEndian(source) != SnapshotVersion)
            throw new InvalidOperationException("Incompatible co-op snapshot.");
        source = source[sizeof(int)..];
        Read(MemoryMarshal.CreateSpan(ref counters, 1), ref source);
        Read(actors.AsSpan(), ref source);
        if (SnapshotVersion >= 45)
        {
            Read(arrows.AsSpan(), ref source);
            Read(bullets.AsSpan(), ref source);
        }
        else
        {
            Array.Clear(arrows);
            Array.Clear(bullets);
            foreach (ref var arrow in arrows.AsSpan())
                Read(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref arrow, 1))[..OldArrowBytes], ref source);
            foreach (ref var bullet in bullets.AsSpan())
                Read(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref bullet, 1))[..OldBulletBytes], ref source);
        }
        Read(tiles.AsSpan(), ref source);
        Read(previousSpawnInputs.AsSpan(), ref source);
        Read(introInputs.AsSpan(), ref source);
        Read(collectedPickups.AsSpan(), ref source);
        if (!Tuning.LegacyCorpses) Read(corpses.AsSpan(), ref source);
        if (SnapshotVersion >= 44) Read(chakrams.AsSpan(), ref source);
        if (SnapshotVersion >= 45) Read(guards.AsSpan(), ref source);
        if (SnapshotVersion >= 46) Read(chakramSupports.AsSpan(), ref source);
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
