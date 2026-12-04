# Static enemy foundation (part 1)

[Part 3](ShootingEnemies.md) updates the old 2/1.5 impulse defaults described below to guaranteed outward speed 6, downward change 4 and configurable 0.2-second steering suppression, while keeping one-hit contact/cooldown and non-lethal behavior.

The subsequent [moving-enemy iteration](MovingEnemies.md) adds Moving, stomp/lethal contact, score bonuses and 1000/2000 enemy unlocks. The static behavior below remains in place; the current setup command is Set Up Enemy Prefabs. Historical descriptions of future behavior refer to the Part 1 state.

## Replacement and structure

`Scripts/PlatformEnemy.cs` replaces the old patrol implementation in place, retaining its script GUID. There is one enemy implementation and one enemy/player collision entry point. No separate patrol enemy remains. The generator's obsolete Enemy Movement Speed field is removed.

The small shared component identifies `PlatformEnemyType.Static` and exposes `IsLethal`, `CanBeStomped` and `IsAlive`. Static is the only implemented type. It has no independent movement, death, stomp-kill, scoring, projectile or attack path. Future types can add focused movement/attack components while retaining the single collision entry point. No placeholder death/reward systems or inheritance framework were added.

New editor scripts: `Editor/StaticEnemySetup.cs` creates/assigns the simple prefab without rebuilding the scene; `Editor/PlatformerEnemyVerification.cs` adds focused physical checks. Runtime changes are confined to PlatformEnemy, PlayerController's enemy knockback method and guard, and PlatformGenerator's enemy settings/spawn helper. The existing platform generation algorithm is unchanged. The generator Inspector and existing verification scripts are updated for static behavior.

## Contact and knockback

The enemy's trigger-enter callback is the only owner of enemy/player interaction. It registers one contact episode per player; continuous overlap does not retrigger after the cooldown expires. A real exit is required before another hit. The player also has a shared enemy cooldown, preventing different nearby enemies from stacking hits. Disabling player simulation for pause does not restart the episode, and the player shifts its cooldown by the pause duration when resuming.

Knockback is a small horizontal impulse away from the obstacle and a configurable downward impulse. It adds to existing velocity rather than resetting the jump or boost. Horizontal steering is released after 0.12 seconds. Platform bouncing is not blocked during this interval. If both strengths are zero, the contact does not change velocity or consume a cooldown. A zero axis leaves that velocity component unchanged.

Static contact never calls Game Over, emits a result or awards points. Falling onto the trigger cannot kill the enemy or produce a stomp bounce; the supporting platform remains responsible for the existing automatic bounce. The normal maximum-fall death rule remains unchanged.

## Prefab and platform attachment

`StaticEnemy.prefab` is a red square using the existing square image, a 0.45 by 0.35 world-unit size, a trigger BoxCollider2D and PlatformEnemy. It has no independent Rigidbody, effector, animation, particles or sound.

The generator instantiates the prefab on an existing branch's top, keeps its full collider inside branch/play bounds and parents it while preserving world size. It therefore follows either moving-platform axis without independent updates. The trigger has no physical response against its supporting platform. Parenting automatically destroys it with broken/cleaned platforms and resets; no competing enemy lifetime manager is required. The existing first-few-jumps safety height is retained. A missing prefab or one wider than the available supporting surface is skipped safely.

## Inspector and assignments

Select **Platforms > Static Enemies**:

- **Static Enemy Prefab:** assigned to the supplied prefab.
- **Static Enemy Chance:** 12% saved default, using the existing spawn-chance field/API.
- **Horizontal Knockback:** 2 velocity units away from the enemy.
- **Vertical Knockback:** 1.5 velocity units downward.
- **Knockback Cooldown:** 0.8 seconds shared per player.

Generator settings configure each new spawned enemy. Replay applies edits to a fresh run. The prefab also exposes matching defaults for manually authored instances. The setup replaces the old large 9.3/13.4 velocity-reset hit values with these smaller impulses; unrelated scene settings, object references and UI text are preserved. No manual assignments are required in the supplied scene. The optional Tree Climb > Set Up Static Enemy command is safe to rerun and preserves assigned tuning.

## Verification and next iteration

Tree Climb > Verify Static Enemies runs focused Play Mode contact and lifetime checks. The complete Verify in Play Mode suite also includes them alongside controls, platform mechanics, score/XP, progression, pause and replay. Temporary high spawn settings are runtime-only and revert when Play Mode exits. Reports are written to `Logs/TreeClimbVerification.txt`; setup/serialization evidence is under `Logs/StaticEnemyReview`.

The next iteration must add lethal types and actual stomp/death/reward behavior. Their shared collision classification should use captured incoming relative movement and contact geometry, including parent movement, rather than only the player's post-solver world Y velocity. None of those future behaviors is enabled now. The current geometry assumes the existing upright, unscaled gameplay setup and the supplied centered square collider. Physical Android testing is separate from the Editor verification.

The completed full regression passed **218 Play Mode checks**, with Android selected and no console errors. This includes the 65-metre keyboard climb, both moving-parent axes, continuous/repeated/overlapping-enemy contact, zero knockback, pause cooldown, top-down non-stomp contact, normal platform bounce, break/cleanup/replay/quit, score/XP and controls. Saved spawn chance is restored to 12%; all non-enemy scene data and the generation placement/progression algorithm match the pre-change snapshot. Physical Android testing and a new APK build were not performed.
