# The Collector · controller coverage

[parties.csv](parties.csv) contains every ordered party for one to four players. Read each name in slot order. B means bow, S means spear and C means Chakram. The 120 rows cover 34 distinct weapon combinations.

[CollectorPartyTests](../../Tower.Headless.Tests/CollectorPartyTests.cs) runs one controller policy per row with the shipped World 1–6 room, normal damage and regular inventory. Tolerance and evasion are pixel thresholds. Cadence is the interval in ticks between attempts to shoot. See [AimOrRecover](../../Tower.Headless.Tests/CollectorRunTests.cs) for the controls. Parameters were selected offline. The test makes a single attempt with those parameters. It requires all three phases, at least one recoil and overload, a core hit by every player and victory. It saves the first target lock, resimulates the recorded inputs and compares the entire final snapshot.

Times include the intro. An unarmed tick counts an opening frame in which no live player has stock in hand. A weapon can already be flying. Captures and returns can differ when a lock breaks, no target is available or stored weapons eject without firing. The last field uses one bit per CollectorShot enum value. Hits and deaths are listed in slot order.

The six [input recordings](../Encounters/) are independent of the aiming controller at playback time. Replay those to review timing and presentation. See [F0](../F0/) for the previous behavior, historical trace checksums and original control parameters.

These runs show that a successful route exists. They do not estimate how often a new player will find one.
