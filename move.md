# Tower gameplay comparison and change plan

[info.md](info.md) records the behavior observed in the supplied TowerFall files. This document compares that behavior with the current Tower co-op prototype and identifies which differences are worth addressing in Tower’s own combat.

## What already matches at a high level

**Tower already fires on release.** The smaller `Suggested` study fires on press. Tower also has directional aim, jump buffering and ground grace, jump pads, wall jumps, wall slides, ledge holds, dodge and slide cancels, wraparound, late catches, arrow recoverability, and stomp interactions. The main differences are in update order, contact geometry, and physics. [Input and movement](Simulation/Movement/CoopWorld.Movement.cs) · [Bow logic](Simulation/Combat/CoopWorld.ArrowLaunch.cs) · [Arrow logic](Simulation/Combat/CoopWorld.Arrows.cs)

## Gaps that affect what the player feels

| Area | Current Tower behavior | Consequence |
|---|---|---|
| **Movement versus aim** | The controller produces one eight-way direction from the D-pad or stick, with a **0.35** radial cutoff. Tower uses it for both movement and aim. **Y** is alternate shoot and **B** can dodge. Keyboard movement, jump, shoot, and dodge broadly line up with the first reference layout. | A shallow diagonal or light stick tilt can produce a different movement or aiming result. The gamepad action layout differs even though both games fire on release. |
| **Release edges** | Main and alternate aim bits can release independently. Tower also retains the last direction if the axis goes neutral while aiming. | Overlapping buttons can give Tower staggered shots. The ordinary reference bow waits for both releases and has a facing fallback when the aim axis is neutral. |
| **Run and jump** | Standing run speed is **1.5 px/tick**. Ground and air acceleration are about **0.180** and **0.117**, with braking of **0.219** and **0.156**. Jump starts from a configured **−2.5 px/tick** before gravity, and a pad from **−3.52**. Holding jump uses lower gravity for up to **12 ticks** by default. | Run ramps and braking are closer to the reference. Tower keeps its own jump launch and hold curve for the current arena. |
| **Dodge, slide, and walls** | Dash starts at **5 px/tick** and slide at **6.5 px/tick**. Both retain **94%** of speed after each moving tick. Tower has its own tap boosts, jump cancels, and ledge hold. Slide jump cancel checks standing headroom. | Dash and slide cover less ground and slow visibly before the stall. The retention is gentler than the reference’s **85%**, and ledge and wall contacts keep Tower’s rules. |
| **Body geometry and stepping** | The regular body is **9×18**, or **9×10** crouched. Tower moves through fixed-point chunks up to one pixel. Allies pass through each other. Opposing bodies can block and be stomped. | A near miss, a narrow gap, or a corner can resolve differently from separate whole-pixel movement remainders and reference-specific player/enemy contact handlers. |
| **Launch and seeking** | Ordinary shots launch at **3 px/tick** after a collision-aware muzzle advance. A target within **28 px** and the launch cone can pull the heading by up to about **7.1°**. From tick 2 through 15, steering can track an opposing actor within **72 px**, with a cap of about **1.8° per tick**. Tower retains a valid target lock. | The early bend is measurable before gravity, and a near target can influence the release heading. The reference uses a wider launch cone, exact launch snap, and priority-based reacquisition in flight. |
| **Normal fall and wrap** | Gravity starts on tick 16 and clears seeking. Downward speed caps at **4 px/tick**, and ordinary flight has no dedicated horizontal deceleration. Both assist queries can use the shortest wrapped delta on each axis. | Long shots retain horizontal travel longer than in the reference. Tower can assist across a seam at release, and corner shots can recognize a different path. |
| **Projectile and contact order** | Actors move before projectiles. Newly spawned shots can advance that tick. Arrows move in **12 shared substeps**. Terrain resolves during movement, then arrow clashes and actor contacts are checked each substep. | Switching only the collision shape cannot match results when a dodge, a clash, and a body hit compete on one tick. Effective player reaction time includes the update order. |
| **Damage, catches, and recovery** | Tower checks the tip against a player-like damage box inset by **1 px**. A **14×6** oriented arrow shape overlaps a body box padded by **2 px** for catch and pickup. There is a **3-tick pending** hit for player-like targets. Dodge can catch the first eligible arrow. Catch-stop lasts **4 ticks**, and further dangerous hits during catch-stop or a full-quiver dodge ricochet without consuming a shield. A successful late catch immediately deflects the remaining pending hits on that actor. | Tower’s generous shaft recovery, smaller damage zone, and temporary protection are distinct co-op rules. The reference’s shield collider, inventory overflow, and dying state give different results even at the same input timing. |
| **Shooter grace, clashes, and terrain** | Self-hit eligibility uses clearance plus age or wrap. A clash uses wrapped tip proximity and requires opposing velocities that are closing or touching. Deflected arrows rearm using time, speed, and downward travel. Stuck arrows have a **12-tick** rest before pickup. Breakable blocks take three hits. | Return shots, glancing clashes, collectible timing, and destructible cover differ. These are combat-design choices with effects on both readability and co-op difficulty. |

[Host bindings](Source/Input/ArcherInput.cs) · [Movement rules](Simulation/Movement/CoopWorld.Movement.cs) · [Body dimensions and step order](Simulation/CoopWorld.cs) · [Projectile code](Simulation/Combat/CoopWorld.Arrows.cs) · [Player tuning](Config/player.json) · [Arrow tuning](Config/arrows.json)

### Enemy comparison

Tower currently has a ground archer, ordinary non-shooting flyers, and the unarmored, five-health Flying5. Spawn requests arrive as tick inputs. The archer uses the common movement path with integer-noise inputs, can react to incoming arrows, and gets periodic opportunities to shoot. Flyers use deterministic patrol positions and collision checks. The reference has per-enemy state and contact handlers, so its enemy behavior cannot be explained by one set of movement constants. For Tower, the valuable gap is **readable intent**. Give the archer a visible wind-up and a clear recovery period, and give flyers a readable response to nearby players while keeping their non-shooting role. Keep their state and target choices deterministic so both peers see the same encounter. [Tower enemy step](Simulation/Enemies/CoopWorld.Enemies.cs) · [Enemy bow and dodge](Simulation/Enemies/CoopWorld.Enemies.cs) · [Spawn commands](Simulation/Enemies/CoopWorld.Spawning.cs)

Shield breaks now impart recoil in the simulation. The Archer skids on defeat, ordinary Flyers drop, and Flying5 loses a health point and briefly stops patrolling and flashes on a nonlethal hit, which also sends the arrow into a falling ricochet before its longer defeat fall on the last hit. Defeat motion is drawn from impact events. The defeated body has no collision, and a lethal arrow keeps moving. [Enemy tuning](Config/enemies.json) · [Enemy impacts](Simulation/Combat/CoopWorld.Damage.cs)

## Order of work for Tower

1. **Launch correction and early steering implemented.** The diagnostics exercise release to fire, assisted and unassisted flight, a solid wall, one-way approaches from both sides, both wrap axes, and a restored snapshot. The results below use the shipped tuning.
2. **Run, jump, dash, and slide tuning implemented.** The diagnostics use an open lane to measure the movement curves and exercise input priority, a ledge jump, and slide headroom. The results below compare the previous and new defaults.
3. **Arrow contact rules verified and tuned.** A late catch now resolves the rest of its queued volley as ricochets during catch-stop. Arrows that contact an actor during active shield grace ricochet immediately once normal team and owner rules admit the hit. Head-on clashes still deflect near terrain. Parallel arrows and arrows moving apart no longer clash just because their tips are close. Solo diagnostics cover these cases alongside full-quiver dashes, weak shield ricochets, and an actual return shot across the wrap seam. Co-op checks cover teammate damage and catches.
4. **Use one enemy encounter to validate readability.** Give the archer a telegraphed shot in an arena with a wrap exit and a moving platform. Verify that timing and sightlines give both players a chance to react and that the archer, flyers, and Flying5 still play different roles.

### First-pass comparison

These values are measured in Tower. The reference column comes from tracing the supplied source, using [info.md](info.md) as the baseline.

| Scenario | Tower diagnostics | Reference behavior |
|---|---|---|
| Clear lane, horizontal shot with a target below the aim line | Release adds **+0.371 px/tick** of vertical velocity. A separate early-flight test adds **+0.094 px/tick**. With assist off both changes are zero. | Launch may snap the heading directly to the target. In-flight turn can begin on the first shooting update. |
| Solid wall on the sightline | Both corrections are zero. | Both targeting paths reject a solid obstruction. |
| One-way platform below the arrow, target beyond it | Both corrections are zero. Approaching from underneath allows both corrections. | The launch query ignores one-way platforms. Flight checks them when aiming downward. |
| Horizontal or vertical seam, clear line | Both corrections fire across either seam. | Launch uses raw target coordinates. Flight uses wrapped geometry. |
| Start of gravity | Tick **16** clears the lock. In the zero-vertical-speed test, gravity adds **+0.078 px/tick** with assist on or off. | Gravity starts after the **25-update** shooting phase. It also ends normal seeking and applies horizontal deceleration. |

[Diagnostic cases](Source/Diagnostics/CoopDiagnostics.Arrows.cs) · [Reference launch query](../../Test/TowerFall/Player.cs#L2982) · [Reference flight states](../../Test/TowerFall/Arrow.cs#L552) · [Reference sight check](../../Test/TowerFall/Arrow.cs#L891)

### Movement measurements

The same solo lane diagnostics ran with the new defaults and with the previous movement settings. Distances use the simulation position before rendering or pixel snapping. The reference figures come from [info.md](info.md).

| Measurement | Previous Tower settings | New Tower settings | Reference comparison |
|---|---:|---:|---|
| Run cap and braking from full pace | 6 ticks to cap, 6 to stop over 3.28 px | 9 ticks to cap, 7 to stop over 4.41 px | At the reference's ground rates, ideal full run takes 10 updates and braking takes 8 with no collision. |
| Tap-jump height and airtime | 7.00 px, 16 ticks | 11.25 px, 18 ticks | Reference normal launch is −3.2 px/tick. |
| Held-jump height and airtime | 26.25 px, 34 ticks | 21.56 px, 28 ticks | The reference also uses lower gravity under its variable-jump conditions. |
| Dash distance, no cancel | 80.00 px | 58.93 px | Tower starts at 5 px/tick with 94% retention. Reference starts at 5.5 with 85% retention. |
| Slide distance, no cancel | 105.00 px | 76.68 px | Tower starts at 6.5 px/tick. The reference applies a 1.4× multiplier to its base dodge. |

Acceleration, braking, launch speeds, gravity, fall caps, retention, and the existing jump and dodge timers are editable in [player.json](Config/player.json) and [arrows.json](Config/arrows.json). Integer speeds and acceleration values use 256 fixed-point units per pixel. [Movement diagnostics](Source/Diagnostics/MovementChecks.cs)

### Rollback and replay checks

Keep shot phases, target selection, enemy decisions, and collision in `Tower.Simulation`. Use deterministic arithmetic and explicit tie-breaks for any new selection rules. Animation and audio can consume simulation events in the MonoGame host. If a change affects simulation compatibility, account for replay compatibility and peer version checks, including the local UDP ready check as well as Steam lobby discovery. Run deterministic restore checks and a two-process match with delayed and dropped packets, then compare confirmed snapshots and replay the targeted gameplay cases. Matching peer snapshots demonstrates sync. The frame traces establish whether the mechanic behaves as designed. [Snapshots](Simulation/Rollback/CoopWorld.Snapshots.cs) · [Ready check](Session/Netcode/ReadyCheck.cs) · [Steam session](Session/Steam/SteamCoopLobby.cs) · [Rollback test harness](Tests/rollback_matrix.py)
