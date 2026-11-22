using System;

namespace Tower;

// A presentation-only report for the most recent Step. Rollback can regenerate
// it from inputs, so it does not belong in a state snapshot.
[Flags]
public enum WorldSound : ushort
{
    None = 0, Bow = 1, Catch = 2, Tink = 4, Shield = 8, Terrain = 16,
    Pickup = 32, Break = 64, Hit = 128, Miracle = 256
}
