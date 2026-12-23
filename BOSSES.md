# Boss levels

## The Collector

Play **PvE → World 1 → The Collector** in the [sixth room](Levels/pve/world1/world1-6.json). Shoot first. You can pass through the lantern. Every attack starts with a player weapon hitting its armor. It cannot take weapons from the floor, conjure ammunition or attack an unarmed party on its own.

Watch the shrinking gold line under the lantern. During that hold it can take more weapons. A second hit never restarts the hold. The glass then locks and fires each stored weapon once, in capture order. The dotted path freezes at commitment. A teammate can intercept the shot. A Perfect Block gives the player control of the real projectile and it resolves normally against whatever the lantern is doing when it gets back.

**Attack the cyan core after the last shot.** Ordinary recoil allows one hit and keeps the gold charge. A full charge gives a longer overload with several hits and clears the charge. Small cyan marks above the core count remaining hits. The bar below it shows time left. Each additional weapon in the volley adds 12 ticks to either opening. One second is 60 ticks.

| Players | HP | Captures for overload | Slots after phase one | Recoil ticks | Overload ticks | Overload hit cap |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 8 | 2 | 2 | 64 | 195 | 2 |
| 2 | 12 | 3 | 3 | 64 | 195 | 3 |
| 3 | 16 | 3 | 4 | 64 | 180 | 4 |
| 4 | 20 | 4 | 5 | 64 | 180 | 5 |

The first capture fixes the charge requirement for that volley. Fully downed players stop counting toward the next requirement. A pending timed respawn still counts. Breaking the latch ends the volley and returns its weapons safely. It preserves charge and awards no damage window.

| Phase | Start | What to watch for |
| --- | --- | --- |
| The Hoarder | Full health | One slot and direct returns. The body pauses at the center and at the ends of its hover. |
| The Arsenal | 65% or less | Multiple slots, a slide before the first lock, crossfire, bank shots and delayed warnings. A weapon hit on either end of the bright horizontal band during collection breaks the loaded latch for 90 ticks. |
| The Unbound | 30% or less | The first shot takes the long route across a horizontal seam. Shorter holds and an occasional longer hold change the timing. |

### Weapons and recovery

- **Bow** starts with three arrows. Save one for recoil or risk charging the lantern faster. Crossfire aims an arrow at another eligible player. The target marker uses that player's color.
- **Spear** starts with one spear. Its warning is 12 ticks longer. Time a Perfect Block so the same spear flies into the opening, or retrieve the spear and attack. A spear that hits the core rebounds toward its attacker.
- **Chakram** starts with one ring. The bank warning marks a real terrain contact. After firing, the ring follows the ordinary bounce, catch and transfer rules. A core hit exhausts it toward its recovery owner.
- **Unarmed** players can defend and recover. Dashes and stomps cannot break the latch. A solo player or last survivor who spends the last weapon waits at most 18 ticks before the warning can start.

The lantern shows actual captured sprites in their source colors. It closes when the timer expires and deflects excess hits after reaching charge or capacity. Only the first weapon can fire until its full warning finishes. A shot with no valid target ejects safely at its deadline. The first deadline is 120 ticks after capture. Later weapons reserve time for their own warning. A stranded release or core rebound normally gets moved to a compatible player for pickup after 90 ticks. Long wrap shots get enough time to travel first. Ordinary capacity, ownership and pickup rules still apply.

### Tune the Collector

Open **Level Editor → PvE** and choose a world and **+ Collector**, or open **world1-6**. In **Boss**, use **Balance** for each party's HP and base overload duration. **Openings** adds the overload bonus, recoil, extra time per weapon, survivor scaling and rescue timing. **Storage**, **Lantern**, **Release**, **Speed**, **Hover** and **Targeting** tune the hold, latch, flight, safety limits and movement. The minimum gap never shortens a warning.

**Phase 2 shots** and **Phase 3 shots** each contain a four-shot cycle. The numbered preview buttons rehearse a captured weapon on that beat. Moving slides before the first lock of a volley. Bank needs a Chakram and falls back to direct if there is no floor to bank from. A shaft on a Bank beat uses Moving. Crossfire needs a bow and a teammate. Solo or non-arrow Crossfire beats use Delayed. When nobody else can be targeted, the arrow can still target its shooter.

Use **Preview** to change loadouts and starting conditions. Try **Mixed**, **LastCharge**, **Survivor**, **Recoil**, **Overload**, **Broken**, **Bank** or **Wrapped**. **Diagnostics** shows charge, remaining hits, source, control, recovery rights, age and release timing. Run and pause, then scrub across the release. Preview fixtures stay out of Save and Playtest. Playtest starts a fresh encounter with the selected party.

## Cathedral Colossus

Play **PvE → World 1 → Cathedral Colossus**. The [room](Levels/pve/world1/world1-5.json) starts directly with the boss. It supports one to four players. For a new room, open **Tools → Level Editor → PvE**, choose a world and select **+ Colossus**.

Two short chains connect the Sun Seal head to the anchors. The head begins completely exposed. Each successful hit covers one of eight regions with a steel plate. The impact point determines the region. An arrow from the same position can find a different gap if you change its trajectory. Every region stays armored until all eight have been hit. The plates then shatter over 24 ticks. A phase change preserves that progress. All players and weapon types share the same plates. Split up, shoot from the balconies or ride a hand to find another angle.

**Stomp the seal.** Land on the crown or either upper diagonal. An exposed sector takes one hit and grows a plate. An armored sector still bounces you up, so you can move to the next gap. Two players landing on the same gap both bounce and cover it once. You can jump up through the head and approach it from the side.

An arrow or spear glances away after one contact with the head, even when it hits existing armor. Watch where it lands. The rebound can still hit a player, be caught in a dash or stick in a fist. Pick it up and shoot again or use a Perfect Block to send it back for another hit.

Dawn Fist uses the hand's current stroke and tick to choose its pose. Sweeps and claps start with a vertical strike and turn sideways at the second warning. The fists are indestructible moving platforms. Dash into one and it stops you like a wall. Stand on it, cling to the side, jump from it or recover a stuck weapon. A slam, sweep or clap can push you safely through open space. If the push pins you against a wall, the floor or the other fist, the crush kills even through a shield. A repositioning hand stops before it pins a player. Keep an eye on the orange warning lane as the fist pulls back. The bright strip marks the edge of the danger area.

| Attack | What happens |
| --- | --- |
| Hammer | A hand follows a target, locks its position and drops. The rider on that hand is excluded from targeting. |
| Sweep | A fist drops, pauses for a second warning, then sweeps across the room. Jump over it or land on top. |
| Alternating | The second fist begins its hammer after the configured delay. |
| Crossing | A Hammer lands first. The opposite hand starts preparing a Sweep as the Hammer lifts. |
| Ascension | The second hand tracks a Hammer as the first recovers. Use the first lift to get above the next slam. |
| Clap | Both hands descend and close toward the middle. Escape above the gap before it closes. |

**Ride the recovery.** Wait for a Hammer to lock, step out of its lane, jump back and dash diagonally onto its flat top after impact. The new rim catches the light during the rest and lift. From there, jump to a high ledge or shoot across the seal. The upper ledges also give you a route to the top sectors when both hands are busy. The final two open sectors glint on the head. The small crest beside the health bar echoes their directions. Set `ShowSealGaps` to false in [gamefeel.json](Config/gamefeel.json) to keep the usual crest.

Each phase repeats five attacks. At a threshold, any attack already underway finishes, including its second hand. The next attack starts at beat one of the new phase. The armor stays in place.

| Phase | 1 | 2 | 3 | 4 | 5 |
| --- | --- | --- | --- | --- | --- |
| 1 | Hammer | Sweep | Hammer | Alternating | Clap |
| 2 | Sweep | Alternating | Crossing | Clap | Hammer |
| 3 | Ascension | Crossing | Clap | Alternating | Sweep |

### Tune the Colossus

- In **Arena**, place the Colossus marker at the bottom center of the head. Leave both raised hands clear of solid geometry. The editor supports one Colossus per wave.
- In **Boss → Hand paths**, drag the grips for the two home positions, shared hand size and raised height. The gold grip sets the impact height. A solid in the path can stop a fist earlier.
- Use **Attack order** and **Lead hand** to edit five beats for each phase. Select a beat and drag across the two colored tracks to inspect both hands. The plan uses neutral inputs and the actual arena collision rules. Set tracking, warning, rest and travel times under **Hand timing** and **Motion**. **Targeting** controls player selection.
- In **Balance**, select a party size for health and recovery. Health is in cycles of eight hits, with one, two, two and three cycles by party size. **Impact** controls the windup, hold and recoil. **Shatter** sets the delay before all eight regions reopen. Recovery shortens at the second phase threshold (65% by default) and again at one third health.
- Choose a phase and first beat in **Preview**. **Loop** repeats the attack. Safe preview stops a fist before it crushes a player. **Playtest** starts wave one with normal rules, including lethal compression.
- Set exact **HP** or an eight-bit **Plates** mask in **Preview**. Zero uses the phase defaults. A nonzero mask sets the hits in the chosen cycle. Bits run clockwise from east. Select a compass button for a one-HP scenario with just that sector open. With more than one player, click the idle partner buttons to set their weapons. All these options are local.
- Optionally select a falling platform in a single-boss room and choose **Link as boss bridge**. It releases at phase two. The supplied room leaves its terrain intact.

## Bell Eye

Play **PvE → World 1 → High Belfry** to fight Bell Eye in the third wave. For a shorter route, open the room in **Tools → Level Editor → PvE**, choose **Boss → Preview**, select phase 1, 2 or 3, then press **Run**. The preview skips the earlier waves. Choose **Swing start** to enter the Pendulum at the left, center, right or strike warning. Use **HP** to try a specific point in the fight.

After reaching the boss wave, the host can choose **Retry boss** or press **B** on the results screen. This starts the wave again with fresh stock and the same party. **Restart** or **R** plays the whole level. A room that already starts with the boss needs only its ordinary retry.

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

## Directing the fight

Open any of the three production boss rooms in **Tools → Level Editor → PvE**. Choose **Director** alongside **Arena** and **Boss**. The inspector edits the level's optional `presentation` section. A room without it uses the built-in settings.

1. Pick an event on the left. Try **Phase change** with the Bell, **Armor breaks** with the Colossus or **Core exposed** with the Collector. Choose the starting phase or wave above the arena.
2. Use **P**, **Step**, **Loop** or the speed button to rehearse. Drag **Seek** to move through the cue, including future frames. The preview can generate missing frames with neutral inputs. Scrubbing restores recent effects silently.
3. Select a track along the bottom. Drag either edge to resize the interval or drag its middle to move it. An interval covering the whole event needs shortening before it can move. Hold **Shift** for precision. A drag takes one undo step.
4. Adjust **Start**, **Length**, **Gain**, curve, palette or pitch on the right. Times are percentages of the event window. A motion lasting 36 ticks with a 25% start and 50% length plays on ticks 9 through 26. **Solo** isolates the selected effect for that cue. Essential collision warnings remain visible.
5. Use **Reset** for the selected track, **Reset this cue** for all seven tracks, or **Revert presentation** for the last save. **Playtest** uses the validated draft with normal combat and waves. **Save** persists the direction with the level.

The rehearsal stages the moment in an isolated world. It can invoke an attack, change health or place armor directly. For a full sequence with natural targeting and timing, use **Boss → Run** or **Playtest**. Cue edits leave attack timing, vulnerability, movement and damage unchanged.

| Track | Effect |
| --- | --- |
| Animation | Secondary motion, contact accents, brief visual holds and the flight of broken parts. |
| Debris | Sparks or fragments with an event-specific trajectory and particle limit. |
| Flash | Short glints at the contact point. |
| Shake | Directional camera impulses. The strongest impulse wins. The HUD stays still. |
| Light | Local colored light over the existing scene. |
| Sound | A single accent with a start, length, gain and pitch in semitones. |
| Music | The amount and timing of a temporary dip in the score. Higher gain makes more room for the cue. |

The encounter controls set title duration, entrance style, atmosphere, warnings, motion and mix. **Ceremony** uses the normal 120-tick incoming wave. **Quick** and retries shorten the title to at most 32 ticks. Players retain the same controls throughout. The entrance moves the backdrop. A full camera push is reserved for confirmed victory. The top-right panel dims when a player crosses behind it. Watch the Bell's underside, the eight Colossus sectors and the Collector's charge and recovery markers near the bodies.

In [gamefeel.json](Config/gamefeel.json), `ReducedMotion` removes camera motion and limits debris. `ReducedFlashes` suppresses bright transients. `BossParticleBudget` accepts 0–256. Separate music, boss, combat and interface volume multipliers accept 0–1.

Boss fights ship with sound effects only. `MusicVolume` defaults to zero. Run `python3 Art/Audio/boss_score.py` to rebuild the effects without changing any supplied music.

To add music, put a looping WAV in `AudioAssets/`. Use `boss-bell-0.wav` for The Last Toll, `boss-stone-0.wav` for Cathedral Colossus or `boss-vault-0.wav` for The Collector. Set `MusicVolume` above zero and rebuild. Optional layers ending in `-1.wav` and `-2.wav` should have the same loop length. They start together and change volume with the phase and vulnerability.

The layered [boss atlas](Art/Enemies/BossDetails.aseprite) contains the crests, mechanisms, wing details, glints, plates and Ouroboros head and tail. Export at 160×96 with `aseprite -b Art/Enemies/BossDetails.aseprite --save-as Content/Assets/Arena/BossDetails.png`.

## Compatibility and verification

v74 retains the 27,032-byte snapshot and both input envelopes. Current encounters open after a real release. Recordings through v73 keep the original threshold ejection and damage rules. See the [Version 9 baseline](Tests/Baseline/F0/README.md), [controller matrix](Tests/Baseline/F4/parties.csv) and [party resimulation tests](Tests/Tower.Headless.Tests/CollectorPartyTests.cs). The tests cover every ordering of one to four players, including repeated weapons.

v71 adds Colossus stomps and limits each arrow or spear to one head contact per flight. The [v70 Cathedral recording](Tests/Baseline/colossus-v70.replay) retains the earlier pass-through and rebound rules. [Contact tests](Tests/Tower.Headless.Tests/ColossusContactTests.cs) check that recording, simultaneous landings, finishing hits and projectile recovery across a restore.

v68 keeps the 27,032-byte snapshot. Replays through v67 retain their original five-beat sequence and the old Offering stroke. Playing an old room under current rules substitutes Hammer for that stroke. [Version 8](Tests/Baseline/E0/) records ten complete frame hashes including a v67 Colossus run. The current [input tests](Tests/Tower.Headless.Tests/ProductionEncounterTests.cs) play the two boss waves with each solo weapon and with mixed parties of two, three and four, exercise the 24 final-sector scenarios and restore a rider mid-recovery.

v67 uses a single lantern with one breakable lock and a shared firing point. The snapshot length stays the same. Historical v66 recordings retain the two shoulder racks and their original targeting. v66 appends weapon links, storage and hazards. The [solo recording](Tests/Baseline/collector-v66.replay) contains a complete Collector victory. The [co-op recording](Tests/Baseline/collector-coop-v66.replay) covers storage, locks, release and overload. The [control tests](Tests/Tower.Headless.Tests/CollectorRunTests.cs) clear the shipped room using all three solo loadouts and a four-player mixed team.

v65 keeps the v64 layout and changes the hand strokes and head armor. v64 recordings still use the sliding plate queue. The v64 snapshot adds 32 part slots and their moving surfaces. Older recordings keep the original crusher hit rules. The [solo Colossus recording](Tests/Baseline/colossus-v64.replay) exercises a complete victory, including seeking through armor changes. The [Ouroboros experiment](Tests/Tower.Headless.Tests/SegmentRouteTests.cs) exercises eight connected segments, both seams, a fork, a self-crossing and a breakable gap. Its combat trial sends a charge from plate to plate every 15 ticks. Segments 2 and 5 stay live for an extra beat. Breaking segment 3 or 6 cancels its hazard and the next warning, leaving a gap that cuts the circuit. The head periodically opens and the tail stays vulnerable. Open **Director → Ouroboros** in the Level Editor to ride the trial. A broken link goes dark on the central seal. The mint band on the timeline marks the open head. The experiment runs in a separate room and cannot be saved as a production encounter.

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

### Desktop presentation checks

Run `dotnet Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll --capture-bosses "$out/collector" --collector-runs` from the repository root for the six Collector films. Each PNG sequence has a matching TSV log of effects and boss events. The regular capture also exercises the firing order, undo and local preview at both editor scales.

After a Debug build, run the following from the repository root on Linux with X11. Omit the SDL variable on other platforms.

```sh
out="$(mktemp -d)"
env SDL_VIDEODRIVER=x11 dotnet Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll --capture-bosses "$out"
```

Run `dotnet Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll --capture-bosses "$out/runs" --runs` from the repository root to render the twelve [controller films](Tests/Baseline/Encounters/README.md) at one PNG per tick. Allow 2 GB of disk space. The TSV files list the sound and presentation events.

The probe captures attacks, entrances, phase changes, exposed cores, armor breaks, finales and the serpent study. It exercises pointer edits, undo, redo and seeking in the Director at 1080p and 1440p. It also edits a hand sequence, undoes the change and scrubs the two-hand preview. Add `--frames` after the output path for all 140 frames of each scene. It reports CPU submission times after 20 warm-up frames. These exclude PNG reads and audio updates. The [D0 checkpoint](Tests/Baseline/D0/) pins the original images and full replay traces. The old Vulkan probe read the target before presentation, so compare nearby frames when reviewing the original images.
