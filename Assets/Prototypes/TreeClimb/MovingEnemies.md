# Moving enemies, stomps and enemy score (part 2)

The following [Part 3 iteration](ShootingEnemies.md) adds shooting/projectiles and stronger static knockback. Its shared stomp, moving behavior and 50-point moving reward remain based on this implementation; historical statements about types refer to Part 2.

## Existing foundation

Before extending the implementation, the existing static-enemy suite passed 22 Play Mode checks. The original result is preserved in `Logs/MovingEnemyReview/StaticBaseline.txt`. Static contact still uses one hit per overlap plus the shared, pause-aware player cooldown. Static enemies remain non-lethal and cannot be stomped. Their prefab reference, spawn chance and knockback tuning are retained.

## Scripts and motion

`Scripts/PlatformEnemy.cs` now supports Static and Moving. A moving enemy uses one axis, a triangle-wave reversal and platform-local offsets converted from world-unit distances. Horizontal Travel is total endpoint distance; Vertical Travel is total rise above the starting surface. Vertical movement never goes below the supporting platform. The enemy has no independent Rigidbody: parent movement is applied once by parenting, and its predicted world velocity is the sum of its own relative displacement and the parent mover's recorded physics displacement. Both are captured before physics, without depending on rendered interpolation.

`Scripts/PlayerController.cs` captures its incoming collider bounds/velocity after wrapping and before physics. One bounce writer serves normal platform landings and enemy stomps. A stomp has priority over a platform bounce in the same fixed step, with one bounce count and an independently configurable strength. A stored boost is retained for the next platform bounce. Supporting-platform callbacks delegate overlapping lethal enemies to the same enemy contact resolver before attempting a normal bounce.

## Contact classification and lifetime

The shared enemy resolver handles trigger entry/stay and the supporting-platform delegation. A moving-enemy stomp requires a live player/enemy in Playing state, feet initially above the enemy's upper surface, downward relative velocity, and lower-foot horizontal overlap at the time those feet cross the moving top during the physics step. Incoming motion includes the platform and enemy's own motion. Side/bottom/late-corner entry or relative separation is lethal; static cooldown never masks that result.

On a stomp, the enemy is marked dead and its trigger disabled before bouncing or awarding score. Deferred destruction cannot cause duplicate rewards or damage. Other lethal contacts call the same guarded `GameManager.GameOver()` transition used by maximum-fall death. The player is stopped and the existing result/XP event is emitted once. Pause prevents movement/contact resolution; replay and quit destroy enemies with their parent platforms. Non-stomp removal has no score path.

## Scoring

`Scripts/GameManager.cs` separates HeightScore from EnemyBonusScore. Total Score is their sum. A stomp adds the configured nonnegative reward once, leaving MaximumHeight and HeightScore independent. Normal height scoring remains based on rising above the previous maximum. The existing HUD, unlock checks, final result, XP tiers and integration events use total Score. Restart and Quit reset both score components. Fall death and lethal contact share one completion implementation.

## Spawning and Inspector

`Scripts/PlatformGenerator.cs` retains its existing platform position/spacing/type algorithm. Its enemy helper chooses only unlocked enemy types using relative enemy weights, with a separate random stream for enemy type and axis. Zero or locked enemy weights produce no enemy. The existing overall chance controls candidates; invalid placement can reduce the final observed frequency.

Saved defaults under **Platforms**:

| Group | Setting | Value |
| --- | --- | ---: |
| Enemy Generation | Overall Spawn Chance | 12% |
| Enemy Generation | Static / Moving Unlock Score | 1000 / 2000 |
| Enemy Generation | Static / Moving Weight | 60 / 40 |
| Enemy Generation | Horizontal Movement Chance | 50% |
| Static Enemy | Knockback X / Y / Cooldown | existing 2 / 1.5 / 0.8 s |
| Moving Enemy | Movement Speed | 0.6 u/s |
| Moving Enemy | Horizontal / Vertical Travel | 0.6 / 0.6 u |
| Moving Enemy | Stomp Bounce / Kill Reward | 12 / 50 |

Moving enemies occupy the far side of the player's arrival and retain an always-clear landing strip at least the player's full width plus a margin. Complete horizontal sweeps fit within the branch/play bounds. Vertical sweeps fit beneath the next row's conservative motion envelope. The safe landing strip must remain normally reachable from the preceding row; otherwise the enemy is skipped. Moving enemies are also skipped on powerup-bearing branches, avoiding a lethal sweep through a seed. At most one enemy is placed per branch. No platforms are added or repositioned for enemies.

## Prefabs, setup and verification

The supplied static enemy stays red; `MovingEnemy.prefab` is purple and uses the same basic square geometry/trigger structure. `Editor/StaticEnemySetup.cs` now creates/assigns both prefabs through **Tree Climb > Set Up Enemy Prefabs** while preserving existing tuning. No manual assignments are needed in the supplied scene. `Editor/PlatformGeneratorEditor.cs` exposes Enemy Generation, Static Enemy and Moving Enemy groups.

The new `Editor/PlatformerMovingEnemyVerification.cs` provides **Verify Moving Enemies** and joins the complete Play Mode suite through `PrototypeVerification.cs`. Existing static/platform/progression fixtures temporarily unlock only their intended enemy type; saved GDD thresholds are restored on exiting Play Mode. Test evidence is under `Logs/MovingEnemyReview` and `Logs/TreeClimbVerification.txt`.

For an immediate manual test, temporarily set both enemy unlock scores to 0, spawn chance to 50-100%, moving weight to 1 and static weight to 0; use speed 0.6, travel 0.4, stomp strength 14 and reward 50, then Replay. Restore saved generation settings afterward.

## Limits

Only static and moving enemies are implemented; there are no shooting enemies or projectiles. Geometry assumes the existing upright, unscaled gameplay coordinate system and centered square colliders. Trigger detection is intended for supported gameplay speeds; enemy displacement is capped to half its smaller collider dimension per physics step. Arbitrary teleports/extreme externally injected player speeds are not continuous collision detection. Enemy placement preserves an available route, not immunity from poor steering or another obstacle. Physical Android testing is not implied by Editor Play Mode results.

## Completed result

The full run passed **275 Play Mode checks** with no console errors. The focused physical cases include an upward-moving player descending relative to a rising enemy, successful and lethal wrap contacts, corner rejection, simultaneous duplicate-trigger/platform contact with one stomp and no consumed breakable, boost preservation, both parent axes, pause, generation sweeps and cleanup without rewards. The existing 65-metre climb and all controls, score/XP, progression, replay, pause and vertical-platform collision regressions also passed. Saved scene content is unchanged apart from the new enemy fields; defaults and static tuning are restored. See `Logs/MovingEnemyReview/FullVerification.txt`, `Result.txt`, `SettingsAudit.txt` and `SceneChanges.diff`. Android was selected, but no device test or new APK build was performed.

Modified runtime scripts: `PlatformEnemy.cs`, `PlayerController.cs`, `GameManager.cs`, `PlatformGenerator.cs`. Modified editor scripts: `PlatformGeneratorEditor.cs`, `StaticEnemySetup.cs`, `PrototypeVerification.cs`, `PlatformerEnemyVerification.cs`, `PlatformerPlatformVerification.cs`, `PlatformerProgressionVerification.cs`. New script: `Editor/PlatformerMovingEnemyVerification.cs`. New asset: `MovingEnemy.prefab`; the existing scene gains its prefab reference and enemy-generation tuning. Existing static prefab and platform/player/UI references are preserved.
