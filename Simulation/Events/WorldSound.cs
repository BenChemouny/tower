using System;

namespace Tower.Simulation;

// A presentation-only report for the most recent Step. Rollback can regenerate
// it from inputs, so it does not belong in a state snapshot.
[Flags]
public enum WorldSound : uint
{
    None = 0, Bow = 1, Catch = 2, Tink = 4, Shield = 8, Terrain = 16,
    Pickup = 32, Break = 64, Hit = 128, Miracle = 256, Dash = 512, Jump = 1024, PowerUp = 2048,
    CrusherWarning = 4096, CrusherImpact = 8192, CrusherTravelStop = 16384, BellEyeWeakHit = 32768, PerfectBlock = 65536,
    ChakramRicochet = 131072, BossLock = 262144, BossPhase = 524288, BossPulse = 1048576,
    SpearRelease = 2097152, ChakramRelease = 4194304
}
