# Platform types and generation

This iteration extends the existing scene and Branch prefab in `Assets/Prototypes/TreeClimb`. The Branch prefab and authored starting branches remain static and unchanged. The generator adds one small behavior component to generated moving/breakable instances; no additional prefab references or dependencies are needed.

## Platform behavior

- **Static:** Original brown branch, one-way effector and normal automatic bounce, indefinitely reusable.
- **Moving:** Blue branch. PlatformerMovingPlatform moves a kinematic Rigidbody2D with MovePosition in FixedUpdate, with continuous collision detection and interpolation. It moves horizontally OR vertically and reverses at bounded endpoints. It does not parent or take control of the player. A frictionless platform material is created and disposed with the component. The existing one-way effector stays active.
- **Breakable:** Orange branch (`ApplyPlatformSprite` weathered tint distinction). PlayerController notifies PlatformerBreakablePlatform only after applying a valid bounce on a top-facing contact. It immediately disables that consumed branch's collider, plays a pre-break visual micro-shake and sag during Break Delay (when quality allows branch bend), preventing a second use, and destroys the visible branch and its child enemy/seed after Break Delay. Underside crossings and enemy/seed triggers never initiate a break. A zero delay is supported. Pending breaks stop at Game Over and are discarded by Replay/Quit.

## Breakable fairness validator & tiered progression

`BreakableFairnessValidator` (`Scripts/Patterns/BreakableFairnessValidator.cs`) enforces progressive breakable fairness across ordinary generation, procedural patterns, custom patterns, and pattern boundaries (`StrictEarly < 20k`, `Development 20k-35k`, `Challenge 35k-50k`, `Advanced > 50k`):
- **Strict Early (`< 20k`)**: Max `1` consecutive breakable, requires a guaranteed safe continuation (or direct bypass) within `earlyContinuationReserveRatio` (`0.78`) without relying on edge screen wraps or directly transitioning into a Moving platform, blocks enemies on Stage A breakables, and preserves Static entrance/exit anchors around breakable pattern boundaries.
- **Development (`20k-35k`) / Challenge (`35k-50k`) / Advanced (`> 50k`)**: Relaxes consecutively allowed breakables (`2`, `2`, `3`) and permits breakable-to-moving transitions from Challenge (`>= 35k`) upward while still preserving navigable routes. Verified across 20 controlled scenarios (`BreakableFairnessVerification.txt`) and `26,057` stress slots (`0` Stage A violations).

PlayerController compares vertical contact velocity relative to the moving surface, so an upward platform can catch a slowly falling player without suppressing the bounce. A same-physics-step guard prevents more than one bounce from a contact step. Keyboard, tilt, touch and wrapping code are retained.

Enemies are now static non-lethal obstacles, fixed in platform-local space. Both enemy and seed follow their platform. Static enemies use one-hit-per-contact knockback with a player-wide cooldown; seed collection is unchanged. See [the static enemy guide](StaticEnemies.md).

## Inspector settings

Select **Platforms** in the scene to edit PlatformGenerator:

| Setting | Default | Meaning |
| --- | ---: | --- |
| Static Platform Weight | 55 | Relative static selection weight |
| Moving Platform Weight | 20 | Relative moving selection weight |
| Breakable Platform Weight | 25 | Relative breakable selection weight |
| Horizontal Movement Chance | 0.5 | 0 = all vertical movers; 1 = all horizontal movers |
| Platform Movement Speed | 0.7 | Requested world units/second; generated speed is capped at 20% of normal bounce velocity |
| Horizontal / Vertical Travel | Preserved requests | Total distance between endpoints, independently adjustable; actual generated travel may be shorter |
| Platform Break Delay | 0.12 | Seconds the consumed branch stays visible after bounce |
| Moving/Breakable Platform Color | Blue/orange | Basic type distinction |
| Jump Height Safety | 0.88 | Fraction of the normal ballistic jump height allowed for a safe route step |
| Horizontal Reach Safety | 0.85 | Margin after reserving time for horizontal reversal |
| Minimum Platform Clearance | 0.2 | Minimum vertical empty space between full travel envelopes |

Existing vertical spacing, horizontal range, maximum horizontal step, ahead count, cleanup distance, enemy/seed chances, knockback and seed settings remain available. The scene now uses sparser spacing and meaningful horizontal offsets. See [current generation and progression settings](GenerationAndPause.md).

Weights are **relative weights before safety fallbacks**, not percentages of the final layout. All-zero weights produce static branches. A static branch always follows a breakable branch, even when Static Platform Weight is zero. A short visible section is not guaranteed to contain every selected type.

The Inspector now displays requested **total travel** between endpoints. Legacy half-range storage is preserved and converted for display; horizontal and vertical requests can be adjusted independently. See [vertical collisions and Inspector settings](VerticalPlatforms.md). The generator reduces it when needed for screen bounds, clearance and normal-jump reachability. Individual generated moving components show their actual range and axis in Play Mode. A moving-platform component added manually to an existing Branch instance also exposes its axis, speed, half-range and horizontal boundary.

## Reliable route and cleanup

The generator retains a sequential high-water spawn cursor. Every type replaces one shared slot, with positions computed before score-gated weighted type selection. There are no half-height special steps or forced static recovery rows. The route includes single-use breakables, so recovery after consuming one is not guaranteed. Score gates remain 500 for breakables and 2000 for movers by default. See [the current generation fix](SpecialGeneration.md) and [generation guide](GenerationAndPause.md).

Vertical moving ranges are reduced to preserve clearance and avoid large gaps at either movement extreme. Horizontal bounds include the entire branch width and its complete travel range. Existing starting branches are retained exactly as authored.

Cleanup remains based on PlayerController.HighestY. A moving branch is removed only after its highest possible top is below the cleanup cutoff, even if it is currently at the bottom of its travel. Destroyed breakable references are pruned safely and never regenerate below the spawn cursor. Attached objects share the parent's lifetime. Replay recreates both platform types with fresh movement phase, colliders, timers and children.

## Verification and integration

**Tree Climb > Verify Platform Types** runs focused Play Mode checks. **Tree Climb > Verify in Play Mode** runs the existing controls/UI/gameplay regression followed by those platform checks. Reports are written to `Logs/TreeClimbVerification.txt`. The latest combined run passed **199 checks**, with Android selected and no Play Mode console errors.

The platform checks exercise both axes and reversals, full-width bounds, underside crossings, normal and single-contact bounces, upward-moving catches, moving-parent seed collection and enemy knockback, fixed enemy attachment and bounds, valid break timing and child cleanup, 24 seeded layouts, upper-range cleanup, an actual mixed-platform keyboard climb and replay while a break is pending.

The existing integration methods, result events, score/XP, UI, camera and death condition are unchanged. New generator values can be set through the Inspector or the existing manager.platformGenerator reference before a run. The minigame still has no main-game dependencies, scene loading or persistence.

No manual scene/prefab references are required. Export the existing TreeClimb folder with dependencies; the new runtime scripts remain inside it and editor-only checks remain in its Editor folder.

Physical Android testing was not performed. Review tilt/touch comfort and performance with moving platforms on a device. The safety margins assume sensible movement/gravity/acceleration settings and the existing upright, unscaled gameplay coordinate system. Extreme low bounce strength, excessive wind, or arbitrary platform shapes/rotations may need balancing. The route guarantees available landing surfaces; it does not prevent a player from missing them or being knocked down by an enemy. Only an all-zero/all-locked weight configuration invokes the existing static fallback; breakables no longer force static successors.

Unity API reference: [Rigidbody2D.MovePosition](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Rigidbody2D.MovePosition.html).

## Script changes in this iteration

Modified runtime scripts: PlatformGenerator.cs, PlayerController.cs, PlatformEnemy.cs.
Created runtime scripts: PlatformerMovingPlatform.cs, PlatformerBreakablePlatform.cs.
Modified editor verification: PrototypeVerification.cs.
Created editor verification: PlatformerPlatformVerification.cs.
Scene: saved the new generator settings in TreeClimb.unity. No assets were moved and no additional prefab was required.
