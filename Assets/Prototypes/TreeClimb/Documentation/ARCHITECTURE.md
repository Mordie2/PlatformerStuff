# TreeClimb Architecture

## 1. Runtime Subsystems & Ownership

| Subsystem | Primary Scripts | Responsibility |
| --- | --- | --- |
| **Game Lifecycle** | `Scripts/Core/GameManager.cs`, `GameplayProfile.cs`, `MobileFrameRate.cs` | Run start/restart/quit state transitions, active `GameplayProfile` binding, practice-run flagging, quality/pipeline hook lifecycle (`EnsureInitialized`, `ApplyActivePipelineSettings`, `RestorePipelineSettings`). |
| **Player & Camera** | `Scripts/Player/PlayerController.cs`, `Scripts/Player/CameraController.cs` | Vertical bounce, touch/keyboard/tilt input, screen wrapping, enemy bounce/knockback (`contactEnemies` scratch buffer, cached `defenceFilter`), spring/freeze/rocket states, and cached camera orthographic resizing. |
| **Platform Generation** | `Scripts/Platforms/PlatformGenerator.cs`, `PlatformerMovingPlatform.cs`, `PlatformerBreakablePlatform.cs`, `MovingBranchSocket.cs` | Streaming vertical branch generation/cleanup ahead of camera/rocket flight, `LiveBranchEntry` cache (avoids `GetComponent` in overlap/envelope/cleanup checks), pickup spawning, freeze timer, `BreakableFairnessValidator` integration, weathered breakable tint + micro-shake, and enemy projectile pool ownership. |
| **Procedural Patterns** | `Scripts/Patterns/EncounterDirector.cs`, `PatternPlanner.cs`, `PatternReachability.cs`, `BreakableFairnessValidator.cs`, `PatternData.cs`, `PlannedSlot.cs`, `PlannerContext.cs` | Score- and biome-paced encounter selection (`Recovery`..`MixedChallenge`, custom & branching), Sky-only `ShootingCorridor` gating, tiered breakable transition validation & Static boundary continuity, deterministic retry budget, and zero-alloc lookahead slot queue. |
| **Enemies & Pooling** | `Scripts/Enemies/PlatformEnemy.cs`, `PlatformEnemyShooter.cs`, `EnemyProjectile.cs`, `EnemyProjectilePool.cs` | Static/moving/shooting patrol behaviors, anticipation cues, lookahead shooter silence below `SkyEntryY`, pooled projectiles (bounded stack, default capacity `24`), and `PlatformEnemy.Generation` ownership token for stale-owner cleanup. |
| **Scenery & Biome Contract** | `Scripts/Environment/ClimbEnvironment.cs`, `ClimbBiomeProgression.cs`, `SceneryAtmosphere.cs`, `SceneryProfile.cs`, `TrunkProfile.cs`, `Shaders/TreeScenery.shader`, `BarkVariation.cs`, `ClimbEnvironment.Bark.cs`, `SkyAtmosphere.cginc` | Altitude-banded forest/canopy/sky parallax strips, shared `ClimbBiomeSnapshot` runtime contract (`LowerForest`/`UpperForest`/`Canopy`/`Sky`, `SkyEntryY`, `ShooterUnlockY`) without GPU/Editor coupling, cached `Shader.PropertyToID` IDs, and GPU quality scaling. |
| **Visual, Death Presentation & Audio** | `Scripts/Presentation/ClimbFeedback.cs`, `EnemyDeathCinematic.cs`, `ClimbDeathContext.cs`, `Scripts/Core/ClimbAudioEvents.cs` | Pooled floating score text (`scoreTextCache`), quality-scaled particle bursts (`Flecks`, including 4 unscaled `Death*.prefab` bursts), branch bend deformation, 4-phase death presentation with authoritative `ClimbDeathContext` capture & safe-area banner, and zero-alloc `ClimbAudioEvents` (including `OnDeathImpact`, `OnDeathCauseRevealed`, `OnDeathResultsPresented`). |
| **Quality & Diagnostics** | `Scripts/Core/ClimbQualitySettings.cs`, `Scripts/Diagnostics/PerformanceMonitor.cs`, `ClimbProfilerMarkers.cs`, `FPSCounter.cs`, `Scripts/Patterns/PatternDebugOverlay.cs` | `Low`/`Medium`/`High` quality profiles (particle multiplier, branch bend toggle, shader quality tier, mobile URP `renderScale`), 18 `ProfilerMarker` scopes, 180-frame circular frame-time stats (Avg, Median, P95, P99, 1% Low), and on-device debug overlay. |
| **Progression & UI** | `Scripts/Progression/ClimbScores.cs`, `PlatformerCollectibleRewards.cs`, `PlatformerRunResult.cs`, `Scripts/UI/TreeClimbUI.cs`, `PlatformerSafeArea.cs`, `PlatformerTouchButton.cs` | Safe-area HUD, run results retaining persistent `Death summary` explanation even after skip/reduced-motion/fall, persistent high scores, XP/collectible persistence (gated off during Practice runs). |
| **Playtesting & Balance Lab** | `Scripts/Playtesting/ClimbInputSources.cs`, `ClimbGhostModels.cs`, `ClimbGhostController.cs`, `ClimbPlaytestAgent.cs`, `ClimbAgentPerception.cs`, `ClimbTrajectoryPredictor.cs`, `ClimbHazardEvaluator.cs`, `ClimbTargetEvaluator.cs`, `ClimbMovementController.cs`, `ClimbAgentCalibrator.cs`, `ClimbGameplayAnalytics.cs`, `ClimbSimulationRunner.cs`, `Editor/BalanceLab/*` | Physical agent control via `PlayerController.ExternalInputSource`, multi-interception prediction, swept hazard checks, zero-GC beam search + MPC steering, cosmetic previous-run ghost, disjoint multi-seed calibration, failure/replay tooling, and Balance Lab (`PLAYTESTING.md`). Zero agent overhead when `ExternalInputSource == null`. |

## 2. Core Frame & Generation Flow

```text
GameManager (Start / RestartRun / QuitRun / GameOver)
  ├─► ClimbQualitySettings.ApplyActivePipelineSettings()
  ├─► ClimbGhostController.EnsureOn(this)
  ├─► GameOver -> ClimbDeathContext.Capture(...) BEFORE cleanup -> EnemyDeathCinematic.Begin (when eligible)
  ├─► PlatformGenerator.ResetRun()
  │     ├─ Clears active branches/enemies/pickups & EnemyProjectilePool
  │     └─ Fills lookahead via EncounterDirector -> PatternPlanner (ClimbBiomeSnapshot + BreakableFairnessValidator)
  ├─► FixedUpdate (Deterministic across 1x..8x simulation speeds):
  │     ├─ GameManager (-100): UpdateHeightScore, TickFreeze, StepGenerationAndCleanup, fall-death check
  │     ├─ PlayerController (0): input, wrap, velocity, enemy bounce/stomp -> ClimbAudioEvents
  │     ├─ PlatformEnemy / PlatformEnemyShooter (gated below SkyEntryY) / PlatformerBreakablePlatform (micro-shake)
  │     ├─ CameraController.StepFixedFollow (when FixedFollowManagedExternally) & ClimbGhostController (25 Hz capture / playback)
  │     └─ ClimbSimulationRunner (+50): replay divergence, analytics, TriggerPendingStop
  ├─► Update:
  │     ├─ Pause/Skip input handling & TreeClimbUI (HUD score + Death summary) / PerformanceMonitor refresh
  │     └─ ClimbSimulationRunner pending-stop handoff (Clean Update-phase run transition)
  └─► LateUpdate:
        ├─ EnemyDeathCinematic.Advance (clamped unscaled delta phases A-D + safe-area banner)
        ├─ CameraController (human 1x SmoothDamp follow when !FixedFollowManagedExternally)
        ├─ ClimbEnvironment (altitude bands & pooled strip materials)
        └─ ClimbFeedback (unscaled death flecks/shake + pooled gameplay flecks/score popups)
```

## 3. Assembly & Future `.asmdef` Guidance

Currently all runtime scripts compile in `Assembly-CSharp` and editor scripts compile in `Assembly-CSharp-Editor`. Scene (`TreeClimb.unity`), prefabs, and `GameplayProfile` / `SceneryProfile` `.asset` files serialize `MonoScript` references pointing to `Assembly-CSharp`.

To introduce `.asmdef` assemblies safely in the future:
1. Keep runtime `.cs` scripts in a single `TreeClimb.Runtime.asmdef` and move GUIDs **only** via Unity's Asset Serialization / `.asmdef` migration with all scenes/prefabs/profiles re-saved afterward (never split types manually outside Unity).
2. Place `Editor/` scripts in `TreeClimb.Editor.asmdef` referencing `TreeClimb.Runtime`.
3. Re-run `RunBatchVerification` and `TreeClimbOptimizationVerification` after migration to confirm zero missing scripts (`0`) in `TreeClimb.unity` and all `16` prefabs.
