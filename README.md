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

Open **Local Play** for a solo run or up to four archers on one PC. The device that opens Local Play controls P1. In Character Selection, press **Enter** on an unused keyboard or **A** on another controller to join. One keyboard and one pad can play together in either order. Each arch shows its device and current action. Each player chooses an archer, then chooses Bow, Peltast, or Chakram. **B / Backspace** backs up one step. When all joined players are ready, only the host can open the level picker. The selected room must have enough starts for the party. Oath Banners groups arenas by mode and world. Switch modes with **Q / E** or **LB / RB**. Choose a pennant to browse its levels. Back returns to that world. In PvE, defeat a wave’s enemies to advance. PvP levels can also enable waves. Under **Settings**, choose **Integer** for whole-pixel scaling or **Aspect Fit** to fill more of the window.

### Tutorials

Open **Tools → Debug Playground → Studies → Tutorials**. From the initial PvE tab, **Q** or **LB** goes directly to Studies. Select any room and press **Enter / A**. These single-player lessons use the active device and saved gameplay bindings. Only the actions for the current exercise are enabled.

| Lesson | What to practice |
| --- | --- |
| First steps | Move to the gold marker, jump, dodge, aim and release, recover an arrow and spend a spare to revive P2. The partner is simulated. |
| Bow | Break the marked block with three hits, collect ammunition and dash into an incoming arrow to catch it. |
| Peltast | Block a shot, hold both aim buttons, release one to throw through a block while guarding, then recover the spear. |
| Chakram | Bank a ring back into your hand, throw diagonally and pick up the ring when it runs out of energy. |

Use **Esc / Start** to remap controls, restart or leave a lesson. On completion, press **Enter / A** to continue. Finishing the last lesson returns to the list.

The [tutorial rooms](Levels/studies/tutorials) also open in **Level Editor → Studies**. Playtest runs the current draft. First steps uses the Revive drill's dormant Flying Eye to keep the rescue wave open. The Bow and Peltast rooms use breakable blocks as targets.

### World 1 • Vesper Keep

In [PvE](Levels/pve/world1/), climb from **Lantern Gate** through **Rose Nave** and **Bellworks** to face Bell Eye in **High Belfry**. **Cathedral Colossus** in World 1–5 starts with a standalone boss fight. Dodge the Hammer, jump onto its recovering fist and ride it up to find another angle. Stomp the top or either upper diagonal to bounce off the Sun Seal. It grows armor wherever you hit it. Cover all eight sectors to break the armor. In **World 1–6**, [The Collector](BOSSES.md#the-collector) catches weapons in a red lantern and fires them back one at a time. Dodge, catch or block the return. Hit the cyan core once after the last shot. A full gold meter grants a longer opening with multiple hits. Paired amber lanterns mark passages that connect across the left and right edges. In Bellworks, take the passage to avoid the crushers or shoot a crusher to trigger it.

In [Crown Court](Levels/pvp/world1/world1-1.json), two to four players compete for a single feather beneath the rose window. The upper and lower starting ledges have cover. Move toward the center for a clear shot or flank through the lantern passage.

The editor and Debug Playground use the numbered filenames. PvE rooms are `world1-1` through `world1-6` in play order. Crown Court is `world1-1` under PvP.

### PvE runs

Choose a PvE level with waves to start a **Run**. Each player has **three respawns** by default. The host can set 0–9 per player below the level grid. A death spends one immediately. After 90 action ticks you return near your resting body if there is room, or at your start when it is clear. You flash for 60 action ticks of protection. When you die with no respawns left, a teammate can give you a respawn or clear the wave. The next wave brings them back without refilling the reserve. If everyone is out and nobody has a return pending, the run ends in defeat. Clearing the final wave wins, including on a simultaneous wipe.

**Give a respawn** by standing within 16 pixels of a downed teammate’s hollow diamond and holding the displayed button (default **V** or **right stick click / R3**) for 30 action ticks (half a second at normal speed). You can keep moving, aiming and fighting within 24 pixels. Releasing, leaving range, dying or clearing the wave cancels without spending anything. When the diamond fills and there is room, you spend one spare and your teammate returns with zero spares. They get 90 ticks of protection and you get 30. Release before giving again. A gem on the results screen counts completed revives.

Edit the `Respawn` section in [player.json](Config/player.json) and restart the game to tune these rules. Times use action ticks (60 per second at normal speed). All peers need matching settings.

| Setting | Default | Effect |
| --- | ---: | --- |
| `DelayTicks` | 90 | Wait before an automatic return, including unlimited practice |
| `ProtectionTicks` | 60 | Protection after a regular PvE return or a wave clear |
| `ReviveStartDistancePixels` | 16 | Maximum distance to begin a rescue |
| `ReviveHoldDistancePixels` | 24 | Maximum distance to keep holding, at least the start distance |
| `ReviveHoldTicks` | 30 | Time to fill the diamond |
| `RevivedProtectionTicks` | 90 | Protection for the teammate who returns |
| `ReviverProtectionTicks` | 30 | Protection for the teammate who gave the respawn |

Set any protection time to zero to disable it. Delay and hold times must be at least one tick.

Crown Glass marks waves with numbered diamonds. A star marks a cleared wave. Each portrait shows a weapon badge and the player’s remaining respawns. During wave introductions the portraits brighten and enemy icons show counts by type. During combat the portraits dim and wave information disappears. The final wave has a distinct chime.

Results show elapsed time, kills and deaths per archer. Move between actions with the arrow keys or D-pad and confirm with **Enter** or **A**. Choose **Retry** or press **R** to play again with the same party and equipment. After reaching a later boss wave such as High Belfry’s third wave, the host can choose **Retry boss** or press **B** to restart that wave with fresh supplies. **Restart** or **R** still starts at wave one. Local players can also **Choose Level** or advance to the **Next Level** after winning when another compatible PvE run is available in the same world. Online, the host retries for everyone. **Back** leaves the match. **Esc** or **Start** opens the match menu during play.

Move down from the level grid to adjust respawns with Left and Right, then press Up to return to the grid. For local practice, cycle past zero to **Unlimited**. PvE rooms without active waves and the Debug Playground keep unlimited respawns. Debug enemy spawning is disabled during runs.

### PvP • Crown Relay

Choose **PvP** in the host’s level picker with two to four players. Each archer has one life per round. When one archer remains, combat continues for another 30 ticks (half a second). If nobody survives, the round is a draw and nobody scores. Otherwise the survivor earns one point. The host sets 1–99 rounds under the arena grid, with three by default. Draws count as played rounds. The highest score wins. Only players tied for first enter overtime. They play until one wins a round. Spectators return on rematch. Starts, equipment, pickups and terrain reset each round.

On the tally screen, **X** plays the end of the round at half speed. The replay returns to the same tally and can be watched again. **Enter / A** confirms the highlighted action. **Continue** opens the next round or the final victory screen. **Rematch** resets scores on the same level with the same loadouts. Local players can also return to **Arena** or **Characters**. Online, the host controls replay, continuation and rematch for the whole party. A guest can leave independently.

### Controls

Open **Settings → Controls**, press **F8 / Y** in Character Selection, or choose **Controls** in the match menu. Each of the four local player slots has a keyboard layout and a controller layout. Any pad assigned to that slot uses its controller layout.

- Select the player at the top. Press **Tab / Y** to switch to the device selector, then use Left and Right. Editing a layout leaves the current device assignment alone.
- Pick an action with **Enter / A**, release the button and press the new input. If it is in use, confirm the swap or cancel. **Esc / controller Back** cancels capture. **Delete / X** clears an extra dodge. Both aim buttons and the first two dodges stay available for guarding and tap cancels.
- Adjust the left stick dead zone and trigger threshold on the pad layout. **Test** opens a separate practice room with the draft bindings. Return with **Esc / Start**. **Defaults** resets just the selected layout. **Apply** saves all edits in `Tower/controls-v1.json` under local application data. Invalid layouts fall back to defaults.
- **Assign** changes the current party immediately. Press **Enter** or **A** on the desired device. Choosing an occupied device offers a swap. Assignments last for this party. Remapped gameplay actions take priority over overlapping training shortcuts.

**Start / Esc** opens the match menu. Local play pauses and lets you resume, restart, change level or leave. Online play continues. If a pad disconnects, use **Reconnect** locally or press **Enter / A** on a free device online. The archer keeps their place. If you were aiming, press the displayed aim button again before releasing to fire.

**F3** toggles diagnostics. **Quit** exits immediately. Selecting a character or weapon also works by clicking its portrait or plaque. Only the host can press **Continue** once everyone is ready.

#### Default gameplay bindings

| Action | Keyboard | Controller |
| --- | --- | --- |
| Move or aim | Arrow keys | D-pad or left stick |
| Jump | C | A |
| Give a respawn in PvE | Hold V | Hold right stick click (R3) |
| Hold to aim or guard, release to fire | X, Z | X, Y |
| Dodge or catch an arrow | Tab, left Shift, right Shift | LB, RB, LT, RT, B |

Bow players start with three arrows by default. In a **PvE run**, dying while aiming drops one drawn arrow. You keep the others. On a timed return, teammate revive or wave clear, you recover one arrow still embedded in your body if you have room. If your quiver is still empty, you get one arrow. A new run or round uses `StartingArrows` from [player.json](Config/player.json).

Set `InventoryCapacity` independently in [peltast.json](Config/peltast.json) and [chakram.json](Config/chakram.json) and restart the game. Each accepts **1–3** and defaults to **1**. The setting controls both the starting amount and carry limit. Each icon above a player represents one available throw. Respawning preserves the remaining count. Online peers must use matching values.

Chakram equips reusable rings. Hold **X or Z** on keyboard or **X or Y** on controller to aim and release to throw. Your own ring is safe and you automatically catch it at full energy when it returns and you have space. It can still kill teammates. A **Perfect Block** changes the ring and trail to the blocker’s color. The blocker is now immune and the reflected ring can kill you. A Peltast cannot collect it. Dash or slide with room for a Chakram to catch any active ring. Dashing with a full hand or another weapon deflects it and spends one ricochet. Once exhausted, the ring turns the color of the player who can collect it in midair or on the ground. If you catch another player’s ring, that player gains recovery rights to your first deployed ring in inventory order. Each ring spins and loses energy independently. Edit [chakram.json](Config/chakram.json) and restart to tune speed in pixels per second (240), collision radius in pixels (4), ricochets before exhaustion (6), and clockwise spin in degrees (2.862405). Set the angle to zero for a straight reflection or use a negative value for counterclockwise spin. The ring and four throw animations live in `Art/Players/`. Re-export with `aseprite -b --script Art/Players/export-chakram.lua`.

Peltasts carry recoverable spears. Hold either aim button to guard in eight directions. As with bow aim, a running player brakes on the ground and carries momentum through a jump. Release to throw. Hold aim again to guard empty-handed, or hold both aim buttons and release one to throw while keeping the shield raised. Incoming arrows and spears rebound from the guarded side and bullets break against it. Only Peltasts can dash-catch a flying spear, and they need a free slot to keep it. A full inventory deflects it. A spear can still kill a dashing Bow or Chakram user. Peltasts can also walk over a resting spear to rearm.

A flying spear knocks arrows aside, breaks bullets and reflects a Chakram without slowing down. The ring spends one ricochet. Ordinary blocks and projectile clashes leave its color and combat ownership unchanged. Two spears still deflect each other. The Chakram trail stays visible through its last active bounce. Once exhausted, the ring pulses gently until the owner collects it. A resting ring rides moving platforms and falls again if its support disappears. A successful Peltast block flashes only the shield.

Flying Chakrams and fast arrows and spears can clear multiple bullets without slowing down, changing course or spending ricochets. This includes fast rebounds. A bullet returned by Perfect Block cancels one incoming enemy bullet. In PvP, bullets returned by different players also cancel each other. Teammates’ returns pass through each other in co-op.

Only a dangerous arrow in free flight can redirect a ring. Resting, held, deflected and body-carrying arrows leave it alone. A Peltast can guard only when the incoming projectile has a clear path to the defender.

**Perfect Block** works during the first six simulation ticks (100 ms at 60 Hz) of a fresh guard. The shield rim lights up during this window. Aim where you want incoming shots to go. A successful block flashes the shield and relaunches intercepted projectiles in your aim direction. Arrows stay arrows, spears stay spears, and returned eye bullets can damage enemies. Bell Eye’s open underside takes at most one hit per returned volley. A reflected Chakram regains its spin and can still hit the blocker on its return. Returning a shot costs no ammunition.

After a miss, the window closes for another 20 ticks. A success clears the cooldown. Release guard and raise it again to start a new window. Turning, switching buttons while guarding and holding through the cooldown keep the normal guard active without restarting the window. Tune `PerfectBlock` in [peltast.json](Config/peltast.json) and restart. `WindowTicks` accepts 0–60 (0 disables Perfect Block), `FailedCooldownTicks` accepts 0–600, and `ReflectionSpeedPercent` accepts 25–200. The other switches control cooldown reset, multiple returns and Chakram energy restoration.

**Dash shots** work with the bow, spear and Chakram. Tap either shoot button during a moving dash or slide. A tap in the first three frames fires on frame four. Later taps fire immediately. If you were already aiming, release during the dash to fire. You keep your momentum and the Chakram flies at its usual speed.

Players, Archers and Armor Archers can shoot while falling or dashing without hitting themselves as the arrow or spear leaves. Launch protection lasts until the whole shaft clears the shooter. Once the tip is out, a ricochet can hit the shooter immediately.

At **45 px/s or faster**, arrows and spears can hurt you even on a rebound or while carrying a body. Dashes and slides work regardless of who fired the shot. Bow users catch arrows with room in their quiver. A full quiver or another weapon deflects the arrow. One dash can destroy multiple bullets, including returned shots, without granting ammo. Slower shots can be picked up on contact once their pickup delay ends. A bullet can hit its shooter or the player who returned it once it clears them and comes back.

A spear passes through an exposed enemy archer or Flying Eye at full speed. A killing arrow, or a spear that kills a player, carries the body and can pin the body to terrain. Once the projectile is embedded, touch it or the visible body with room for the matching ammunition to recover it. Collecting it releases the body. When the body fades completely, only the shaft counts for pickup. Bell Eye uses its boss defeat animation.

The shoot and dodge bindings track separate presses. For a tap cancel, start a dodge with one binding and tap a second. **Tools → Movement Lab** has a ghost demonstration and drills for chaining dodges, jumps, and catches. In the training tools, **R** resets the arena, **H** switches both launch assist and in-flight seeking off or on, **F** toggles darkness, **Enter** pauses, and **period** steps one paused tick. **F3** opens diagnostics. Where the spawn palette is available, **F7** opens it so you can add an enemy to a free slot. [Input mapping](Source/Input/ControlProfile.cs)

## Author a level

Open **Tools → Level Editor**. In Archive Rail, use Left/Right to change worlds and Up/Down to preview levels. Select **Studies** for tutorial rooms and visual studies. Open the focused room, or use **+ Level** or **+ World** to start an unsaved draft. Debug Playground shares this browser; its Open action starts a play session. When launched from the directory containing `Tower.sln`, the editor reads and saves repository levels. A packaged game uses the `Levels/` folder beside the executable. [PvE rooms](Levels/pve/) · [PvP rooms](Levels/pvp/) · [Training and visual studies](Levels/training/)

### Boss levels

Open **Director** in a boss room to rehearse entrances, impacts, phase changes and defeats. Drag the seven presentation tracks to adjust timing, isolate a layer with **Solo**, then playtest or save. **Director → Ouroboros** opens a temporary wraparound serpent study. See [Directing the fight](BOSSES.md#directing-the-fight) for the controls, music, accessibility settings and capture command.

In **Level Editor → PvE**, choose a world and select **+ Bell**, **+ Colossus** or **+ Collector** to start a playable room. For the Collector, use **Boss → Phase 2 shots** or **Phase 3 shots** to edit and rehearse returns. Fill the lantern in **Preview → Scenario** and inspect the captured weapons under **Diagnostics**. For the Colossus, drag the hand grips in **Boss → Hand paths**, then edit the attack order, timing, targeting and armor. Use **Make boss level** to convert an existing PvE draft. Place Bell Eye over a fixed central platform in **Arena**. Open **Boss** to tune the Awakening, Pendulum and Last Toll phases, adjust party balance or start a preview in any phase. **Save** stores the fight with this level. See [Boss levels](BOSSES.md) for controls and playback.

### Place and inspect objects

Choose a sprite from **Brushes** on the left. Hover a thumbnail to see its name. Drag on the 10-pixel grid to paint terrain or click to place an entity. Player starts appear as **P1–P4** labels. Place P1 and P2 in clear space. You can author P3 and P4 explicitly for larger groups or let the game choose free starts.

Choose **Terrain → Solid Block**, then pick **Kilnwall**, **Moonstone**, **Briar Keep**, **Rose Window**, or **Blackforge** under **Ground Style** in the inspector. Each stroke keeps its style. To restyle a placed rectangle, press **V**, click it, and choose a swatch. Touching solids share edges and corners across styles and both arena seams. Where rectangles overlap, the last piece in the level draws on top. Old levels use Kilnwall. Open **Studies → visuals_2** to see a mix.

Use **Select** to move a piece and inspect it on the right. Canvas handles edit properties such as platform travel and terrain size. Drag a number field horizontally to scrub it, or hold **Shift** for finer adjustment. Right-click a placed object to delete it. **Map actions** contains terrain mirroring, clearing the draft, and the PvP wave toggle.

Glass blocks bodies, rings and bullets. Arrows and spears pass through it. Breakable blocks take three hits from arrows or flying Chakram bounces in any combination. The ring bounces even on the last hit. A direct spear throw shatters a block in one hit and continues at full speed.

A crusher has a flat, solid face. It pushes you until it runs out of travel or pins you against another surface. Contact alone is safe. Select a crusher to adjust its drop distance and trigger. **Arrows** accepts arrows, spears and flying Chakrams. **Bodies** accepts players and enemies. **Both** accepts either. Eye bullets and exhausted rings cannot trigger a crusher. Use **Start end** on a moving platform to switch between the near and far ends of its path.

### Place a delayed enemy in Wave 2

1. Select **Wave 2** in the bottom timeline.
2. Pick an enemy thumbnail, such as **Flying Eye**.
3. Press at its spawn point and drag right to set its delay before releasing. A click uses the current brush delay. The inspector displays the delay in seconds, measured from the end of the wave intro.

Use the selected enemy’s **Wave** and **Spawn delay** fields to revise it. A room supports up to 16 waves and up to 12 enemies per wave. Enemies, feathers, barriers, and jump pads have wave assignments. Place a **Barrier** from **Interactives** to grant one hit of protection. The Half Moon arcs use the player’s color. A protected player leaves additional barriers for teammates. **Reorder** swaps the active wave with its neighbor. Toggle **All waves / Solo wave** to isolate one wave. The lower-right **Layers** controls toggle Terrain, Entities, and Lighting independently. Shift-click a layer to solo it, then Shift-click again to restore the previous visibility.

### Set the scene or light a prop

Open **Environment** to choose **Cumulus Blue**, **Crescent Drift**, or **Lancet Chapel**, adjust ambient or directional lighting, or place a standalone point or area light. The arena toolbar cycles through the final scene, original art, and lighting map.

Open **Environment → Ground lighting** to adjust the two solid-ground effects. **Material rim** lights exposed pixels inside the tile boundary. **Backdrop shadows** projects a stepped shadow behind solid terrain and adds contact shading close to walls. Both follow the directional light, with an upper-left fallback in rooms without one. These effects wrap at the arena edges. They are off in older rooms until enabled.

In **Studies → visuals_2** the rim is 2 px wide at 50% strength. The shadows use 63% strength, 16 px reach and five steps, with 20% contact shading in a 6 px radius. Set Contact to zero to isolate projection, or shadow Strength to zero to isolate contact shading. **Debug Playground → Effects** lets you switch Ground rim and Backdrop shadows independently for the current playtest. Reopening the room restores its saved settings. Actor contact shadows are separate.

For a lantern, place **Brushes → Props → Gate Lantern**. It starts unlit. Select it, expand **Advanced**, and choose **+ Point light** for a local glow or **+ Area light** for a rectangular source. Adjust the light’s swatch, intensity, and geometry, then choose **Back to object**. Any placed piece can own multiple lights. Moving the piece carries its lights with it. A lantern also has a **Mount platform** setting for attaching it to moving terrain. Older rooms with lantern fixtures load with the original glow attached to the prop.

### Review and playtest

**Save** and **Playtest** validate the draft, including required player starts, enemy spawns intersecting terrain, and empty gaps between enemy waves. Boss levels play from wave one inside the editor. Other drafts open in the Debug Playground. Press **Esc** to return to editing. With panels visible, the arena uses a clean 3× scale at 1920×1080 and 4× at 2560×1440. Focus view hides the panels and recenters the arena at the same scale.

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
| **Debug Playground** | Pick a room, then use **F5** to toggle the inspector. Switch weapons live or paused with **1** Bow, **2** Peltast or **3** Chakram, or use the buttons below the arena. Each weapon keeps its ammo and shots in flight. Switching cancels aim. **R** resets the room with the selected weapon. Switching is unavailable during recording and scenario drills. **B** cycles sprites, hitboxes, and both. **Timing** lets you try input delay, preview a forecast, and toggle **Launch** and **Flight** independently. Forecasts and recordings use the selected assist settings. Scenario drills keep both off. **Effects** lets you compare presentation and lighting. **Scenarios → Perfect Block** puts you on the left with an empty Peltast shield. Hold X or Z (controller X or Y) just before contact, then release between shots. A stationary archer shoots every 2.5 seconds. Adjust local delay from 0 to 12 frames. Changing delay or pressing R resets the scores. Return to level restores the room you left. Pause and step to inspect a particular tick. Back returns to the selected room in Archive Rail. In both tools, **F8** or controller **Start** switches between playing and navigating the inspector, and **F5** recenters the arena at the same scale. |
| **Play Replay** | Open a recording and scrub its timeline. Use **Enter** to pause, **comma** or **period** to step backward or forward while paused, and **R** to restart. |

**Scenarios → Revive** puts you on the left as P1. P2 spends their last respawn, returns and takes a second hit after protection expires. Approach the diamond and hold the displayed Give button to give your spare. **Rescue only** skips straight to the downed teammate. **Full drill** includes the automatic return. **R** repeats the current drill. Changing the delay (0–12 frames) also restarts it and clears queued input.

Compare **Give** (your button) with **Applied** (the delayed input). The panel tracks distance, hold progress, respawn time and both protection timers. Press **Enter** to pause and **.** to step one tick. After editing [player.json](Config/player.json), **Reload JSON** restarts the drill using the new `Respawn` settings. Invalid edits keep the last working drill. Overrides stay in the Revive drill through resets and delay changes. Restart the game to use saved changes in regular play.

Start and stop a practice recording in the Playground inspector. Recordings are saved under `Tower/Replays` in the user’s local application data directory. Hover or focus a recording in Replays to watch a silent loop. The preview uses Smith and Cumulus Blue because practice files omit character art and backdrops. The same desktop executable can verify a replay headlessly.

## Play online

All peers need a compatible build, gameplay tuning, and the host’s level. Tower exchanges tick inputs and runs the same simulation on each machine. GekkoNet predicts missing inputs, restores a snapshot when a prediction differs, and replays the corrected ticks. Local Perfect Block cues play immediately on the predicted contact tick for each local controller. Remote block cues wait for confirmation. A prediction corrected by rollback can leave a brief flash or sound even if the block did not succeed. Diagnostics show RTT, stalls, rollback depth, and the active settings.

### Steam friends

1. Sign in to Steam, choose **Play on Steam** and select **Host** for a friends-only room.
2. Select **Invite**, then choose a friend with the arrows and press their name to send an invitation. **Steam Overlay** opens Steam’s invite dialog. Guests can open Steam Friends with **Accept Invite** or choose **Join**, enter the lobby ID and confirm.
3. Once the intended PCs have joined, each selects **Ready** to enter Character Selection. Up to four archers can play, including two controllers on each of two PCs. After everyone chooses a weapon, the host chooses the level. Each peer checks its local copy against the host’s level fingerprint.

The ready check measures the gameplay route and agrees on one network profile for the roster. Steam handles direct and relayed connections. For development outside the Steam library, use a local `steam_appid.txt` for an App ID accessible to both accounts. Testing an invite that launches a closed copy of Tower requires an App ID configured to launch Tower.

To test a relay, launch each peer with `--steam-relay-only --record-steam /path/to/unique.replay` using a different unused filename on each machine. Check for **STEAM RELAY** in the match overlay. Leave with **F1** to finish the recording, then verify each replay and compare its common confirmed frames.

### Direct UDP and ready checks

For a loopback match, open two instances, choose **Direct UDP**, and choose **Host** on one instance and **Join** on the other. The defaults pair ports 7000 and 7001. Select **Ready** on both peers to negotiate a profile. For LAN play, enter the other peer’s reachable IPv4 address and UDP port. Select **Auto** to open connection settings. For **Manual**, choose the same input delay and rollback window on both peers, press **Done**, then **Connect**. **Cancel** returns to the address form while waiting. Character Selection opens once every PC has responded.

To try an asymmetric connection on loopback, use **Latency** in connection settings on one peer. A setting of 100 ms on *both* adds about 200 ms of round-trip latency. Use **F6** to compare remote correction smoothing during a Direct UDP match. The automated peer harness can also introduce seeded loss and jitter.

The automatic profiles pair RTT and loss thresholds with input delay and rollback window sizes. Each peer sends 200 probes. The first band covering both measurements wins, and the final band handles higher values. Edit the shipped profile file and restart both peers to change the bands. [Network profiles and current defaults](Config/network.json)

## Configuration and assets

Tower reads each configuration file from `Config/` in the working directory when present, falling back to the packaged copy. Restart after edits. Gameplay tuning is part of match and replay compatibility. Game feel and level lighting affect presentation.

| File | What it controls |
| --- | --- |
| [player.json](Config/player.json) | Movement, body dimensions, dodge and jump timing, respawns, revives, shields, and quivers |
| [chakram.json](Config/chakram.json) | Ring count (`InventoryCapacity`), speed, radius, ricochets and spin angle |
| [peltast.json](Config/peltast.json) | Spear count (`InventoryCapacity`), launch, flight and pickup settings under `Throw`. The shield uses `GuardRadiusPixels` and `GuardMinDotPercent`, the minimum cosine of the half-angle as a percentage. Lower values widen the guard. |
| [arrows.json](Config/arrows.json) | Launch and flight, ricochet, catch and damage zones, seeking, and teammate damage |
| [corpses.json](Config/corpses.json) | Enable physical corpses by entity type. At 60 ticks per second, `Fade.DelayTicks` sets the hold after defeat and `Fade.DurationTicks` sets the fade length, including while pinned |
| [enemies.json](Config/enemies.json) | Archer, Armor Archer, Flying Eye, and Bell Eye behavior, movement, and attacks |
| [tiles.json](Config/tiles.json) | Jump-pad strength and crusher warning, slam, and return |
| [network.json](Config/network.json) | Ready-check thresholds, input delay, and rollback windows |
| [gamefeel.json](Config/gamefeel.json) | Hitstop, shake, stretch, particles, audio, and contact-shadow reach and intensity |

### Shot assist

The Bow and Peltast favor the visible target closest to the aim direction. At equal angles the nearer target wins. A valid flight lock stays on its target until it leaves the cone, falls out of range, or becomes ineligible. The Chakram has no assist.

| Weapon and configuration | Launch range / cone | Maximum launch turn | Flight range / cone | Maximum turn per tick | Burst |
| --- | --- | --- | --- | --- | --- |
| [Bow](Config/arrows.json) | 36 px / ±65° | 2196 (≈65°) | 70 px / ±40° | 36 (≈2.01°) | 25 ticks |
| [Peltast](Config/peltast.json) under `Throw` | 36 px / ±65° | 320 (≈17.4°) | 70 px / ±40° | 16 (≈0.90°) | 15 ticks |
| [Enemy archers](Config/enemies.json) under `Archer.ShotAssist` | 36 px / ±65° | 2196 (≈65°) | 70 px / ±40° | 36 (≈2.01°) | Bow burst |

- Set `ArrowLaunchAssistRange` (0–60 px) and `ArrowLaunchAssistTurn` (0–2200) for release. Set `ArrowSeekingRange` (0–120 px) and `ArrowSeekTurn` (0–64) for flight. Zero range or turn disables that phase. Turn values convert to degrees using `atan(value / 1024) × 180 / π`.
- Under `Targeting`, set `LaunchConeDegrees` and `SeekConeDegrees` to the angle on **each side** of the shot direction, from 0 to 90. The cone selects candidates. The turn cap limits steering. Set `PreferAlignedTargets` to false to prioritize distance. For enemy archers these three keys live directly under `Archer.ShotAssist` and distance wins by default.
- Reflected arrows and spears leave in the Perfect Block direction, then seek by default when flight assist is on. Set `Targeting.SeekAfterPerfectBlock` to false for either projectile to disable steering after a Perfect Block.
- `ArrowBurstTicks` controls both the flight seeking window and the delay before gravity starts. Flight steering can start on the release tick. Both enemy archer types share Bow physics.

Players and enemies cast contact shadows onto terrain beneath them. In `gamefeel.json`, `ContactShadowReachPixels` is the height at which a shadow disappears (default 24 native pixels, range 1–60). `ContactShadowIntensity` scales its opacity (default 0.75, range 0–1). Set intensity to 0 to turn contact shadows off. Arrows and bullets have no contact shadow.

Set `DashTrail.Style` in `Config/gamefeel.json` to `Echo` (default), `Phantom`, or `Off` and restart the game. These settings apply to standing and crouched dashes on all four characters. They affect only rendering.

- Echo leaves a pose every 3 ticks (`EchoSpacingTicks`) and fades each over 10 ticks (`EchoLifetimeTicks`). `EchoTint` mixes in the player's color (0.30) and `EchoOpacity` sets starting opacity (0.83).
- Phantom draws a silhouette 5 ticks behind the player (`PhantomDelayTicks`) at 0.40 opacity (`PhantomOpacity`). `PhantomStreakLength` sets the base streak length in native pixels (default 31, range 0–64).
- Timing settings accept 1–30 ticks at 60 ticks per second. Tint and opacity accept 0–1.

The `ChalkPuff` section of `Config/gamefeel.json` controls ground jump and landing dust for all four players. Restart after editing. Set `Opacity` to 0 to disable the puffs or 1 for the original artwork (default 0.80). At `RunningSpeedPixelsPerSecond` (45) or faster, dust trails behind the jump. Slower takeoffs kick up dust on both sides. At `HeavyLandingSpeedPixelsPerSecond` (155) or faster, a larger cloud appears on impact. Both speed thresholds accept 1–1000 pixels per second. Wing jumps and enemies keep their separate particles.

In the same file, `HeelPuff` controls running, braking and turnaround dust. Set `RunOpacity`, `BrakeOpacity` or `TurnaroundOpacity` independently from 0 (off) to 1 (full), with 0.80 as the default for each. `MinimumSpeedPixelsPerSecond` sets the running speed needed to kick up dust or start a skid (default 70, range 1–1000). Running puffs follow the two foot plants in each character's run cycle. Releasing the direction or reversing kicks dust in the original direction of travel.

`ChalkBloom` controls wall dust for all four players. Set `SlideOpacity`, `WallJumpOpacity` and `LedgeGrabOpacity` independently from 0 (off) to 1 (full), each defaulting to 0.80. A descending boot emits chalk every `SlideIntervalTicks` (11 by default, range 1–120 at 60 Hz). `ExtraSlideFlecks` adds 0–4 falling specks per puff, default 2. Wall jumps emit once at takeoff and ledge grabs emit once at the lip. Restart the game after changing these settings.

`ChalkRoll` controls crouched ground slides for all four players, independently of `DashTrail`. Set `PushOffOpacity`, `SkimOpacity` and `SettleOpacity` from 0 (off) to 1 (full), each defaulting to 0.80. `SkimIntervalTicks` sets the spacing of the smaller puffs during the first three quarters of the slide (1–120 ticks, default 5). A standard 20-tick slide emits at ticks 0, 5, 10 and 16. Jumping or leaving the floor stops new puffs. Restart after editing `Config/gamefeel.json`.

Combat effects in [gamefeel.json](Config/gamefeel.json) use opacity from 0 (off) to 1 (authored strength, the default). Restart after editing. Disabling a sheet effect leaves its associated hitstop, sounds and shield flash independent.

| Section | What it controls |
|---|---|
| `Flint` | `ArrowOpacity` and `SpearOpacity` for shots that embed in terrain. Grazing a surface does not emit Flint. |
| `Crossfire` | `ClashOpacity`, `CatchOpacity` and `DeflectOpacity` for a clash, a catch or a dash deflecting a Chakram. |
| `Orbit` | `RicochetOpacity`, `LowSpinOpacity` and `ExhaustOpacity` for the three bounce states. `TrailOpacity`, `ArcOpacity` and `RestOpacity` control the wake, rotating accents and pickup pulse. Trail length interpolates from `TrailLengthPixels` (14) toward `LowSpinTrailPixels` (10) as spin decreases. Both accept 0–32 native pixels. |
| `Waveguard` | `BlockOpacity`, `PerfectBlockOpacity` and `BarrierBreakOpacity`. A volley emits one perfect wave per defender per tick. |
| `EmberCut` | `DamageOpacity` and `DamageTicks` (15) for nonlethal hits. `EnemyDefeatOpacity` and `EnemyDefeatTicks` (27) for regular enemy defeats. |
| `Starfall` | `PlayerDeathOpacity` and `PlayerDeathTicks` (27) for bursts in the defeated player's color. `BossDefeatOpacity` and `BossDefeatTicks` (36) for Bell Eye's violet burst. |

Ember Cut and Starfall durations accept 1–120 ticks at 60 Hz. Changing the duration retimes only the animation. Hit flashes, body movement and respawn timing remain independent.

Older files may retain `CatchSparkCount`, `ClashSparksPerDirection`, `PerfectBlockSparkCount` and `DefeatSparkCount`. The new animations use their own opacity settings. `ShieldSparkCount` still applies to other shield impacts.

The menus use the shipped [pixel UI art and fonts](UIAssets/Pixel/). The editor uses its own [workbench font assets](UIAssets/Workbench/).

## Edit art in Aseprite

Open the layered source to draw, animate, or recolor. Export at the original canvas size, then rebuild and relaunch Tower. DesktopVK copies the exported textures into the game when it builds. Aseprite is needed for authoring and export only.

| Art | Editable source | Files used by the game |
| --- | --- | --- |
| Smith, Diver, Herder, Claw | [Player sprites](Art/Players/) | [Player atlases](Content/Assets/Players/) such as `Smith.png`, `SmithBow.png`, and `SmithPeltast.png` |
| Jump and landing dust | [ChalkPuff.aseprite](Art/Players/ChalkPuff.aseprite) | [ChalkPuff.png](Content/Assets/Arena/ChalkPuff.png), 20 columns of 64×24 frames |
| Running and skid dust | [HeelPuff.aseprite](Art/Players/HeelPuff.aseprite) | [HeelPuff.png](Content/Assets/Arena/HeelPuff.png), 16 columns of 48×16 frames |
| Wall and ledge dust | [ChalkBloom.aseprite](Art/Players/ChalkBloom.aseprite) | [ChalkBloom.png](Content/Assets/Arena/ChalkBloom.png), 20 columns of 32×32 frames |
| Crouched slide dust | [ChalkRoll.aseprite](Art/Players/ChalkRoll.aseprite) | [ChalkRoll.png](Content/Assets/Arena/ChalkRoll.png), 18 columns of 48×16 frames |
| Combat effects | [Art/Effects](Art/Effects) | Flint, Crossfire, Orbit and Waveguard in [Arena](Content/Assets/Arena), 20 columns of 56×48 frames |
| Damage and defeats | [Art/Effects](Art/Effects) | EmberCut and Starfall in [Arena](Content/Assets/Arena), 18 columns of 80×80 frames |
| Archer and Armor Archer | [Enemy archers](Art/Enemies/) | [Arena atlases](Content/Assets/Arena/) such as `ArmorArcherBody.png` and `ArmorArcherBow.png` |
| Colossus hands | [DawnFist.aseprite](Art/Enemies/DawnFist.aseprite) | [DawnFist.png](Content/Assets/Arena/DawnFist.png), 30 frames of 32×32 |
| Collector | [Oculus.aseprite](Art/Enemies/Oculus.aseprite) | [Oculus.png](Content/Assets/Arena/Oculus.png), five 48×48 states. Stored weapons use the projectile sprites. |
| Collector hinges | [LanternMechanism.aseprite](Art/Enemies/LanternMechanism.aseprite) | [LanternMechanism.png](Content/Assets/Arena/LanternMechanism.png), 49 frames at 72×64 for the moving leaves and their effects. |
| Bell Eye | [BellEye.aseprite](Content/Assets/Arena/BellEye.aseprite) | [BellEye.png](Content/Assets/Arena/BellEye.png), 16 columns of 56×52 frames |
| Terrain and Gate Lantern | [Terrain sheets and export instructions](Art/Terrain/README.md) · [Lantern source](Art/Environment/GateLantern.aseprite) | [Arena textures](Content/Assets/Arena/) |
| Cumulus Blue, Crescent Drift, Lancet Chapel | [Layered backgrounds](Art/Backgrounds/) | One static [420×240 PNG per backdrop](Content/Assets/Arena/Backgrounds/) |
| Character Selection | [36×36 portraits](Art/Players/Selection/) · [Banner Hall stage](Art/UI/BannerHall.aseprite) | [Selection assets](UIAssets/Pixel/Selection/) including a PNG and frame-timing JSON per portrait |

From the repository root, run the exporter for the family you edited. The boss exporter checks tag order and frame counts before writing each atlas.

```sh
aseprite -b --script Art/Players/export-atlases.lua
aseprite -b --script Art/Enemies/export-archers.lua
aseprite -b --script Art/Enemies/export-bosses.lua
```

Keep all four Chalk Puff tags in order (standing jump, running jump right, short landing, heavy landing). Each has 20 frames, including transparent frames at the end. The bottom center anchors to the floor. Export with `aseprite -b Art/Players/ChalkPuff.aseprite --sheet-type rows --sheet-columns 20 --sheet Content/Assets/Arena/ChalkPuff.png`.

Heel Puff has three 16-frame tags (run left, brake right, turn right to left). All three send dust to the right from the bottom center. The renderer mirrors them for the opposite direction. Export with `aseprite -b Art/Players/HeelPuff.aseprite --sheet-type rows --sheet-columns 16 --sheet Content/Assets/Arena/HeelPuff.png`.

Chalk Bloom uses the center of each 32×32 frame as its contact point on a left wall. The renderer mirrors it for a right wall. Keep the seven 20-frame rows in order (slide, wall jump, ledge grab, then four individually selectable falling flecks). Export with `aseprite -b Art/Players/ChalkBloom.aseprite --sheet-type rows --sheet-columns 20 --sheet Content/Assets/Arena/ChalkBloom.png`.

Chalk Roll has three 18-frame rows (push off, skim, settle) for a rightward slide. Keep the heel at the bottom center and preserve transparent trailing frames. The renderer mirrors each puff for leftward movement. Export with `aseprite -b Art/Players/ChalkRoll.aseprite --sheet-type rows --sheet-columns 18 --sheet Content/Assets/Arena/ChalkRoll.png`.

The 56×48 combat sheets use a central (28, 24) pivot. Author Flint and Orbit against the wall on the right. The Crossfire deflection and Waveguard shield face right. Preserve the mint palette for player recoloring and the untrimmed 20-frame tags in playback order. Orbit's trail and spinning accents are drawn in [ArenaView.Chakram.cs](Source/Presentation/ArenaView.Chakram.cs). Export the sheets with

```sh
for effect in Flint Crossfire Orbit Waveguard; do
    aseprite -b "Art/Effects/$effect.aseprite" --sheet-type rows --sheet-columns 20 --sheet "Content/Assets/Arena/$effect.png"
done
```

Ember Cut and Starfall use a (40, 40) pivot. Keep each tag padded to 36 frames across two rows. Ember Cut starts with upward damage (15 frames), then regular enemy defeat (27). Starfall starts with player death (27 frames, mint for recoloring), then boss defeat (36, violet). If the visible frame counts change, update [CombatCue.Cell](Source/Presentation/CombatCue.cs) too.

```sh
for effect in EmberCut Starfall; do
    aseprite -b "Art/Effects/$effect.aseprite" --sheet-type rows --sheet-columns 18 --sheet "Content/Assets/Arena/$effect.png"
done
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
