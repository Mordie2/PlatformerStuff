# Vertical platform collision fix and Inspector guide

This is a targeted update to the existing TreeClimb scene and scripts. Player bounce strength, gravity, input, wrapping, scoring/XP, UI, pause and integration methods are retained.

## Investigation and likely cause

The four-second recording was reviewed frame by frame. The player repeatedly remains close to a blue moving branch instead of following a full normal jump arc. The simple stacked-platform reproduction already passed before the fix, so the exact recorded state was not deterministically reproduced. The existing implementation nevertheless had two concrete weaknesses relevant to that failure:

1. Landing validation compared the player's incoming velocity with the platform's **post-simulation Rigidbody velocity**, and also tested the player's velocity after the contact solver could change it. MovePosition's reported velocity is reset after a step; the captured trace shows zero platform Rigidbody velocity despite visible movement. This makes reversals and persistent contacts unreliable to classify.
2. OnCollisionStay2D could retry the same contact in later physics steps. The guard only prevented duplicate bounces within one step. The mover could also participate in contact resolution during the player's ascent before that callback rejected the contact.

No increase in bounce strength was used.

## Collision changes

PlatformerMovingPlatform now runs before the player's fixed step and records the planned displacement/velocity and starting top surface before MovePosition. PlayerController validates a descending contact from above against that incoming motion and gravity, instead of relying on velocities already modified by the solver. Consumed contacts remain gated until the contact exits; the existing same-step guard remains a secondary duplicate check.

Moving branches also apply pair-specific one-way filtering before physics: an ascending player, or a player whose feet are still below the top, passes through that branch. After a successful bounce the pair is released immediately. Collision eligibility is restored from descent and geometry, not a timed cooldown. Only the player/platform collider pair is affected; the platform remains available to its attached enemy and seed. Ignore state is restored/recomputed over disable, pause and restart.

The movement remains kinematic MovePosition, one axis at a time, with the existing triangle-wave endpoint reversal, speed caps, interpolation and one-way effector. New selected-object Scene gizmos show the actual runtime endpoints, or the configured endpoints in Edit Mode.

The generator continues checking complete motion envelopes for spacing, normal-jump reachability and cleanup. Your large requested range was already being shortened by generation; the raw 3.34 value did not imply a generated branch actually traveled 6.68 units. This update makes requested versus actual travel explicit.

## Inspector layout

Select **Platforms**. The same flat serialized fields are now drawn in lightweight foldout groups:

- References (player, camera, existing branch prefab, local manager)
- Layout & Spacing
- Platform Progression, including all three unlock scores and relative weights
- Moving Platforms
- Breakable Platforms
- Static Enemies
- Powerups
- Advanced Generation / Reachability

Labels use short names such as Min Y Gap, Max X Offset and Speed (u/s). Here, **u means world units**, s means seconds, and Travel means total endpoint-to-endpoint distance. Chance sliders display percentages (for example 18%), while retaining the original 0â€“1 serialized numbers. Spawn weights stay relative values and exclude locked types, as before.

The advanced tooltips explain the effects of increasing/decreasing each factor. Jump Height Factor increases maximum allowed gaps at the expense of headroom. Min Height Factor raises the preferred gap floor. X Reach Factor increases permitted lateral travel at the expense of steering margin. All still defer to the actual normal jump, movement envelopes and safe fallback route.

## Preserved settings and travel semantics

Every pre-existing serialized generator tuning value was compared before/after saving; none changed. Player/camera/prefab/manager references and player bounce 12 / gravity scale 3 were also checked. No nested settings classes or field renames were introduced, so existing data does not need FormerlySerializedAs mappings.

- Existing platformMovementDistance is still stored as its original **half-range**, preserving the scene value **3.34** and existing serialized data.
- The Horizontal Travel Inspector field displays twice that legacy value: **6.68 total**. Editing the displayed total converts back to the legacy half-range.
- The new separate vertical total-range field is initialized to **6.68**, preserving the old shared vertical request. It can now be adjusted independently.
- Existing moving-platform components also retain their movementDistance half-range data; their Inspector displays it as total Travel Range. The existing Configure method continues accepting half-range for caller compatibility.
- Your saved movement speed remains **0.25 u/s**. Spacing stays **1.8 / 2.15**, and unlock scores stay **0 / 500 / 2000**.

Generation may shorten requested travel to fit screen bounds, clearance and reachability. Select a generated moving branch during Play Mode to see **Actual Travel** and the cyan endpoint gizmos. Increasing the requested value above a safety cap does not silently overwrite your saved request or enlarge the generated envelope beyond that cap.

The serialization audit is `Logs/VerticalBounceReview/SerializationAudit.txt`; the pre-change generator block is stored beside it for comparison.

## Suggested initial test values

For visible motion, try **Speed 0.7 u/s**, **Horizontal Travel 1–2 u**, and **Vertical Travel 0.3–0.8 u**. These are recommendations only; your requested ranges stay saved. Use Horizontal Chance 0% to test vertical movers or 100% to test horizontal movers. For quick testing, temporarily lower Moving Unlock Score to 0, then restore 2000. Do not change the player's bounce/gravity to compensate.

## Verification and limits

Tree Climb > Verify Vertical Bounce runs the focused physical checks. The full Verify in Play Mode command also includes them after the existing game regression. The earlier collision-fix run passed **172 checks**, including six upward and six downward repeated landings, with Android selected and no Play Mode console errors. Checks cover stacked movers, full bounce separation, repeated landings in both directions, no invalid bounce when a faster mover overtakes an ascending player, independent travel settings, and safety clamping of the large legacy request. Landing traces are written under Logs/VerticalBounceReview.

The exact video state was not reproduced deterministically; these checks target the identified contact-lifecycle and incoming-motion weaknesses. Physical Android/device testing and a new APK build were not performed. Generated geometry still assumes the project's existing upright, unscaled gameplay setup; arbitrary manually placed overlapping platforms need sensible authoring.

Unity references: [Platform Effector 2D](https://docs.unity3d.com/6000.3/Documentation/Manual/2d-physics/effectors/platform-effector-2d-reference.html), [Physics2D.IgnoreCollision](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Physics2D.IgnoreCollision.html).

Modified runtime scripts: PlayerController.cs, PlatformerMovingPlatform.cs, PlatformGenerator.cs.
Modified editor verification: PrototypeVerification.cs.
Created editor scripts: PlatformGeneratorEditor.cs (also draws the moving-platform Inspector), PlatformerVerticalVerification.cs.
No manual scene or prefab references are required.

## Travel with shared generation positions

The later [special-generation fix](SpecialGeneration.md) supersedes the earlier travel-cap behavior. Travel no longer reduces row spacing or center offsets. The Inspector shows **H Travel Upper** and **V Travel Upper** (about 0.89 and 0.35 total units with the current spacing/physics), and each generated branch may have less Actual Travel to fit its neighbors and screen bounds. These are geometric budgets rather than a hidden fixed fraction of the request. Requested values remain saved.

Movement changes affect newly generated branches. Replay creates a fresh layout; existing branches keep their allocated spawn envelope. Smaller vertical motion is necessary when shared spawn gaps already use most of the normal jump height. Decreasing the shared gap or horizontal offset creates more room for motion and applies equally to all types. Vertical motion remains enabled. The collision and bounce fixes described above are unchanged.

The range regression measures real Rigidbody motion over complete cycles at several requested ranges, including extreme requests. Measurements are saved to `Logs/VerticalBounceReview/TravelRangeMeasurements.csv`; seeded checks validate both movement extremes of every consecutive slot.
