# TreeClimb Project Map

Root folder: `Assets/Prototypes/TreeClimb/` (scene entrypoint: `TreeClimb.unity`).

## 1. Code Organization

### `Scripts/` (`Assembly-CSharp`)
- `Scripts/Core/`: `GameManager.cs`, `GameplayProfile.cs`, `MobileFrameRate.cs`, `PlatformerEventSystemScope.cs`, `ClimbQualitySettings.cs`, `ClimbAudioEvents.cs`
- `Scripts/Player/`: `PlayerController.cs`, `CameraController.cs`
- `Scripts/Platforms/`: `PlatformGenerator.cs`, `PlatformerMovingPlatform.cs`, `PlatformerBreakablePlatform.cs`, `MovingBranchSocket.cs`
- `Scripts/Patterns/`: `EncounterDirector.cs`, `PatternPlanner.cs`, `PatternReachability.cs`, `BreakableFairnessValidator.cs`, `PatternData.cs`, `PlannedSlot.cs`, `PlannerContext.cs`, `PatternDebugOverlay.cs`
- `Scripts/Enemies/`: `PlatformEnemy.cs`, `PlatformEnemyShooter.cs`, `EnemyDifficultyStage.cs`, `EnemyProjectile.cs`, `EnemyProjectilePool.cs`
- `Scripts/Powerups/`: `LeafPowerup.cs`
- `Scripts/Progression/`: `ClimbScores.cs`, `PlatformerCollectibleRewards.cs`, `PlatformerRunResult.cs`
- `Scripts/Environment/`: `ClimbEnvironment.cs`, `ClimbBiomeProgression.cs`, `SceneryAtmosphere.cs`, `SceneryProfile.cs`, `TrunkProfile.cs`
- `Scripts/Presentation/`: `ClimbFeedback.cs`, `EnemyDeathCinematic.cs`, `ClimbDeathContext.cs`
- `Scripts/UI/`: `TreeClimbUI.cs`, `PlatformerSafeArea.cs`, `PlatformerTouchButton.cs`
- `Scripts/Diagnostics/`: `ClimbProfilerMarkers.cs`, `PerformanceMonitor.cs`, `FPSCounter.cs`
- `Scripts/Playtesting/`: `ClimbInputSources.cs`, `ClimbAgentProfile.cs`, `ClimbAgentPerception.cs`, `ClimbTrajectoryPredictor.cs`, `ClimbHazardEvaluator.cs`, `ClimbTargetEvaluator.cs`, `ClimbMovementController.cs`, `ClimbPlaytestAgent.cs`, `ClimbAgentDebugVisualizer.cs`, `ClimbSpectatorOverlay.cs`, `ClimbGhostModels.cs`, `ClimbGhostController.cs`, `ClimbAnalyticsModels.cs`, `ClimbFailureClassifier.cs`, `ClimbStatistics.cs`, `ClimbBalanceRecommender.cs`, `ClimbGameplayAnalytics.cs`, `ClimbRunRecorder.cs`, `ClimbReplayController.cs`, `ClimbScenarioDefinition.cs`, `ClimbDataExporter.cs`, `ClimbSimulationRunner.cs`, `ClimbDefectDiscovery.cs`, `ClimbAgentCalibrator.cs`

### `Editor/` (`Assembly-CSharp-Editor`)
- `Editor/GameplayDesigner/`: `GameplayDesignerWindow.cs`, `PatternDesignerTab.cs`, `PatternPreviewRenderer.cs`
- `Editor/SceneryDesigner/`: `SceneryViewWindow.cs`, `ClimbEnvironmentSaveHandler.cs`, `TreeSceneryShaderGUI.cs`
- `Editor/Inspectors/`: `PlatformGeneratorEditor.cs`, `PlatformEnemyShooterEditor.cs`, `ClimbEnvironmentEditor.cs`, `EnemyDifficultyStageDrawer.cs`
- `Editor/Setup/`: `PrototypeSetup.cs`, `PlatformerMobileSetup.cs`, `StaticEnemySetup.cs`, `EnemyDifficultySetup.cs`
- `Editor/BalanceLab/`: `ClimbBalanceLabWindow.cs`, `BalanceLabCharts.cs`, `BalanceLabOverviewTab.cs`, `BalanceLabSpectatorTab.cs`, `BalanceLabAgentDesignerTab.cs`, `BalanceLabExperimentTab.cs`, `BalanceLabAnalyticsTab.cs`, `BalanceLabFailureReplayTab.cs`, `ClimbAgentProfileAssets.cs`
- `Editor/Verification/`:
  - Balance, presentation, biome & fairness: `ClimbGameplayBalanceVerification.cs`, `ClimbBalanceScenariosVerification.cs`, `EnemyDeathCinematicVerification.cs`
  - Playtesting, patterns & optimization: `ClimbPlaytestVerification.cs`, `ClimbAdvancedVerification.cs`, `PlatformerPatternVerification.cs`, `TreeClimbOptimizationVerification.cs`
  - Feature suites: `PrototypeVerification.cs`, `PlatformerPlatformVerification.cs`, `PlatformerVerticalVerification.cs`, `PlatformerEnemyVerification.cs`, `PlatformerMovingEnemyVerification.cs`, `PlatformerShootingEnemyVerification.cs`, `PlatformerEnemyDifficultyVerification.cs`, `EnemyDifficultyBuildVerification.cs`, `EnemyVerificationSettings.cs`, `PlatformerProgressionVerification.cs`, `ForestVerification.cs`

## 2. Content & Prefabs

- **Scene & Root Prefabs**: `TreeClimb.unity`, `Branch.prefab`, `StaticEnemy.prefab`, `MovingEnemy.prefab`, `ShootingEnemy.prefab`, `EnemyProjectile.prefab`, `Square.png`, `FlatSprite.mat`
- **`Gameplay/`**: `DefaultGameplay.asset` (updated balanced profile, GUID `cdd4170e29524cc184650ae39040f3bc`), `BaselineOriginalGameplay.asset` (pre-balance baseline snapshot), `Candidates/` (`CandidateB_StrictEarlyFairness.asset`, `CandidateC_GradualFairness.asset`, `CandidateD_ConservativeBreakables.asset`), `SandboxGameplay.asset`, `Test.asset`
- **`Playtesting/Agents/`**: `Beginner.asset`, `Intermediate.asset`, `Advanced.asset`, `Expert.asset`, `Calibrated_Expert.asset`, `EliteHumanLike.asset`, `EliteAnalytical.asset`, `Oracle.asset`, `Cautious.asset`, `Speedrunner.asset`, `EnemyHunter.asset`, `PowerupCollector.asset`, `RiskTaker.asset`, `RandomizedNovice.asset`
- **`Environment/`**: `TreeScenery.shader`, `SkyAtmosphere.cginc`, `TreeScenery_Test.mat`, textures (`Bark.png`, `CanopyFronds.png`, `DistantWoods.png`, `ForestTrunks.png`), `Profiles/` (`Test.asset` referenced by `TreeClimb.unity`, `Init.asset`), and `LegacyPresets/` (`test.preset`, `test2.preset`, `test3.preset` — legacy `ClimbEnvironment` migration inputs for `ClimbEnvironmentEditor`)
- **`Assets/`**: Gameplay & sky sprites (`Branch platform *.png`, `moving platform sketch.png`, `*Enemy.png`, `* powerup.png`, `cloud day.png`, `testcanopy*.png`, `Layered Misty Forest Canopy.png`)
- **`Feedback/`**: Particle & fleck feedback (`Fleck.png`, `Flecks.mat`, `Frost.prefab`, `Landing.prefab`, `Muzzle.prefab`, `Rocket.prefab`, `Slipstream.prefab`, `Splinters.prefab`, `Spring.prefab`, `Stomp.prefab`, and 4 unscaled death prefabs: `DeathBeeSting.prefab`, `DeathWaspBurst.prefab`, `DeathCaterpillarLeaves.prefab`, `DeathFallLeaves.prefab`)
- **`UI/`**: `TreeClimb Interface.prefab`, `Primary Button.prefab`, `Secondary Button.prefab`, `LeafButton.png`, `Outlined.png`, `Surface.png`, `Numans-*.ttf`, `Nunito-*.ttf`
- **`Documentation/`**: Architecture, design rules, project map, current state, performance report, plus historical system specs (`ProceduralPatterns.md`, `Platforms.md`, `ForestArt.md`, `Integration.md`, etc.)
