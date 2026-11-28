# Tower

Tower is an online co-op archery prototype for two to four Steam players. The arena wraps on both axes. PvE rooms can spawn authored waves with any combination of Archers, Flyers, and BellEyes up to 12 active enemies. Each new wave starts after the previous one is defeated. Rooms without enemy markers start with just the player archers. The **s** button (or **F7**) can spawn an enemy in an open slot.

The current build includes Steam friends-only lobbies and invites, Direct UDP for local and LAN testing, a solo movement lab, and an in-game rollback diagnostics popup.

## Project structure

| Area | Entry points and responsibilities |
| --- | --- |
| [DesktopVK](Platforms/DesktopVK/) | The .NET 10 executable. [Game1](Source/Game1.cs) uses MonoGame’s native game loop, samples keyboard and controller input, and pumps Steam callbacks. [CoopLobby](Source/Coop/CoopLobby.cs) maps controls, routes screens, and handles presentation. |
| [Simulation](Simulation/) | The engine-independent .NET Standard 2.1 library. [CoopWorld](Simulation/CoopWorld.cs) runs both solo and co-op at 60 ticks per second. Its partial class files separate movement, combat, terrain, and snapshots. The host loads and validates the [Config](Config/) files, then passes typed tuning to the world. |
| [Session](Session/) | The engine-independent .NET 10 library. [SessionController](Session/SessionController.cs) owns practice, replay, and match advancement. [MatchSession](Session/MatchSession.cs) owns the ready check and online session. [GekkoSession](Session/GekkoSession.cs) connects the simulation to GekkoNet. Steam and Direct UDP provide packet transport. |
| [Presentation](Source/UI/) | [TowerUi](Source/UI/TowerUi.cs) builds the menus and HUD. [ArenaView](Source/UI/ArenaView.cs) draws the arena. [RemoteArcherView](Source/Coop/RemoteArcherView.cs) smooths remote position corrections for display. |
| [Native](Native/) and [Content](Content/) | The C++20 rollback bridge and the separate MonoGame asset build. |
| [Tests](Tests/) | Headless peer tests, simulated network impairments, and a pre-refactor replay with reference hashes. |

The main menu and both lobbies use [Kenney nine-slice textures and bitmap fonts](UIAssets/Pixel/). Silkscreen is used for titles and Pixelify Sans for controls and labels. The build ships the atlases with their license files, so players can run it without installing fonts.

## How a tick reaches the screen

```mermaid
flowchart LR
    Input["Keyboard or controller"] --> Scene["CoopLobby maps input to CoopInput"]
    Scene --> Session["SessionController"]
    Session -->|Solo or replay| World["CoopWorld advances a 60 Hz tick"]
    Session -->|Co-op| Rollback["GekkoSession and GekkoNet"]
    Peer["Remote peer"] <-->|Steam or Direct UDP| Rollback
    Rollback -->|Confirmed or predicted inputs| World
    World -->|Saved snapshots| Rollback
    Rollback -->|Load snapshot and replay on correction| World
    World --> View["ArenaView draws the current state"]
    Rollback -->|Remote position correction| Smooth["RemoteArcherView"]
    Smooth -->|Visual offset| View
```

Solo steps the world directly. In co-op, GekkoNet supplies each tick’s inputs and requests snapshot saves or restores. Rendering uses the latest simulated state. The correction offset affects only the displayed remote archer.

## Libraries and tools

| Library or tool | Role in Tower |
| --- | --- |
| **MonoGame 3.8.6.1 DesktopVK** | C# game host, input, graphics, and audio. The project references Vulkan runtime packages for Windows, Linux, and macOS. |
| **Gum.MonoGame 2026.11.2.1** | In-game menus, lobby controls, HUD, and diagnostics. |
| **GekkoNet** | Peer input prediction, rollback, confirmed frames, and replay. [CMake](Native/CMakeLists.txt) pins the native revision, and [the C++ bridge](Native/bridge.cpp) exposes it to C#. |
| **Steamworks.NET.AnyCPU 2026.164.3** | Managed access to Steam lobbies, invitations, user identity, and direct or relayed gameplay datagrams. |
| **MonoGame Content Pipeline** | Build-time asset processing. The [content project](Content/Content.csproj) references FreeType, MojoShader, BasisU, Crunch, DXC, FFmpeg, FFprobe, and Assimp through AssimpNetter and MonoGame packages. |
| **Python standard library** | Starts test peers, proxies packets, and compares confirmed replay snapshots. |

The [DesktopVK project file](Platforms/DesktopVK/Tower.DesktopVK.csproj) lists the direct runtime package references. FMOD, the earlier networking code, and the [old Monocle arena](Legacy/MonocleArena/) are references outside the active game build.

## Build and run

Install the .NET 10 SDK, CMake, Git, a C++20 compiler, and a Vulkan-capable graphics driver. From this directory:

```sh
cmake -S Native -B Native/build -DCMAKE_BUILD_TYPE=Release
cmake --build Native/build --config Release
cmake --install Native/build --config Release --prefix "$PWD/Native/artifacts"
dotnet run --project Platforms/DesktopVK
```

CMake fetches the exact GekkoNet commit pinned in [Native/CMakeLists.txt](Native/CMakeLists.txt). The managed project copies the native bridge and license into its output directory. The co-op path was exercised on Linux x64. On Linux, if the Vulkan window does not open on Wayland, try running with `SDL_VIDEODRIVER=x11`.

Rebuild the native bridge for this version before launching Steam co-op. Previous Windows archives contain an earlier bridge and protocol. Recordings made before the new snapshot format require their original build.

## Author enemy waves

The level picker reads the project’s `Levels/` folder when launched through `dotnet run`. A packaged build reads `Levels/` beside its executable. Editor saves go to the same folder the picker reads.

Levels use a 420×240 arena with a 10×10 editor grid. The menu and editor use an 864×480 UI canvas. Matches draw the arena at its own aspect ratio, and the editor, replay player, and Playground tools fit it between their side controls. Use **F5** or **Hide Tools** in the Playground to switch to the full arena view. Earlier 320×240 recordings require their original build.

In the level editor, open a room or use **New Level** or **New World** in the editor’s level picker. The right sidebar selects the current wave. New enemies, feathers, and jump pads go into that wave. Terrain and player spawn points are shared by all waves. To reassign a placed object, select it and use the arrows around **Move To**. Each wave can contain up to 12 enemies, and wave numbering must be consecutive. Use **Playtest** to try the draft and return to the same selection.

For PvP rooms, use **Waves On/Off** in the editor’s right sidebar. Each wave, including the first, starts with two seconds of half-speed play while its enemies fade in and remain intangible. In play, jump pads stay active from their assigned wave onward. A feather stays available until an actor collects it and returns on a level reset.

The **Tools** tab sits below **Terrain** and opens its controls in the right sidebar. **Clear** empties the draft across all waves. Select a moving platform and use **Flip** to start it at the opposite end of its path. Flip an enemy or player spawn to reverse its starting facing. The arrows beside **Mirror** copy terrain in the direction they point. Each tool supports undo and redo.

The **Terrain** tab includes **Moon Glass** and **Crusher**. Moon Glass blocks bodies and Flyer bullets while arrows pass through. A Crusher flashes and marks its lane before slamming down, then returns to its starting position. Select it to set the maximum drop distance or cycle its trigger between **Both**, **Bodies**, and **Arrows**. Solid terrain can stop the drop early.

For three- and four-player layouts, use **P3 Spawn** and **P4 Spawn** under **Spawns**. Older levels can use automatically chosen free starts. Share the same saved level with everyone before starting co-op.

## Networking

Each peer exchanges per-tick inputs and advances its own copy of the world. GekkoNet predicts missing inputs within the configured rollback window. If an input arrives and differs from the prediction, GekkoNet requests a prior snapshot and advances the world again with corrected inputs. If it reaches the prediction limit, simulation advancement can stall while it waits for inputs. The world snapshots include all active players, enemy slots and generations, wave progress, arrows, and terrain. Replay verification compares the serialized state of confirmed frames on both peers.

[ReadyCheck](Session/ReadyCheck.cs) uses the same datagram route as gameplay. It exchanges measurements and profile acknowledgments before starting GekkoNet. Steam uses the highest profile reported across the roster. Steam checks the build protocol and simulation tuning in the lobby. The UDP ready check verifies the simulation settings and profiles before starting.

[Smoothing](Source/Coop/RemoteArcherView.cs) only affects the displayed position of the remote player in two-player matches. Ordinary movement displays immediately. When rollback changes the position at the same tick, the renderer applies a correction offset along the shortest wrapped path. The offset is capped at 24 pixels and retains 70% of its value each tick. The simulation continues to use the exact actor position for collisions. The diagnostics show RTT, jitter, stalls, rollback depth, and the active profile settings.

## Play with Steam friends

Everyone needs to be signed into Steam and running the same Tower build under the same App ID. The DesktopVK build uses the pinned Steamworks.NET.AnyCPU package with its matching native Steam API. Build the GekkoNet bridge on the target OS.

1. Choose **Play on Steam** in the Gum main menu, then select **Create Lobby** to host a friends-only room.
2. Select **Steam Invite** to open the overlay, or select an online friend with the arrows and click **Invite Friend** to send the invite from Tower.
3. Guests accept the invite in Steam or enter the host’s lobby ID and select **Join Lobby**. The lobby loads the host’s selected mode and level from each guest’s own `Levels/` folder. If a file is missing or differs from the host’s, copy the host’s level file into the matching folder and use **Recheck Host Level**. Wait for the intended roster to join, then have everyone select **Ready**. The ready check measures each peer link and agrees on one profile for the whole group. The host is Archer 1. Click the **i** icon or press **F3** to open diagnostics from any screen. The pop-up does not pause the match.

Steam transports GekkoNet packets by Steam ID, using its direct or relayed route. This mode does not need an IP address, a manually opened port, or port forwarding. The lobby checks protocol compatibility before starting, and the match overlay reports the active Steam route when available. There is no public matchmaking, mid-game joining, or reconnection.

For a development launch outside the Steam library, create a local `steam_appid.txt` in the launch directory with the App ID your test accounts can access. Keep it out of the distributed Steam build. The workspace's sample file is App ID 480 (Spacewar). It can help with local integration experiments, but an invite accepted while Tower is closed must target a Steam Playtest or other App ID that actually launches Tower on the guest's machine.

To verify a real relay, run two Steam accounts on separate networks without port forwarding. Start each Tower executable with `--steam-relay-only --record-steam /path/to/unique.replay` for the in-game invite test. That mode disables ICE and lets you check for **STEAM RELAY** in the match overlay. Use a different, unused replay filename for each peer. Leave the match normally with F1 to write the replay. Run `dotnet Tower.dll --verify-replay input.replay output.frames` on each and compare the common frame lines. Test accepting another invite while Tower is closed using the configured Steam app launch options.

## Ready check profiles

Edit [Config/network.json](Config/network.json) and restart Tower to tune the automatic profiles. List profiles in ascending order of inclusive `MaxRttMs` with nondecreasing `MaxLossPercent`. The final profile uses `null` for RTT and is the fallback even when measured loss exceeds its budget. Input delay supports 0–6 ticks. Rollback windows support even values from 6–18 ticks. Direct UDP Manual mode offers the same values.

Use matching profile files on both peers. Steam checks the profile fingerprint when joining, and the automatic ready check also compares fingerprints before opening a match. Direct UDP Manual mode uses the settings chosen in the lobby.

Steam and Direct UDP Auto Profile mode probe over the same datagram route used for gameplay. Each peer sends 200 numbered probes. The profile uses the higher median RTT and higher directional loss rate reported by the two peers. If loss exceeds the RTT band’s budget, the ready check moves up to the first band whose budget covers it, capped at Over 300. The lobby shows the profile, input delay, rollback window, measured RTT, and loss before starting the arena.

| Measured RTT | Input delay | Rollback window | Loss budget per direction |
| --- | ---: | ---: | ---: |
| 60 ms or less | 0 ticks | 6 ticks | 0% |
| 61–120 ms | 1 ticks | 8 ticks | 0% |
| 121–149 ms | 2 ticks | 10 ticks | 0.5% |
| 150–199 ms | 3 ticks | 12 ticks | 1% |
| 200–249 ms | 4 ticks | 14 ticks | 1.5% |
| 250–300 ms | 5 ticks | 16 ticks | 2% |
| Over 300 ms | 6 ticks | 18 ticks | 3% |

## Direct UDP development mode

Press F4 to switch to Direct UDP. For two windows on one computer, leave the first as Archer 1 and press Right in the second to choose Archer 2. The defaults pair UDP ports 7000 and 7001 over loopback. Select **Ready** in each window to negotiate a profile. For manual comparison, set both windows to **Mode Manual** and select the same input delay and rollback window before connecting. The in-match diagnostics show the settings applied to that session.

Click **Simulated Latency** or press **L** before connecting two loopback peers. It cycles Off, 30, 60, 100, 150, and 200 ms per outgoing packet on that peer. Set 100 ms on each side for about 200 ms added round-trip latency. Set it on only one side for asymmetry. The diagnostics pop-up shows the configured delay separately from measured RTT; Steam and LAN play are unaffected. For packet loss and jitter, use the automated matrix below.

**Correction Smoothing** starts on in Direct UDP. Click its lobby button or press **F6** in the focused game window to toggle it during a match. The HUD and diagnostics show its current state. It affects only the remote archer on that window. For the comparison, set 150 ms outbound on both peers, use 4 ticks of input delay, and repeat with rollback windows of 14 and 18 ticks.

For LAN debugging, choose opposite slots and enter the other player's reachable IPv4 and UDP port. Up/Down selects a field, Left/Right switches archer slots, and Delete clears the selected field.

## Controls

| Action | Keyboard | Controller |
| --- | --- | --- |
| Move / aim | Arrow keys | D-pad or left stick |
| Jump | C | A |
| Draw and shoot | X and Z, separately | X and Y, separately |
| Dodge / catch | Tab and Shift, separately | Left and right shoulders or triggers, separately. B also uses the left channel. |

Allies can pass through each other and dodge-catch each other’s arrows. Set `TeammateDamage` in `Config/arrows.json` to control allied arrow damage. It defaults to on. Returning arrows can hit their shooter with either setting. Enemies can trigger and be hurt by falling platforms. In Solo Practice, **R** resets the arena, **H** toggles seeking, **F** toggles darkness, and **Enter** pauses.

## Verify the pre-refactor baseline

[Tests/Baseline](Tests/Baseline/) contains the original confirmed replay, its gameplay tuning, capture metadata, and per-frame SHA-256 hashes. After building the debug executable, run this from the project directory:

```sh
cd Tests/Baseline
dotnet ../../Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll \
  --verify-replay arena-v7.replay /tmp/tower-baseline.frames --require-coverage
cut -d ' ' -f1,2 /tmp/tower-baseline.frames | diff -u arena-v7.sha256 -
```

The archived baseline is for snapshot schema v7. Use a v7 build for the command above. The revised arrow rules and moving-platform attachments use a newer snapshot schema and require fresh recordings. An empty diff means the tested build reproduced every baseline snapshot. This checks for shared gameplay regressions that a comparison between two freshly built peers alone would miss.

## Reproduce the two-process tests

Build DesktopVK, then run the Direct UDP latency sweep from this directory:

```sh
python3 Tests/local_latency_matrix.py Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll /tmp/tower-local-latency.json
```

The sweep compares both peers' confirmed snapshots for all 18 combinations at 100 and 150 ms per direction with zero added packet loss.

To test the ready-check handshake, run the packet proxy with `--ready-check`:

```sh
python3 Tests/rollback_matrix.py --dll Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll \
  --out /tmp/tower-ready --ticks 600 --ready-check \
  --profiles ready-band-0 ready-band-1 ready-band-2 ready-band-3 ready-band-4 ready-band-5 ready-band-6 ready-loss
python3 Tests/rollback_matrix.py --dll Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll \
  --out /tmp/tower-ready-framed --ticks 600 --ready-check --managed-adapter --profiles ready-burst
```

For the seeded jitter and packet loss matrix, run:

```sh
python3 Tests/rollback_matrix.py \
  --dll Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll \
  --out /tmp/tower-rollback-results
```

Add `--managed-adapter` to exercise the same native adapter and match-token framing used by Steam over a local UDP test wire. This validates rollback across the adapter without requiring Steam accounts. It does not exercise Steam's invite backend or relay service.

The runner starts two headless instances of the same executable and routes their GekkoNet UDP packets through a seeded delay and drop proxy. It verifies each peer's recorded checksums through GekkoNet replay, then compares canonical state bytes for every common confirmed tick. It reports the first differing snapshot word if any tick diverges. Each output folder contains peer logs, replays, and per-frame hashes and snapshots. The summary includes packet drops, rollback counts and depths, stalls, and exercised game events.

Timing and which packets get dropped can vary with process scheduling, even with the same proxy seed. The expected invariant is zero mismatches over the common confirmed frames.

## Tune arrows

Edit `Config/arrows.json` and restart Tower. The default outlined arrow is 14 × 6 pixels. Arrow length and thickness scale the sprite and the pickup and dodge-catch shape. Damage still checks the tip against the smaller player damage box. Arrows moving slower than `ArrowLethalSpeed` (45 pixels per second by default) can be picked up in flight. A shield hit produces a weak, recoverable ricochet. After a lethal hit resolves, the arrow resumes flight with its existing velocity. Standing archers and ground enemies occupy 9 × 18 pixels, and terrain uses a 10 × 10 pixel grid. Arrow speeds are in pixels per second, gravity in pixels per second squared, and durations in 60 Hz ticks. The default straight burst is 15 ticks. A catch stops movement for 4 ticks, set in `Config/player.json`. Steam checks the tuning values before starting a match. For Direct UDP and replay verification, use the same tuning on both sides.

## Debug Playground

Open **Debug Playground** from the main menu. **F5** toggles the inspector, **B** cycles sprite and hitbox views, **Enter** pauses or resumes, and **period** advances one tick while paused. Pause and step shortcuts also work in Solo Practice. Cyan outlines show bodies, red shows the arrow damage zones and attack markers, green shows pickup geometry, pink marks the drawn pivot, and white marks the simulated position. The current placeholder art uses static frame 0. Start and end recording in the inspector. Replays get unique names under `Tower/Replays` in the user’s local application data directory and can be verified with `--verify-replay input.replay output.frames`. A reset or exit closes an active recording.

The movement readout shows input edges, velocity, dodge and cooldown, jump windows, catch stop, wings, and pad state. Velocity is shown in fixed-point units (256 units per pixel per tick). The green strip on the right is a jump pad. Touch the gold wings in the center shaft to gain a wing jump that refreshes when you land.

- **Tap cancel:** Start a dodge and press the other Dodge button on the next tick. Pressing both on the same tick starts one dodge. Hold a Dodge button through its normal duration to stall for up to five additional ticks.
- **Super and hyper jump:** Hold Down and a horizontal direction as you dodge on a floor. For a super jump, release Down and jump. For a hyper jump, tap cancel the slide and jump while the boost is active.
- **Vertical cancels:** Aim the dodge Up or Down before tap cancelling. Repeat upward cancels as cooldown ends to hover. For an elevator jump, start from a platform, cancel an upward dodge, use the delayed jump, then dodge upward again at the peak once cooldown clears.
- **Walls and wings:** Jump beside a wall during the dodge and then tap cancel to carry the wall boost. With wings, jump while airborne, then dodge up and tap cancel.
- **Twitch and miracle:** Dodge during the pending-hit window to catch a late arrow. An ordinary catch stops you. During the stop, deliberately tap Dodge again or jump from an eligible surface to cancel early.
- **Stagger shot:** Draw with X and Z (or the two controller Shoot buttons) and release them on successive ticks.

Movement timing and boost tuning are in `Config/player.json`. Projectile tuning is in `Config/arrows.json`. Restart after edits. Builds that change the input format or snapshot layout require matching peers and fresh recordings.

Body size and crouch height are in `Config/player.json`. Arrow pickup padding and damage inset are in `Config/arrows.json`. Default standing arrow zones are 13 × 22 for ground pickups and dodge catches, and 7 × 16 for damage.

### Configuration files

Edit the files in `Config/` and restart Tower. The build includes the same folder beside the executable. Tower reads each file from `Config/` under the current working directory when present, then falls back to the packaged file.

| File | Settings |
| --- | --- |
| [player.json](Config/player.json) | Movement, body dimensions, dodge, shield, and quiver |
| [arrows.json](Config/arrows.json) | Arrow physics, hit and pickup zones, aim assist, and friendly fire |
| [enemies.json](Config/enemies.json) | Enemy AI, movement, projectiles, health, and hit reactions |
| [tiles.json](Config/tiles.json) | Jump-pad strength and Crusher timing and speeds |
| [network.json](Config/network.json) | Latency and loss thresholds, input delay, and rollback windows |
| [gamefeel.json](Config/gamefeel.json) | Local effects and audio presentation |

Set `Crusher.WarningTicks` in `Config/tiles.json` to change the time between the trigger and the start of the drop. The default is 18 simulation ticks (0.30 seconds at normal speed). Set it to 0 for no warning. The impact time also depends on the drop distance and slam speed. Each Crusher’s maximum travel and trigger mode are saved in its level file.

Existing custom settings from `gameplay.json` and `rollback.json` can be moved to the corresponding new files. Co-op peers must use matching simulation and network settings. Older recordings use the original configuration fingerprint and should be opened with their original build.

### Enemy tuning

Edit [Config/enemies.json](Config/enemies.json) and restart Tower. Speeds are in pixels per second and times are in 60 Hz simulation ticks.

| Enemy | Settings |
| --- | --- |
| Archer | Run speed, how often it checks for a dodge, and arrow shot interval |
| Flyer | Flight speed, patrol periods, bullet speed, initial shot delay, retry interval when it has no target, shot interval, shooting frame duration, and range |
| BellEye | Flight speed, noise patrol periods, health, stagger, bullet speed, range, and cooldown |

By default the Flyer shoots at 145 pixels per second within 120 pixels. Its shot interval is 120 ticks with up to 12 ticks of variation in either direction. Set `ShotIntervalVariationTicks` to 0 for a fixed interval. The shortest interval must exceed the six-frame animation. The Flyer checks its target again on frame four before firing. Terrain blocks sight along the same wrapped path used by projectiles. Dashing into a bullet destroys it without dealing damage or adding ammo. Peers and replay verification use the same enemy settings.

BellEye deflects arrows off its shell. Shoot upward through the exposed eye in the center of its underside to deal damage. BellEye fires three five-shot pulses when it has a player in range and sight, with a 90-tick cooldown after the last scheduled pulse by default. It commits to the aim direction at the start of windup and keeps it for the full volley.

Edit [Config/gamefeel.json](Config/gamefeel.json) and restart Tower to tune hitstop, flashes, shake, squash and stretch, particles, and audio layers and pitch. It does not affect rollback checksums or replay compatibility. In **Debug Playground → Effects**, use **FX ON/OFF** to compare the presentation. With effects off, the base sound cues still play. The **Timing** tab contains the forecast and input delay controls.

The Steamworks.NET.AnyCPU package selects the native Steam API for the target platform. If the lobby reports a load error, extract the entire ZIP rather than copying only Tower.exe.


To exercise wave completion and slot reuse through the two-process proxy:

```sh
python3 Tests/rollback_matrix.py --dll Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll   --out /tmp/tower-waves --ticks 900 --profiles jitter --wave-fixture
```
