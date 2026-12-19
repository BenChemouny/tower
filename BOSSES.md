# Boss levels

## Cathedral Colossus

Play **PvE → World 1 → Cathedral Colossus**. The [room](Levels/pve/world1/world1-5.json) starts directly with the boss. It supports one to four players. For a new room, open **Tools → Level Editor → PvE**, choose a world and select **+ Colossus**.

The gold head begins completely exposed. Each successful hit covers one of eight regions with a steel plate. The impact point determines the region. An arrow from the same position can find a different gap if you change its trajectory. Every region stays armored until all eight have been hit. The plates then shatter over 24 ticks. A phase change preserves that progress. All players and weapon types share the same plates. Split up, shoot from the balconies or ride a hand to find another angle.

The fists are indestructible moving platforms. Dash into one and it stops you like a wall. Stand on it, cling to the side, jump from it or recover a stuck weapon. A slam, sweep or clap can push you safely through open space. If the push pins you against a wall, the floor or the other fist, the crush kills even through a shield. A repositioning hand stops before it pins a player. Keep an eye on the orange warning lane as the fist pulls back. The bright strip marks the edge of the danger area.

| Attack | What happens |
| --- | --- |
| Hammer | A hand follows a target, locks its position and drops. The rider on that hand is excluded from targeting. |
| Sweep | A fist drops, pauses for a second warning, then sweeps across the room. Jump over it or land on top. |
| Alternating | The second fist begins its hammer after the configured delay. |
| Offering | The hand lowers gently, waits and lifts riders toward the head. A green warning marks the opening. |
| Clap | Both hands descend and close toward the middle. Escape above the gap before it closes. |

### Tune the Colossus

- In **Arena**, place the Colossus marker at the bottom center of the head. Leave both raised hands clear of solid geometry. The editor supports one Colossus per wave.
- In **Boss → Hand paths**, drag the grips for the two home positions, shared hand size and raised height. The gold grip sets the impact height. A solid in the path can stop a fist earlier.
- Use **Attack order** and the lead hand settings to arrange five repeating beats. Set tracking, warning, rest and travel times under **Hand timing** and **Motion**. **Targeting** controls player selection.
- In **Balance**, select a party size for health and recovery. Health is in cycles of eight hits, with one, two, two and three cycles by party size. **Impact** controls the windup, hold and recoil. **Shatter** sets the delay before all eight regions reopen. Recovery shortens at the second phase threshold (65% by default) and again at one third health.
- Choose a phase and first beat in **Preview**. **Loop** repeats the attack. Safe preview stops a fist before it crushes a player. **Playtest** starts wave one with normal rules, including lethal compression.
- Optionally select a falling platform in a single-boss room and choose **Link as boss bridge**. It releases at phase two. The supplied room leaves its terrain intact.

## Bell Eye

Play **PvE → World 1 → High Belfry** to fight Bell Eye in the third wave. For a shorter route, open the room in **Tools → Level Editor → PvE**, choose **Boss → Preview**, select phase 1, 2 or 3, then press **Run**. The preview skips the earlier waves.

### The fight

**1. The Awakening.** Two chains hold the bell over the platform. Shoot the bright eye from below. It tracks a player, locks its aim and fires three pulses. A hit interrupts the volley. A second hit can land while the shell closes. The two-hit limit is shared by the whole party.

**2. The Pendulum.** At 65% health the first chain breaks. The bell swings across the room. The eye moves along the underside and each pulse fires from that moving point toward the lock. Dash through the body or stay out of its path. When the platform flashes, leave the center. The strike sends a low shockwave in both directions. Hold jump to clear it.

**3. The Last Toll.** At 30% health the second chain breaks. The bell crashes onto the platform and the casing splits. The core stays open to shots from every direction. The gaps between shots shift with each pulse and the eye rests less between volleys as it takes damage or continues firing.

Each health threshold rounds down to a whole hit, reserving at least one hit for each phase. With the default 10 solo HP, the first chain breaks at 6 HP and the last at 3 HP. Simultaneous hits stop at each threshold. The bell is armored during both transitions.

### Build a Bell Eye room

Choose a PvE world and select **+ Bell**. The draft contains four player markers, Bell Eye, a raised center platform, a floor and two side ledges. **Save** adds it to that world with a **BOSS** label.

**Make boss level** converts a regular PvE draft. It keeps the geometry and lighting and promotes an existing Bell Eye or places one in a free space. **Arena** lets you move the marker, edit platforms, or change the wave and spawn delay. New Bell Eyes in boss levels use this fight. If a room has several bells you can set a secondary one to Classic. **Make regular level** asks for a second click and restores Classic behavior, keeping the pieces and clearing the level's boss settings. You can undo these changes.

Position Bell Eye above the center of a fixed platform with space on both sides. Its marker sets the horizontal center of the swing and the crash. It lands on the first solid, glass or one-way surface beneath the marker. Leave the path clear and test both extremes of the arc in **Overlay**. A room without a surface underneath uses a fallback height near the bottom of the screen. The bell never needs a linked platform or moves the room.

### Tune and play

The **Boss** tab uses the current draft, including unsaved changes. Arrows above the arena switch between waves containing bosses. P1 uses your controls. Other slots stand idle for targeting tests.

| Panel | Controls |
| --- | --- |
| Preview | Party size, starting phase, weapon, safe hits and boss shield. These settings stay local. |
| Balance | Health, recovery and simultaneous targets for each party size from 1P through 4P. |
| Awakening | Tracking, warning, pulse count and interval, rays, spread and speed. The later phases reuse these volley timings. |
| Pendulum | First threshold, chain break duration, ticks per swing, angle from vertical and warning before the strike. |
| Last Toll | Second threshold, crash duration, fan order and defeat duration. Split % applies to Weighted order. |
| Weak spot | Eye width, closing, armored and opening durations, and shared hit cap. |
| Hover and Targeting | Initial movement, easing, player selection, range, line of sight, protected players and leading. |
| Diagnostics | Stage, attack, targets, vulnerability, bullet pool usage, snapshot size and seek time. |

Drag a value horizontally or use its arrows. Hold **Shift** for fine steps. One drag is one undo step. Click a green label to revert it. **Revert tuning** restores the level's last saved settings. **Load defaults** reads [BellEye.json](Config/Bosses/BellEye.json) into the draft. **Save** stores the tuning in this level's JSON. Tunable bosses in the same room share it. Units are ticks at 60 Hz, pixels and pixels per second. Spread scales the tangent increment by 384.

**Run** starts the selected wave. **P** pauses and **.** steps one tick when those keys are free. **Loop** repeats the opening attack or a full swing cycle. Slow down to half or quarter speed, drag the timeline or step by 15 ticks. The editor stores up to 7,200 inputs with checkpoints every 60 ticks. Continuing from a past frame replaces the future. **Playtest** starts the entire level at wave one with normal damage, phase progression and respawns. **End test** or **Esc** returns to tuning.

## Compatibility and verification

v65 keeps the v64 layout and changes the hand strokes and head armor. v64 recordings still use the sliding plate queue. The v64 snapshot adds 32 part slots and their moving surfaces. Older recordings keep the original crusher hit rules. The [solo Colossus recording](Tests/Baseline/colossus-v64.replay) exercises a complete victory, including seeking through armor changes. The [Ouroboros experiment](Tests/Tower.Headless.Tests/SegmentRouteTests.cs) exercises eight connected segments, both seams, a fork, a self-crossing and a breakable gap. It runs in headless tests only.

The [Bell behavior](Simulation/Bosses/BellEye/BellEyeBehavior.cs) and [swing](Simulation/Bosses/BellEye/BellEyePendulum.cs) use the existing v63 state layout. The swing, weak spot, strike and shockwave derive from the phase clock, marker and authored terrain. [Telegraphs](Source/Presentation/Bosses/) use the current world. One-shot sounds and impacts follow the confirmed feedback path. The input mask and both replay envelopes are unchanged. Both peers must agree on gameplay and level fingerprints.

Older Trial and Hand recordings keep their original rules. Existing levels using the linked prototype retain their controls, including the hand timing and motion pages. Its vertical and falling platforms use the original numeric links, carry, push, crush and release behavior. Classic Bell Eyes in ordinary rooms keep the standard enemy rules.

After building the native bridge and solution, run the focused tests and two-peer fixture from the repository root.

```sh
dotnet test Tests/Tower.Headless.Tests --filter 'FullyQualifiedName~Boss|FullyQualifiedName~BellEye|FullyQualifiedName~Colossus|FullyQualifiedName~PhysicalCrusher|FullyQualifiedName~SegmentRoute'
out="$(mktemp -d)"
dll="$PWD/Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll"
python3 Tests/rollback_matrix.py --dll "$dll" --out "$out/boss" \
  --managed-adapter --boss-fixture --profiles jitter stress --ticks 900
python3 Tests/rollback_matrix.py --dll "$dll" --out "$out/colossus" \
  --managed-adapter --colossus-fixture --profiles jitter stress --ticks 1100
dotnet "$dll" --verify-replay Tests/Baseline/coop-v62.replay "$out/coop.frames"
```

The Colossus fixture checks confirmed armor, slams and sweeps in World 1–5. The Bell Eye fixture uses a saved three-HP encounter and a shorter swing. It requires confirmed shots during a swing, a strike, a shockwave and a firing core, then compares every shared frame. [BellFightTests](Tests/Tower.Headless.Tests/BellFightTests.cs) checks transitions, party thresholds, dodging, jumping and weapon hits. The [v62 reference tests](Tests/Tower.Headless.Tests/BellEyeBaselineTests.cs) compare Classic behavior to pre-migration traces.
