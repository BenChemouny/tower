# Contributing to Tower

Tower is a pixel-art archery arena game with Solo Practice, PvE waves, PvP arenas, and online co-op. The .NET 10 desktop app uses MonoGame DesktopVK and Gum. An engine-independent, fixed-point simulation steps at 60 Hz. A C++20 GekkoNet bridge provides rollback for Direct UDP and Steam lobbies.

## Repository map

| Path | Ownership |
| --- | --- |
| `Tower.sln`, `Tower.slnLaunch`, `.vscode/`, `.editorconfig` | Solution, desktop launch targets, and formatting conventions. |
| `Simulation/Tower.Simulation.csproj` | Dependency-free gameplay assembly. `CoopWorld.cs` owns the tick and `CoopInput.cs` defines the 16-bit input mask. |
| `Simulation/Arena/`, `Simulation/Movement/`, `Simulation/Terrain/` | Validated arena definitions, fixed-point geometry and wrap, actor movement and collision, ledges, platforms, and crushers. |
| `Simulation/Combat/`, `Simulation/Enemies/` | Arrow launch, flight, seeking, contacts, damage, and bullets. Enemy AI, BellEye, spawning, and waves. |
| `Simulation/Rollback/`, `Simulation/Tuning/`, `Simulation/Events/` | Simulation state and its binary codec, typed tuning, and deterministic per-tick feedback events. |
| `Session/Tower.Session.csproj` | Session assembly. `Configuration/` owns JSON and fingerprints. `Netcode/` owns ready checks, transports, match lifecycle, and native event handling. `Steam/` owns Steamworks lobbies and datagrams. `Playback/` owns practice, forecasts, recording, and playback. `Tools/` contains the level editor model. |
| `Platforms/DesktopVK/Tower.DesktopVK.csproj` | Runnable desktop project and asset packaging. `Program.cs` dispatches game and diagnostic commands. |
| `Source/App/`, `Source/Input/`, `Source/Presentation/` | MonoGame loop and screen flow, keyboard and controller mapping, arena drawing, animation, audio, and rollback correction smoothing. |
| `Source/UI/`, `Source/Tools/` | Gum menus, HUD, lobby binding, and level picker. The tools folder contains the editor, Playground, Replay Browser, and timeline UI. |
| `Source/Diagnostics/`, `Tests/` | Desktop diagnostic commands, NUnit headless tests, Python peer harnesses, and saved replay fixtures. |
| `Native/` | Pinned GekkoNet source revision and C ABI bridge. CMake writes local output to `Native/build/` and installs the shared library to `Native/artifacts/`. |
| `Config/`, `Levels/pve/`, `Levels/pvp/` | Restart-loaded tuning, network and game-feel settings, and authored arenas. |
| `Content/Assets/Arena/`, `AudioAssets/`, `UIAssets/Pixel/`, `Resources/` | Sprites and their source art, audio, bitmap fonts and UI textures, app icons, and macOS packaging resources. |
| `Legacy/MonocleArena/`, `Builds/` | Historical prototype source and local distribution archives. |

## Architecture and invariants

- Dependencies flow from DesktopVK to Session to Simulation. Keep MonoGame, Gum, Steamworks, sockets, filesystem access, wall-clock time, and threading outside simulation. The host schedules ticks. Each call to `CoopWorld.Step` advances one tick using explicit inputs.
- Use integers in gameplay. Position uses 256 units per pixel and velocity uses fixed-point units per tick. The 420×240 arena wraps on both axes. Preserve wrap tie-breaking, rounding and truncation, traversal order, substep counts, and early exits. Use deterministic, tick-keyed `IntegerValueNoise` for patrols and enemy timing.
- Keep the tick order in `CoopWorld.cs`. Wave and spawn handling comes before player and enemy updates, followed by terrain, arrows, and bullets. A wave-intro tick can buffer inputs and return early. Movement contains deliberate ordering between jump and dodge windows, shooting, collision, and landing.
- Keep all mutable gameplay state on the world instance. Public readers get read-only spans and counter values. The internal `Fixture*` accessors are for deterministic diagnostic setup. Keep mutable statics, floating-point state, `System.Random`, unordered gameplay iteration, and presentation timers out of gameplay.
- Snapshot v42 is 12,520 bytes. It starts with the version followed by counters, actors, arrows, bullets, tiles, previous spawn inputs, wave-intro inputs, and collected feather bits. The codec writes sequential 32-bit words in little-endian order through caller-provided spans. Preserve field order, widths, capacity, and enum ordinals. Every field that can change a later step must be restored or supplied explicitly. The arena, tuning, and player count come from world construction. The seeking toggle comes from the practice input timeline.
- `WorldSound` and `WorldImpact` are per-tick outputs generated again during resimulation. The session presents confirmed match feedback through `CoopFeedback`. Remote smoothing, camera shake, sprite animation, audio, and visual hitstop stay in presentation.
- Keep the fixed 864×480 Gum canvas and its side panels aligned with the scaled 420×240 arena. Put tool controls and HUD readouts in the side panels where they fit. `ArenaLayout` owns integer and aspect-fit scaling and the docked tool rectangle.

## Changing core systems

| System | Where to work |
| --- | --- |
| Movement | Start in `Simulation/Movement/CoopWorld.Movement.cs`. Dodge activation, ledge attachment and hopping, and body collision have dedicated partials. Run the movement diagnostics after touching buffers, coyote time, wall slides, corner correction, supers, or hypers. |
| Platforms and crushers | `Simulation/Terrain/` owns moving and falling platforms, carry and push resolution, Crusher triggers, warning, slam, and return. Preserve attachment slots and the ordering of platform carry, crush, and landing. |
| Arrows and combat | `Simulation/Combat/` separates launch, seeking, projectile stepping, contacts, and damage. Keep the shared projectile step order and the pending-hit window used by late catches. Check ricochet, pickup, and player-versus-enemy targeting together. |
| Enemies and waves | `Simulation/Enemies/` contains slot reuse, spawn generations, wave intros, and enemy decisions. BellEye shell and weak-spot rules use deterministic geometry and timers. `Source/Presentation/EnemyAnimation.cs` maps simulation timing to atlas frames. |
| Wraparound | `Simulation/Arena/FixedMath.cs` owns fixed-point wrapping and shortest displacement. Collision, sight, and projectiles use these helpers. `RemoteArcherView` and arena drawing handle visual wrapping in their own coordinate space. |
| Rollback and networking | `Session/Netcode/GekkoSession.cs` handles advance, save, and load events. `GekkoNative.cs` mirrors the native bridge ABI. `ReadyCheck.cs` negotiates level, tuning, and profiles before a match. Steam roster and lobby protocol checks live in `Session/Steam/`. Compare confirmed frames with the peer harness after changing any of them. |
| JSON and tuning | `Session/Configuration/` reads `Config/` on startup. A local `Config/` takes precedence over the packaged copy. `LevelFiles` reads the repository levels when launched from the source root, and the packaged levels otherwise. Keep the legacy level array and object layouts, the `Flying5` alias, tuning defaults, and canonical fingerprints compatible. Network profiles use generated JSON metadata. Gameplay tuning uses property initializer defaults when older files omit fields. |
| Level Editor | `Session/Tools/LevelEditor.cs` edits and validates drafts. The Gum bindings and preview live in `Source/Tools/TowerUi.LevelEditor.cs` and `TowerUi.LevelPreview.cs`. Exercise selection, undo/redo, wave assignment, saving, and playtest return for changes. |
| Debug Playground | `Session/Playback/PlaygroundTools.cs` applies local input delay and forecasts by stepping a separate world restored from the live snapshot. `Source/Tools/TowerUi.Playground.cs` binds the inspector, timing, and effects controls. |
| Replays | `PracticeReplay` records and checks solo input and seeking state, including seeks through checkpoints. `GekkoReplay` owns the co-op recording envelope. `Source/Tools/TowerUi.Replay.cs` handles browsing, playback controls, and timeline scrubbing. Preserve the `TOWERSOLO2` and `TOWERCOOP2` envelopes during behavior-preserving work. |

An intentional compatibility break requires coordinated changes to snapshot or input versions, replay handling, and Steam and UDP checks. Level fingerprints serialize with canonical CRLF line endings. Gameplay fingerprints include the state version, arena dimensions, and the validated tuning. Game-feel settings are presentation-only.

## Build, run, and debug

Install the .NET 10 SDK, CMake 3.20 or newer, Git, a C++20 compiler, and a Vulkan-capable graphics driver. Run these commands from the repository root in a shell such as Bash.

```sh
cmake -S Native -B Native/build -DCMAKE_BUILD_TYPE=Release
cmake --build Native/build --config Release
cmake --install Native/build --config Release --prefix "$PWD/Native/artifacts"
dotnet build Tower.sln
dotnet run --project Platforms/DesktopVK/Tower.DesktopVK.csproj --no-build
```

Use the DesktopVK launch profile in the IDE for breakpoints. On Linux, run `SDL_VIDEODRIVER=x11 dotnet run --project Platforms/DesktopVK/Tower.DesktopVK.csproj` to select X11 explicitly. A packaged build can be produced with `dotnet publish Platforms/DesktopVK/Tower.DesktopVK.csproj -c Release`.

## Verify changes

```sh
dotnet test Tower.sln
tower_dll="$PWD/Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll"
dotnet "$tower_dll" --check-simulation
dotnet "$tower_dll" --verify-replay Tests/Baseline/solo-v42.replay /tmp/tower-solo.frames
python3 Tests/rollback_matrix.py --dll "$tower_dll" --out /tmp/tower-rollback
python3 Tests/rollback_matrix.py --dll "$tower_dll" --out /tmp/tower-ready \
  --managed-adapter --ready-check --profiles ready-burst
python3 Tests/local_latency_matrix.py "$tower_dll" /tmp/tower-latency.json
```

- Use a fresh output directory for each matrix run. The rollback harness can pair the build under test with a reference executable via `--peer-dll /absolute/path/to/reference/Tower.dll`. Add `--wave-fixture` to a managed-adapter jitter run to exercise wave completion and slot reuse.
- Compare canonical bytes for every common confirmed frame. Paired peers alone can share a regression, so replay a recording produced by the reference build as well. The v42 solo fixture was captured from the pre-refactor build for 660 ticks with seeking changes and a PvE level. The archived v7 capture in `Tests/Baseline/` uses its original build and settings.
- Check the effect timeline, menus, level picker, editor, and replay scrubbing in the desktop app for UI changes. The managed-adapter test uses Steam's packet framing and the native transport adapter over local UDP. Live Steam lobbies, invites, and relay need two signed-in clients. Use `dotnet "$tower_dll" --check-steam` to check the local Steam API.

## C# conventions

Use file-scoped namespaces, four-space indentation, and the repository `.editorconfig`. Prefer immutable records or readonly record structs for value data that benefits from equality, and use spans for snapshot buffers and read-only views. Leave serialized gameplay structs sequential and explicit. Keep rendering and input utilities in the host and preserve the contracts in the pinned MonoGame, Gum, Steamworks, and GekkoNet packages. DesktopVK copies the runtime PNG, WAV, font, level, and configuration files directly into the build and publish outputs.
