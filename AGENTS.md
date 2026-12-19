# Contributing to Tower

Tower is a pixel-art archery arena game with Solo Practice, PvE waves, PvP arenas, and online co-op. The .NET 10 desktop app uses MonoGame DesktopVK, Gum menus, and a SpriteBatch level editor. An engine-independent, fixed-point simulation steps at 60 Hz. A C++20 GekkoNet bridge provides rollback for Direct UDP and Steam lobbies. See [Architecture](ARCHITECTURE.md) for the path from input to confirmed feedback and the [README](README.md) for player controls and level authoring.

## Repository map

| Path | Ownership |
| --- | --- |
| `Tower.sln`, `Tower.slnLaunch`, `.vscode/`, `.editorconfig` | Solution, desktop launch targets, and formatting conventions. |
| `Simulation/Tower.Simulation.csproj` | Dependency-free gameplay assembly. `CoopWorld.cs` owns the tick and `CoopInput.cs` defines the 16-bit input mask. |
| `Simulation/Arena/`, `Simulation/Movement/`, `Simulation/Terrain/` | Validated arena definitions, fixed-point geometry and wrap, actor movement and collision, ledges, platforms, and crushers. |
| `Simulation/Combat/`, `Simulation/Enemies/` | Arrow launch, flight, seeking, contacts, damage, and bullets. Enemy AI, spawning and waves. Bell Eye behavior lives in `Simulation/Bosses/BellEye/`. |
| `Simulation/Rollback/`, `Simulation/Tuning/`, `Simulation/Events/` | Simulation state and its binary codec, typed tuning, and deterministic per-tick feedback events. |
| `Session/Tower.Session.csproj` | `SessionController.cs` routes sampled inputs. Its practice and replay partials manage the two local modes. `Configuration/` owns JSON, tuning validation, fingerprints and legacy profiles. |
| `Session/Netcode/`, `Session/Steam/` | Ready checks, transports, match lifecycle, native rollback events, Steamworks lobbies and datagrams. |
| `Session/Practice/`, `Session/Playback/`, `Session/Tools/` | Local drills and forecasts, solo and co-op replay formats, and the level editor model and selection geometry. |
| `Platforms/DesktopVK/Tower.DesktopVK.csproj` | Runnable desktop project and asset packaging. `Program.cs` dispatches game and diagnostic commands. |
| `Platforms/Web/Tower.Web.csproj` | Separate WebGL2 preview. Shares the app, input, presentation, UI and tools sources. Browser-specific input and save storage live here. |
| `Source/App/`, `Source/Input/`, `Source/Presentation/` | MonoGame loop and screen flow, keyboard and controller mapping, arena drawing, animation, audio, and rollback correction smoothing. |
| `Source/UI/`, `Source/Tools/` | Gum menus, HUD, character and weapon selection, lobbies, and level picker. The tools folder contains the Brush Library Workbench, Movement Lab, Debug Playground, and replay browser and timeline. |
| `Source/Diagnostics/`, `Tests/` | Desktop diagnostic commands, NUnit headless tests, Python peer harnesses, and saved replay fixtures. |
| `Native/` | Pinned GekkoNet source revision and C ABI bridge. CMake writes local output to `Native/build/` and installs the shared library to `Native/artifacts/`. |
| `Config/`, `Levels/` | Startup tuning, network profiles, and game feel. PvE and PvP worlds live under their mode folders. Training contains the Movement Lab arena and visual studies. |
| `Art/` | Aseprite sources for players, portraits, enemy archers, terrain, props, backdrops, and selection UI. Player and enemy atlas exporters live alongside their sources. Bell Eye’s source lives beside its runtime PNG in `Content/Assets/Arena/`. |
| `Content/Assets/`, `AudioAssets/`, `UIAssets/`, `Resources/` | Arena, backdrop and player art, audio, pixel UI assets, workbench fonts, app icons, and packaging resources. The DesktopVK project selects the runtime files to ship. |
| `Legacy/MonocleArena/`, `Builds/` | Historical prototype source and local distribution archives. |

## Architecture and invariants

- Dependencies flow from each host to Session to Simulation. Keep MonoGame, Gum, Steamworks, sockets, filesystem access, wall-clock time, and threading outside simulation. The host schedules ticks. Each call to `CoopWorld.Step` advances one tick using explicit inputs.
- Use integers in gameplay. Position uses 256 units per pixel and velocity uses fixed-point units per tick. The 420×240 arena wraps on both axes. Preserve wrap tie-breaking, rounding and truncation, traversal order, substep counts, and early exits. Use deterministic, tick-keyed `IntegerValueNoise` for patrols and enemy timing.
- Keep the tick order in `CoopWorld.cs`. Process waves, spawns, players in slot order, enemies, terrain, arrows, Chakrams, bullets, then corpses. An odd remaining wave-intro tick buffers inputs and returns early. Movement contains deliberate ordering between jump and dodge windows, shooting, collision, and landing.
- Keep all mutable gameplay state on the world instance. Public readers get read-only spans and counter values. The internal `Fixture*` accessors are for deterministic diagnostic setup. Keep mutable statics, floating-point state, `System.Random`, unordered gameplay iteration, and presentation timers out of gameplay.
- `Simulation/Rollback/CoopWorld.State.cs` lists the buffers in codec order. Snapshot v62 is 19,684 bytes. It starts with the version followed by counters, actors, arrows, bullets, tiles, previous spawn inputs, wave-intro inputs, collected pickup bits (feathers first, then barriers), the corpse pool, four Chakram slots, four guard timers, four Chakram support records (one-based dynamic tile slot and fixed-point X/Y offsets), four original thrower overrides (one-based, zero uses the recovery slot), PvE run phase, start and end ticks, four pairs of elimination and death counts, then the Crown Relay round number, last-standing tick, one-based winner (zero for a draw), replay start tick and four point totals. v58 appends four seven-word revival records in player order. v59 keeps that layout and changes active Chakram returns. v60 appends eight more Chakrams, eight supports and eight thrower overrides. v61 keeps the v60 layout and uses arrow clearance value 2 for a departing shot whose tip has cleared a moving shooter. v62 keeps the v61 layout and changes bullet collisions with other projectiles. Older recordings use the v42–v61 layouts and rules. Versions 47–51 retain the v46 layout. v47 changed projectile contacts, v48 changed pickup after a body fades, v49 uses speed for damage, and v50 makes Chakram damage depend on exhaustion. v51 changes dash contacts and uses the Chakram’s former single-actor word as a mask of ongoing contacts. v53 retains the v52 layout and changes shot assist. v54 uses the three spawn bits together on slot zero during results to retry a run. v55 uses two distinct pairs of those bits to replay or continue a PvP round. v56 retains the v55 byte layout and derives individual reserves from deaths. MatchRules are immutable world inputs. The host sends them in MatchLoadout and the v56 co-op replay header stores both bytes after the gameplay fingerprint. v57 keeps the v56 layout and limits overtime to the players tied for first. During PvE play v58 uses the Flying Eye and Bell Eye spawn bits together for Give. Resolve holds after corpses move and before the wave outcome. Preserve the absolute tick across retries, rounds and rematches. The bullet contact mask reserves bit 16 for launch overlap and retains the Bell Eye volley bits. The codec writes sequential 32-bit words in little-endian order through caller-provided spans. Preserve field order, widths, capacity, and enum ordinals. Every field that can change a later step must be restored or supplied explicitly. The arena, tuning, and player count come from world construction. Launch and flight assist come from the practice input timeline. Its one-byte mode preserves 0 for off and 1 for both, adding 2 for launch only and 3 for flight only.
- A successful load clears per-tick sounds, impacts and solo movement feedback. Capture outputs before the next step or restore. Resimulation regenerates them. The session presents confirmed match feedback through `CoopFeedback` and deduplicates predicted local actions, including Perfect Blocks per defender and tick. Remote smoothing, camera shake, sprite animation, audio, and visual hitstop stay in presentation.
- The menus, HUD, and docked Gum tools use an 864×480 canvas. The workbench scales its own chrome from 1280×720. Keep arena rendering, overlays, and pointer hit testing aligned with the device-pixel rectangle from `ArenaLayout.FitEditorArena`. At 1920×1080 the 420×240 arena renders at 3× and at 2560×1440 it renders at 4×. Focus view recenters it at the same scale.

## Changing core systems

| System | Where to work |
| --- | --- |
| Movement | Start in `Simulation/Movement/CoopWorld.Movement.cs`. Contacts, jumps, dodges, running, ledges and body collision have dedicated partials. Run the movement diagnostics after touching buffers, coyote time, wall slides, corner correction, supers, or hypers. |
| Platforms and crushers | `Simulation/Terrain/` owns moving and falling platforms, carry and push resolution, Crusher triggers, warning, slam, and return. Preserve attachment slots and the ordering of platform carry, crush, and landing. |
| Arrows and combat | `Simulation/Combat/` separates launch, seeking, projectile stepping, contacts, and damage. Keep the shared projectile step order and the pending-hit window used by late catches. Check ricochet, pickup, and player-versus-enemy targeting together. Use the projectile kind for tuning, rendering and ammo compatibility. Perfect Block changes combat ownership while preserving the source. InventoryCapacity sets starting stock and capacity independently for spears and Chakrams (1–3 each). Chakram slot modulo PlayerCapacity identifies who can recover a spent ring. Use ChakramThrower for launch clearance. Tint the active ring and trail with the controller’s color and the exhausted ring with its recovery owner’s color. The controller is immune to the active ring and catches it automatically with a free Chakram slot after launch clearance or a bounce. Perfect Block transfers control, immunity and hit credit. Ordinary redirects preserve them. A Chakram user with a free slot can dash or slide to catch any active ring. Transfer their first outstanding ring in slot order and its support to the vacated slot, preserving original thrower and step order. Other dashes deflect once per continuous contact and cost one bounce. Exhausted rings are immediately safe. |
| Enemies and waves | `Simulation/Enemies/` contains slot reuse, spawn generations, wave intros, and enemy decisions. The `Simulation/Bosses/BellEye/` shell and weak-spot rules use deterministic geometry and timers. `Source/Presentation/EnemyAnimation.cs` maps simulation timing to atlas frames. |
| Wraparound | `Simulation/Arena/FixedMath.cs` owns fixed-point wrapping and shortest displacement. Collision, sight, and projectiles use these helpers. `RemoteArcherView` and arena drawing handle visual wrapping in their own coordinate space. |
| Menus | `Source/UI/TowerUi.Rail.cs` lays out the title rail and local pages. The Navigation, Controls and Hud partials own page registration, shared Gum widgets and the overlay. `MenuNavigator.cs` shares focus, navigation, Back, and page entrances. `MenuArcher.cs` animates the rail from the runtime player and bow atlases on a silent presentation clock. |
| Loadouts and input | `Source/UI/TowerUi.Loadout.cs` handles selection and `TowerUi.LoadoutView.cs` owns its visuals. `Session/Netcode/MatchLoadout.cs` tracks each peer’s controller slots, the host’s level choice, and entrance readiness. Map occupied slots to actors in peer order, then controller order. `Source/Input/ArcherInput.cs` maps independent shoot and dodge presses into `CoopInput`. Preserve those edges through replays and rollback. |
| Rollback and networking | `Session/Netcode/GekkoSession.cs` exchanges packets and `GekkoSession.Events.cs` handles advance, save, and load events. `GekkoNative.cs` mirrors the native bridge ABI. `ReadyCheck.cs` negotiates level, tuning, and profiles before a match. Steam roster and lobby protocol checks live in `Session/Steam/`. Compare confirmed frames with the peer harness after changing any of them. |
| JSON and tuning | `Session/Configuration/` reads `Config/` on startup. Each file in the working directory’s `Config/` takes precedence over its packaged counterpart. `GameplayFingerprint.cs` defines the canonical bytes. `ReplayProfiles.cs` resolves historical rules. Keep the legacy level array and object layouts, the `Flying5` alias, tuning defaults, and canonical fingerprints compatible. Network profiles use generated JSON metadata. Gameplay tuning uses property initializer defaults when older files omit fields. |
| Level Editor | `Session/Tools/LevelEditor.cs` edits and validates drafts. `Source/Tools/TowerUi.LevelEditor.cs` owns the picker and playtest flow. `BrushWorkbench*.cs` owns layout, input, gizmos, and inspectors. `WorkbenchCanvas.cs` draws the chrome. `TowerUi.LevelPreview.cs` and `Source/Presentation/ArenaView.LevelPreview.cs` draw the draft with the game’s art. |
| Lighting and art | `Session/Configuration/LightingScene.cs` models presentation lights. `Source/Presentation/ArenaLightingRenderer.cs` renders them. Contact shadows use local game-feel tuning. Keep appearance, lighting, and shadow state outside gameplay snapshots. |
| Movement Lab | `Session/Practice/MovementLab.cs` owns the drills and `MovementLabDemo.cs` drives the demonstration ghost. The arena is `Levels/training/movement-lab.json`. The controls and drill readouts live in `Source/Tools/TowerUi.MovementLab.cs`. |
| Debug Playground | `Session/Practice/PlaygroundTools.cs` applies local input delay and forecasts by stepping a separate world restored from the live snapshot. `Source/Tools/TowerUi.Playground.cs` binds the inspector, timing, effects and Scenarios controls. `PerfectBlockDrill` and `ReviveDrill` implement `IPlaygroundDrill` in separate rooms using that delay queue. Share scripted steps with forecasts and keep readouts on the live drill. Reloading player.json in Revive only changes that drill’s respawn tuning. |
| Replays | `PracticeReplay` records and checks solo input and shot assist mode, including seeks through checkpoints. `GekkoReplay` owns the co-op recording envelope. `Source/Tools/TowerUi.Replay.cs` handles browsing, playback controls, and timeline scrubbing. Preserve the `TOWERSOLO2` and `TOWERCOOP2` envelopes during behavior-preserving work. |

An intentional compatibility break requires coordinated changes to snapshot or input versions, replay handling, and Steam and UDP checks. Level fingerprints serialize with canonical CRLF line endings. Gameplay fingerprints include the state version, arena dimensions, and the validated tuning. Game-feel settings are presentation-only.

## Art and animation

Edit the layered Aseprite source and include its matching runtime exports when integrating art. Use the production files directly under each art category. Keep exploratory variants in `Studies/`. The [Aseprite workflow](README.md#edit-art-in-aseprite) lists the source and destination paths, export commands, and in-game review steps.

- **Players.** Each frame is 32×26 with its feet anchored at (16, 23). Body and weapon share the same canvas, frame and flip. Keep `Bow`, `Bow hand`, and `Arrow` as separately named layers. The exporter routes those visible layers to the bow atlas and other visible layers to the body. Keep the sheets untrimmed. The atlas has six columns, 26 movement and aim rows, and a final single-frame `defeated` body row. If a clip layout changes, update the exporter and pose lookup together. [Player exporter](Art/Players/export-atlases.lua) · [Pose and drawing code](Source/Presentation/PlayerAppearance.cs)
- **Movement.** Aim and dash use eight numpad directions, with `aim_7` and `dash_7` pointing up-left. Five is neutral and has no row. The crouched dash uses `dash_crouch`. For wall slides and ledge hangs, author contact against the right wall and check the mirrored pose on the left. Keep the braced hand or boot planted as the body moves.
- **Enemies.** Use **Armor Archer** in display text and `ArmorArcher` in filenames. Enemy archers use 24-frame horizontal strips ending in a single `defeated` body frame with `Bow and hand` and `Arrow` equipment layers. The exporter omits the nocked arrow after the aim tag so the projectile owns it on release. Bell Eye has its own frame layout and timed shell closing, armored hold, and opening phases. Preserve their order when editing its sheet. [Archer exporter](Art/Enemies/export-archers.lua) · [Archer drawing code](Source/Presentation/ArenaView.EnemyArchers.cs) · [Bell Eye animation](Source/Presentation/EnemyAnimation.cs)
- **Selection portraits.** Preserve the 36×36 canvas, transparent margins, and a stable palette across idle frames. Export a horizontal PNG and JSON array together. The loadout screen reads each frame rectangle and duration from that JSON. Check the loop at its displayed size. [Loadout screen](Source/UI/TowerUi.Loadout.cs)
- **Terrain and backgrounds.** Preserve the tile frame order and the Glass perimeter color in the top-left pixel of its second frame. Keep backdrop layers editable and export one native 420×240 composite per scene. Check silhouettes against the lit arena and inspect terrain at both wrap seams. [Terrain export details](Art/Terrain/README.md)
- **Lighting and recolors.** Players, enemies, and projectiles sample the scene light map for a tint. The body and weapon share it. Bell Eye’s iris and glint use exact palette colors, and the bullet core uses a red-channel threshold. If those colors change, check their extraction in the texture loader and test readability in Moon Gate. Actor contact shadows are drawn against terrain in presentation. Tune their height and opacity in `Config/gamefeel.json`. [Texture loader](Source/Presentation/ArenaView.Art.cs) · [Contact shadows](Source/Presentation/ArenaView.ContactShadows.cs)

## Level authoring and compatibility

- `LevelFiles` owns level discovery, JSON conversion, and fingerprints. A working directory containing `Tower.sln` uses repository levels. Packaged desktop builds use the executable’s `Levels/` directory. The web preview uses `/Content/Levels/` and `BrowserSaves` persists edits for the current origin. Preserve legacy piece arrays, object-form levels, and historical kind names when changing the serializer.
- Save and Playtest both use the validated draft. Keep model edits in `LevelEditor` so history restores the whole change. Commit a drag or scrub as one undo step. The editor numbers waves from 1 on screen and stores them from 0. Enemy spawn delays are simulation ticks.
- A Gate Lantern is an arena piece in the Props shelf. A placed piece can own several point or area lights. Level JSON stores them in the piece’s `lights` array with offsets from its starting bounds’ center. The loader resolves those offsets and assigns the in-memory `OwnerPiece` index. Scene lights live under the level’s lighting settings. Old Gate Lantern fixtures load as props with their light attached.
- Preserve light ownership when pieces move, are deleted, or change index. Keep platform mounts aligned with dynamic terrain slots. Level fingerprints exclude backdrops, lights, and decorative lanterns and retain gameplay fields such as nonzero spawn delay. Exercise old-file loading and save/reload alongside scene edits.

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

The WebGL2 preview builds separately from `Tower.sln`. With `wasm-tools` installed, use the [Release publish workflow](README.md#webgl2-preview). A standalone untrimmed Web build on SDK 10.0.115 fails when the WebAssembly generator scans the unused Steamworks `InternalOnServerResponded` callback.

## Verify changes

```sh
out="$(mktemp -d)"
dotnet test Tower.sln
tower_dll="$PWD/Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll"
dotnet "$tower_dll" --check-simulation
dotnet "$tower_dll" --verify-replay Tests/Baseline/solo-v42.replay "$out/solo.frames"
python3 Tests/rollback_matrix.py --dll "$tower_dll" --out "$out/direct"
python3 Tests/rollback_matrix.py --dll "$tower_dll" --out "$out/waves" \
  --managed-adapter --wave-fixture --profiles jitter --ticks 1200
python3 Tests/rollback_matrix.py --dll "$tower_dll" --out "$out/ready" \
  --managed-adapter --ready-check --profiles ready-burst
python3 Tests/local_latency_matrix.py "$tower_dll" "$out/latency.json"
```

- Use a fresh output directory for each matrix run. The rollback harness can pair the build under test with a reference executable via `--peer-dll /absolute/path/to/reference/Tower.dll`. The wave fixture exercises wave completion and slot reuse. At 1,200 ticks or more it also requires a confirmed clear after a host retry.
- `SnapshotCompatibilityTests` checks four-player traces for v42–v47. Compare canonical bytes for every common confirmed frame. Paired peers alone can share a regression, so replay a recording produced by the reference build as well. The v42 solo fixture covers 660 ticks with seeking changes in a PvE level. The archived v7 capture in `Tests/Baseline/` uses its original build and settings.
- For workbench changes, run the headless `WorkbenchTests`, `LevelEditorTests`, and `PropAttachmentTests`. In the desktop app check thumbnail picking, P1–P4 labels, wave assignment and delay, layer isolation, gizmo or light edits, undo/redo, save/reload, and returning from an unsaved playtest. Verify pointer alignment at 1080p and 1440p.
- For other desktop UI changes, exercise the affected menu, loadout, Movement Lab drill, Playground panel, or replay timeline.
- The managed-adapter test uses Steam's packet framing and the native transport adapter over local UDP. Live Steam lobbies, invites, and relay need two signed-in clients. Use `dotnet "$tower_dll" --check-steam` to check the local Steam API.

## C# conventions

Use file-scoped namespaces, four-space indentation, and the repository `.editorconfig`. Prefer immutable records or readonly record structs for value data that benefits from equality, and use spans for snapshot buffers and read-only views. Leave serialized gameplay structs sequential and explicit. Keep rendering and input utilities in the host and preserve the contracts in the pinned MonoGame, Gum, Steamworks, and GekkoNet packages. DesktopVK copies the runtime PNG, WAV, font, level, and configuration files directly into the build and publish outputs.
