# Tower interaction audit

**Chakram × Breakable Block** — Each flying bounce deals one hit and costs one ricochet. The third hit breaks the block. A spear can break it immediately and keep flying. An exhausted ring can rest on it without dealing damage.

This describes the working tree's **v47 simulation** with the workspace [configuration](Config/). It covers current solo, PvE, PvP and co-op play, including PvP waves. Older replay rules are excluded. All times are **action ticks** at 60 Hz unless specified. During the 120-tick wave intro, every other world tick buffers input and skips action. Rows group states with identical outcomes. Apply the projectile state, eligibility and defense rules before reading a normal hit as damage.

[Findings](#findings) · [Weapons](#weapons) · [Projectile states](#projectile-states) · [Projectile pairs](#projectile-pairs) · [Terrain](#terrain) · [Moving terrain](#moving-terrain) · [Players](#players) · [Enemies](#enemies) · [Bell Eye](#bell-eye) · [Bodies and pickups](#bodies-and-pickups) · [Order and verification](#order-and-verification)

## Findings

**Likely bug** means a reproducible result conflicts with another rule or gives an unexpected advantage. **Open** means the code gives an outcome but the intended rule needs a decision. **Review** marks a defined trade-off worth checking. The table lists remaining questions. The reaction tables below include the v47 changes.

| Priority | Interaction | Current result and why it matters | Recommendation |
| --- | --- | --- | --- |
| **High · Likely bug** | Respawn × moving platform | A player can respawn inside the platform on a pause tick or be shoved across it on a movement tick. Enemy activation already waits for clear terrain. | Check the current body space before player respawn. Test both directions and stationary ticks. |
| **High · Likely bug** | One-way top at Y = 0 × downward wrap | A fractional crossing can miss the top entirely. An arrow landing exactly on zero can stick on the next substep. The same surface behaves differently with a small change of starting position. | Test the swept crossing in a continuous vertical coordinate for bodies, projectile tips, ring edges and sight. |
| **Medium · Likely bug** | Faded pin × pickup | The body disappears visually at age 60 but its pickup area survives until collection. A player outside shaft range can take ammo by touching empty space. | Retain the attachment for simulation if needed, disable its pickup area at full fade, and keep the shaft collectible. |
| **Medium · Open** | Friendly fire and Perfect Block | PvE allies can be killed by arrows and spears. They ignore ordinary ring contact and returned bullets. An ally can still take control of a ring and kill its thrower in PvE. Disabling teammate damage also disables direct arrow/spear damage between PvP opponents. | Define damage, interception and catch rights separately for self, ally and opponent. Decide whether a co-op return should endanger its source. |
| **Medium · Open** | Glass, breakables and projectile strength | Spears pass through Glass. A slow, recoverable arrow can crack a block. Neither type of eye bullet can. These decisions follow shared terrain code. | Confirm the spear rule and whether break damage requires a dangerous impact. Test first, second and third hits by kind and mixed sequences. |
| **Low · Review** | Lasting support and simultaneous impacts | A block breaking during arrow movement releases earlier embedded shots next tick, but a supported ring drops in the current tick. A terrain bounce and an actor hit can each charge the ring in one substep. | Decide whether the timing and two charges are intentional. Add simultaneous-contact and rollback cases. |

### Friendly fire proposal

No change to damage permissions in v47. For a future version, use one simulation rule for arrows, spears, rings and returned bullets. Classify the current controller and target as self, ally, opponent or enemy before applying damage. Keep the original source for attribution and the original ring slot for recovery.

| Relationship | Proposed damage rule |
| --- | --- |
| Player against a different player in PvE | Use one shared friendly-fire setting, off by default. Apply it after every control transfer. |
| Player against a different player in PvP | Allow damage regardless of the co-op setting. |
| Self | Keep shaft clearance and grace, owner ring catches and returned-bullet immunity. |
| Player against enemy or enemy against player | Keep existing attack eligibility and armor rules. Enemy allies remain protected. |

For example, a Peltast can Perfect Block a teammate's ring. With friendly fire off it passes through the thrower without damage or a bounce. The thrower still recovers it after exhaustion. With friendly fire on, or in PvP, it can hit the thrower. Keep guards, catches, pickups, clashes and seeking separate from the damage rule. An ignored body should neither consume a bullet nor start a pending hit. Validate and fingerprint the setting for online matches. Version old replay behavior and test both modes with original and returned shots.

## Weapons

### Matchups at a glance

These are the defensive options for **different players in PvP** with the current defaults. Read across from the attacker. An unprotected hit is lethal once any late-dodge window ends. Holding a Bow or Chakram out to aim provides no automatic defense.

| Attacker | Bow defender | Peltast defender | Chakram defender |
| --- | --- | --- | --- |
| Bow | Dash to catch or deflect. Opposing arrows can clash. | Guard, Perfect Block or dash-deflect. A spear can knock the arrow away. | Dash-deflect. A deployed ring can redirect off the arrow and knock it away. |
| Peltast | Spear beats dash and arrow. Avoid the tip. | Guard, Perfect Block, clash spears or dash. An empty hand can keep the catch. | Spear beats dash and reflects a deployed ring without stopping. Avoid the tip. |
| Chakram | Dash gives no protection. An arrow can redirect the ring. | Guard, Perfect Block or deflect with a spear. Dash gives no protection. | Flying rings can repel each other. Dash gives no protection and only your own ring is collectible. |

### Equipment and recovery

| Equipped state | Aim and release | Defense, collection and respawn |
| --- | --- | --- |
| Bow, loaded | Starts with 3, capacity 12. Each released aim button can fire one arrow if ammo and a slot remain. Speed 180 px/s. | Dash catches arrows with space. Full quiver deflects on dangerous tip contact. Respawn restores 3. |
| Bow, empty | Cannot sustain ordinary bow aim or fire. Can use a buffered counter-shot after a catch. | Pickup or catch any arrow regardless of shooter. Cannot take a spear or another player's ring. |
| Peltast, loaded | One spear at 205 px/s. Hold either button to guard. Releasing one while holding both can throw and maintain guard. | Cannot keep a second spear. Can deflect it during a dash. Respawn preserves the held spear. |
| Peltast, empty | Guard and Perfect Block still work. Release alone produces no shot. | Can take any eligible spear, including another player's. No arrow pickup. Respawn stays empty. |
| Chakram, held | Either button aims. Release throws one ring at 240 px/s, radius 4 px, energy 6. No bow fallback or dash-shot. | No arrow or spear collection. Dash still protects against arrows and incoming bullets. |
| Chakram, deployed | Cannot throw another or maintain ring aim. No recall. Ring and trail use the current controller's color. | Original slot retains recovery rights across death, respawn and control transfers. Catch restores full energy. |
| Bow or Peltast, dodge or slide | Dash cancels aim and guard. A buffered shot can cancel a moving dash after startup, inherit 25% of motion, or fire in a follow-up window. | Catch-stop pauses the shot buffer. Ordinary aim brakes on ground and preserves air momentum. No extra hit power from speed beyond collision thresholds. |
| Playground weapon switch | Cancels aim and queued shots. Each loadout keeps its ammo. Deployed shots keep kind, controller and support. | Pickup eligibility uses the equipped weapon. The ring still checks its original player slot. Switching is unavailable during recording and the block drill. |

[Launch and ammo](Simulation/Combat/CoopWorld.ArrowLaunch.cs) · [Movement](Simulation/Movement/CoopWorld.Movement.cs) · [Dodge](Simulation/Movement/CoopWorld.Dodge.cs) · [Practice switching](Session/Practice/PlaygroundTools.cs) · [World edits](Simulation/CoopWorld.Practice.cs) · [Player defaults](Config/player.json)

## Projectile states

An **arrow** includes shots from either enemy archer. A **spear** uses the arrow pool with its own tuning. Perfect Block preserves the original source and projectile kind. The new combat owner controls damage, seeking and self-protection. A ring's original slot always controls recovery.

| State | Movement and transitions | Contacts still enabled |
| --- | --- | --- |
| Free slot, unlaunched aim, held ring | No independent projectile. Shared capacity is 80 arrows/spears and 32 bullets. Each player has one ring slot. | None. A full pool prevents that launch. A failed arrow/spear allocation costs no ammo. |
| Arrow / spear, launch and burst | Muzzle advances in pixel steps until blocked by terrain or another tangible actor. Launch assist within 36 px. Flight seeking within 70 px for 25 / 15 ticks respectively. Spears steer less. | Normal terrain, clashes, guard, catch and damage. Shooter must first be cleared. Wrap costs no energy and can end early shooter grace. |
| Arrow / spear, ballistic | Gravity after burst, capped at 240 px/s downward. No timed despawn. | Same contacts while dangerous. Very slow shots switch to recovery. |
| Arrow / spear, skim | A shallow non-ricochet impact can remove the minor velocity component if the remaining axis is clear. Threshold 18%. Seeking turns off. | Continues along the surface without embedding or registering a break hit. |
| Arrow / spear, slow or dropped | Below 45 px/s is recoverable. A support drop sets velocity to zero, disables seeking and ages the shot into gravity. | No actor damage, guard or ordinary clash while recoverable. Pickup possible. Terrain and crusher lanes still work. Recoverable shots cannot redirect rings. Falling can restore lethality. |
| Arrow / spear, pending hit | Mode 3 freezes the tip against a target for 3 ticks. Resolution uses the stored target even if it moved. | Starting a dash can catch through the deadline. No new terrain, clash or guard check. A late guard alone cannot undo the hit. An invalid target resumes flight, and slot reset drops a pending shot. |
| Arrow / spear, impact hold | Bell Eye armor pauses the next tick. A valid weak hit pauses the next two ticks, including a lethal hit. | Normal stepping and clashes suspended. Rings ignore held shots. |
| Ricochet 1 / 2 / 3 / 4 | Standard shield or protected hit / projectile clash / surviving Bell Eye weak hit / Bell Eye shell. All lose seeking and gain gravity and drag. They start 10 ticks of grace and pickup delay, except that a bullet interception skips the pickup delay. Shell has stronger gravity and lower drag. | No terrain skim. Recoverable while grace, descent distance or speed requirements are unmet. Can be picked up after delay if still recoverable. |
| Rearmed ricochet | Requires elapsed grace, 18 px accumulated descent, at least 60 px/s downward and lethal speed. Shield and shell rearming enabled by default. | Can damage, be guarded, caught or clash with another eligible arrow/spear. Still cannot redirect rings or break bullets. Previous unshielded targets are masked until reset. |
| Arrow / spear, embedded | Mode 2 holds position or tracks a dynamic tile by offset. Rest counter reaches 12 before pickup. Lost support drops it. | No attack, deflection or clash. Touch the shaft or attached body with compatible ammo space. No owner reservation. |
| Arrow / spear, carrying a body | Keeps moving without seeking and can embed, travel with a support or drop. Attachment persists after visual fade. | Terrain still works. No normal actor contact, pickup in flight, ordinary clash or spear interception. Rings ignore carriers. |
| Ring, flying | Constant speed. Natural bounce adds about 2.86° clockwise spin. Each ordinary bounce costs 1 energy. No gravity, timeout or homing. | Hits eligible actors, terrain, other flying rings and eligible shafts. Clears bullets for free. Skips the most recently hit actor until separated or another actor replaces it. |
| Ring, last bounce | Energy reaches 0. Velocity becomes one third of the outgoing bounce. | Immediately exhausted. Further flying contacts cease. A cleared original owner can now recover it even after a transfer. |
| Ring, exhausted and falling | Gravity up to 3 px/tick. Side impact stops horizontal motion. Ceiling stops ascent. Landing stops motion. | Harmless. Ignores guard, other shots and non-owners. The original owner can take it in midair after clearance. |
| Ring, exhausted and supported | Rests against static surfaces or follows a dynamic top by offset. A rising top can catch it. Loss of support restores gravity. | Original owner only, with no 12-tick delay. No damage, trigger or platform activation. |
| Eye bullet, born | Flying Eye fires a single shot at 145 px/s. Bell Eye emits fans at 165 px/s. | Can meet active shafts, rings, guard or dash immediately. No normal movement or body damage on its birth tick. |
| Eye bullet, live / returned | Straight flight, wraps, expires at age 90 unless returned. Perfect Block resets the lifetime and direction using base speed. Original shooter and birth tick survive. | Same terrain and projectile responses. Return changes eligible actors and enables the boss volley limit. No pickup. |
| Destroyed / expired bullet | Slot clears on impact or expiry. | No residual attack or ammo. |

Seeking checks the nearest eligible visible candidate in the forward cone, favoring an existing valid flight lock. The launch and flight cones are about 65° and 40° from the forward axis. It ignores the current shooter, prior masked hits and intangible targets. It does not aim specifically for exposed faces, guards or the Bell Eye underside. Turning off seeking leaves collision rules intact.

[State layout](Simulation/Rollback/CoopWorld.State.cs) · [Arrows](Simulation/Combat/CoopWorld.Arrows.cs) · [Contact rules](Simulation/Combat/CoopWorld.ArrowHits.cs) · [Seeking](Simulation/Combat/CoopWorld.ArrowSeeking.cs) · [Rings](Simulation/Combat/CoopWorld.Chakram.cs) · [Bullets](Simulation/Combat/CoopWorld.Bullets.cs)

## Projectile pairs

Each unordered pair appears once. These rows assume active, eligible shots. Source, team and Perfect Block history do not otherwise change the pair reaction. **Pass** means neither object changes from that contact.

| Pair | Reaction | Conditions and exceptions |
| --- | --- | --- |
| Arrow × arrow | Both hop apart into clash ricochet. | Requires the shaft clash conditions below. |
| Arrow × spear | Arrow hops away. Spear continues unchanged and can still hit an actor. | Same clash conditions. A rearmed spear can win this clash. |
| Spear × spear | Both hop apart into clash ricochet. | Same clash conditions. |
| Arrow × ring | Ring takes the arrow's heading without added spin and spends 1. Arrow enters clash ricochet. | Within 5 px of a moving, non-ricochet tip. No opposing-direction or different-owner requirement. Slow, attached and held arrows are excluded. |
| Spear × ring | Ring reverses with spin and spends 1. Spear continues unchanged. | Entering the 5 px radius while closing. No repeat cost while continuously overlapping. Requires dangerous, non-ricochet, unattached spear outside impact hold. |
| Ring × ring | Both bounce along opposite center-line directions with spin and each spends 1. | Both flying, closing and within 8 px. Checked by lower owner slot against higher slots. No control transfer. |
| Arrow × bullet | Bullet breaks and arrow falls with no horizontal speed. | One bullet per active arrow. Pickup is immediately eligible during the harmless fall. Normal ricochet rearming and embedded rest rules still apply. |
| Spear × bullet | Bullet destroyed. Spear continues and can break several. | Within 3 px of an eligible spear tip. Checked during spear and bullet movement. Same exclusion rules as spear × ring. |
| Ring × bullet | Bullet breaks. Ring continues with the same energy, speed and direction. | Flying only, within the ring radius. Works on multiple original or returned bullets. |
| Bullet × bullet | Pass. | Same or different fans, original or returned. |

Shaft clashes require two flying, cleared, dangerous, unattached shots outside impact hold, different owner or generation, opposing velocities, tips within 3 px on both axes and no separation in progress. Same-owner shots, parallel shots and shots moving apart pass. These tests use wrapped distances. No ordinary clash changes ownership. Pending and embedded shafts and exhausted rings are excluded from every pair.

[Clash loop](Simulation/Combat/CoopWorld.Arrows.cs#L218) · [Ring contacts](Simulation/Combat/CoopWorld.Chakram.cs#L106) · [Spear and bullet](Simulation/Combat/CoopWorld.Bullets.cs#L34)

## Terrain

**Stick** means embed unless the skim rule succeeds. **Bounce** means reflect the blocked axis or axes with spin and spend one energy. **Stop** for a spent ring means land on top or lose the blocked component. **Break** in the bullet column always destroys the bullet, leaving the tile unchanged. These rules include enemy shots and all returned shots.

| Piece or state | Arrow | Spear | Flying ring | Exhausted ring | Eye bullet | Player and enemy bodies |
| --- | --- | --- | --- | --- | --- | --- |
| Solid Block | Stick | Stick | Bounce | Stop | Break | Blocks all sides. |
| Glass | Pass | **Review** pass | Bounce | Stop | Break | Blocks all sides. No shatter state. |
| One-way Platform, descending across top | Stick | Stick | Bounce on lower edge probe | Land | Break | Land unless dropping through. **Likely bug** at vertical seam. |
| One-way Platform, rising, side entry or already below top | Pass | Pass | Pass | Pass | Pass | Pass. Players can drop from the top with Down + Jump when allowed. |
| Breakable, 0 hits | Stick, +1 | Shatter, pierce | Bounce, +1 | Rest, +0 | Break, +0 | Solid. No impact damage to tile. |
| Breakable, 1 hit | Stick, +1 | Shatter, pierce | Bounce, +1 | Rest, +0 | Break, +0 | Still solid. |
| Breakable, 2 hits | Shatter, shot drops | Shatter, pierce | Shatter, bounce | Rest until lost | Break, +0 | Solid until shattered. No area damage. |
| Breakable, gone | Pass | Pass | Pass | Fall | Pass | Empty permanently for this world. |
| Horizontal Platform, either direction, stopped or reversing | Stick and ride | Stick and ride | Bounce | Ride top | Break | Carry, push or crush horizontally. |
| Vertical Platform, rising, falling, stopped or reversing | Stick and ride | Stick and ride | Bounce | Ride top | Break | Carry, push or crush vertically. |
| Falling Platform, idle | Stick | Stick | Bounce | Rest | Break | Solid. Downward landing can arm it. No projectile arms it. |
| Falling Platform, countdown | Stick | Stick | Bounce | Rest | Break | Solid until countdown ends. Cannot restart it. |
| Falling Platform, falling | Stick and ride | Stick and ride | Bounce | Ride top | Break | No ordinary body blocking. Descent can hit bodies underneath. |
| Falling Platform, gone | Pass | Pass | Pass | Fall | Pass | Empty. No regeneration on player respawn or wave change. |
| Crusher body, all six phases | Stick and ride | Stick and ride | Bounce | Ride top | Break | Solid. See slam and return rules below. |
| Crusher lane, idle, Arrows or Both | Trigger on moving tip | Trigger on moving tip | Trigger on center entry | Pass | Pass | Only Both also checks bodies. The lane itself has no collision. |
| Crusher lane, idle, Bodies | Pass | Pass | Pass | Pass | Pass | Any tangible player or enemy can arm it. |
| Crusher lane, already active | Pass | Pass | Pass | Pass | Pass | Cannot retrigger until idle. |
| Jump Pad, unavailable / active | Pass | Pass | Pass | Pass | Pass | Active pad boosts a qualifying jump by a player or ground archer. No automatic launch. Flyers ignore. |
| Feather, unavailable / active / collected | Pass | Pass | Pass | Pass | Pass | Active pickup grants wings once to a wingless player or ground archer. Flyers ignore. |
| Barrier, unavailable / active / collected | Pass | Pass | Pass | Pass | Pass | Grants one shield charge to an unshielded player. Enemies ignore. |
| Gate Lantern, fixed or mounted | Pass | Pass | Pass | Pass | Pass | Decorative. Only the underlying mount can collide. |
| P1–P4 starts and enemy markers | Pass | Pass | Pass | Pass | Pass | Placement only. Spawned actors have separate rules. |
| Empty space and ordinary wrap | Continue | Continue | Continue, no energy cost | Continue falling | Continue until expiry | Bodies wrap during normal ground movement and forced displacement. No boundary wall. |

A break hit is recorded on a non-skimming terrain contact before actor damage eligibility is checked. A normal arrow drops on the third hit. Only an active, dangerous spear pierces. Deflected, slow and body-carrying spears use normal arrow terrain rules. Already embedded shots see the missing support on the next arrow update. A ring resting there sees the loss in the later ring update. Surviving breakables keep their crack count across waves. Terrain in the same spot is checked in order — Glass when applicable, solid, one-way, then active dynamic slots in arena order. Each probe returns the first matching surface. A ring can hit two distinct blocks at a corner, but spends one bounce.

**Sight** follows the same terrain query. Bow and spear assist and enemy arrow-dodge prediction see through Glass. Both eye types need a clear bullet path to acquire a player. One-way platforms obstruct those paths only on a downward crossing. Ground archers can release toward a target behind cover even when assist cannot steer through it.

[Piece inventory](Simulation/Arena/ArenaDefinition.cs) · [Terrain query and shatter](Simulation/Combat/CoopWorld.Arrows.cs#L92) · [Ring terrain and supports](Simulation/Combat/CoopWorld.Chakram.cs#L140) · [Body collision](Simulation/Movement/CoopWorld.Collision.cs) · [Sight](Simulation/Enemies/CoopWorld.FlyingEye.cs)

## Moving terrain

| State or contact | Reaction |
| --- | --- |
| Horizontal / Vertical Platform outbound, endpoint, return | Follows its authored ping-pong path, including flipped starts. Moves before crushers and falling platforms. Does not stop for terrain along the path. Riders, qualifying side contacts and ledge hops follow actual displacement. A blocked carry alone need not kill. |
| Falling Platform, first downward body contact | A player, either archer or a descending patrolling eye can start the 24-tick countdown. The tile step can decrement it on that same action tick. Resting projectiles and loose corpses do not start it. |
| Falling Platform, timer reaches zero | Accelerates down. Does not carry a standing actor as a normal rider. Breaks on a blocking surface or disappears when its top leaves the bottom of the arena. Attached projectiles then drop. |
| Crusher, idle | Lane runs below the body to the travel limit or the nearest blocking surface. Body checks include both eyes and both archers. Projectile checks include flying ring centers, muzzle advances, skims, enemy arrows, spears, drops, ricochets and moving body carriers. A stuck shaft or a hit on the crusher body alone does not trigger it. |
| Warning → slamming | Default warning 32 ticks. Zero warning starts the slamming state directly. The slam travels down at 360 px/s. It stops on terrain or at its travel limit. |
| Holding → returning | Holds 30 ticks. Returns toward home at 100 px/s. Return can lift riders and crush against a ceiling. A blocking obstacle can stall return. |
| Resetting → idle | Waits 40 ticks at home before accepting new triggers. The next trigger clears the per-actor slam hit mask. |
| Falling Platform or slamming Crusher × actor below | Tries to push the actor down. A successful downward push applies one ordinary hit per actor for that fall or slam. No bonus protection from guard, dash, back armor or catch-stop. Bell Eye receives a shell shove. |
| Moving solid × trapped actor | If still overlapping and the required push fails against terrain or an opposing body, direct crush kills, bypassing shields and Bell Eye health. A normal successful non-slam push does no damage. |
| Falling tile or Crusher × other terrain | Solids, Glass and present dynamic tiles stop travel. One-ways stop downward travel only. The struck surface takes no break damage. A falling tile removes itself on impact. A crusher holds and returns. |
| Tile × tile at the same tick | Moving paths update first, then falling tiles and crushers in dynamic slot order. A removed tile no longer supports or stops another. Pads, feathers, lanterns, spawn points and corpses never obstruct tile travel. |

[Platforms, carry and crush](Simulation/Terrain/CoopWorld.Platforms.cs) · [Crusher phases and lanes](Simulation/Terrain/CoopWorld.Crushers.cs) · [Tile defaults](Config/tiles.json) · [Ledge support](Simulation/Movement/CoopWorld.Ledges.cs)

## Players

### Who can hit whom

| Projectile and current controller | Self | Other player in PvE | Other player in PvP | Tangible enemies |
| --- | --- | --- | --- | --- |
| Player arrow / spear, including returns | Once clear and either age ≥6 or wrapped, if self-damage enabled | **Review** yes by default | Yes by default | Yes |
| Enemy archer's arrow | Its shooter can self-hit under the same rule | Yes | Yes | Other enemies ignore damage. Ground archers can still catch or deflect while dodging. |
| Original ring, still under thrower's control | Catch after clearance | Body ignored, guard can intercept | Yes | Yes |
| Ring taken by Perfect Block | Current controller ignored | **Review** original owner can be hit after clearance. Other allies ignored unless guarding. | All except controller, with original owner clearance rule | Yes |
| Original eye bullet | Shooter ignored | Yes | Yes | All ignored |
| Returned eye bullet | Controller ignored, including guard | All players ignored, including guard | Yes, can be returned again | Yes, including original shooter |

Arrow and spear damage each use their own `TeammateDamage` and `ArrowSelfDamage` settings, both true here. PvP changes player-shot seeking to include other players. PvE player shots seek enemies only. Enemy arrows seek players only. Turning off teammate damage skips other players' guard and ordinary damage checks for that shot type, but a compatible dash catch or protected deflection can still occur. Enemy ownership includes spawn generation. A reused enemy slot does not become the shooter of an old arrow.

### What happens on contact

Read the table for an eligible hostile projectile. **Pending** means a 3-tick late-dodge window followed by damage if unprotected. **Kill** assumes an ordinary unshielded player. A killing arrow or spear can carry the player. Bullets disappear on damage. A ring bounces after damage.

| Defender state | Arrow | Spear | Flying ring | Eligible eye bullet |
| --- | --- | --- | --- | --- |
| Bow idle, aiming, empty or firing | Pending | Immediate kill | Kill | Kill |
| Peltast unguarded, loaded or empty, or shot outside guard | Pending | Pending | Kill | Kill |
| Chakram held, aiming, thrown or exhausted | Pending | Immediate kill | Kill, subject to owner rules | Kill |
| Bow dash / slide, room | Catch, +1 | Kill | Kill | Destroy |
| Bow dash / slide, full | Deflect | Kill | Kill | Destroy |
| Empty Peltast dash / slide | Deflect | Catch, +1 | Kill | Destroy |
| Loaded Peltast dash / slide | Deflect | Deflect | Kill | Destroy |
| Chakram dash / slide | Deflect | Kill | Kill | Destroy |
| Catch-stop, Bow / enemy archer | Deflect | Kill unless rear armor applies | Kill unless rear armor applies | Pass through player. Enemy rules differ below. |
| Catch-stop, Peltast | Deflect | Deflect | Kill | Pass through |
| Ordinary Peltast guard in arc | Shield ricochet | Shield ricochet | Reverse with spin, −1, no transfer | Destroy |
| Perfect Block in arc | Relaunch as arrow | Relaunch as spear | Transfer control and refill energy | Return, reset lifetime |
| Dash cooldown, tap cancel, expired guard with aim released | Normal exposed rule | Normal exposed rule | Normal exposed rule | Normal exposed rule |
| Crouching, jumping, wing jump, hanging or wall sliding | Usual weapon rule | Usual weapon rule | Usual weapon rule | Usual weapon rule |
| Dead or waiting to respawn | Ignore | Ignore | Ignore, no recovery | Ignore |

A dodge includes its moving, sliding and stationary held phases while `Dash > 0`. After a tap cancel the actor may still move quickly but has lost that protection. A non-guarding Peltast can stop an arrow with a dash even though it cannot be added to the spear inventory.

**Hit areas.** Standing players and archers are 9×18 px. Crouching reduces height to 10 px. Damage uses a tip check, with a 1 px tip radius offsetting the 1 px player inset. Arrow and spear catch and pickup instead use the oriented 14×5 or 21×7 px shaft against a body padded by 2 px. Ring contact expands the body by its radius. Bullets test a point. A full inventory deflects on a qualifying tip hit, without a shaft catch.

**Late catch.** Starting a dodge takes the first compatible pending shot if space permits. A catch stops motion for 4 ticks, ends the dodge and resolves other pending shots under that protection. A dodge or eligible jump can cancel the stop. A defender without compatible ammo space needs dodge protection at resolution to deflect a pending hit. Ordinary movement out of the way after contact does not cancel it.

**Guard.** Both loaded and empty Peltasts can intercept an approaching shot in the aimed sector within 16 px of body center, minimum aim cosine 0.20. The path to the defender must be clear for that projectile kind, including Glass and directional one-ways. A fresh guard gives 6 Perfect Block ticks, then ordinary guard. A miss imposes 20 more ticks of cooldown. Success clears cooldown by default and permits multiple returns in the same window. Release and raise guard again to start a new window. Turning, changing buttons or continuing to hold does not restart it. Returns follow aim at 100% base speed by default and spend no ammo. Arrow/spear flight history resets. The ring keeps its recovery slot. Bullet volley identity survives.

**Separate shield state.** Current normal spawns have no consumable shield. The Barrier pickup grants one charge. This `Actor.Shield` is separate from guard and rear armor. An ordinary hit consumes a charge and applies recoil. Arrow/spear and player bullet hits give 12 ticks of protection. The ring, stomp and falling-tile damage paths do not set that timer. During protection, eligible shafts deflect, bullets vanish and the ring generally bounces without damage. Stomp and crush bypass the timer.

[Damage and death](Simulation/Combat/CoopWorld.Damage.cs) · [Guard and Perfect Block](Simulation/Combat/CoopWorld.Peltast.cs) · [Arrow contact priority](Simulation/Combat/CoopWorld.ArrowHits.cs#L48) · [Ring recovery and control](Simulation/Combat/CoopWorld.Chakram.cs#L275) · [Bullet targeting](Simulation/Combat/CoopWorld.Bullets.cs#L109) · [Bow](Config/arrows.json) · [Peltast](Config/peltast.json) · [Chakram](Config/chakram.json)

## Enemies

These rows use a damaging player-controlled shot, including an enemy arrow returned by Perfect Block. Original eye bullets pass through every enemy. Other enemies' arrows normally pass through as well, subject to the catch and self-hit exceptions above. A **pierce** kills, produces a loose body and leaves the spear moving at full speed. A **carry** kills and attaches the body to the projectile with default corpse settings.

| Enemy and state | Arrow | Spear | Flying ring | Returned bullet | Stomp from above |
| --- | --- | --- | --- | --- | --- |
| Any, delayed, fading in, blocked spawn, defeated or inactive | Ignore | Ignore | Ignore | Ignore | No body contact |
| Archer, walking, jumping, aiming, firing, recovering, empty or on dodge cooldown | Pending → carry if no dodge | Pierce | Kill, bounce | Kill, bullet gone | Kill, stomper bounces |
| Armor Archer, exposed front, vertical hit or missed rear test, including draw and recovery | Pending → carry if no dodge | Pierce | Kill, bounce | Kill, bullet gone | Kill, bypasses rear shield |
| Armor Archer, rear shield hit | Immediate shield ricochet unless dash catch wins first | Shield ricochet | Bounce without damage | Shield stops bullet | Rear shield does not apply |
| Either archer, dashing, quiver space | Catch, +1 | Pierce unless rear shield | Kill unless rear shield, bounce | Kill unless rear shield | Kill |
| Either archer, dashing full or in catch-stop | Deflect | Pierce unless rear shield | Kill unless rear shield, bounce | Kill unless rear shield | Kill |
| Flying Eye, initial delay, patrol, windup, release, recovery or cooldown | Immediate carry | Pierce | Kill, bounce | Kill, bullet gone | Kill |
| Bell Eye, any live state | See below | See below | See below | See below | Shell shove only, stomper bounces |

**Armor Archer rear test.** The shot must travel horizontally in the facing direction, with its previous position behind the archer and in the accepted vertical span. A diagonal can qualify. A purely vertical shot cannot. The shield is directional in every live phase. Arrow and spear check the preceding substep before pending damage. Bullets use the previous point. The ring estimates the previous position from a full velocity step. Guard-like effects do not spend the armor.

| Enemy action state | Attack, targeting and defensive behavior |
| --- | --- |
| Archer / Armor Archer, mobile | Starts with 3 arrows. Uses the ground movement system, can jump, collect, catch, stomp, trigger falling tiles and be carried or crushed. Archer body hits use an expanded tip region. |
| Arrow threat, enough space, not cooling down | AI considers dangerous player arrows in flight or pending against it, within 12 px horizontally and 9 px vertically, approaching from the front on a mostly horizontal clear route. No deliberate dodge for spear, ring or bullet. |
| Draw, release, recovery | Both fire toward the nearest tangible player on a slot-staggered 142-tick schedule with ammo. Armor Archer suppresses voluntary walking and jumping while braced within 37 ticks of release and during its 32-tick recovery timer. It can still dodge. Its facing can change which side is exposed. |
| Flying Eye, acquiring | 12×10 px. Patrols until its initial delay of 60 ticks plus a slot offset. Searches for the nearest visible player within 120 px. No sight means retry in 15 ticks. |
| Flying Eye, attacking | Stops patrol for six 5-tick phases. Rechecks the locked player's visibility and range at age 15 before firing one bullet. Failure skips the shot. Next attack interval is 120 ±12 ticks from windup. No contact damage simply from flying into a player. |
| Bell Eye, acquiring and firing | 36×30 px. Acquires a visible player within 120 px, retries after 6 ticks without one. Tracks the selected wrap route, keeping the last in-range aim if tracking fails. Fires up to five rays per pulse at ages 36, 51 and 66, center first. Does not recheck cover at release. Terrain can intercept the rays. |
| Bell Eye, after pulses | Attack sequence lasts 123 ticks. Next normal opportunity is 90 ticks after the last pulse. Can patrol outside the attack unless staggered or being pushed. A weak hit cancels remaining pulses. Already launched shots persist. |
| Wave entry, debug spawn and slot reuse | Authored delay follows the wave intro. Debug fade takes 30 world ticks. Blocked activation waits for space. A reserved wave enemy counts toward completion but cannot act or be hit. Defeated enemies do not respawn. Slot reuse increments generation and clears old shaft target history and tile hit bits. |

[Enemy decisions](Simulation/Enemies/CoopWorld.Enemies.cs) · [Flying Eye](Simulation/Enemies/CoopWorld.FlyingEye.cs) · [Spawning](Simulation/Enemies/CoopWorld.Spawning.cs) · [Enemy tuning](Config/enemies.json)

## Bell Eye

The boss starts at **5 HP**. Only an upward entry through the bottom opening qualifies. The center span is 16 px wide, with a 2 px bevel for angled entry. The swept test uses the leading edge of a 1 px tip, 4 px ring or point bullet. Touching the side, roof or underside outside that test is a shell hit, even when the eye looks open.

| State at contact | Arrow or spear | Flying ring | Returned bullet |
| --- | --- | --- | --- |
| Exposed, valid underside, survives | −1 HP, weak ricochet after hold | −1 HP, bounce | −1 HP, bullet gone, mark volley |
| Closing, ages 0–14, valid underside | Still −1 HP, weak ricochet if surviving | Still −1 HP, bounce | Still −1 HP if a new volley |
| Armored, ages 15–44 | Shell ricochet and shove | Shove and bounce | Shove, bullet gone |
| Opening, ages 45–59 | Still shell ricochet and shove | Shove and bounce | Shove, bullet gone |
| Reopened, age 60 onward | Exposed rules | Exposed rules | Exposed rules |
| Any live phase, wrong angle, side, top or off-center | Shell ricochet and shove | Shove and bounce | Shove, bullet gone |
| Same volley already damaged this boss | No shared cap for shafts | No shared cap for rings | Shell response even at a valid opening |
| Valid final hit at 1 HP | Defeat, weak hold then continue by default, no surviving-hit bounce | Defeat and bounce | Defeat, bullet gone |
| Defeat animation, 51 ticks | Ignore | Ignore | Ignore |

A surviving weak hit starts a 6-tick stagger, cancels the current attack and delays the next one until at least reopening and 90 ticks after the hit. **Closing remains vulnerable** even during stagger. Additional closing hits can extend attack delay without restarting the shell cycle. A shaft that already damaged this boss carries a hit mask. A ring needs renewed contact after its ignore rule clears. Returned bullets from the same original shooter and birth tick share one damage allowance per boss. Each of the three pulses is a separate volley.

Shell impacts shove the boss without HP loss. For arrow and spear the shell rebound has a 1-tick hold, special drag and a vertical hop directed downward on an underside strike. A surviving weak hit has a 2-tick hold and usually sends an upward shot back down. Ordinary stomps and falling hits cannot exploit the opening. Direct crush bypasses it.

[Shell geometry, timing and attack](Simulation/Enemies/CoopWorld.BellEye.cs) · [Weak and armor resolution](Simulation/Combat/CoopWorld.ArrowHits.cs#L162) · [Returned volleys](Simulation/Combat/CoopWorld.Bullets.cs#L160) · [Health and interruption](Simulation/Combat/CoopWorld.Damage.cs)

## Bodies and pickups

| Contact or state | Reaction |
| --- | --- |
| Player × player, enemy × enemy | Pass through each other even in PvP. No same-side body block or stomp. This rule is independent of projectile friendly fire. |
| Player × enemy from side or below | Opposing bodies block movement, including during dodge. No automatic touch damage. A flyer patrol also stops against a player. |
| Descending player × enemy top, descending ground archer × player top | Crossing the top during body movement applies a stomp and bounces the stomper. Bypasses directional guard and dash. Flyers do not perform stomps during patrol. A platform push into another body can instead cause crush. |
| Grounded actor × active Jump Pad | Feet must lie over the pad. Eligible ground or coyote jump uses 900 fixed-point units/tick. The pad is reusable, prevents a normal dash-super from taking precedence and does not itself provide a floor. |
| Wingless player or archer × active Feather | First overlap consumes it globally. Gain an extra air jump, refreshed on grounding. A winged actor cannot consume another. Wings prevent normal player wall sliding. Player respawn removes wings without restoring the pickup. |
| Wave items before and after activation | Pads, Barriers and Feathers become available from their assigned wave onward. Prior pads and uncollected Feathers remain active. With waves disabled only wave index 0 is available. |
| Dead player | Inactive for 90 action ticks. Returns at the assigned start when opposing bodies allow. No normal spawn shield. Old projectiles remain in play. **Likely bug** — current moving terrain is not checked by the respawn gate. |
| Killing arrow × player, Archer, Armor Archer or Flying Eye | Body attaches, can pin to terrain and tracks the shaft even across wrap. The carrier stops hitting actors. Disabling that victim's corpse setting can therefore enable further hits. |
| Killing spear × player / non-boss enemy | Player attaches. Ground archers and Flying Eyes instead leave loose bodies and the spear pierces. |
| Killing ring, bullet, stomp, fall or crush | Loose body for enabled victims. Bell Eye normally uses its defeat animation without a physical corpse. |
| Pinned body × compatible collector | After 12 ticks of rest, touching the body or shaft grants one arrow or spear if space permits. This includes ground archers taking arrows. Early collection releases the body to fall. After fade the attachment clears without a visible drop. |
| Loose body, falling / resting | Can bounce and settle against body-blocking terrain and descend onto one-ways. Gravity resumes if support goes away. No dedicated platform attachment, damage, pickup, crusher trigger, pad boost, Feather consumption or projectile interception. |
| Fade or pool pressure | Default hold 30 ticks, fade 30. Loose bodies expire. A pool of 32 loose slots reuses the oldest if full. Attached bodies use separate shaft-indexed slots and can persist invisibly. |

[Actor collision and stomp](Simulation/Movement/CoopWorld.Collision.cs#L222) · [Pads and wings](Simulation/Movement/CoopWorld.Jump.cs) · [Respawn](Simulation/CoopWorld.cs) · [Corpse simulation](Simulation/Combat/CoopWorld.Corpses.cs) · [Visual fade](Source/Presentation/ArenaView.Corpses.cs) · [Corpse settings](Config/corpses.json)

## Order and verification

Order matters when more than one row applies. The simulation uses deterministic slot order, including when several actors can pick up the same object.

| Order | What resolves first |
| --- | --- |
| 1. Wave and actors | Wave checks and overlapping-spawn delays, possible intro early return, then players in slot order and enemies. Guard timing updates after each player's movement. A dash can destroy existing bullets during movement. |
| 2. Terrain | Path platforms, then crushers and falling platforms. Forced movement, damage and crush precede projectile movement. |
| 3. Arrow and spear | Resolve due pending hits and update resting shots, then 12 shared movement substeps. Each checks terrain before shaft clashes. Active spears check rings and bullets, ordinary arrows check rings and bullets, then recovery, guard, dash catch and tip hits. A guard can intercept before another actor's body is evaluated. |
| 4. Chakram | Per owner, check support or gravity, terrain, crusher lanes, bullets, breakable damage, bounce, owner recovery and other actors. A blocking surface ends that substep after actor contact. Otherwise check shafts then higher-slot rings. A shot can already have redirected a ring during step 3. |
| 5. Bullets | Expire, check current-position guard and dash, skip movement on birth tick, then test terrain, flying rings and active shafts before moving-point contacts. Player checks run by slot, then returned shots check enemies. |
| 6. Corpses | Follow carriers or advance loose body physics and fade lifetime. |

### Original v46 reproduction notes

The following observations predate the v47 changes. They are from temporary headless fixtures using `GameplayConfiguration.Current` and `CoopWorld.Step` with seeking disabled. They are reproduction notes, not additional committed tests. Coordinates are native pixels. Other rows are traced from the linked code and existing tests. The full cross-product of timing, overlapping contacts and custom tuning was not run.

| Fixture | Observed result |
| --- | --- |
| Block at (100, 80), size 20×40. Repeatedly inject fresh horizontal shots at Y = 100. | Arrow and spear each produced hit counts 1, 2, 3 and removal on the third. Three fresh rings each went from 6 to 5 with the block still at 0. Both bullet types vanished at 0 hits. A 30 px/s recoverable arrow still cracked it. |
| Same side approach to Glass, solids, moving platforms, falling platform and Crusher, then cross an Arrows-only lane. | Glass passed both shafts. Other surfaces stuck them. All bounced rings and destroyed bullets. Only shaft types warned the crusher, including a slow arrow. |
| Wall from X = 305 to 315. Peltast at X = 319.5 facing left, right-moving arrow at X = 304 and body-center height. Repeat with bullet and defender at X = 320. | Fresh guard changed ownership and reversed both shots across the wall. |
| Horizontal platform starts (265, 140), size 30×20, travel 65. Respawn at (320, 160) on action tick 90 or 91. | Tick 90 pushed the player to X = 344.5. Tick 91 left a tangible player at X = 320 inside the platform spanning 310–340. |
| One-way top at Y = 0. Downward arrow and bullet at Y = 239, speed 3 px/tick. Repeat 12/256 px lower. Ring center at Y = 235, speed 4 px/tick. | Exact steps stuck the arrow and destroyed the bullet. Fractional steps passed both. The ring crossed with all 6 energy. |
| Fly a ring into a slow arrow, a held non-ricochet arrow, then an arrow carrying a defeated Flying Eye in separate runs. | All three changed the arrow to clash ricochet and spent one ring energy. |
| Pin a Flying Eye to a wall. At body age 69 place a Bow user's feet 6 px above the body's center, beyond shaft overlap. | One pickup despite the body being fully transparent. |
| PvE guard returns a teammate's ring, then bring it back into its original owner's body. Place an Armor Archer over an active Feather separately. | The original owner died. The archer gained wings and removed the Feather. |

**Verification run.** DesktopVK built successfully and `--check-simulation` passed. `dotnet test Tower.sln --no-restore` passed 244 of 245 tests. The single failure was [the reference fingerprint check](Tests/Tower.Headless.Tests/ConfigurationTests.cs#L113) for `pve/world1/world1-2` (expected `D4B3C5FE…`, observed `C0E8DC18…`). No reference values were changed.

**Existing evidence.** [Arrow contacts](Tests/Tower.Headless.Tests/ArrowContactTests.cs) · [Peltast](Tests/Tower.Headless.Tests/PeltastTests.cs) · [Perfect Block](Tests/Tower.Headless.Tests/PerfectBlockTests.cs) · [Chakram](Tests/Tower.Headless.Tests/ChakramTests.cs) · [Chakram supports](Tests/Tower.Headless.Tests/ChakramPlatformTests.cs#L74) · [Archers](Tests/Tower.Headless.Tests/EnemyArcherTests.cs) · [Corpses](Tests/Tower.Headless.Tests/CorpseTests.cs) · [Terrain diagnostics](Source/Diagnostics/CoopDiagnostics.Terrain.cs) · [Arrow diagnostics](Source/Diagnostics/CoopDiagnostics.ArrowContacts.cs) · [Enemy diagnostics](Source/Diagnostics/CoopDiagnostics.Enemies.cs) · [Tick order](Simulation/CoopWorld.cs)

[Projectile regression tests](Tests/Tower.Headless.Tests/ProjectileInteractionTests.cs) cover the v47 changes and v46 playback. The original [support test](Tests/Tower.Headless.Tests/ChakramPlatformTests.cs#L74) still checks the exhausted ring’s release.
