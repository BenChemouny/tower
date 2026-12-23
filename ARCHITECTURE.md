# Tower architecture

Start with the [build commands](AGENTS.md#build-run-and-debug) and [verification commands](AGENTS.md#verify-changes). For a change that crosses layers, follow one input through the files below.

## One input, one tick

| Layer | Entry point | Responsibility |
| --- | --- | --- |
| Host | [Game1](Source/App/Game1.cs) and [ArcherInput](Source/Input/ArcherInput.cs) | Sample devices, map independent button presses to a 16-bit [CoopInput](Simulation/CoopInput.cs) per slot, schedule updates and draw. Frame pacing changes when the host runs an update. |
| Session | [SessionController](Session/SessionController.cs) | Route inputs to [practice](Session/SessionController.Practice.cs), [playback](Session/SessionController.Replay.cs) or a [match](Session/Netcode/MatchSession.cs). A match can execute several ticks in one update after a rewind. |
| Simulation | [CoopWorld.Step](Simulation/CoopWorld.cs) | Consume one input per active player and the launch and flight assist flags. Advance exactly one 60 Hz tick. Keep device state, wall time, files, networking and drawing outside this assembly. |
| Feedback | [CoopFeedback](Session/Netcode/CoopFeedback.cs) and [CoopLobby](Source/App/CoopLobby.Presentation.cs) | Copy transient events before the next step or load. Replace predicted events during resimulation and deduplicate local effects when a frame is confirmed. |
| Presentation | [Game1.Rendering](Source/App/Game1.Rendering.cs) and [Presentation](Source/Presentation/) | Read the world and apply animation, audio, camera shake and remote smoothing. Keep visual corrections out of the next tick. |

Both [DesktopVK](Platforms/DesktopVK/Tower.DesktopVK.csproj) and [WebGL2](Platforms/Web/Tower.Web.csproj) compile shared host files from `Source/`. Desktop includes that tree recursively. Web lists individual directories and omits desktop diagnostics. Check both project files before moving shared code into a new directory.

## Gameplay changes

- Read [Step](Simulation/CoopWorld.cs) for system order and [MoveActor](Simulation/Movement/CoopWorld.Movement.cs) for movement order. The partial files beside them share one world. Preserve slot iteration, collision substeps, tie-breaking and early returns.
- A wave intro buffers inputs on alternate ticks. `Tick` counts every step. `ActionTick` excludes those buffered ticks. Choose the same clock as the surrounding rules when adding a timer.
- Use integer units of 1/256 pixel and [FixedMath](Simulation/Arena/FixedMath.cs) for wrapping. Spin tuning is converted to integers at world construction. Enemy timing uses deterministic integer noise. Keep mutable state on the world.
- Put local drills and delay queues in [Session/Practice](Session/Practice/). Forecasts step a separate restored world. Explicit [practice setup](Simulation/CoopWorld.Practice.cs) is separate from online input. Reserve `Fixture*` access for tests and diagnostics.

## Restore and replay

1. Construct the world with the same arena, player count and validated tuning. [ReplayProfiles](Session/Configuration/ReplayProfiles.cs) selects historical rules by [gameplay fingerprint](Session/Configuration/GameplayFingerprint.cs). The practice timeline supplies launch and flight assist. The original seeking byte stores off (0), both (1), launch only (2) or flight only (3).
2. [GekkoSession.Events](Session/Netcode/GekkoSession.Events.cs) processes events in native order. Frame N advances world tick N to N + 1. Its save and load refer to tick N + 1. Frame −1 can restore the captured starting world before the first native save.
3. Keep [world buffers](Simulation/Rollback/CoopWorld.State.cs), [actor fields](Simulation/Rollback/CoopWorld.Actor.cs), [other records](Simulation/Rollback/CoopWorld.SnapshotRecords.cs) and [the codec](Simulation/Rollback/CoopWorld.Snapshots.cs) aligned. The v74 snapshot contains 27,032 bytes of little-endian 32-bit words. Use the instance's `SnapshotSize` for historical worlds.
4. A successful load clears abandoned feedback. [Solo playback](Session/Playback/PracticeReplay.cs) also synchronizes position, shot assist, bytes and hash when restoring a checkpoint. Preserve both replay envelopes and coordinate any protocol change with UDP and Steam.

## PvE match lifecycle

[CoopWorld.Run](Simulation/CoopWorld.Run.cs) resolves the outcome after all damage on an action tick. A finite respawn timer reserves a return. A player at `int.MaxValue` can return through a teammate’s gift or a wave clear. The snapshot appends phase, start and finish ticks followed by kills and deaths for each of the four slots. Remaining respawns derive from each slot’s deaths, gifts and initial allowance. The v54 and v55 profiles still spend a shared reserve.

v74 gives the Collector a fixed collection period and one warning at a time. The boss record stores the unwrapped launch vector, return style, volley size, party count at capture, opening hit cap and overload marker in existing words. The sockets keep wrapped target coordinates and the original projectile slots. The v73 replay profile preserves threshold ejection and the earlier recovery rules. Timing and authored orders belong to the level. The optional exchange section stays absent in older room encodings.

v73 changes bow deaths and revivals in PvE runs. A drawn arrow drops into a free projectile slot and starts moving on the next action tick. With no free slot it stays in the quiver. A resting arrow embedded in a returning bow player's body can share its slot after the body leaves the wall. An earlier pickup moves the body to the loose pool before freeing the arrow slot. All return paths collect an eligible embedded arrow before granting one arrow to an empty quiver. The existing corpse, arrow and actor records hold the full state.

v72 keeps the bow player's existing `Actor.Ammo` on timed returns, wave returns and teammate revives. Arena initialization still uses `StartingArrows`. Recordings through v71 restore the starting count on each return.

v71 checks downward foot movement against the Colossus head’s upper arc. Stomps and weapons share the eight armor sectors. Arrows and spears retain the head's bit in `HitMask` through separation, so a falling rebound cannot hit it again. Ricochet 6 carries the shot away with reduced drag. The snapshot layout stays the same. Earlier profiles retain the passable head and ordinary shield rebounds.

v70 uses the existing dash shot buffer for both Chakram buttons. A successful throw uses a held ring and preserves the player's momentum. Test launch separation after the thrower moves and before the ring advances. A bounce enables an immediate catch. Earlier profiles check separation during each projectile substep and ignore Chakram dash shots.

v69 uses the same arrow clearance word for players, Archers and Armor Archers. The tip starts inside the shooter (0). Once the tip exits (2), clashes and dash catches are possible. The shooter is protected until the shaft clears their body (1), checked with wrapped coordinates after movement. A pending hit pauses the arrow and keeps the same separation test. Ending the burst has no effect on clearance. A deflection after tip exit arms the shot immediately, even during shaft overlap. A contact inside the muzzle keeps its initial overlap protection until the tip exits. A drop ends the launch.

v64 keeps the 21,844-byte v63 layout up to the new part count. It appends that count, 32 [part records](Simulation/Bosses/Components/BossPart.cs) of 16 words each and 32 matching surfaces of seven words each. The 2,948 extra bytes include the motion endpoints, clock, target, generation, health and head armor. Historical profiles keep their byte lengths, crusher contact behavior and gameplay fingerprints.

v63 appends a [boss record](Simulation/Bosses/BossEncounter.cs) for each of the twelve enemy slots. Each record contains 45 words. The encounter owns the phase, targeting, attack channels and terrain references. Its slot and spawn generation identify the physical actor. Pending encounters hold the wave through transitions and active finales. After corpse movement the world resolves the encounters, revival holds and then the run outcome.

v62 keeps the v61 layout. Opposing bullets cancel in pairs using current ownership and arena mode. Moving arrows and spears at lethal speed, including ricochets, clear bullets without changing their own state. Both movement passes check the same eligibility rules. Older replays keep their previous bullet collisions.

v61 keeps the v60 layout. For moving or crouched players, arrow and spear clearance advances from 0 at launch to 2 when the tip leaves the shooter. Clashes and dash catches can then occur. Check shaft separation after both the shooter and projectile have moved for the tick. Separation, a deflection or the end of the launch burst sets clearance to 1 and restores normal self-damage. Older recordings use tip clearance alone.

v60 appends eight Chakrams, eight platform supports and eight thrower overrides to the v59 layout. Three rows of four slots reserve up to three rings per player. Slot `player + 4 * row` holds a single ring. A player can catch a foreign ring if they have a free inventory space. The first deployed ring in their slot order moves into the vacated recovery slot with its support and original thrower. Each ring steps once per tick. Spears use the actor’s ammo count. Both capacities enter the gameplay fingerprint.

v59 keeps the v58 layout. The active Chakram's controller receives hit credit and is safe from that ring. Perfect Block transfers both. The active ring and trail use the controller’s color. The original thrower determines launch clearance. After exhaustion, the ring slot determines the pickup color and who can recover it.

v58 appends [revival state](Simulation/CoopWorld.Revivals.cs) for each slot. Each record stores death tick, falling duration, one-based donor, hold progress, gifts spent, successful return tick and release latch. The actor’s protection timer handles immunity. The Flying Eye and Bell Eye debug bits together carry Give only in PvE runs. The world resolves holds after damage and body movement. Existing pairs take priority, then each donor claims the nearest available target in slot order. A gift only spends a reserve on successful placement, and clearing a wave cancels pending gifts before the free return.

The online world keeps advancing its absolute tick through the end animation and results. The session waits for confirmation before showing the result. Only slot zero can request a rematch by sending all three spawn flags together during results. The first such input starts the next run, preserving the frame clock and resetting the action clock. Active runs ignore spawn commands. Current co-op replays infer run mode from the arena and gameplay version. Practice snapshots carry their mode and v53 and earlier recordings retain unlimited respawns.

## PvP match lifecycle

[Crown Relay](Simulation/CoopWorld.Relay.cs) runs in scored PvP rooms with two to four players. Slot order comes from the committed party. All damage resolves before counting survivors. Death lasts until the next round, including across enemy waves. A sole survivor earns one point after 30 more ticks. Zero survivors means a draw. Only a confirmed result opens the online tally. A winning tally still offers a replay before advancing to victory.

The host includes the respawn allowance and round limit in the level proposal. These settings stay fixed in the world’s tuning through rollback. v57 keeps the v56 layout and excludes trailing players from overtime without reassigning slots. v56 keeps the v55 layout and writes the two settings after the gameplay fingerprint in co-op recordings. The new fingerprint separates old peers on both transports. A match ends on Continue when the round limit has been reached and a single player leads. The winner field then names the match winner, who may differ from the last round’s survivor. v55 recordings retain the original first-to-three rule.

The v55 snapshot appends eight words to v54. They store round, last-standing tick, one-based winner, replay start tick and four scores. The host sends replay, continue or rematch as distinct combinations of the existing spawn bits. During a replay the match clock advances and combat stays frozen. [RoundClip](Session/Playback/RoundClip.cs) caches up to 100 frames plus rollback slack. Each Gekko advance replaces the predicted snapshot at its tick. Playback loads a different world for rendering. The cache never drives simulation or the next round. Recordings from v54 retain unscored PvP.

## Investigating a mismatch

Find the first differing confirmed frame. Compare the input masks in slot order, shot assist, level and tuning fingerprints, then the saved bytes in codec order. If the bytes agree, check feedback capture and presentation separately. [SnapshotCompatibilityTests](Tests/Tower.Headless.Tests/SnapshotCompatibilityTests.cs) compares four-player traces with a known build across v42–v47. Keep the reference independent of the code under test.

## Boss ownership and compatibility

[BossCue](Simulation/Events/BossCue.cs) records observations on the world for one step. A defeat records each component's role and pose before retirement. Clearing feedback on step and load prevents stale effects after rollback. [CoopFeedback](Session/Netcode/CoopFeedback.cs) releases these observations on confirmed frames. The [presentation history](Session/Playback/BossPlayback.cs) holds 128 entries keyed by run, actor and generation. The initial incoming wave can already exist before the first recorded step. The view seeds that entrance from its initialized pose. Current colliders, attack lanes and vulnerability read the rendered world directly. Scroll, visual holds and impacts cannot delay simulation ticks.

[BossDirection](Session/Configuration/Bosses/BossDirection.cs) belongs to the level alongside lighting. The level editor includes it in revisions and validates it before saving. Gameplay fingerprints and replay arena encoding omit this optional data. The editor and replay scrubber rebuild recent events silently from inputs. [BossRehearsal](Simulation/Bosses/BossRehearsal.cs) is an editor fixture invoked only by the isolated practice driver. A full test always goes through the normal wave path.

The [boss renderer](Source/Presentation/Bosses/) adds phase lights after cached lighting, then draws parts, warnings and actors. The health display and entrance titles use a separate native pass. Music and sound voices belong to the host. The default build ships effects only. Optional music supports up to three synchronized loops under separate gain controls and follows pause, seeking and room changes.

See [Boss levels](BOSSES.md) for the editor preview, phase tuning and network tests. The three-phase Bell Eye uses the existing motion channel and phase clock. Its [pendulum and shockwave](Simulation/Bosses/BellEye/BellEyePendulum.cs) need no dynamic tiles. Trial and Hand stay available for historical levels and replays. An optional validated `boss` object belongs to the arena. Both replay formats and the level fingerprint include it. The world applies it over the global defaults on construction. Preview wave, pattern and safety overrides stay local to the editor.

[Boss behavior](Simulation/Bosses/BellEye/) runs in enemy slot order. The world owns actor position, health, slot generations and tick order. Boss logic requests targeting, projectiles and terrain changes through simulation operations. The movement and terrain systems resolve contacts and carry, including upcoming velocity queries during player movement. Combat owns weapon reactions. A boss owns its vulnerability and interruption decisions. Presentation consumes the resulting poses and confirmed impacts, never driving gameplay from an animation frame.

[Cathedral Colossus](Simulation/Bosses/CathedralColossus/) uses one enemy slot and three components. The head is a circular combat target. Its eight armor sectors share an eight-bit mask in v65 and newer. The v64 rules retain the ordered queue. Hands use tile indices starting after the arena's 16 slots. The world plans displacements in slot order before player movement, reserves the swept bounds and applies each actual stroke through the moving platform code in one-pixel substeps. The plans are scratch data. Projectiles, ledge hops and exhausted Chakrams use the same one-based support IDs as regular platforms. Retiring the owner releases all attachments before slot reuse. [Segment route tests](Tests/Tower.Headless.Tests/SegmentRouteTests.cs) exercise the same surfaces across horizontal and vertical seams.

Keep independent, integer-only motion primitives under `Simulation/Motion`. Add boss runtime records to the world in codec order. Append sequential 32-bit words, retain old lengths and rule selection in ReplayProfiles, clear new records on retry and slot reuse, and restore them before replaying predicted ticks. Check the level and tuning fingerprints, native byte count, Steam lobby protocol and ready checks together. Do not extend the [historical Bell Eye aliases](Simulation/Bosses/BellEye/BellEyeLegacyFields.cs).

### v62 reference

[BellEyeBaselineTests](Tests/Tower.Headless.Tests/BellEyeBaselineTests.cs) pins every snapshot in two 720-tick traces recorded before the extraction. A solo archer hits the opening from below and a four-player room tracks across the horizontal seam. [The solo recording](Tests/Baseline/solo-v62.replay) also checks assist decoding and backward seeks through checkpoints. The v62 snapshot is 19,684 bytes.

Run the observational benchmark separately from correctness tests.

```sh
dotnet test Tests/Tower.Headless.Tests -c Release --filter FullyQualifiedName=Tower.Headless.Tests.BellEyeBaselineTests.Measure --logger 'console;verbosity=detailed'
```

The pre-extraction Linux .NET 10 Release run measured median microseconds per operation over seven warmed batches of 4,000. Step took 6.330, save 3.364, load 3.257, and a restore plus 12 steps from tick 144 took 36.852. Continuous play and the fixed replay interval exercise different inputs. Compare each row with the same workload on the same machine. These numbers are informational and machine-dependent.

### Milestone A comparison

A separate pair of runs used the same four-player Classic scenario on Linux with `DOTNET_TieredCompilation=0` for both builds. Times are median microseconds per operation. The v63 snapshot adds 2,160 bytes per world. The largest relative cost in this sample was serializing and restoring that extra state.

| Build | Bytes | Step | Save | Load | Restore and advance 12 ticks |
| --- | ---: | ---: | ---: | ---: | ---: |
| v62 reference | 19,684 | 5.094 | 3.237 | 3.228 | 40.523 |
| v63 Classic | 21,844 | 5.196 | 3.698 | 3.662 | 40.988 |

### Milestone B comparison

The same Classic test ran on the pre-B workspace and the v64 build with tiered compilation off. Both rows use median microseconds. This measures the shared cost of the new state in an unchanged room. Actual Colossus strokes add collision work proportional to travel.

| Build | Bytes | Step | Save | Load | Restore and advance 12 ticks |
| --- | ---: | ---: | ---: | ---: | ---: |
| v63 reference | 21,844 | 5.334 | 3.744 | 3.733 | 44.169 |
| v64 Classic | 24,792 | 5.218 | 4.163 | 4.149 | 43.422 |

The [co-op fixture](Tests/Baseline/coop-v62.replay) preserves 1,200 confirmed frames from the v62 peer. [BossIntegrationTests](Tests/Tower.Headless.Tests/BossIntegrationTests.cs) checks every confirmed frame of the v62 and v63 co-op fixtures, restores the v63 solo crusher recording mid-slam and replays a full v64 Colossus victory.

### Combat baseline (v65)

The Colossus now shares an eight-sector armor mask. Its head uses Start and Duration for the shatter delay. Replays through v64 retain the plate queue and earlier movement. [CombatBaselineTests](Tests/Tower.Headless.Tests/CombatBaselineTests.cs) hashes every snapshot of six 480-tick four-player sessions, with bows, spears, Chakrams and mixed inventories at capacities one to three. The [v65 recording](Tests/Baseline/colossus-v65.replay) adds the new strokes and physical crushing.

An arrow or spear occupies one of 80 slots. OriginalOwner is independent of combat owner and generation. Any eligible user with space can recover it. A Chakram occupies one of 12 slots. Its slot modulo four gives the recovery player. Thrower overrides follow recovery swaps, while only Perfect Block transfers control. Corpse attachment and terrain support are separate from ownership. Bullets occupy 32 non-recoverable slots. Preserve slot order for simultaneous contacts and the late-catch window before declaring a hit.

### Weapon possession and hazards (v66–v67)

The 24,792-byte v65 layout is followed by 92 [weapon links](Simulation/Combat/CoopWorld.Possession.cs) of three words each, six sockets of ten words each and 16 [hazards](Simulation/Bosses/Components/Hazard.cs) of 14 words each. These add 2,240 bytes. References between weapons and sockets are one-based, with zero for empty. A captured arrow, spear or Chakram retains its actual slot. A recovery swap moves the Chakram and link together and updates the socket. The combat controller, original source, last launcher, recovery player and storage component have separate lifetimes.

The [Collector](Simulation/Bosses/Collector/) has a single 30×36 lantern. All occupied sockets reference the same part and launch from the center of the glass, 11 pixels above the foot anchor. The shared lock can eject them together. The v67 rules reuse the v66 snapshot layout. Legacy v66 replays use separate racks. Movement and target commitment run in enemy order. After terrain moves, attached hazards resolve against the corrected surfaces, then the recovery pass detaches stale storage and handles overdue pickups. A release clears its socket before ordinary projectile substeps. In v74, the final release opens the core before projectile substeps. Earlier profiles resolve charge after all projectile contacts. A destroyed component retires its hazards and attachments immediately. [Formation geometry](Simulation/Bosses/Components/ProjectileFormation.cs) uses fixed-point directions and origins for the emitter and warning preview. The Bell shockwave samples its original phase clock.

A local Release measurement with tiered compilation off used the World 1–6 room, four mixed players, four occupied sockets and 16 active hazards. The 12-tick sample crossed two weapon releases. Median times across seven batches of 4,000 calls after warmup were 4.626 µs to save, 4.608 µs to load, 9.419 µs to load and advance once and 121.400 µs to load and advance 12 ticks. The measured operations allocated zero managed bytes. These timings cover simulation and snapshot work only.

### Production encounters (v68)

The [Colossus](Simulation/Bosses/CathedralColossus/ColossusBehavior.cs) uses the existing attack counter and per-part clocks. A phase change resets the counter. A coordinated stroke schedules its follow-up from actual contact and recovery, so an early terrain stop also advances the second hand. Legacy recordings retain the original counter and stroke rules. The level stores phase one in its original fields. Absent phase two or three sequences inherit phase one. [Boss Practice](Session/Practice/BossPractice.cs) computes its timing tracks in a separate simulation. Local health, armor, swing and loadout controls stay out of the saved level.

The results screen derives the boss checkpoint from the reached wave and authored spawns. Slot zero can request a boss retry with the existing Archer and Bell Eye spawn bits while viewing PvE results. A retry rebuilds the run at that wave, retaining the absolute tick and loadout. Replay envelopes, input width and snapshot size stay unchanged. [Replay profiles](Session/Configuration/ReplayProfiles.cs) resolve v68 and earlier independently of current encounter defaults.
