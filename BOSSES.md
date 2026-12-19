# Boss levels

## The Collector

Play **PvE → World 1 → The Collector** in the [sixth room](Levels/pve/world1/world1-6.json). Shoot first. The armor catches a direct hit, lights a gold segment and displays the actual weapon on a shoulder. Watch for the red aim line. Move, dash to catch a compatible weapon or Perfect Block it back into the armor. A reflected weapon counts as one fresh hit when it connects. A miss stays in the world. The Collector cannot retrieve it from the floor.

The body moves across the background. You can pass through it. A committed shot locks a point and the body pauses. A spear has a longer warning. A Chakram keeps bouncing after release. Active hostile rings are orange-red. An exhausted ring shows its recovery player's color.

| Phase | Opening | How to play |
| --- | --- | --- |
| The Hoarder | Start | One rack holds one weapon. Charge persists after it fires. Overload ejects stored weapons and exposes the cyan core. Hit it up to twice. |
| The Arsenal | At or below 65% HP | Both shoulders store weapons. Strike the glowing center of a loaded rack to break the lock and drop its contents. The rack repairs after 90 ticks. |
| The Unbound | At or below 30% HP | Holds are shorter and releases come closer together. Both shoulders take damage during an opening. |

| Players | HP | Captures to open | Slots after phase one | Release origins | Open ticks |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 8 | 2 | 2 | 1 | 150 |
| 2 | 12 | 3 | 3 | 1 | 135 |
| 3 | 16 | 4 | 4 | 2 | 120 |
| 4 | 20 | 5 | 5 | 2 | 120 |

Charge is shared. One surviving player can fill it across several releases. Shots resolve in slot order. The opening begins after that tick's projectile contacts, so threshold shots cannot also score core damage. A full rack deflects excess hits. By default an unavailable target triggers safe ejection by tick 120 after capture. If a released weapon remains stranded for 300 ticks, it returns to an eligible player for normal pickup. Arrows and spears require compatible inventory space. An exhausted Chakram returns to its recovery slot's owner.

### Tune the Collector

In **Level Editor → PvE**, choose a world and **+ Collector**. Open **Boss** and choose **Players** in **Preview** before adjusting **Balance** for that party. Choose phase, loadout and a scenario. Try **Mixed** to see the three weapon types together, **Broken** to check ejection or **Exposed** to practice attacking the core. **Full** can stock extra arrows for inspection. Scenario overrides stay in the preview. **Playtest** starts the room from its first wave.

- **Storage** controls solo slots, overload, hits per opening and the two recovery deadlines. Each additional player adds a slot and a charge requirement, up to six physical slots.
- **Racks**, **Release** and **Speed** control the two shoulder targets, repair time, warning duration, spacing and speed of each weapon.
- **Hover** and **Targeting** control travel and aiming. The default prefers the original shooter and falls back to an eligible teammate.
- **Diagnostics → Next projectile** cycles deployed weapons. Check source, controller, recovery rights, occupied rack, age and release timing. Scrub the timeline across a shot to see control change.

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
| Formation | Fan, parallel, radial, alternating or rotating patterns for the first two phases. Turn is in degrees per pulse. Region sets a fixed aim point for the Region policy. |
| Pendulum | First threshold, chain break duration, ticks per swing, angle from vertical and warning before the strike. |
| Last Toll | Second threshold, crash duration, fan order and defeat duration. Split % applies to Weighted order. |
| Weak spot | Eye width, closing, armored and opening durations, and shared hit cap. |
| Hover and Targeting | Initial movement, easing, player selection, range, line of sight, protected players and leading. |
| Diagnostics | Stage, attack, targets, vulnerability, bullet pool usage, snapshot size and seek time. |

Drag a value horizontally or use its arrows. Hold **Shift** for fine steps. One drag is one undo step. Click a green label to revert it. **Revert tuning** restores the level's last saved settings. **Load defaults** reads [BellEye.json](Config/Bosses/BellEye.json) into the draft. **Save** stores the tuning in this level's JSON. Tunable bosses in the same room share it. Units are ticks at 60 Hz, pixels and pixels per second. Spread scales the tangent increment by 384.

**Run** starts the selected wave. **P** pauses and **.** steps one tick when those keys are free. **Loop** repeats the opening attack or a full swing cycle. Slow down to half or quarter speed, drag the timeline or step by 15 ticks. The editor stores up to 7,200 inputs with checkpoints every 60 ticks. Continuing from a past frame replaces the future. **Playtest** starts the entire level at wave one with normal damage, phase progression and respawns. **End test** or **Esc** returns to tuning.

## Compatibility and verification

v66 appends weapon links, storage and hazards. The [solo recording](Tests/Baseline/collector-v66.replay) contains a complete Collector victory. The [co-op recording](Tests/Baseline/collector-coop-v66.replay) covers storage, locks, release and overload. The [control tests](Tests/Tower.Headless.Tests/CollectorRunTests.cs) clear the shipped room using all three solo loadouts and a four-player mixed team.

v65 keeps the v64 layout and changes the hand strokes and head armor. v64 recordings still use the sliding plate queue. The v64 snapshot adds 32 part slots and their moving surfaces. Older recordings keep the original crusher hit rules. The [solo Colossus recording](Tests/Baseline/colossus-v64.replay) exercises a complete victory, including seeking through armor changes. The [Ouroboros experiment](Tests/Tower.Headless.Tests/SegmentRouteTests.cs) exercises eight connected segments, both seams, a fork, a self-crossing and a breakable gap. Its combat trial sends a charge from plate to plate every 15 ticks. Segments 2 and 5 stay live for an extra beat. Breaking segment 3 or 6 cancels its hazard and the next warning, leaving a gap that cuts the circuit. The head periodically opens and the tail stays vulnerable. This remains a headless experiment.

The [Bell behavior](Simulation/Bosses/BellEye/BellEyeBehavior.cs) and [swing](Simulation/Bosses/BellEye/BellEyePendulum.cs) use the existing v63 state layout. The swing, weak spot, strike and shockwave derive from the phase clock, marker and authored terrain. [Telegraphs](Source/Presentation/Bosses/) use the current world. One-shot sounds and impacts follow the confirmed feedback path. The input mask and both replay envelopes are unchanged. Both peers must agree on gameplay and level fingerprints.

Older Trial and Hand recordings keep their original rules. Existing levels using the linked prototype retain their controls, including the hand timing and motion pages. Its vertical and falling platforms use the original numeric links, carry, push, crush and release behavior. Classic Bell Eyes in ordinary rooms keep the standard enemy rules.

After building the native bridge and solution, run the focused tests and two-peer fixture from the repository root.

```sh
dotnet test Tests/Tower.Headless.Tests --filter 'FullyQualifiedName~Boss|FullyQualifiedName~BellEye|FullyQualifiedName~Colossus|FullyQualifiedName~PhysicalCrusher|FullyQualifiedName~SegmentRoute|FullyQualifiedName~Collector|FullyQualifiedName~Hazard|FullyQualifiedName~CombatBaseline'
out="$(mktemp -d)"
dll="$PWD/Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll"
python3 Tests/rollback_matrix.py --dll "$dll" --out "$out/boss" \
  --managed-adapter --boss-fixture --profiles jitter stress --ticks 900
python3 Tests/rollback_matrix.py --dll "$dll" --out "$out/colossus" \
  --managed-adapter --colossus-fixture --profiles jitter stress --ticks 1100
python3 Tests/rollback_matrix.py --dll "$dll" --out "$out/collector" \
  --managed-adapter --collector-fixture --profiles jitter stress --ticks 1100
dotnet "$dll" --verify-replay Tests/Baseline/coop-v62.replay "$out/coop.frames"
```

The Colossus fixture checks confirmed armor, slams and sweeps in World 1–5. The Bell Eye fixture uses a saved three-HP encounter and a shorter swing. It requires confirmed shots during a swing, a strike, a shockwave and a firing core, then compares every shared frame. [BellFightTests](Tests/Tower.Headless.Tests/BellFightTests.cs) checks transitions, party thresholds, dodging, jumping and weapon hits. The [v62 reference tests](Tests/Tower.Headless.Tests/BellEyeBaselineTests.cs) compare Classic behavior to pre-migration traces.
