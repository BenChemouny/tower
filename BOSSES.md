# Boss levels

## The Collector

Play **PvE → World 1 → The Collector** in the [sixth room](Levels/pve/world1/world1-6.json). Shoot first. The armor catches a direct hit, lights a gold segment and shows the captured weapon beside the red Wisp Lantern. Watch for the red aim line. Move, dash to catch a compatible weapon or Perfect Block it back into the armor. A reflected weapon counts as one fresh hit when it connects. A miss stays in the world. The Collector cannot retrieve it from the floor.

The body moves across the background. You can pass through it. A committed shot locks a point and the body pauses. A spear has a longer warning. A Chakram keeps bouncing after release. Active hostile rings are orange-red. An exhausted ring shows its recovery player's color.

| Phase | Opening | How to play |
| --- | --- | --- |
| The Hoarder | Start | The lantern holds one weapon. Charge persists after it fires. Overload ejects stored weapons and exposes the cyan core. Hit it up to twice. |
| The Arsenal | At or below 65% HP | The lantern holds multiple weapons. Hit either end of the lit band on the loaded lantern to break its lock and drop everything. It repairs after 90 ticks. |
| The Unbound | At or below 30% HP | Holds are shorter and releases come closer together. Hit the cyan glass during an opening. |

| Players | HP | Captures to open | Slots after phase one | Release origins | Open ticks |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 8 | 2 | 2 | 1 | 150 |
| 2 | 12 | 3 | 3 | 1 | 135 |
| 3 | 16 | 4 | 4 | 1 | 120 |
| 4 | 20 | 5 | 5 | 1 | 120 |

Oculus shows the actual weapon sprites in their source colors. Rings sit above shafts and can share a row in a crowded lantern. The pile is rebuilt from the occupied sockets and their capture ticks on every draw, including after timeline seeks and rollback.

All stored weapons launch in sequence from the center of the glass. The charge survives a broken lock. One surviving player can fill it across several releases. Shots resolve in slot order. The opening begins after that tick's projectile contacts, so threshold shots cannot also score core damage. A full lantern deflects excess hits. By default an unavailable target triggers safe ejection by tick 120 after capture. If a released weapon remains stranded for 300 ticks, it returns to an eligible player for normal pickup. Arrows and spears require compatible inventory space. An exhausted Chakram returns to its recovery slot's owner.

### Tune the Collector

In **Level Editor → PvE**, choose a world and **+ Collector**. Open **Boss** and choose **Players** in **Preview** before adjusting **Balance** for that party. Choose phase, loadout and a scenario. Try **Mixed** to see the three weapon types together, **Broken** to check ejection or **Exposed** to practice attacking the core. With four players selected, **Mixed** adds a second arrow if the container has room. **Full** can stock up to six arrows for inspection. Scenario overrides stay in the preview. **Playtest** starts the room from its first wave.

- **Storage** controls solo slots, overload, hits per opening and the two recovery deadlines. Each additional player adds a slot and a charge requirement, up to six physical slots.
- **Lantern**, **Release** and **Speed** control lock health, repair time, warning duration, spacing and speed of each weapon.
- **Hover** and **Targeting** control travel and aiming. The default prefers the original shooter and falls back to an eligible teammate.
- **Diagnostics → Next projectile** cycles deployed weapons. Check source, controller, recovery rights, occupied slot, age and release timing. Scrub the timeline across a shot to see control change.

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

After a Debug build, run the following from the repository root on Linux with X11. Omit the SDL variable on other platforms.

```sh
out="$(mktemp -d)"
env SDL_VIDEODRIVER=x11 dotnet Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll --capture-bosses "$out"
```

Run `dotnet Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll --capture-bosses "$out/runs" --runs` from the repository root to render the twelve [controller films](Tests/Baseline/Encounters/README.md) at one PNG per tick. Allow 2 GB of disk space. The TSV files list the sound and presentation events.

The probe captures attacks, entrances, phase changes, exposed cores, armor breaks, finales and the serpent study. It exercises pointer edits, undo, redo and seeking in the Director at 1080p and 1440p. It also edits a hand sequence, undoes the change and scrubs the two-hand preview. Add `--frames` after the output path for all 140 frames of each scene. It reports CPU submission times after 20 warm-up frames. These exclude PNG reads and audio updates. The [D0 checkpoint](Tests/Baseline/D0/) pins the original images and full replay traces. The old Vulkan probe read the target before presentation, so compare nearby frames when reviewing the original images.
