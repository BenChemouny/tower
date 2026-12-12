# Tower visual theme

## The trip from menu to arena

| Screen | What the player should see first | Layout and behavior |
| --- | --- | --- |
| Narrow Rail, Tools, Settings, Quit | The focused action | The chapel and archer occupy the left 132 of 432 art pixels. One menu occupies the right. Returning restores the invoking action. The archer performs silent moves and rotates every 15 seconds. |
| Oath Banners | A world crest and its name | Hang pennants from one rod. On confirmation the chosen pennant slides to the left and the level rows arrive to its right. Back restores the same world. Keep the world art legible without terrain previews. |
| Character Selection | The local archer and their equipment | Keep four arches aligned. Solo occupies the left slot. Reserve one arch per joined controller, including controllers sharing a PC. Each archer confirms their bow. Once everyone is ready, the host opens Oath Banners. Cycle the portrait in place. Place the bow above the selected archer. Use the same portrait through the weapon step. |
| Steam and Direct UDP | The next connection or ready action | Use framed, full-width forms. Keep level, peer, editable fields and connection status legible as values change. Preserve UDP field editing and Steam join-code input. |
| Archive Rail | The focused level and its arena | Keep the world control and level rows left and the full arena right. Refresh the preview on focus. Separate browsing from opening. Group creation controls in the footer. |
| Playground, Movement Lab, replay | The arena | Dock inspectors, drills and the replay timeline beside the playfield. Keep the same camera and arena scale when changing tabs. The replay browser uses the framed menu style. |
| Match HUD, diagnostics, spawn palette | Players and projectiles | Keep live status near the edge. Put expanded diagnostics and spawn controls in deliberate overlays. Gameplay UI composites at 70% opacity. |
| Brush Library Workbench | The draft at its actual bounds | Use steel-gray panels, legible regular/bold tool fonts, a brush library and an inspector. Use mint for selection and warm orange for warnings. Keep preview, lighting and pointer coordinates aligned. |

## Color and type

| Role | Color | Use |
| --- | --- | --- |
| Menu clear / ink / muted text | `#11101E` / `#F4EFFC` / `#BCB4D2` | Dark ground, primary labels, secondary hints |
| Idle control / focused control | `#4F456C` / `#2C7479` | Nine-slice button faces |
| Mint accent / focus edge | `#77E4C4` / `#8CEDCF` | Focus arrow, section cue or outline |
| Amber / ready green | `#FFC37F` / `#3A7653` | Status and readiness. Add a label for the state. |
| Selection gold / cream | `#FFD081` / `#F5DDBF` | Selected identity, cloth trim and loadout lettering |
| Workbench panel / text / active | `#23282E` / `#E7EAED` / `#30504C` | Dense authoring controls and persistent selection |

Use SilkscreenTitle for the Tower wordmark, Silkscreen for headings and short identity labels, and Pixelify for actions and body text. Use the bitmap fonts and nine-slices in UIAssets/Pixel. Reserve full brightness for foreground information. Subdue chapel masonry behind controls. Give focus both color and a shape such as the Narrow Rail arrow, outlined pennant, or Archive Rail tick.

## Resolution, motion and feedback

- Author game menu art on the 432×240 grid. Gum lays it out on an 864×480 canvas. The arena itself is 420×240 and wraps on both axes. Keep the full arena aspect ratio in preview panes. The workbench fits its own chrome from 1280×720.
- Use point sampling for pixel art. Snap motion to whole art pixels before applying the canvas scale. Move sprites at a fixed size. Clip or reveal lists at the pane edge.
- Narrow Rail page entrances ease out over 150 ms and travel eight art pixels. For Rod Slide, allow about 180 ms for the pennant to settle, with a short stagger on level rows. Reverse from the current position when Back interrupts the slide.
- Gate Leaves reveals the bow in place over 140 ms and parts the Character Selection screen over 240 ms on the way to Oath Banners. On level confirmation, part the picker over 500 ms, hold black for 350 ms, then fade in a stationary arena over 1,400 ms. Start simulation after the entrance.
- Live Cursor is a short positional accent, about 85 ms. Selection, the preview and the Open action follow input immediately, even during repeated presses. Keep menu timers and audio in presentation.
- Play the existing focus, confirm and back cues once per action. Keep the background archer silent. Hold the selected row, world and portrait stable while neighboring UI changes.
- Preserve a visible Back route and keyboard, pointer and controller access. Use disabled styling and a readable reason for an unavailable level. Exercise rapid reversals, the last row on a page, and the return from loadout or an editor draft.

## Art handoff and review

Keep production Aseprite sources under Art and export the corresponding PNGs to the packaged content folders. Keep cloth, trim and crests independently recolorable. Check transparency and the palette at the displayed size. Portrait exports also carry frame durations. Player body, bow, bow hand and arrow share a pivot and frame; their editable layers support later weapon changes.

Review the full route from home through archer, bow, world and level selection to the arena, then return through the selection steps. For the tools route, switch between day, night and the Moon Gate study before opening the Playground or editor. Check alignment at nominal size and after resizing. For detailed art and renderer contracts see [the contributor guide](AGENTS.md) and [the Aseprite workflow](README.md#edit-art-in-aseprite).
