# TowerFall mechanics reference

This document describes the behavior visible in the supplied source tree at `/home/bbo/Source/Monogame/Test`. It covers the base player and ordinary arrow paths at normal time, with selected enemy examples. Character upgrades, match variants, special arrows, and individual enemy overrides can change those paths. The shorter `Suggested` files are a separate sample with a narrower scope.

## Input and the player update

The engine polls devices before updating the scene. The player reads a snapshot with separate held and pressed actions. A press begins aiming. With ordinary arrows, the shot fires after both shoot buttons are released. With armed trigger arrows, alternate shoot can detonate them and main shoot can still aim and release a shot. The bow takes one arrow from inventory per successful shot. Aim uses eight directions by default, supports a free-aim variant, and falls back to horizontal facing when the aim axis is neutral. [Engine.cs](../../Test/Monocle/Engine.cs#L133) · [Player.cs](../../Test/TowerFall/Player.cs#L1275) · [Bow logic](../../Test/TowerFall/Player.cs#L1740)

| Input | Behavior |
|---|---|
| Gamepad direction | The D-pad takes precedence over the left stick. Movement is thresholded separately at **0.5 horizontal** and **0.8 vertical**. Aim uses a **0.3 radial dead zone**. A diagonal stick position can therefore aim diagonally while registering horizontal movement only. |
| Gamepad actions | **A** jumps, **X** shoots, **B** is alternate shoot, and **Y** changes arrow selection. Either bumper or either trigger dodges. Triggers use a **0.1** threshold. |
| Default keyboard | Arrow keys move and aim, **C** jumps, **X** shoots, **Z** is alternate shoot, **Left Shift** or **Tab** dodges, and **S** changes arrow selection. |

[Gamepad input](../../Test/TowerFall/XGamepadInput.cs#L232) · [Keyboard input](../../Test/TowerFall/KeyboardInput.cs) · [Aim conversion](../../Test/TowerFall/PlayerInput.cs#L103)

### Movement and collision

Speeds below are in pixels per normal tick. Acceleration and braking values are changes in that speed per tick.

| Mechanic | Baseline behavior |
|---|---|
| Run and aim | Run tops out at **1.5**. Ground and air acceleration are **0.15** and **0.10**. Baseline braking is **0.20** on the ground and **0.14** in air. Grounded aiming brakes horizontal movement and aiming suppresses run acceleration. |
| Jump and fall | A regular jump starts at **−3.2**, and a pad jump starts at **−4.3**. The normal gravity increment is **0.30**. It is **0.15** while the variable-jump conditions hold, including held jump and vertical speed at most **1**. Basic jump buffering and ground grace are **6 ticks**. The normal fall cap is **2.8**, or **3.5** when fast-falling. |
| Dodge and slide | Base dodge launch speed is **5.5**, with speed decay of **0.85×** per normal update. Grounded down-dodge outside mud can use the duck collider and a **1.4×** speed multiplier. There is a **20-tick** dodge timer, up to **5 ticks** of held-button stall, and a **25-tick** cooldown on exit. A second dodge press or an eligible jump can end it early. A slide jump checks headroom. |
| Wall and ledge | Standard wall jumps probe **2 px** sideways and have additional restrictions near the floor and with wings. Wall slide starts with a low fall cap of **0.5** that rises toward **1.6**. The ledge check runs after movement and scans from the player’s current height up to **9 px** above it. |

[Movement constants](../../Test/TowerFall/Player.cs#L28) · [Normal update](../../Test/TowerFall/Player.cs#L1574) · [Dodge states](../../Test/TowerFall/Player.cs#L1833) · [Wall and jump checks](../../Test/TowerFall/Player.cs#L2719)

Normal state can handle grounded ducking first. It updates velocity, lets a valid dodge take priority over jump and bow actions, then resolves jump before firing. It moves X before Y and checks for a ledge afterward. In dodge, the catch overlap runs after the movement portion and before jump and exit checks. These orders matter when two actions or contacts occur in the same tick. [Normal state](../../Test/TowerFall/Player.cs#L1574) · [Dodge update](../../Test/TowerFall/Player.cs#L1910)

The player has an **8×14** standing body, **8×6** ducking body, **12×16** dodge catch box, **22×30** arrow pickup box, and **16×18** shield box. Each box has its own origin offset. The target collider can override the normal body for an arrow query. `Actor.MoveH` and `MoveV` accumulate separate fractional remainders, round to whole pixels with midpoint-to-even rounding, then step a pixel at a time. An impact clears the blocked axis’s remainder. Downward movement checks one-way platforms using an outside-to-inside test. [Player collider setup](../../Test/TowerFall/Player.cs#L598) · [Target collider](../../Test/TowerFall/LevelEntity.cs#L197) · [Actor movement](../../Test/TowerFall/Actor.cs#L133)

## Ordinary arrows

### Launch, flight, and targeting

1. **Launch.** The bow spawns the arrow one pixel above the player’s position. It can snap the launch angle to a positive-priority opposing target within **36 px** and a **65° half-angle** if the direct solid sightline is clear. The query uses raw target position. There is an iteration-order quirk where a nearer candidate with lower priority can replace the current choice. The in-flight seeking flag is a separate rule.
2. **Shooting.** The ordinary arrow starts at **4 px/tick** and can seek during the **25-update** shooting phase, with no gravity. The phase timer can be held by the anti-gravity variant. Seeking uses a **70 px** strict upper range and **40° half-angle**, with a **2° per normal update** turn cap, doubled for super seeking. Heading changes rebuild velocity at launch speed. Each query chooses the highest-priority eligible target, then the smallest turn among ties.
3. **Gravity.** Once the shooting update transitions to gravity, the next gravity update reduces horizontal speed toward zero by **0.03** and adds **0.20** to downward speed, capped at **5.5**. Normal gravity flight no longer seeks and remains dangerous.
4. **Falling after deflection.** This is a separate state from ordinary gravity flight. It has horizontal damping and a gentler gravity increment around low vertical speeds. It becomes dangerous again when downward speed reaches **5.5** and the arrow points within **4°** of straight down.

[Launch snap](../../Test/TowerFall/Player.cs#L2946) · [Arrow constants](../../Test/TowerFall/Arrow.cs#L179) · [Flight states](../../Test/TowerFall/Arrow.cs#L474) · [Seeking query](../../Test/TowerFall/Arrow.cs#L846)

`EnableTarget` registers the target tag, seeking eligibility, priority, and allegiance. Players register at **100**, common enemies and dummies at **50**, and some trackable projectiles and orbs at **0**. Lanterns and treasure chests are target-tagged with seeking disabled. Launch excludes priority zero, while flight can track a priority-zero entity with seeking enabled. Flight uses the target’s seek offset and wrapped sightline, including one-way platforms when the target is below. Typical offsets are zero for standing players, **+5 Y** for ducking players, and **+13 Y** for dummies. The wrapped distance and sightline helpers compare horizontal and vertical routes separately, which matters near corners. [Target registration](../../Test/TowerFall/LevelEntity.cs#L185) · [Player target and offsets](../../Test/TowerFall/Player.cs#L579) · [Dummy target](../../Test/TowerFall/Dummy.cs#L19) · [Orb target](../../Test/TowerFall/Orb.cs#L54) · [WrapMath.cs](../../Test/TowerFall/WrapMath.cs#L249)

### Collision and outcomes

- **Movement and overlap.** The normal arrow moves a centered **2×2** hitbox against terrain in pixel steps, with horizontal before vertical. Dangerous arrows check target overlap after movement. Target handlers decide whether to accept and resolve the contact.
- **Shooter grace.** The arrow starts with its owner excluded. It checks the **20 wrapped-pixel** distance after the target pass, so the shooter is still protected for that pass when the threshold is crossed. Enemy-fired arrows start a separate **10-tick** gate against enemy targets.
- **Clash.** The querying arrow temporarily uses a **4×4** box. A dangerous contact with another dangerous arrow enters falling mode for both when the velocity dot product is **−0.4 or less**. This comes after target handling and the shooter-distance check.
- **Catch and shield.** An unshielded dodger can catch a dangerous arrow through the dodge overlap or the arrow’s hit callback. A valid catch starts a **10-tick** movement pause within dodge. A catch with no inventory space drops the arrow. A dangerous shield hit removes the shield, transfers arrow velocity to the player, and sends the arrow into falling mode.
- **Unshielded hit.** The player enters a non-collidable **3-tick** dying state and the arrow freezes. A valid dodge during that window can catch it if cooldown permits. Otherwise the player dies when the counter expires. This describes the player path. Enemy hit and death hooks can differ by type.
- **Terrain.** A conventional stick stops velocity, records the platform, and locks pickups for **15 ticks**. Losing support can move the arrow into falling mode. Certain shallow collisions instead zero the blocked velocity component, letting the shot continue along the surface. A non-dangerous falling arrow can bounce sideways or settle.

[Arrow update order](../../Test/TowerFall/Arrow.cs#L655) · [Terrain callbacks](../../Test/TowerFall/Arrow.cs#L783) · [Sticking and falling](../../Test/TowerFall/Arrow.cs#L915) · [Player dying state](../../Test/TowerFall/Player.cs#L2441) · [Player catch](../../Test/TowerFall/Player.cs#L3035) · [Player shield and fatal contact](../../Test/TowerFall/Player.cs#L3168)

Input polling, depth, and list insertion also affect contact timing. In the same layer, descending depth puts an ordinary arrow at **−70** ahead of a normal player at **−100**. A shot queued during player update joins the entity list at a subsequent list flush. That differs from advancing a newly fired projectile in the same simulation step. [Engine.cs](../../Test/Monocle/Engine.cs#L133) · [Scene.cs](../../Test/Monocle/Scene.cs#L73) · [Layer.cs](../../Test/Monocle/Layer.cs#L148)

## Enemies

`Enemy` is a shared base with health, optional arrow inventory, a state machine, and overridable callbacks. It registers for player contact, explosions, and seeking. The arrow callback can reject the hit while flashing, catch if the enemy is eligible, or apply damage. The common hurt path takes the arrow velocity as force and reduces health by one. A subclass can add armor rules or custom reactions. [Enemy initialization](../../Test/TowerFall/Enemy.cs#L129) · [Arrow contact](../../Test/TowerFall/Enemy.cs#L498) · [Health and death](../../Test/TowerFall/Enemy.cs#L751)

Player contact is directional. A player coming down onto a stompable enemy can bounce and deal stomp damage. An enemy configured to bounce on players can do the reverse. Side contact can displace the player and enemy, with special handling for inventory interactions. The common class distinguishes these cases using prior positions and wrap-aware comparisons. [Enemy player contact](../../Test/TowerFall/Enemy.cs#L406)

Two examples show where the behavior diverges by type. The **bat** bobs and reverses at walls, then enters a swoop when it detects a suitable player within sight. The **skeleton** can enter alert, shooting, and dodge states. Its shooting sequence checks visibility and its ability to fire, includes an aim wind-up, and consumes inventory. It can catch while in its eligible dodge state. [Bat.cs](../../Test/TowerFall/Bat.cs#L240) · [Skeleton.cs](../../Test/TowerFall/Skeleton.cs#L552)
