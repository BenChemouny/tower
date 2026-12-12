# Tower

Tower is a pixel-art archery game set in a 420×240 arena that wraps horizontally and vertically. Play solo, clear authored PvE waves with friends, or duel in a PvP room. The desktop game includes a movement training course, a level editor, and tools for inspecting and replaying a match.

## Build and run

Install the .NET 10 SDK, CMake 3.20 or newer, Git, a C++20 compiler, and a Vulkan-capable graphics driver. From the directory containing `Tower.sln`, run the following in Bash.

```sh
cmake -S Native -B Native/build -DCMAKE_BUILD_TYPE=Release
cmake --build Native/build --config Release
cmake --install Native/build --config Release --prefix "$PWD/Native/artifacts"
dotnet build Tower.sln
dotnet run --project Platforms/DesktopVK/Tower.DesktopVK.csproj --no-build
```

The first CMake configure fetches the pinned GekkoNet source. The desktop build copies the installed native bridge, game assets, levels, and configuration into its output. On Linux, set `SDL_VIDEODRIVER=x11` for the launch if you need X11. To produce a release build with its runtime files, run `dotnet publish Platforms/DesktopVK/Tower.DesktopVK.csproj -c Release`. [Native build definition](Native/CMakeLists.txt) · [Desktop packaging](Platforms/DesktopVK/Tower.DesktopVK.csproj)

## WebGL2 preview

The MonoGame 3.8.7-preview.1 web build opens the local title menu, with character selection, PvE and PvP levels, tools, and replays. Steam and Direct UDP are disabled. Touch or pen input enables the arena controls. Keyboard or mouse use and a browser-detected controller hide them. Editor saves and completed practice recordings are stored for the current browser origin.

```sh
dotnet workload install wasm-tools
dotnet publish Platforms/Web/Tower.Web.csproj -c Release -o /tmp/tower-web
python3 -m http.server 8080 --bind 127.0.0.1 --directory /tmp/tower-web/wwwroot
```

Open `http://localhost:8080/` on the build machine. To share a phone preview, run `cloudflared tunnel --url http://127.0.0.1:8080` and open its HTTPS link.

## Play

Open **Local Play** for solo practice or up to four archers on one PC. In Character Selection, the first controller or keyboard controls P1. Additional controllers press **A** to join. Each player chooses an archer, then chooses Bow, Peltast, or Chakram. **B / Backspace** backs up one step. When all joined players are ready, only the host can open the level picker. The selected room must have enough starts for the party. Oath Banners groups arenas by mode and world. Choose a pennant to browse its levels. Back returns to that world. In PvE, defeat a wave’s enemies to advance. PvP levels can also enable waves. Under **Settings**, choose **Integer** for whole-pixel scaling or **Aspect Fit** to fill more of the window.

| Action | Keyboard | Controller |
| --- | --- | --- |
| Move or aim | Arrow keys | D-pad or left stick |
| Jump | C | A |
| Hold to aim or guard, release to fire | X, Z | X, Y |
| Dodge or catch an arrow | Tab, left Shift, right Shift | LB, RB, LT, RT, B |

Chakram equips one reusable ring. Hold **X or Z** on keyboard or **X or Y** on controller to aim and release to throw. Touch the returning ring to catch it while you control it. The entire ring and its trail match the current controller’s color. A Perfect Block changes control and makes the flying ring dangerous to its original thrower. After the last ricochet the ring falls and its original owner can collect it. Edit [chakram.json](Config/chakram.json) and restart to tune speed in pixels per second (240), collision radius in pixels (4), ricochets before exhaustion (6), and clockwise spin in degrees (2.862405). Set the angle to zero for a straight reflection or use a negative value for counterclockwise spin. The ring and four throw animations live in `Art/Players/`. Re-export with `aseprite -b --script Art/Players/export-chakram.lua`.

Each Peltast starts with one recoverable spear. Respawning preserves whether you were carrying it when you died. Hold either aim button to guard in eight directions. As with bow aim, a running player brakes on the ground and carries momentum through a jump. Release to throw. Hold aim again to guard empty-handed, or hold both aim buttons and release one to throw while keeping the shield raised. Incoming arrows and spears rebound from the guarded side and bullets break against it. Only Peltasts can dash-catch a flying spear, and they need an empty hand to keep it. A dash offers bow users and enemies no protection from a spear hit. Peltasts can also walk over a resting spear to rearm.

A flying spear knocks arrows aside, breaks bullets and reflects a Chakram without slowing down. The ring spends one ricochet. Ordinary blocks and projectile clashes leave its color and combat ownership unchanged. Two spears still deflect each other. The Chakram trail stays visible through its last active bounce. Once exhausted, the ring pulses gently until the owner collects it. A resting ring rides moving platforms and falls again if its support disappears. A successful Peltast block flashes only the shield.

A flying Chakram clears eye bullets without changing direction or spending energy. An arrow clears one bullet and drops for pickup. Only a dangerous arrow in free flight can redirect a ring. Resting, held, deflected and body-carrying arrows leave it alone. A Peltast can guard only when the incoming projectile has a clear path to the defender.

**Perfect Block** works during the first six simulation ticks (100 ms at 60 Hz) of a fresh guard. The shield rim lights up during this window. Aim where you want incoming shots to go. A successful block flashes the shield and relaunches every intercepted projectile in your aim direction under your control. Arrows stay arrows, spears stay spears, and returned eye bullets can damage enemies. Bell Eye’s open underside takes at most one hit per returned volley. A reflected Chakram regains its spin. Returning a shot costs no ammunition.

After a miss, the window closes for another 20 ticks. A success clears the cooldown. Release guard and raise it again to start a new window. Turning, switching buttons while guarding and holding through the cooldown keep the normal guard active without restarting the window. Tune `PerfectBlock` in [peltast.json](Config/peltast.json) and restart. `WindowTicks` accepts 0–60 (0 disables Perfect Block), `FailedCooldownTicks` accepts 0–600, and `ReflectionSpeedPercent` accepts 25–200. The other switches control cooldown reset, multiple returns and Chakram energy restoration.

A spear passes through an exposed enemy archer or Flying Eye at full speed. A killing arrow, or a spear that kills a player, carries the body and can pin the body to terrain. Once the projectile is embedded, touch it or the body with room for the matching ammunition to recover it. The body drops when the projectile is collected. Bell Eye uses its boss defeat animation.

The shoot and dodge bindings track separate presses. For a tap cancel, start a dodge with one binding and tap a second. **Tools → Movement Lab** has a ghost demonstration and drills for chaining dodges, jumps, and catches. In solo practice, **R** resets the arena, **H** toggles seeking, **F** toggles darkness, **Enter** pauses, and **period** steps one paused tick. **F3** opens diagnostics. Where the spawn palette is available, **F7** opens it so you can add an enemy to a free slot. [Input mapping](Source/Input/ArcherInput.cs)

## Author a level

Open **Tools → Level Editor**. In Archive Rail, use Left/Right to change worlds and Up/Down to preview levels. Select **Studies** for visual studies. Open the focused room, or use **+ Level** or **+ World** to start an unsaved draft. Debug Playground shares this browser; its Open action starts a play session. When launched from the directory containing `Tower.sln`, the editor reads and saves repository levels. A packaged game uses the `Levels/` folder beside the executable. [PvE rooms](Levels/pve/) · [PvP rooms](Levels/pvp/) · [Training and visual studies](Levels/training/)

### Place and inspect objects

Choose a sprite from **Brushes** on the left. Hover a thumbnail to see its name. Drag on the 10-pixel grid to paint terrain or click to place an entity. Player starts appear as **P1–P4** labels. Place P1 and P2 in clear space. You can author P3 and P4 explicitly for larger groups or let the game choose free starts.

Use **Select** to move a piece and inspect it on the right. Canvas handles edit properties such as platform travel and terrain size. Drag a number field horizontally to scrub it, or hold **Shift** for finer adjustment. Right-click a placed object to delete it. **Map actions** contains terrain mirroring, clearing the draft, and the PvP wave toggle.

Glass blocks bodies, rings and bullets. Arrows and spears pass through it. Breakable blocks take three hits from arrows or flying Chakram bounces in any combination. The ring bounces even on the last hit. A direct spear throw shatters a block in one hit and continues at full speed.

Select a crusher to adjust its drop distance and trigger. **Arrows** accepts arrows, spears and flying Chakrams. **Bodies** accepts players and enemies. **Both** accepts either. Eye bullets and exhausted rings cannot trigger a crusher. Use **Start end** on a moving platform to switch between the near and far ends of its path.

### Place a delayed enemy in Wave 2

1. Select **Wave 2** in the bottom timeline.
2. Pick an enemy thumbnail, such as **Flying Eye**.
3. Press at its spawn point and drag right to set its delay before releasing. A click uses the current brush delay. The inspector displays the delay in seconds, measured from the end of the wave intro.

Use the selected enemy’s **Wave** and **Spawn delay** fields to revise it. A room supports up to 16 waves and up to 12 enemies per wave. Enemies, feathers, barriers, and jump pads have wave assignments. Place a **Barrier** from **Interactives** to grant one hit of protection. The Half Moon arcs use the player’s color. A protected player leaves additional barriers for teammates. **Reorder** swaps the active wave with its neighbor. Toggle **All waves / Solo wave** to isolate one wave. The lower-right **Layers** controls toggle Terrain, Entities, and Lighting independently. Shift-click a layer to solo it, then Shift-click again to restore the previous visibility.

### Set the scene or light a prop

Open **Environment** to choose **Cumulus Blue**, **Crescent Drift**, or **Lancet Chapel**, adjust ambient or directional lighting, or place a standalone point or area light. The arena toolbar cycles through the final scene, original art, and lighting map.

For a lantern, place **Brushes → Props → Gate Lantern**. It starts unlit. Select it, expand **Advanced**, and choose **+ Point light** for a local glow or **+ Area light** for a rectangular source. Adjust the light’s swatch, intensity, and geometry, then choose **Back to object**. Any placed piece can own multiple lights. Moving the piece carries its lights with it. A lantern also has a **Mount platform** setting for attaching it to moving terrain. Older rooms with lantern fixtures load with the original glow attached to the prop.

### Review and playtest

**Save** and **Playtest** validate the draft, including required player starts, enemy spawns intersecting terrain, and empty gaps between enemy waves. **Playtest** opens the current draft in the Debug Playground. Press **Esc** to return to editing. With panels visible, the arena uses a clean 3× scale at 1920×1080 and 4× at 2560×1440. Focus view hides the panels and recenters the arena at the same scale.

| Editor action | Shortcut |
| --- | --- |
| Select / brush / erase | V / B / E |
| Delete at pointer | Right-click |
| Undo / redo | Ctrl+Z / Ctrl+Shift+Z or Ctrl+Y |
| Save | Ctrl+S |
| Toggle grid / focus view / fullscreen | G / Tab / F11 |

## Train, inspect, and replay

| Tools menu | What to do there |
| --- | --- |
| **Movement Lab** | Press **1–7** to switch between Dash, Slide, Stored Jump, Wave Dash, Wall Jump, Air Hypers, and Catch. Hover or focus a row to preview its instructions. Confirm to start the drill. The paired input strips show the last 16 ticks, oldest first. Open **Trace** for timing and recent actions. Use **G** to change ghost speed, or press **T** in Catch to feed an arrow. |
| **Debug Playground** | Pick a room, then use **F5** to toggle the inspector. Switch weapons live or paused with **1** Bow, **2** Peltast or **3** Chakram, or use the buttons below the arena. Each weapon keeps its ammo and shots in flight. Switching cancels aim. **R** resets the room with the selected weapon. Switching is unavailable during recording and the Perfect Block drill. **B** cycles sprites, hitboxes, and both. **Timing** lets you try input delay and preview a simulation forecast. **Effects** lets you compare presentation and lighting. **Scenarios → Start drill** puts you on the left with an empty Peltast shield. Hold X or Z (controller X or Y) just before contact, then release between shots. A stationary archer shoots every 2.5 seconds. Adjust local delay from 0 to 12 frames. Changing delay or pressing R resets the scores. Return to level restores the room you left. Pause and step to inspect a particular tick. Back returns to the selected room in Archive Rail. In both tools, **F8** or controller **Start** switches between playing and navigating the inspector, and **F5** recenters the arena at the same scale. |
| **Play Replay** | Open a recording and scrub its timeline. Use **Enter** to pause, **comma** or **period** to step backward or forward while paused, and **R** to restart. |

Start and stop a practice recording in the Playground inspector. Recordings are saved under `Tower/Replays` in the user’s local application data directory. The same desktop executable can verify a replay headlessly.

## Play online

All peers need a compatible build, gameplay tuning, and the host’s level. Tower exchanges tick inputs and runs the same simulation on each machine. GekkoNet predicts missing inputs, restores a snapshot when a prediction differs, and replays the corrected ticks. Local Perfect Block cues play immediately on the predicted contact tick for each local controller. Remote block cues wait for confirmation. A prediction corrected by rollback can leave a brief flash or sound even if the block did not succeed. Diagnostics show RTT, stalls, rollback depth, and the active settings.

### Steam friends

1. Sign in to Steam, choose **Play on Steam** and select **Create Lobby** for a friends-only room.
2. Use **Steam Invite** for the overlay or **Invite Friend** in Tower. Guests can accept an invite or enter the lobby ID and select **Join Lobby**.
3. Once the intended PCs have joined, each selects **Ready** to enter Character Selection. Up to four archers can play, including two controllers on each of two PCs. After everyone chooses a weapon, the host chooses the level. Each peer checks its local copy against the host’s level fingerprint.

The ready check measures the gameplay route and agrees on one network profile for the roster. Steam handles direct and relayed connections. For development outside the Steam library, use a local `steam_appid.txt` for an App ID accessible to both accounts. Testing an invite that launches a closed copy of Tower requires an App ID configured to launch Tower.

To test a relay, launch each peer with `--steam-relay-only --record-steam /path/to/unique.replay` using a different unused filename on each machine. Check for **STEAM RELAY** in the match overlay. Leave with **F1** to finish the recording, then verify each replay and compare its common confirmed frames.

### Direct UDP and ready checks

For a loopback match, open two instances, choose **Direct UDP**, and set one instance to **Host** and the other to **Guest**. The defaults pair ports 7000 and 7001. Select **Ready** on both peers to negotiate a profile. For LAN play, enter the other peer’s reachable IPv4 address and UDP port. In **Manual** mode choose the same input delay and rollback window on both peers, then select **Connect**.

To try an asymmetric connection on loopback, use **Simulated Latency** on one peer. A setting of 100 ms on *both* adds about 200 ms of round-trip latency. Use **F6** to compare remote correction smoothing during a Direct UDP match. The automated peer harness can also introduce seeded loss and jitter.

The automatic profiles pair RTT and loss thresholds with input delay and rollback window sizes. Each peer sends 200 probes. The first band covering both measurements wins, and the final band handles higher values. Edit the shipped profile file and restart both peers to change the bands. [Network profiles and current defaults](Config/network.json)

## Configuration and assets

Tower reads each configuration file from `Config/` in the working directory when present, falling back to the packaged copy. Restart after edits. Gameplay tuning is part of match and replay compatibility. Game feel and level lighting affect presentation.

| File | What it controls |
| --- | --- |
| [player.json](Config/player.json) | Movement, body dimensions, dodge and jump timing, shields, and quivers |
| [peltast.json](Config/peltast.json) | Spear launch, flight and pickup settings under `Throw`. The shield uses `GuardRadiusPixels` and `GuardMinDotPercent`, the minimum cosine of the half-angle as a percentage. Lower values widen the guard. |
| [arrows.json](Config/arrows.json) | Launch and flight, ricochet, catch and damage zones, seeking, and teammate damage |
| [corpses.json](Config/corpses.json) | Enable physical corpses by entity type. At 60 ticks per second, `Fade.DelayTicks` sets the hold after defeat and `Fade.DurationTicks` sets the fade length, including while pinned |
| [enemies.json](Config/enemies.json) | Archer, Armor Archer, Flying Eye, and Bell Eye behavior, movement, and attacks |
| [tiles.json](Config/tiles.json) | Jump-pad strength and crusher warning, slam, and return |
| [network.json](Config/network.json) | Ready-check thresholds, input delay, and rollback windows |
| [gamefeel.json](Config/gamefeel.json) | Hitstop, shake, stretch, particles, audio, and contact-shadow reach and intensity |

Players and enemies cast contact shadows onto terrain beneath them. In `gamefeel.json`, `ContactShadowReachPixels` is the height at which a shadow disappears (default 24 native pixels, range 1–60). `ContactShadowIntensity` scales its opacity (default 0.75, range 0–1). Set intensity to 0 to turn contact shadows off. Arrows and bullets have no contact shadow.

The menus use the shipped [pixel UI art and fonts](UIAssets/Pixel/). The editor uses its own [workbench font assets](UIAssets/Workbench/).

## Edit art in Aseprite

Open the layered source to draw, animate, or recolor. Export at the original canvas size, then rebuild and relaunch Tower. DesktopVK copies the exported textures into the game when it builds. Aseprite is needed for authoring and export only.

| Art | Editable source | Files used by the game |
| --- | --- | --- |
| Smith, Diver, Herder, Claw | [Player sprites](Art/Players/) | [Player atlases](Content/Assets/Players/) such as `Smith.png`, `SmithBow.png`, and `SmithPeltast.png` |
| Archer and Armor Archer | [Enemy archers](Art/Enemies/) | [Arena atlases](Content/Assets/Arena/) such as `ArmorArcherBody.png` and `ArmorArcherBow.png` |
| Bell Eye | [BellEye.aseprite](Content/Assets/Arena/BellEye.aseprite) | [BellEye.png](Content/Assets/Arena/BellEye.png), 16 columns of 56×52 frames |
| Terrain and Gate Lantern | [Terrain sheets and export instructions](Art/Terrain/README.md) · [Lantern source](Art/Environment/GateLantern.aseprite) | [Arena textures](Content/Assets/Arena/) |
| Cumulus Blue, Crescent Drift, Lancet Chapel | [Layered backgrounds](Art/Backgrounds/) | One static [420×240 PNG per backdrop](Content/Assets/Arena/Backgrounds/) |
| Character Selection | [36×36 portraits](Art/Players/Selection/) · [Banner Hall stage](Art/UI/BannerHall.aseprite) | [Selection assets](UIAssets/Pixel/Selection/) including a PNG and frame-timing JSON per portrait |

From the repository root, run the exporter for the family you edited. Each script regenerates the body and bow sheets for every member of that family.

```sh
aseprite -b --script Art/Players/export-atlases.lua
aseprite -b --script Art/Enemies/export-archers.lua
```

Each playable character and enemy has a single `defeated` frame in its own Aseprite source and body atlas. The [anchor table](Art/Defeated/Defeated.tsv) uses zero-based atlas rows and columns. Pivot and floor-edge coordinates are measured within the native frame. The [pose reference](Art/Defeated/Anchor-reference.png) shows the pivot and resting edge.

For a selection portrait, export the full cells and their durations together. This example updates Smith. Use the matching character name for Diver, Herder, or Claw.

```sh
aseprite -b Art/Players/Selection/Smith.aseprite --sheet-type horizontal \
  --format json-array --sheet UIAssets/Pixel/Selection/Smith.png \
  --data UIAssets/Pixel/Selection/Smith.json
```

For a static backdrop, keep the editable layers in Aseprite and export their visible composite. For example, run `aseprite -b Art/Backgrounds/CrescentDrift.aseprite --save-as Content/Assets/Arena/Backgrounds/CrescentDrift.png`. The `Studies/` folders hold design alternatives.

To review a portrait, cycle the leftmost slot in **Solo Practice**, confirm the character, then select **Bow**. To review arena art, open **Debug Playground** and choose **visuals_1**. Compare **Original**, **Lighting Only**, and **Final**. Move from shadow into lantern light to check that the bow and hand stay lit with the body. [Moon Gate level](Levels/training/visuals_1/visuals_1.json)

## Verify a build

From the repository root, after building Debug, run the headless tests, simulation diagnostics, and the current reference replay.

```sh
dotnet test Tower.sln
tower_dll="$PWD/Platforms/DesktopVK/bin/Debug/net10.0/Tower.dll"
dotnet "$tower_dll" --check-simulation
dotnet "$tower_dll" --verify-replay Tests/Baseline/solo-v42.replay /tmp/tower-solo.frames
```

The v42 fixture verifies 660 ticks. The archived `arena-v7.replay` needs its original build and tuning. For rollback work, run the two-process matrices as well. They replay both recordings and compare canonical state bytes for common confirmed ticks. The contributor guide lists commands for jitter, ready checks, loopback latency, and comparing against a reference executable. [Contributor guide](AGENTS.md) · [Replay fixtures](Tests/Baseline/)

## Code map

[Architecture](ARCHITECTURE.md) traces a tick from input through rollback and presentation.

| Area | Responsibility |
| --- | --- |
| [Simulation](Simulation/) | Engine-independent, fixed-point 60 Hz movement, combat, enemies, terrain, waves, and rollback snapshots |
| [Session](Session/) | Level files and editing model, tuning, network sessions, Steam, local playback, and training |
| [Desktop host](Source/App/) and [DesktopVK project](Platforms/DesktopVK/) | MonoGame loop and input routing, executable and diagnostic entry points, asset packaging |
| [Presentation](Source/Presentation/), [UI](Source/UI/), and [Tools](Source/Tools/) | Arena rendering and lighting, Gum menus and HUD, workbench, lab, Playground, and replay UI |
| [Native](Native/) and [Tests](Tests/) | C++20 GekkoNet bridge, NUnit headless suite, peer harnesses, and replay fixtures |

The [visual theme guide](theme.md) covers menu colors, focus, picker transitions, art handoff and screen review.
