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
    public const int StateVersion = 74;
    private static readonly int CorpseStateSize = LegacySize + Unsafe.SizeOf<Corpse>() * CorpseCapacity;
    private static readonly int RingStateSize = CorpseStateSize + Unsafe.SizeOf<Chakram>() * PlayerCapacity;
    private static readonly int GuardStateSize = RingStateSize + sizeof(int) * (2 * ArrowCapacity + 4 * BulletCapacity)
        + Unsafe.SizeOf<GuardTiming>() * PlayerCapacity;
    private static readonly int SupportStateSize = GuardStateSize + Unsafe.SizeOf<ChakramSupport>() * PlayerCapacity;
    private static readonly int ThrowerStateSize = SupportStateSize + sizeof(int) * PlayerCapacity;
    private static readonly int RunStateSize = ThrowerStateSize + Unsafe.SizeOf<RunState>() + Unsafe.SizeOf<PlayerResult>() * PlayerCapacity;
    private static readonly int RelayStateSize = RunStateSize + Unsafe.SizeOf<RelayState>() + sizeof(int) * PlayerCapacity;
    private static readonly int RevivalStateSize = RelayStateSize + Unsafe.SizeOf<RevivalState>() * PlayerCapacity;
    private static readonly int InventoryStateSize = RevivalStateSize + (RingSlots - PlayerCapacity) *
        (Unsafe.SizeOf<Chakram>() + Unsafe.SizeOf<ChakramSupport>() + sizeof(int));
    private static readonly int EncounterStateSize = InventoryStateSize + EnemyCapacity * Unsafe.SizeOf<BossState>();
    private static readonly int PartsStateSize = EncounterStateSize + sizeof(int) +
        PartCapacity * (Unsafe.SizeOf<BossPart>() + Unsafe.SizeOf<Tile>());
    public static readonly int StateSize = PartsStateSize + (ArrowCapacity + RingSlots) * Unsafe.SizeOf<WeaponLink>()
        + SocketCapacity * Unsafe.SizeOf<WeaponSocket>() + HazardCapacity * Unsafe.SizeOf<Hazard>();
    public int SnapshotSize => SnapshotVersion switch
    {
        42 => LegacySize, 43 => CorpseStateSize, 44 => RingStateSize, 45 => GuardStateSize,
        <= 51 => SupportStateSize, <= 53 => ThrowerStateSize, 54 => RunStateSize, <= 57 => RelayStateSize,
        <= 59 => RevivalStateSize, <= 62 => InventoryStateSize, 63 => EncounterStateSize, <= 65 => PartsStateSize, _ => StateSize
    };
    private int SnapshotVersion => Tuning.LegacyCorpses ? 42 : Tuning.LegacyHalo ? 43 : Tuning.LegacyReflections ? 44 :
        Tuning.LegacyFreeChakrams ? 45 : Tuning.LegacyProjectileInteractions ? 46 :
        Tuning.LegacyFadedCarriers ? 47 : Tuning.LegacyProjectileSafety ? 48 :
        Tuning.LegacyChakramImmunity ? 49 : Tuning.LegacyDashContacts ? 50 :
        Tuning.LegacyChakramDeflectOnly ? 51 : Tuning.LegacyShotAssist ? 52 :
        Tuning.LegacyUnlimitedRespawns ? 53 : Tuning.LegacyUnscoredPvP ? 54 : Tuning.LegacySharedLives ? 55 :
        Tuning.LegacyOpenOvertime ? 56 : Tuning.LegacyNoGifts ? 57 : Tuning.LegacyChakramSelfHits ? 58 :
        Tuning.LegacySingleInventory ? 59 : Tuning.LegacyLaunchClearance ? 60 :
        Tuning.LegacyBulletContacts ? 61 : Tuning.LegacyBossActors ? 62 : Tuning.LegacyCrushers ? 63 :
        Tuning.LegacyPlateQueue ? 64 : Tuning.LegacyWeaponPools ? 65 :
        Tuning.LegacyCollectorRacks ? 66 : Tuning.LegacyBossSequences ? 67 :
        Tuning.LegacyPartialLaunchClearance ? 68 : Tuning.LegacyNoChakramDashShots ? 69 :
        Tuning.LegacySealContacts ? 70 : Tuning.LegacyBowRefill ? 71 :
        Tuning.LegacyBowRevival ? 72 : Tuning.LegacyCollectorExchange ? 73 : StateVersion;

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
        Write(tiles.AsSpan(0, DynamicTileCount), ref destination);
        Write(previousSpawnInputs.AsSpan(), ref destination);
        Write(introInputs.AsSpan(), ref destination);
        Write(collectedPickups.AsSpan(), ref destination);
        if (!Tuning.LegacyCorpses) Write(corpses.AsSpan(), ref destination);
        if (SnapshotVersion >= 44) Write(chakrams.AsSpan(0, PlayerCapacity), ref destination);
        if (SnapshotVersion >= 45) Write(guards.AsSpan(), ref destination);
        if (SnapshotVersion >= 46) Write(chakramSupports.AsSpan(0, PlayerCapacity), ref destination);
        if (SnapshotVersion >= 52) Write(chakramThrowers.AsSpan(0, PlayerCapacity), ref destination);
        if (SnapshotVersion >= 54)
        {
            Write(MemoryMarshal.CreateReadOnlySpan(ref run, 1), ref destination);
            Write(results.AsSpan(), ref destination);
        }
        if (SnapshotVersion >= 55)
        {
            Write(MemoryMarshal.CreateReadOnlySpan(ref relay, 1), ref destination);
            Write(points.AsSpan(), ref destination);
        }
        if (SnapshotVersion >= 58) Write(revivals.AsSpan(), ref destination);
        if (SnapshotVersion >= 60)
        {
            Write(chakrams.AsSpan(PlayerCapacity), ref destination);
            Write(chakramSupports.AsSpan(PlayerCapacity), ref destination);
            Write(chakramThrowers.AsSpan(PlayerCapacity), ref destination);
        }
        if (SnapshotVersion >= 63) Write(bosses.AsSpan(), ref destination);
        if (SnapshotVersion >= 64)
        {
            Write(MemoryMarshal.CreateReadOnlySpan(ref partCount, 1), ref destination);
            Write(parts.AsSpan(), ref destination);
            Write(tiles.AsSpan(DynamicTileCount), ref destination);
        }
        if (SnapshotVersion >= 66)
        {
            Write(links.AsSpan(), ref destination);
            Write(sockets.AsSpan(), ref destination);
            Write(hazards.AsSpan(), ref destination);
        }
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
        Read(tiles.AsSpan(0, DynamicTileCount), ref source);
        Read(previousSpawnInputs.AsSpan(), ref source);
        Read(introInputs.AsSpan(), ref source);
        Read(collectedPickups.AsSpan(), ref source);
        if (!Tuning.LegacyCorpses) Read(corpses.AsSpan(), ref source);
        if (SnapshotVersion >= 44) Read(chakrams.AsSpan(0, PlayerCapacity), ref source);
        if (SnapshotVersion >= 45) Read(guards.AsSpan(), ref source);
        if (SnapshotVersion >= 46) Read(chakramSupports.AsSpan(0, PlayerCapacity), ref source);
        if (SnapshotVersion >= 52) Read(chakramThrowers.AsSpan(0, PlayerCapacity), ref source);
        if (SnapshotVersion >= 54)
        {
            Read(MemoryMarshal.CreateSpan(ref run, 1), ref source);
            Read(results.AsSpan(), ref source);
        }
        if (SnapshotVersion >= 55)
        {
            Read(MemoryMarshal.CreateSpan(ref relay, 1), ref source);
            Read(points.AsSpan(), ref source);
        }
        if (SnapshotVersion >= 58) Read(revivals.AsSpan(), ref source);
        if (SnapshotVersion >= 60)
        {
            Read(chakrams.AsSpan(PlayerCapacity), ref source);
            Read(chakramSupports.AsSpan(PlayerCapacity), ref source);
            Read(chakramThrowers.AsSpan(PlayerCapacity), ref source);
        }
        if (SnapshotVersion >= 63) Read(bosses.AsSpan(), ref source);
        if (SnapshotVersion >= 64)
        {
            Read(MemoryMarshal.CreateSpan(ref partCount, 1), ref source);
            if ((uint)partCount > PartCapacity) throw new InvalidOperationException("Invalid boss part count.");
            Read(parts.AsSpan(), ref source);
            Read(tiles.AsSpan(DynamicTileCount), ref source);
        }
        if (SnapshotVersion >= 66)
        {
            Read(links.AsSpan(), ref source);
            Read(sockets.AsSpan(), ref source);
            Read(hazards.AsSpan(), ref source);
        }
        Array.Clear(handPlans);
        ClearTickFeedback();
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
