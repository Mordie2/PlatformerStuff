# TreeClimb Project Map

Root folder: `Assets/Prototypes/TreeClimb/` (scene entrypoint: `Scenes/TreeClimb.unity`).

## 1. Code Organization

### `Scripts/` (`Assembly-CSharp`)
- `Scripts/Core/`: `GameManager.cs`, `GameplayProfile.cs`, `MobileFrameRate.cs`, `PlatformerEventSystemScope.cs`, `ClimbQualitySettings.cs`, `ClimbAudioEvents.cs`
- `Scripts/Audio/`: `ClimbAudioController.cs`, `ClimbAudioProfile.cs`, `ClimbAudioEventConfig.cs`, `ClimbAudioTypes.cs`
- `Scripts/Player/`: `PlayerController.cs`, `CameraController.cs`
- `Scripts/Platforms/`: `PlatformGenerator.cs`, `PlatformerMovingPlatform.cs`, `PlatformerBreakablePlatform.cs`, `MovingBranchSocket.cs`
- `Scripts/Patterns/`: `EncounterDirector.cs`, `PatternPlanner.cs`, `PatternReachability.cs`, `BreakableFairnessValidator.cs`, `PatternData.cs`, `PlannedSlot.cs`, `PlannerContext.cs`, `PatternDebugOverlay.cs`
- `Scripts/Enemies/`: `PlatformEnemy.cs`, `PlatformEnemyShooter.cs`, `EnemyDifficultyStage.cs`, `EnemyProjectile.cs`, `EnemyProjectilePool.cs`
- `Scripts/Powerups/`: `LeafPowerup.cs`
- `Scripts/Progression/`: `ClimbScores.cs`, `PlatformerCollectibleRewards.cs`, `PlatformerRunResult.cs`
- `Scripts/Environment/`: `ClimbEnvironment.cs`, `ClimbEnvironment.Bark.cs`, `BarkVariation.cs`, `ClimbBiomeProgression.cs`, `SceneryAtmosphere.cs`, `SceneryProfile.cs`, `TrunkProfile.cs`
- `Scripts/Presentation/`: `ClimbFeedback.cs`, `EnemyDeathCinematic.cs`, `ClimbDeathContext.cs`
- `Scripts/UI/`: `TreeClimbUI.cs`, `PlatformerSafeArea.cs`, `PlatformerTouchButton.cs`
- `Scripts/Diagnostics/`: `ClimbProfilerMarkers.cs`, `PerformanceMonitor.cs`, `FPSCounter.cs`
- `Scripts/Playtesting/`: `ClimbInputSources.cs`, `ClimbAgentProfile.cs`, `ClimbAgentPerception.cs`, `ClimbTrajectoryPredictor.cs`, `ClimbHazardEvaluator.cs`, `ClimbTargetEvaluator.cs`, `ClimbMovementController.cs`, `ClimbPlaytestAgent.cs`, `ClimbAgentDebugVisualizer.cs`, `ClimbSpectatorOverlay.cs`, `ClimbGhostModels.cs`, `ClimbGhostController.cs`, `ClimbAnalyticsModels.cs`, `ClimbFailureClassifier.cs`, `ClimbStatistics.cs`, `ClimbBalanceRecommender.cs`, `ClimbGameplayAnalytics.cs`, `ClimbRunRecorder.cs`, `ClimbReplayController.cs`, `ClimbScenarioDefinition.cs`, `ClimbDataExporter.cs`, `ClimbSimulationRunner.cs`, `ClimbDefectDiscovery.cs`, `ClimbAgentCalibrator.cs`

### `Editor/` (`Assembly-CSharp-Editor`)
- `Editor/ArtistTools/`: `TreeClimbArtistToolsWindow.cs`, `TreeClimbArtistToolsWindow.Artwork.cs`, `TreeClimbArtistToolsWindow.Audio.cs`, `ClimbAudioAssetUtility.cs`, and `ClimbAudioEditorPreview.cs` provide the dashboard, artwork browser, audio implementation/mixing/monitoring workspace, demo previews and guide links (`Tree Climb > Artist Tools`, `Help > Artist Quick Start`, `Help > Audio Guide`)
- `Editor/GameplayDesigner/`: `GameplayDesignerWindow.cs`, `PatternDesignerTab.cs`, `PatternPreviewRenderer.cs`
- `Editor/SceneryDesigner/`: `SceneryViewWindow.cs`, `ClimbEnvironmentSaveHandler.cs`, `TreeSceneryShaderGUI.cs`
- `Editor/Inspectors/`: `PlatformGeneratorEditor.cs`, `PlatformEnemyShooterEditor.cs`, `ClimbEnvironmentEditor.cs`, `ClimbEnvironmentEditor.Bark.cs`, `EnemyDifficultyStageDrawer.cs`
- `Editor/Setup/`: `PrototypeSetup.cs`, `PlatformerMobileSetup.cs`, `StaticEnemySetup.cs`, `EnemyDifficultySetup.cs`
- `Editor/BalanceLab/`: `ClimbBalanceLabWindow.cs`, `BalanceLabCharts.cs`, `BalanceLabOverviewTab.cs`, `BalanceLabSpectatorTab.cs`, `BalanceLabAgentDesignerTab.cs`, `BalanceLabExperimentTab.cs`, `BalanceLabAnalyticsTab.cs`, `BalanceLabFailureReplayTab.cs`, `ClimbAgentProfileAssets.cs`
- `Editor/Verification/`:
  - Balance, presentation, biome & fairness: `ClimbGameplayBalanceVerification.cs`, `ClimbBalanceScenariosVerification.cs`, `EnemyDeathCinematicVerification.cs`
  - Playtesting, patterns & optimization: `ClimbPlaytestVerification.cs`, `ClimbAdvancedVerification.cs`, `PlatformerPatternVerification.cs`, `TreeClimbOptimizationVerification.cs`
  - Feature suites: `PrototypeVerification.cs`, `PlatformerPlatformVerification.cs`, `PlatformerVerticalVerification.cs`, `PlatformerEnemyVerification.cs`, `PlatformerMovingEnemyVerification.cs`, `PlatformerShootingEnemyVerification.cs`, `PlatformerEnemyDifficultyVerification.cs`, `EnemyDifficultyBuildVerification.cs`, `EnemyVerificationSettings.cs`, `PlatformerProgressionVerification.cs`, `ForestVerification.cs`, `BarkVerification.cs`, `ClimbAudioVerification.cs`

## 2. Artist-Facing Content, Prefabs & Configuration

- **`Scenes/`**: `TreeClimb.unity` (only enabled build scene, GUID `c739cb5857566014eb71fe2e2f094abc`)
- **`Art/`**:
  - `Art/Enemies/`: `PlatformEnemy.png` (Caterpillar), `FlyingEnemy.png` (Bee), `ShootingEnemy.png` (Wasp)
  - `Art/Platforms/`: `Branch platform normal.png`, `Branch platform weak.png`, `Branch platform broken.png`, `moving platform sketch.png`
  - `Art/Powerups/`: `Spring powerup.png`, `Freeze powerup.png`, `Rocket powerup.png`
  - `Art/Environment/Bark/` contains replaceable grain tiles in `Variations/` and transparent marks in `Details/`. See [Bark artwork](BARK_ARTWORK_GUIDE.md).
  - `Art/Environment/Forest/`: `Bark.png`, `DistantWoods.png`, `ForestTrunks.png`, `CanopyFronds.png`
  - `Art/Environment/Canopy/`: `testcanopy2.png` (active), `testcanopy.png` (unused alt), `Layered Misty Forest Canopy.png` (unused alt)
  - `Art/Environment/Sky/`: `cloud day.png`
  - `Art/UI/`: `LeafButton.png`, `Outlined.png`, `Surface.png`, `Nunito-Regular.ttf`, `Nunito-ExtraBold.ttf`, `nunito-License.txt`, `Numans-Regular.ttf` (unused alt), `numans-License.txt`
  - `Art/VFX/`: `Fleck.png`, `Flecks.mat`
  - `Art/Shared/`: `Square.png` (placeholder sprite for Player & EnemyProjectile), `FlatSprite.mat` (shared unlit sprite material)
- **`Prefabs/`**:
  - `Prefabs/Platforms/`: `Branch.prefab`
  - `Prefabs/Enemies/`: `StaticEnemy.prefab`, `MovingEnemy.prefab`, `ShootingEnemy.prefab`, `EnemyProjectile.prefab`
  - `Prefabs/UI/`: `TreeClimb Interface.prefab`, `Primary Button.prefab`, `Secondary Button.prefab`
  - `Prefabs/VFX/`: `Landing.prefab`, `Splinters.prefab`, `Spring.prefab`, `Rocket.prefab`, `Slipstream.prefab`, `Frost.prefab`, `Stomp.prefab`, `Muzzle.prefab`, and 4 unscaled death prefabs (`DeathBeeSting.prefab`, `DeathWaspBurst.prefab`, `DeathCaterpillarLeaves.prefab`, `DeathFallLeaves.prefab`)
- **`Audio/`**:
  - `Audio/Mixers/`: `TreeClimbAudioMixer.mixer` (native Unity AudioMixer with exposed category volume parameters and +12 dB positive event gain headroom)
- **`Configuration/`**:
  - `Configuration/Audio/`: `DefaultAudioProfile.asset` (active default `ClimbAudioProfile` bound to `Audio Controller` in `TreeClimb.unity`)
  - `Configuration/Gameplay/`: `DefaultGameplay.asset` (active production profile, GUID `cdd4170e29524cc184650ae39040f3bc`), `BaselineOriginalGameplay.asset`, `Candidates/` (`CandidateB_StrictEarlyFairness.asset`, `CandidateC_GradualFairness.asset`, `CandidateD_ConservativeBreakables.asset`), `SandboxGameplay.asset`, `Test.asset`
  - `Configuration/Environment/`: `Test.asset` (active `SceneryProfile` bound in `TreeClimb.unity`, GUID `d75c34bf56f5aa14fbcc37b62751bb78`), `Init.asset` (alternate-biome verification fixture), Bark Variation Demo, Organic Bark Demo and Height-Based Bark Demo
  - `Configuration/LegacyPresets/`: `test.preset`, `test2.preset`, `test3.preset` (legacy `ClimbEnvironment` migration inputs for `ClimbEnvironmentEditor`)
- **`Shaders/`**: `TreeScenery.shader`, `SkyAtmosphere.cginc`, `TreeScenery_Test.mat` (unused shader preview material)
- **`Playtesting/Agents/`**: `Beginner.asset`, `Intermediate.asset`, `Advanced.asset`, `Expert.asset`, `Calibrated_Expert.asset`, `EliteHumanLike.asset`, `EliteAnalytical.asset`, `Oracle.asset`, `Cautious.asset`, `Speedrunner.asset`, `EnemyHunter.asset`, `PowerupCollector.asset`, `RiskTaker.asset`, `RandomizedNovice.asset`
- **`Documentation/`**: Developer onboarding (`DEVELOPER_GUIDE.md`), artist onboarding (`ARTIST_QUICK_START.md`), audio implementation & mixing (`AUDIO_GUIDE.md`), bark guide (`BARK_ARTWORK_GUIDE.md`), architecture, design rules, project map, current state, performance report, playtesting guide, plus historical system specs (`ProceduralPatterns.md`, `Platforms.md`, `ForestArt.md`, `Integration.md`, etc.). Coding conventions are configured in the repository root `.editorconfig`.
