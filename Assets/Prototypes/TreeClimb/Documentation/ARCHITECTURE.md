# TreeClimb Architecture

## 1. Runtime Subsystems & Ownership

| Subsystem | Primary Scripts | Responsibility |
| --- | --- | --- |
| **Game Lifecycle** | `Scripts/Core/GameManager.cs`, `GameplayProfile.cs`, `MobileFrameRate.cs` | Run start/restart/quit state transitions, active `GameplayProfile` binding, practice-run flagging, quality/pipeline hook lifecycle (`EnsureInitialized`, `ApplyActivePipelineSettings`, `RestorePipelineSettings`). |
| **Player & Camera** | `Scripts/Player/PlayerController.cs`, `Scripts/Player/CameraController.cs` | Vertical bounce, touch/keyboard/tilt input, screen wrapping, enemy bounce/knockback (`contactEnemies` scratch buffer, cached `defenceFilter`), spring/freeze/rocket states, and cached camera orthographic resizing. |
| **Platform Generation** | `Scripts/Platforms/PlatformGenerator.cs`, `PlatformerMovingPlatform.cs`, `PlatformerBreakablePlatform.cs`, `MovingBranchSocket.cs` | Streaming vertical branch generation/cleanup ahead of camera/rocket flight, `LiveBranchEntry` cache (avoids `GetComponent` in overlap/envelope/cleanup checks), pickup spawning, freeze timer, and enemy projectile pool ownership. |
| **Procedural Patterns** | `Scripts/Patterns/EncounterDirector.cs`, `PatternPlanner.cs`, `PatternReachability.cs`, `PatternData.cs`, `PlannedSlot.cs`, `PlannerContext.cs` | Score-paced encounter selection (`Recovery`, `Staircase`, `Vertical Ladder`, `Zigzag`, `Breakable Rush`, `Precision Climb`, `Horizontal Moving`, `Vertical Moving`, `Enemy Gauntlet`, `Shooting Corridor`, `Powerup Assisted`, `Mixed Challenge`, optional experimental branching & custom patterns), deterministic retry budget (no wall-clock stopwatch early exits), and zero-alloc lookahead slot queue. |
| **Enemies & Pooling** | `Scripts/Enemies/PlatformEnemy.cs`, `PlatformEnemyShooter.cs`, `EnemyProjectile.cs`, `EnemyProjectilePool.cs` | Static/moving/shooting patrol behaviors, anticipation cues, pooled projectiles (bounded stack, default capacity `24`), and `PlatformEnemy.Generation` ownership token for stale-owner cleanup on enemy disable/death/recycle. |
| **Scenery & Shader** | `Scripts/Environment/ClimbEnvironment.cs`, `SceneryAtmosphere.cs`, `SceneryProfile.cs`, `TrunkProfile.cs`, `Environment/TreeScenery.shader`, `SkyAtmosphere.cginc` | Altitude-banded forest/canopy/sky parallax strips, cached `Shader.PropertyToID` uniform IDs, GPU quality scaling (`_SceneryQuality`), and center-corridor early texture skip. |
| **Visual & Audio Boundaries** | `Scripts/Presentation/ClimbFeedback.cs`, `Scripts/Core/ClimbAudioEvents.cs` | Pooled floating score text (`scoreTextCache`), quality-scaled particle bursts (`Flecks`, prefabs under `Feedback/`), branch bend deformation, and 14 static zero-alloc gameplay events ready for FMOD/AudioSource listeners. |
| **Quality & Diagnostics** | `Scripts/Core/ClimbQualitySettings.cs`, `Scripts/Diagnostics/PerformanceMonitor.cs`, `ClimbProfilerMarkers.cs`, `FPSCounter.cs`, `Scripts/Patterns/PatternDebugOverlay.cs` | `Low`/`Medium`/`High` quality profiles (particle multiplier, branch bend toggle, shader quality tier, mobile URP `renderScale`), 18 `ProfilerMarker` scopes, 180-frame circular frame-time stats (Avg, Median, P95, P99, 1% Low), and on-device debug overlay. |
| **Progression & UI** | `Scripts/Progression/ClimbScores.cs`, `PlatformerCollectibleRewards.cs`, `PlatformerRunResult.cs`, `Scripts/UI/TreeClimbUI.cs`, `PlatformerSafeArea.cs`, `PlatformerTouchButton.cs` | Safe-area HUD, run results, persistent high scores, XP/collectible persistence (gated off during Practice runs). |
| **Playtesting & Balance Lab** | `Scripts/Playtesting/ClimbInputSources.cs`, `ClimbGhostModels.cs`, `ClimbGhostController.cs`, `ClimbPlaytestAgent.cs`, `ClimbAgentPerception.cs`, `ClimbTrajectoryPredictor.cs`, `ClimbHazardEvaluator.cs`, `ClimbTargetEvaluator.cs`, `ClimbMovementController.cs`, `ClimbAgentCalibrator.cs`, `ClimbGameplayAnalytics.cs`, `ClimbSimulationRunner.cs`, `Editor/BalanceLab/*` | Physical agent control via `PlayerController.ExternalInputSource`, multi-interception prediction, swept hazard checks, zero-GC beam search + MPC steering, cosmetic previous-run ghost, disjoint multi-seed calibration, failure/replay tooling, and Balance Lab (`PLAYTESTING.md`). Zero agent overhead when `ExternalInputSource == null`. |

## 2. Core Frame & Generation Flow

```text
GameManager (Start / RestartRun / QuitRun)
  ├─► ClimbQualitySettings.ApplyActivePipelineSettings()
  ├─► ClimbGhostController.EnsureOn(this)
  ├─► PlatformGenerator.ResetRun()
  │     ├─ Clears active branches/enemies/pickups & EnemyProjectilePool
  │     └─ Fills lookahead via EncounterDirector -> PatternPlanner (PlannerContext reused)
  ├─► FixedUpdate (Deterministic across 1x..8x simulation speeds):
  │     ├─ GameManager (-100): UpdateHeightScore, TickFreeze, StepGenerationAndCleanup, fall-death check
  │     ├─ PlayerController (0): input, wrap, velocity, enemy bounce/stomp -> ClimbAudioEvents
  │     ├─ PlatformEnemy / PlatformEnemyShooter / PlatformerBreakablePlatform
  │     ├─ CameraController.StepFixedFollow (when FixedFollowManagedExternally) & ClimbGhostController (25 Hz capture / playback)
  │     └─ ClimbSimulationRunner (+50): replay divergence, analytics, TriggerPendingStop
  ├─► Update:
  │     ├─ Pause/Skip input handling & TreeClimbUI / PerformanceMonitor refresh
  │     └─ ClimbSimulationRunner pending-stop handoff (Clean Update-phase run transition)
  └─► LateUpdate:
        ├─ CameraController (human 1x SmoothDamp follow when !FixedFollowManagedExternally)
        ├─ ClimbEnvironment (altitude bands & pooled strip materials)
        └─ ClimbFeedback (flecks/score popups; skips loop when idle)
```

## 3. Assembly & Future `.asmdef` Guidance

Currently all runtime scripts compile in `Assembly-CSharp` and editor scripts compile in `Assembly-CSharp-Editor`. Scene (`TreeClimb.unity`), prefabs, and `GameplayProfile` / `SceneryProfile` `.asset` files serialize `MonoScript` references pointing to `Assembly-CSharp`.

To introduce `.asmdef` assemblies safely in the future:
1. Keep runtime `.cs` scripts in a single `TreeClimb.Runtime.asmdef` and move GUIDs **only** via Unity's Asset Serialization / `.asmdef` migration with all scenes/prefabs/profiles re-saved afterward (never split types manually outside Unity).
2. Place `Editor/` scripts in `TreeClimb.Editor.asmdef` referencing `TreeClimb.Runtime`.
3. Re-run `RunBatchVerification` and `TreeClimbOptimizationVerification` after migration to confirm zero missing scripts (`0`) in `TreeClimb.unity` and all `16` prefabs.
