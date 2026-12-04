# TreeClimb Procedural Pattern System, Encounter Director & Pattern Designer

## 1. Implementation Summary

TreeClimb now includes a data-driven procedural pattern planning layer built above the existing platform placement, reachability, movement-envelope, and encounter safety systems.

- **Architecture**: Separated pure-C# planning (`PatternData`, `PlannedSlot`, `PlannerContext`, `PatternReachability`, `PatternPlanner`, `EncounterDirector`) from GameObject instantiation in `PlatformGenerator`.
- **Pattern Library**: Implemented all 12 production archetypes (`Recovery`, `Staircase`, `VerticalLadder`, `Zigzag`, `BreakableRush`, `PrecisionClimb`, `HorizontalMovingChallenge`, `VerticalMovingChallenge`, `EnemyGauntlet`, `ShootingCorridor`, `PowerupAssisted`, `MixedChallenge`), designer-authored `Custom` sequences, and an opt-in experimental `BranchingRiskReward` route generator.
- **Encounter Director**: Coordinates pacing around existing `GameplayStage` thresholds with alternating ordinary traversal, challenges, and recovery sections, cooldowns, repetition decay, high-score length bonuses (50,000–200,000+), and strict mechanic eligibility checks.
- **Difficulty & Profile Integration**: Extended `GameplayProfile` (`patterns`) and `GameplayStage` (`patternSettings`) without modifying any existing serialized fields. Legacy profiles (`SandboxGameplay`, `Test`) deserialize with `patterns.enabled == false` and retain original generation behavior.
- **Pattern Designer**: Added a dedicated **Patterns** tab in `GameplayDesignerWindow` featuring pattern-only presets, global director controls, full pattern library editing, reorderable custom sequence authoring, a live interactive world-space **Visual Pattern Preview**, per-stage pattern pacing overrides, and a compact progression chart.
- **Runtime Debug & Practice Protection**: Added `PatternDebugOverlay` (`F9` in Editor/Development builds) and enriched `TreeClimbUI`'s debug stage readout. Any pattern-forcing or difficulty-altering debug override marks the run as Practice (`0` XP, no collectibles, no personal best updates).
- **Production Balancing**: Populated `DefaultGameplay.asset` with the `Balanced` pattern preset and stage pacing curve without changing player physics, rewards, scenery, or base stage values.

---

## 2. Technical Documentation

### Files Created
- [PatternData.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/Patterns/PatternData.cs): Serializable configuration classes (`PatternDefinition`, `PatternsTuning`, `StagePatternSettings`, `CustomPatternStep`, `PatternWeightOverride`), enums, and `PatternPresets` (`PatternsDisabled`, `Beginner`, `Balanced`, `Challenging`, `StressTest`).
- [PlannedSlot.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/Patterns/PlannedSlot.cs): Value-type slot/movement/interval structs (`PlannedPlatformSlot`, `MovementSpec`, `ReachableInterval`, `PlannedSequence`, `ActiveSlotRecord`, `PatternTelemetry` with incremental FNV-1a 64-bit `LayoutSignature`).
- [PlannerContext.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/Patterns/PlannerContext.cs): Read-only snapshot of player physics, branch/trunk geometry, enemy extents, and stage eligibility used identically by runtime planning, Editor previews, and headless verification.
- [PatternReachability.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/Patterns/PatternReachability.cs): Reachable landing interval calculation, conservative vs. phase-sampled timing reachability (`SampleMovingTransitionTiming`), swept movement envelope calculation, and overlap/enemy-safety checks.
- [PatternPlanner.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/Patterns/PatternPlanner.cs): Bounded sequence planner with reusable scratch buffers, per-archetype geometry/encounter orchestration, exit-feasibility verification, and multi-stage retry/relaxation/shortening fallbacks.
- [EncounterDirector.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/Patterns/EncounterDirector.cs): Score pacing curve, mechanic eligibility filtering, cooldown/repetition history, challenging-streak recovery scheduling, and debug overrides.
- [PatternDebugOverlay.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/Patterns/PatternDebugOverlay.cs): Editor/Development-build-only runtime diagnostic window (`F9`) distinguishing generated-ahead vs. player-traversed patterns and providing practice-only pattern forcing controls.
- [PatternPreviewRenderer.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Editor/PatternPreviewRenderer.cs): Interactive zoom/pan Editor preview calling the actual `PatternPlanner` with a local seed.
- [PatternDesignerTab.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Editor/PatternDesignerTab.cs): Patterns tab UI for `GameplayDesignerWindow`.
- [PlatformerPatternVerification.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Editor/PlatformerPatternVerification.cs): Automated headless verification, stress test, preset isolation/Undo checks, and Play Mode integration checks.

### Files Modified
- [GameplayProfile.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/GameplayProfile.cs): Added `GameplayStage.patternSettings` and `GameplayProfile.patterns`.
- [PlatformGenerator.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/PlatformGenerator.cs): Integrated `GenerateAheadWithPatterns`, `InstantiatePlannedSlot`, `SpawnExtrasForSlot`, `BuildExistingEnvelopeCache`, separate pattern RNG streams, cleanup of `activeSlotRecords`, `preferredEnemyNormalizedX` support in `TryPlaceEnemy`, and `#if UNITY_EDITOR || DEVELOPMENT_BUILD` debug hooks. Preserved original `GenerateAhead` path untouched when `!PatternsActive`.
- [GameManager.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/GameManager.cs): Marks runs as Practice when `platformGenerator.HasPatternDebugOverrides` or `RunProfile.patterns.enableExperimentalSkillAssist` is active; exposed `IsPractice` and `#if UNITY_EDITOR || DEVELOPMENT_BUILD` `ActivateDebugSkip()` cleanly.
- [TreeClimbUI.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Scripts/TreeClimbUI.cs): Added concise pattern coverage/status summary to the Pause Debug stage readout.
- [GameplayDesignerWindow.cs](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Editor/GameplayDesignerWindow.cs): Added the **Patterns** tab, per-stage **Pattern Pacing** controls, progression chart, overview pattern summary, and pattern validation warnings.
- [DefaultGameplay.asset](file:///d:/Unity/PlatformerMinigame/Assets/Prototypes/TreeClimb/Gameplay/DefaultGameplay.asset): Serialized `Balanced` production pattern library and stage pacing.

### Planning & Generation Data Flow
1. `PlatformGenerator.GenerateAhead` checks `PatternsActive`. When false, the original ordinary generator runs unchanged without touching pattern RNG streams.
2. When `PatternsActive` is true:
   - If `plannedQueue` contains validated slots, the next `PlannedPlatformSlot` is dequeued, re-checked against live `Blocked(sweptEnvelope)` with `minimumMovementClearance`, and instantiated via `InstantiatePlannedSlot` using the exact resolved `branchWidth` and `MovementSpec` (no post-validation width re-hashing).
   - When `plannedQueue` is empty, `EncounterDirector.TrySelectNextPattern` checks cooldowns, `minimumOrdinaryInterval`, stage pacing probability, mechanic eligibility, and debug overrides.
   - If selected and an ordinary lookahead (`hasPendingPosition`) is reserved, that reserved slot is committed first as a clean static bridge (`forceStaticBridge: true`) so lookahead reservations are never orphaned.
   - `PatternPlanner.PlanSequence` builds candidate slots, validates each slot's bounds, trunk attachment, swept-envelope non-overlap against `existingEnvelopeCache` + prior sequence slots, consecutive reachability (`PatternReachability.IsTransitionValid`), and exit feasibility above the final slot.
   - Failures follow a structured 5-step fallback: (1) randomized parameter retries up to `retryBudget` within `planningBudgetMs`, (2) geometry/travel relaxation (`isRelaxed`), (3) local moving-to-static slot fallback, (4) trimming to a validated prefix >= `max(2, minLength - 1)` when allowed, (5) aborting cleanly to ordinary generation with diagnostics recorded in `PatternTelemetry`.

### Determinism & Performance Considerations
- Separate `System.Random` streams seeded from `runSeed` (`patternSelectRandom`, `patternGeometryRandom`, `patternRetryRandom`) keep pattern choices decoupled from cosmetic effects and Editor previews.
- **Limitation**: In live gameplay, score-dependent difficulty stage transitions depend on actual player height/stomp actions; therefore a fixed seed guarantees identical layouts only for equivalent score progression inputs.
- Runtime planning uses reusable preallocated lists (`workingSlots`, `existingEnvelopeCache`, `activeSlotRecords`), zero speculative GameObject allocations, soft per-frame budget fallback (`planningBudgetMs = 2.5f`), and high-water pruning of `activeSlotRecords` alongside `Platforms` cleanup.

---

## 3. Designer Guide

- **Enable/Disable Patterns**: Open **Tree Climb > Gameplay Designer**, select a profile (e.g., `DefaultGameplay`), open the **Patterns** tab, and toggle **Enable Procedural Patterns** under **Global Pattern & Encounter Director Settings**. Unchecking it (or applying the **Patterns Disabled** preset) immediately restores pure ordinary generation.
- **Change Pattern Frequency & Pacing**:
  - Global multiplier: **Pattern Frequency Multiplier (x)** and **Min Ordinary Platforms Between Patterns** in the **Patterns** tab.
  - Per-stage pacing: Open the **Progression** tab, select a stage, and enable **Override Pattern Pacing** under **Pattern Pacing** to tune `Pattern Start Chance (%)`, `Recovery Preference (%)`, `Allowed Categories`, `Max Challenge Intensity`, `Length Scale`, `Geometry Scale`, and per-pattern weight multipliers. Click **Apply Default Pattern Pacing** to reset the curve.
- **Modify, Duplicate, or Reset Individual Patterns**: In the **Patterns** tab, select any entry in the **Pattern Library** dropdown to adjust General, Geometry, Platform, Encounter, or Advanced transition settings. Use **Duplicate Selected** to create a variant with an automatic unique ID, or **Reset to Default** to restore a built-in archetype.
- **Author a Custom Pattern**: Click **Add Custom Pattern**, then edit the **Custom Sequence Steps** list (`dX`, `dY`, `Width`, `Type`, `Axis`, `Encounter`, and X/Y jitter). Use `Up`/`Dn`/`Dup`/`Del` to arrange steps. Every custom step still passes reachability, trunk-attachment, and envelope safety validation at runtime.
- **Use Visual Pattern Preview**: Expand **Visual Pattern Preview** at the bottom of the **Patterns** tab. Adjust **Preview Seed** and **Preview Score**, drag to pan, scroll to zoom, and toggle Grid, Trunk, Envelopes, Reachability, and Path arrows.
- **Runtime Debug & Testing**: Press **`F9`** during Play Mode (in Editor or Development builds) to open **TreeClimb Pattern Diagnostics**:
  - Inspect **Ahead** (generating above camera) vs. **Traversed** (at player Y) pattern progress, coverage %, completed/aborted/retry/fallback counts, recent history, per-pattern counts, and `LayoutSignature`.
  - Use `<` / `>` + **Force Pattern**, **Repeat forced pattern**, **Force Recovery**, **Force Ordinary**, **Disable Patterns**, or **Gizmos** to isolate any sequence. All overrides mark the run as **Practice** so ranked high scores, XP, and collectibles are protected.

---

## 4. Verification Report

All automated checks were executed via Unity `6000.3.25f1` batchmode against `DefaultGameplay.asset` (Balanced preset) and legacy assets, plus Roslyn (`csc.dll`) C# 9.0 compilation checks for Editor, Release Player, and Editor assemblies. Logs are saved in [PatternVerificationReport.txt](file:///d:/Unity/PlatformerMinigame/Logs/PatternVerificationReport.txt) and [PatternPlayModeVerification.txt](file:///d:/Unity/PlatformerMinigame/Logs/PatternPlayModeVerification.txt).

### Measured Individual Pattern Results (25 seeds each)

| Pattern | Score Tested | Committed | Relaxed | Aborted | Avg Width (u) | Avg Gap (u) | Geometry Violations | Key Metric |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| `recovery` | 2,500 | 25/25 (100%) | 0 | 0 | 3.01 | 1.20 | 0 | Widened static branches |
| `staircase` | 1,000 | 25/25 (100%) | 0 | 0 | 2.63 | 1.19 | 0 | Sustained progression |
| `vertical_ladder` | 1,000 | 25/25 (100%) | 0 | 0 | 2.63 | 1.19 | 0 | Compact trunk column |
| `zigzag` | 2,500 | 25/25 (100%) | 0 | 0 | 2.63 | 1.35 | 0 | 106/106 direction reversals |
| `breakable_rush` | 5,000 | 25/25 (100%) | 0 | 0 | 2.63 | 1.48 | 0 | 73 breakable slots |
| `precision_climb` | 10,000 | 25/25 (100%) | 0 | 0 | 1.94 | 1.77 | 0 | Narrowed landing surfaces |
| `horizontal_moving` | 10,000 | 25/25 (100%) | 0 | 0 | 2.64 | 1.71 | 0 | 56 coordinated H movers |
| `vertical_moving` | 15,000 | 25/25 (100%) | 0 | 0 | 2.69 | 2.10 | 0 | 56 coordinated V movers |
| `enemy_gauntlet` | 20,000 | 25/25 (100%) | 0 | 0 | 2.97 | 2.13 | 0 | Wider combat branches |
| `shooting_corridor` | 25,000 | 25/25 (100%) | 0 | 0 | 2.87 | 2.42 | 0 | 48 spaced shooter requests |
| `powerup_assisted` | 5,000 | 25/25 (100%) | 0 | 0 | 2.75 | 1.52 | 0 | 25/25 eligible pickups |
| `mixed_challenge` | 35,000 | 25/25 (100%) | 0 | 0 | 2.37 | 2.76 | 0 | 7 movers + 62 breakables |
| `branching_risk_reward` (Exp.) | 10,000 | 25/25 (100%) | 0 | 0 | 2.60 | 1.68 | 0 | 14 non-overlapping opt. slots |
| `custom_pattern` | 0 | 25/25 (100%) | 0 | 0 | 2.63 | 1.63 | 0 | Custom steps validated |

### Multi-Seed & High-Score Stress Test (8 seeds x 12 score tiers from 0 to 200,000)
- **Total generated slots**: 7,680
- **Patterns started**: 731 | **Completed**: 701 (95.9%; remainder open at 80-slot boundary)
- **Aborted patterns**: 3 (0.41%) | **Placement retries**: 95 | **Ordinary fallbacks**: 3
- **Reachability / Bounds / Swept-Envelope Violations**: 0
- **Measured CPU planning time (Editor batchmode)**: 37.1 ms total (**4.84 ms per 1,000 slots**)
- **Pattern distribution**: `recovery`: 216, `staircase`: 92, `zigzag`: 80, `vertical_ladder`: 73, `breakable_rush`: 61, `precision_climb`: 45, `powerup_assisted`: 43, `horizontal_moving`: 37, `vertical_moving`: 26, `enemy_gauntlet`: 24, `shooting_corridor`: 20, `mixed_challenge`: 14
- **Determinism**: Seed `424242` produced identical `LayoutSignature` (`D753F7EE905D4838`) before and after interleaved Editor preview planning; seed `424243` produced `049337E3DEFF6758`.
- **Editor & Edge Cases**: All 5 presets verified to mutate pattern fields only (`player`/`platforms`/`enemies`/`powerups`/`rewards`/`advanced` JSON identical before/after); Undo/Redo and unique-ID duplication passed; all-disabled, all-zero-weights, and contradictory spacing/width settings degraded cleanly without errors.

### Play Mode Integration Verification (`RunBatchPlayModeVerification`)
- Patterns-disabled profile runs pure ordinary generation and reproduces identical fixed-seed platform positions.
- Forced `precision_climb` spawns pattern branches cleanly (`started=2, aborted=0`) with valid collider widths inside play bounds.
- Rapid `+10k` debug rocket skip continues generating platforms ahead with patterns active.
- Pattern debug forcing marks runs as Practice with `0` XP and `null` collectible rewards.
- Restart clears pattern queues, telemetry, and director state cleanly with zero TreeClimb Play Mode console errors (batchmode `UnityEditor.Search.SearchInit.IndexationOnStartup` startup log from Unity Search package excluded).

---

## 5. Limitations & Future Improvements

- **Verified vs. Approximate**: Moving-platform reachability in `TimingBased` and `Unrestricted` modes uses bounded 10-sample phase analysis (`SampleMovingTransitionTiming`) rather than a continuous physics trajectory solver; `Strict` mode uses full conservative analytical budgets.
- **Experimental Features (Disabled by Default)**:
  - `enableExperimentalBranching` (`BranchingRiskReward`): Places optional side routes checked against primary envelopes, disabled in production (`weight = 0`) until validated across longer manual playtesting sessions.
  - `enableExperimentalSkillAssist`: Gently boosts Recovery weighting when falling below `45%` of `deathFallDistance`; disabled by default and forces Practice mode if enabled.
- **Untested / Not Measured**:
  - Physical Android device frame-time profiling and APK touch/tilt playtesting were **not** performed (throughput was measured only in Windows Unity Editor batchmode).
  - Visual Pattern Preview uses a default `TrunkProfile` and ignores neighboring scene platforms; it is labeled as approximate in the Designer window.
  - Interactive manual inspection of `GameplayDesignerWindow` tabs in a live GUI Editor session and the existing standalone `PlatformerPlatformVerification` menu run were not separately executed outside the patterns-disabled parity and live Play Mode checks in `PlatformerPatternVerification`.
