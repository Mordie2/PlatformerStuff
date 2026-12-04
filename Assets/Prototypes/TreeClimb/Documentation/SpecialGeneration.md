# Shared special-platform generation

## Cause

The generator already had one Instantiate call per loop iteration. The crowding came from type-dependent placement: breakables and their forced static successors used half the normal gap, and movers could reduce gaps/center offsets to reserve travel. The camera-height loop therefore generated more rows when specials were eligible. No duplicate generator component, extra prefab branch children or second procedural spawn pass was found. The two authored starting branches remain fixed and are copied once per run into the active layout; inactive runtime templates are not additional playable platforms.

## Current sequence

1. Calculate the next initial position using shared minimum/maximum Y spacing, X offsets, spawn range, normal bounce and wrap-aware steering rules.
2. Check current score and sample only eligible weights.
3. Spawn exactly one static, moving or breakable branch in that slot.
4. Configure its existing mechanic, extras and color, then advance the cursor once.

A separate random stream handles type/axis/extras selection. With the same nonzero seed and spacing settings, changing types, unlocks, weights or extras leaves initial positions and generated count unchanged. One planned position ahead provides the next neighbor for motion validation; that lookahead is a position only, not an instantiated branch. Existing ahead-generation and high-water cleanup remain.

## Motion and breakables

Movement is fitted after placement. The preceding branch's complete envelope, next planned position, normal-jump steering budget, platform thickness, clearance and full-width screen bounds limit travel. The supported destination landing strip includes the player's full width plus a 0.05-unit edge inset. The outgoing budget reserves space for the next mover. Branches are not moved closer together to meet a travel request.

Vertical movement remains active but its range can be small when initial gaps use most of the normal jump height. Horizontal movement can also be reduced near a wall or a demanding jump. H/V Travel Upper are upper bounds; select a live mover for Actual Travel and endpoint gizmos. Requests remain saved, and Replay applies edits to fresh branches. Extreme incompatible spacing/physics settings still require balancing; the existing upright gameplay coordinate system is assumed.

Breakables now occupy ordinary slots and retain their single-use bounce, break delay and cleanup behavior. They no longer force a static successor or promise a permanent route that bypasses every consumed branch. The player must continue along the consecutive upward path.

## Inspector

- **Layout & Spacing:** Min/Max Y Gap, Min/Max X Offset, X Spawn Range, Direction Bias, Platforms Ahead, Ahead Distance and Cleanup Below Max apply to every type.
- **Platform Progression:** unlock scores remain static 0, breakable 500 and moving 2000; weights remain 55/25/20. Locked weights are excluded, and existing all-zero/all-locked static fallback remains.
- **Moving Platforms:** axis chance, speed and requested total H/V travel; actual motion is fitted to each slot without changing its initial position.
- **Advanced Generation / Reachability:** normal-jump safety factors, clearance, seed and **Show Generation Debug**. Debugging defaults off and logs index, type, initial position and delta Y.

## Files and verification

Runtime changes are confined to `Scripts/PlatformGenerator.cs`. `Editor/PlatformGeneratorEditor.cs` exposes debugging and explains shared spacing/local movement budgets. `Editor/PlatformerPlatformVerification.cs` checks identical positions/counts across static, breakable, horizontal, vertical and mixed profiles (including extras), no duplicate updates, logged data, seeded consecutive reachability and a mixed keyboard climb using breakables. `Editor/PlatformerVerticalVerification.cs` measures fitted motion while retaining the collision regressions.

Evidence is written to `Logs/SpecialGenerationReview/SharedSequence.csv`, `GenerationDebug.txt`, `Logs/VerticalBounceReview/TravelRangeMeasurements.csv` and `Logs/TreeClimbVerification.txt`. Scene settings and references are audited against the pre-change snapshot. No player, scoring/XP, input, pause, UI, integration, enemy, powerup or collision script changes are required.

The completed full run passed **199 Play Mode checks** with no console errors, including all five distribution profiles, 24 reachability seeds, a mixed keyboard climb, score boundaries, replay/quit, pause and prior vertical-bounce fixtures. Android remained selected; no new APK or physical-device test was performed. Saved scene settings/references are byte-for-byte unchanged. See `Logs/SpecialGenerationReview/Result.txt` for measured counts and gap ranges.
