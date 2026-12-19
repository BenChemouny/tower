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
3. Keep [world buffers](Simulation/Rollback/CoopWorld.State.cs), [actor fields](Simulation/Rollback/CoopWorld.Actor.cs), [other records](Simulation/Rollback/CoopWorld.SnapshotRecords.cs) and [the codec](Simulation/Rollback/CoopWorld.Snapshots.cs) aligned. The v62 snapshot contains 19,684 bytes of little-endian 32-bit words. Use the instance's `SnapshotSize` for historical worlds.
4. A successful load clears abandoned feedback. [Solo playback](Session/Playback/PracticeReplay.cs) also synchronizes position, shot assist, bytes and hash when restoring a checkpoint. Preserve both replay envelopes and coordinate any protocol change with UDP and Steam.

## PvE match lifecycle

[CoopWorld.Run](Simulation/CoopWorld.Run.cs) resolves the outcome after all damage on an action tick. A finite respawn timer reserves a return. A player at `int.MaxValue` can return through a teammate’s gift or a wave clear. The snapshot appends phase, start and finish ticks followed by kills and deaths for each of the four slots. Remaining respawns derive from each slot’s deaths, gifts and initial allowance. The v54 and v55 profiles still spend a shared reserve.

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

[Boss behavior](Simulation/Bosses/BellEye/) runs in enemy slot order. The world owns actor position, health, slot generations and tick order. Boss logic requests targeting, projectiles and terrain changes through simulation operations. The movement and terrain systems resolve contacts and carry, including upcoming velocity queries during player movement. Combat owns weapon reactions. A boss owns its vulnerability and interruption decisions. Presentation consumes the resulting poses and confirmed impacts, never driving gameplay from an animation frame.

Keep independent, integer-only motion primitives under `Simulation/Motion`. Add boss runtime records to the world in codec order. Append sequential 32-bit words, retain old lengths and rule selection in ReplayProfiles, clear new records on retry and slot reuse, and restore them before replaying predicted ticks. Check the level and tuning fingerprints, native byte count, Steam lobby protocol and ready checks together. Do not extend the [historical Bell Eye aliases](Simulation/Bosses/BellEye/BellEyeLegacyFields.cs).

### v62 reference

[BellEyeBaselineTests](Tests/Tower.Headless.Tests/BellEyeBaselineTests.cs) pins every snapshot in two 720-tick traces recorded before the extraction. A solo archer hits the opening from below and a four-player room tracks across the horizontal seam. [The solo recording](Tests/Baseline/solo-v62.replay) also checks assist decoding and backward seeks through checkpoints. The v62 snapshot is 19,684 bytes.

Run the observational benchmark separately from correctness tests.

```sh
dotnet test Tests/Tower.Headless.Tests -c Release --filter FullyQualifiedName=Tower.Headless.Tests.BellEyeBaselineTests.Measure --logger 'console;verbosity=detailed'
```

The pre-extraction Linux .NET 10 Release run measured median microseconds per operation over seven warmed batches of 4,000. Step took 6.330, save 3.364, load 3.257, and a restore plus 12 steps from tick 144 took 36.852. Continuous play and the fixed replay interval exercise different inputs. Compare each row with the same workload on the same machine. These numbers are informational and machine-dependent.
