# Tower architecture

Start with the [build commands](AGENTS.md#build-run-and-debug) and [verification commands](AGENTS.md#verify-changes). For a change that crosses layers, follow one input through the files below.

## One input, one tick

| Layer | Entry point | Responsibility |
| --- | --- | --- |
| Host | [Game1](Source/App/Game1.cs) and [ArcherInput](Source/Input/ArcherInput.cs) | Sample devices, map independent button presses to a 16-bit [CoopInput](Simulation/CoopInput.cs) per slot, schedule updates and draw. Frame pacing changes when the host runs an update. |
| Session | [SessionController](Session/SessionController.cs) | Route inputs to [practice](Session/SessionController.Practice.cs), [playback](Session/SessionController.Replay.cs) or a [match](Session/Netcode/MatchSession.cs). A match can execute several ticks in one update after a rewind. |
| Simulation | [CoopWorld.Step](Simulation/CoopWorld.cs) | Consume one input per active player and the seeking flag. Advance exactly one 60 Hz tick. Keep device state, wall time, files, networking and drawing outside this assembly. |
| Feedback | [CoopFeedback](Session/Netcode/CoopFeedback.cs) and [CoopLobby](Source/App/CoopLobby.Presentation.cs) | Copy transient events before the next step or load. Replace predicted events during resimulation and deduplicate local effects when a frame is confirmed. |
| Presentation | [Game1.Rendering](Source/App/Game1.Rendering.cs) and [Presentation](Source/Presentation/) | Read the world and apply animation, audio, camera shake and remote smoothing. Keep visual corrections out of the next tick. |

Both [DesktopVK](Platforms/DesktopVK/Tower.DesktopVK.csproj) and [WebGL2](Platforms/Web/Tower.Web.csproj) compile shared host files from `Source/`. Desktop includes that tree recursively. Web lists individual directories and omits desktop diagnostics. Check both project files before moving shared code into a new directory.

## Gameplay changes

- Read [Step](Simulation/CoopWorld.cs) for system order and [MoveActor](Simulation/Movement/CoopWorld.Movement.cs) for movement order. The partial files beside them share one world. Preserve slot iteration, collision substeps, tie-breaking and early returns.
- A wave intro buffers inputs on alternate ticks. `Tick` counts every step. `ActionTick` excludes those buffered ticks. Choose the same clock as the surrounding rules when adding a timer.
- Use integer units of 1/256 pixel and [FixedMath](Simulation/Arena/FixedMath.cs) for wrapping. Spin tuning is converted to integers at world construction. Enemy timing uses deterministic integer noise. Keep mutable state on the world.
- Put local drills and delay queues in [Session/Practice](Session/Practice/). Forecasts step a separate restored world. Explicit [practice setup](Simulation/CoopWorld.Practice.cs) is separate from online input. Reserve `Fixture*` access for tests and diagnostics.

## Restore and replay

1. Construct the world with the same arena, player count and validated tuning. [ReplayProfiles](Session/Configuration/ReplayProfiles.cs) selects historical rules by [gameplay fingerprint](Session/Configuration/GameplayFingerprint.cs). The practice timeline supplies seeking.
2. [GekkoSession.Events](Session/Netcode/GekkoSession.Events.cs) processes events in native order. Frame N advances world tick N to N + 1. Its save and load refer to tick N + 1. Frame −1 can restore the captured starting world before the first native save.
3. Keep [world buffers](Simulation/Rollback/CoopWorld.State.cs), [actor fields](Simulation/Rollback/CoopWorld.Actor.cs), [other records](Simulation/Rollback/CoopWorld.SnapshotRecords.cs) and [the codec](Simulation/Rollback/CoopWorld.Snapshots.cs) aligned. The v47 snapshot contains 18,904 bytes of little-endian 32-bit words. Use the instance's `SnapshotSize` for historical worlds.
4. A successful load clears abandoned feedback. [Solo playback](Session/Playback/PracticeReplay.cs) also synchronizes position, seeking, bytes and hash when restoring a checkpoint. Preserve both replay envelopes and coordinate any protocol change with UDP and Steam.

## Investigating a mismatch

Find the first differing confirmed frame. Compare the input masks in slot order, seeking, level and tuning fingerprints, then the saved bytes in codec order. If the bytes agree, check feedback capture and presentation separately. [SnapshotCompatibilityTests](Tests/Tower.Headless.Tests/SnapshotCompatibilityTests.cs) compares four-player traces with a known build across v42–v47. Keep the reference independent of the code under test.
