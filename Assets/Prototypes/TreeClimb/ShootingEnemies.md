# Shooting enemies, projectiles and static knockback (part 3)

[Part 4 difficulty stages](EnemyDifficulty.md) replace the global enemy chance/weights/unlock fields described below. Individual shooting, projectile, stomp and knockback mechanics remain unchanged.

## Static knockback investigation and targeted change

The previous hit added a 2-unit horizontal impulse to whatever velocity the player already had. A player travelling toward the enemy at 6 units/s could therefore still travel toward it at 4 units/s after the hit. Steering suppression lasted only 0.12 seconds; after that, normal acceleration/deceleration quickly erased the small remaining displacement. The previous flat starting hit covered about 0.24 units during suppression, small relative to a 2.1-unit branch.

`PlayerController.TryApplyEnemyKnockback` now guarantees at least the configured outward speed, retaining any already-faster outward motion. The downward setting still subtracts from current Y velocity. A zero axis leaves that component unchanged, and zero strengths do not consume cooldown. Steering suppression is configurable per static enemy/generator. The supplied scene and static prefab use **6 horizontal, 4 downward, 0.2 seconds suppression**, retaining the **0.8-second** cooldown. Setup migrates only the former weak defaults, preserving deliberate custom/zero values.

One hit per continuous overlap and the shared static cooldown remain intact. Platform bounces are deliberately not blocked: a supporting branch may replace the downward hit with its normal recovery bounce, while the outward push remains protected from input. The obstacle never directly calls Game Over or dies from a stomp. No health, stun or damage framework was introduced.

## Shooting enemies and targeting

`PlatformEnemyType.Shooting` shares the existing lethal contact/stomp resolver. Only Moving uses independent movement; Shooting remains fixed relative to its supporting platform and inherits its motion once. The existing incoming collider bounds, relative velocities, top-crossing/foot-overlap test, one-bounce priority and guarded score award are reused without a second stomp classifier.

The focused `PlatformEnemyShooter` component handles attacks and ownership. It only advances its timer when its live owner and live/active player are in Playing state, unpaused, within range, and both visible in the game camera. Hidden/out-of-range time does not charge surprise shots. The default first shot waits five eligible seconds, and subsequent shots use the same interval. Pause preserves remaining time; Resume cannot reset or duplicate the shot, and no catch-up burst is generated.

Each shot captures the player's current world position and stores one constant direction/speed. It never homes. The muzzle is offset toward the target without placing a close-range shot beyond that target. No line-of-sight, navigation or advanced aiming system was added.

## Projectile physics and ownership

`EnemyProjectile` uses a kinematic Rigidbody2D and a small trigger box. Its world movement is independent of the owner/platform, under the stationary generator root. Triggers do not physically block against the source enemy or platform; only player contacts request the existing Game Over transition. A projectile cannot be stomped and never awards points. It marks itself spent before completion, preventing duplicate results.

A simultaneous valid stomp of the projectile's own enemy delegates to the same enemy resolver first. Defeating the owner immediately disables its damage/attacks and removes every owned shot. This preserves stomp priority without inventing a projectile stomp.

Owners track their live projectiles. Expiry, leaving the viewport/play bounds plus a small margin, player hit, owner defeat/disable, broken/cleaned supporting platform, Restart and Quit all remove projectiles and ownership references. Game Over also removes in-flight shots. Local pause freezes projectile movement and lifetime. There is no pooling or global projectile/event framework.

## Scoring, generation and fairness

A successful shooting-enemy stomp awards **100 bonus points once** through the unchanged enemy bonus score system. MaximumHeight, HeightScore, moving-enemy reward 50, final total score and XP tiers are unchanged. Cleanup, projectile hits, platform breaks and run resets have no kill-reward path.

Enemy generation gates remain static **1000**, moving **2000**, shooting **3000**, all editable. Locked/zero weights are excluded; no eligible enemy means no spawn. Overall chance stays **12%**. Existing static/moving weights **60/40** are preserved, and Shooting Weight starts at **20**. Type selection uses the existing separate enemy random stream. Ahead-generated enemies retain their original types.

Shooters use the existing safe placement process on one existing platform. They fit within the full platform/play bounds, follow moving-platform displacement, occupy the far side of the player's arrival and leave an achievable player-width landing strip. Powerup-bearing or otherwise invalid slots are skipped. No platforms are added or repositioned, and the position/spacing/progression/movement-envelope generation methods are unchanged.

## Inspector defaults and suggested tuning

Select **Platforms**:

| Group | Setting | Saved value |
| --- | --- | ---: |
| Enemy Generation | Overall Spawn Chance | 12% |
| Enemy Generation | Static / Moving / Shooting Unlock | 1000 / 2000 / 3000 |
| Enemy Generation | Static / Moving / Shooting Weight | 60 / 40 / 20 |
| Static Enemy | Knockback X / Y | 6 / 4 |
| Static Enemy | Steering Suppression / Cooldown | 0.2 / 0.8 s |
| Shooting Enemy | Fire Interval | 5 s |
| Shooting Enemy | Shooting Range | 7 u |
| Shooting Enemy | Projectile Speed | 3 u/s |
| Shooting Enemy | Projectile Lifetime | 6 s |
| Shooting Enemy | Projectile Size | 0.18 u square |
| Shooting Enemy | Stomp Bounce / Kill Reward | 12 / 100 |

These are moderate starting values for the current portrait layout. For a quick manual test, temporarily lower Shooting Unlock Score to 0, use Shooting Weight 1 with Static/Moving Weight 0 and Overall Chance 50-100%, then Replay. Keep the five-second interval when assessing fairness; a 0.5-second interval is useful only for a cleanup stress test. Restore saved defaults afterward. Existing Moving Enemy controls and tuning are preserved.

## Scripts, prefabs and assignments

New runtime scripts: `Scripts/PlatformEnemyShooter.cs`, `Scripts/EnemyProjectile.cs`.

Modified runtime: `PlatformEnemy.cs` adds Shooting classification, shooter defeat cleanup and configurable static suppression; `PlayerController.cs` makes the outward hit reliable; `PlatformGenerator.cs` adds shooting settings/eligible selection/configuration. GameManager, its Game Over transition, scoring and XP code are unchanged.

New prefabs: `ShootingEnemy.prefab` (orange square, shared contact component and shooter), `EnemyProjectile.prefab` (bright cyan square, trigger and kinematic body). The existing red StaticEnemy prefab is retuned; the purple MovingEnemy prefab and existing references remain.

Editor changes: `PlatformGeneratorEditor.cs`, `StaticEnemySetup.cs` and `PrototypeVerification.cs`; older enemy/platform/progression fixtures isolate their intended types and use the updated knockback expectations. New `Editor/PlatformerShootingEnemyVerification.cs` adds **Tree Climb > Verify Shooting Enemies** and participates in the full suite.

Both new prefab references are assigned in the supplied scene, and the shooting prefab references its projectile. **No manual assignments are required.** The existing **Tree Climb > Set Up Enemy Prefabs** command creates missing assets/references and migrates only old weak defaults without rebuilding the scene.

## Verification and limits

The focused suite passed **49 Play Mode checks**, including actual five-second cadence, constant aim, both moving-parent axes, active/range/visibility gates, pause-preserved timer/travel/lifetime, expiry/area/hit cleanup, one Game Over, shared stomps with 100-point rewards, simultaneous own-shot/stomp priority, invalid-contact deaths, owner/platform/run cleanup, 2999/3000 boundaries, safe placement, no extra platform rows and all three eligible weighted types. Evidence is under `Logs/ShootingEnemyReview` and `Logs/TreeClimbVerification.txt`.

Geometry retains the existing upright/unscaled gameplay assumptions. Trigger projectiles are tested at moderate configured speeds; arbitrary externally injected speeds/teleports beyond a collider per physics step are not a general swept collision solver. The camera gate is a simple visibility/range check and deliberately does not test line of sight. There is an available route/reaction window, not guaranteed immunity from poor steering. No physical Android testing is implied by Editor tests.

## Completed full-suite result

The completed full run passed **322 Play Mode checks**, with no console errors. This includes the prior 65-metre keyboard climb, static/moving-enemy behavior, both parent axes, the 49-check Part 3 physical coverage, powerups, platform generation/reachability, scoring/XP, controls, wrap, pause, replay/quit and the previous vertical-bounce regressions. A full-suite projectile travel measurement was given a fixed-step margin after its original threshold fell within one physics tick; the gameplay behavior was unchanged. Saved defaults are restored and audited. See `Logs/ShootingEnemyReview/FullVerification.txt`, `FocusedVerification.txt`, `SettingsAudit.txt`, `SceneChanges.diff` and `Result.txt`. Android was selected in the Editor; physical Android testing was not performed.
