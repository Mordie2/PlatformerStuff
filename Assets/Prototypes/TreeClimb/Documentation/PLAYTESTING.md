# TreeClimb Automated Playtesting & Balance Lab

## 1. Purpose & Non-Negotiable Grounding

The playtesting framework turns `Assets/Prototypes/TreeClimb/` into a self-testing vertical platformer using the **actual `PlayerController`, Unity Physics2D, enemies, projectiles, powerups, `PlatformGenerator`, and `PatternPlanner`**. Agents never teleport, boost speed/jump stats, suppress collisions, or spawn rescue platforms during ordinary evaluation runs.

## 2. Quick-Start Guide

### Live Spectator in Unity Editor
1. Open `Assets/Prototypes/TreeClimb/TreeClimb.unity`.
2. Open **`Tree Climb > Balance Lab`** (`ClimbBalanceLabWindow`).
3. Switch to the **Live Spectator** tab and click **Enter Play Mode** (or **Start Live Expert Demo** on **Overview**).
4. Pick an Agent (`Beginner`, `Intermediate`, `Advanced`, `Expert`, `Oracle`, etc.), GameplayProfile (`DefaultGameplay`), Scenario, and Seed (`0` = auto-increment, or fixed seed).
5. Use transport & debug tools:
   - **Speed**: `0.25x`, `0.5x`, `1x`, `2x`, `4x`, `8x` (preserves `Time.fixedDeltaTime`, adjusts `Time.timeScale`, and reports actual `AchievedSpeed`).
   - **Single-Step**: `1 Physics Tick`, `1 Frame`, `1 Decision`, `Until Landing`, `Until Pattern`, `Until Powerup`, `Until Death`.
   - **Manual Takeover**: Toggle **Manual Takeover** to drive with keyboard/touch/tilt mid-run, then **Return to Agent** (`isMixedControl = true`, auto-excluded from pure-agent stats).
   - **Agent Decision Inspector**: Click **Pause Here to Inspect** or click any evaluated row to see score components, safety pockets, rejection reasons, and template explanations.
   - **Game-View / Scene Overlay**: Enable **Agent Visualization** to draw target/candidate/rejected bounds, safe landing intervals, predicted arc, moving-platform leads, hazards, projectiles, and actual recent trail.

### Automated Verification Commands (Batchmode / Clone)
Always run batchmode Play Mode commands against a temporary workspace clone if Unity Editor is open on the main repo, and omit `-quit` for Play Mode entry points:
- `TreeClimb.Editor.ClimbPlaytestVerification.RunPlaytestVerification` -> `Logs/PlaytestVerificationReport.txt` (EditMode checks, input takeover, practice protection, 13 real-physics calibrations, v1 JSON replay & divergence detection).
- `TreeClimb.Editor.ClimbPlaytestVerification.RunDemoExperiments` -> `Logs/PlaytestDemoReport.txt` + `PlaytestResults/Demo_*` (Experiments A–F: agent capability, all 12 patterns, high difficulty, reproducibility, `1x`/`4x`/`8x` speed comparison, 10-run endurance).
- `TreeClimb.Editor.ClimbPlaytestVerification.RunLongBaselineBenchmark` -> `Logs/Baseline_Before.txt` (pre-upgrade `Original Advanced` / `Original Expert` / `Original Oracle` baseline across `20` shared seeds).
- `TreeClimb.Editor.ClimbAdvancedVerification.RunComprehensiveVerification` -> `Logs/ComprehensiveVerificationReport.txt` (Ghost system checks, 21 controlled scenarios + Seed `1003` loop escape, `1x..8x` fixed-step speed parity, 12-run Mono stability).
- `TreeClimb.Editor.ClimbAdvancedVerification.RunCalibrationAndBeforeAfter` -> `Logs/BeforeAfterBenchmarkReport.txt` (disjoint Calibration/Validation/Unseen automated calibration + 20-seed Before/After comparison + skill ladder).
- `TreeClimb.Editor.ClimbAdvancedVerification.RunHighScoreChallenge` -> `Logs/HighScoreChallengeReport.txt` (unseen `360s` endurance runs from natural score `0`).
- `TreeClimb.Editor.ClimbGameplayBalanceVerification.RunBaselineExperiment` -> `Logs/GameplayBalance_Baseline.txt` + `PlaytestResults/BalancePass/Baseline/` (`120` true pre-change baseline runs against `BaselineOriginalGameplay.asset`).
- `TreeClimb.Editor.ClimbGameplayBalanceVerification.RunBalanceVerification` -> `Logs/GameplayBalanceVerificationSummary.txt` + `DeathPresentationVerification.txt` (28 checks) + `ShooterBiomeVerification.txt` (12 biome scenarios) + `BreakableFairnessVerification.txt` (20 fairness scenarios + `26,057`-slot stress) + `GameplayBalancePerformance.txt` (`1x..8x` parity `maxDrift=0`, `+4.0 KB` MonoDelta).
- `TreeClimb.Editor.ClimbGameplayBalanceVerification.RunCandidateExperiments` -> `Logs/GameplayBalance_Candidates.txt` + `PlaytestResults/BalancePass/Candidates/candidate_comparison.csv` (Screening + Detailed Comparison across `CandidateB`, `CandidateC`, `CandidateD`).
- `TreeClimb.Editor.ClimbGameplayBalanceVerification.RunFinalValidation` -> `Logs/GameplayBalanceBeforeAfter.txt` + `PlaytestResults/BalancePass/FinalValidation/*` + `PlaytestResults/BalancePass/Summary.md` (`30` unseen seeds `2001..2030` natural + `10` unseen diagnostic seeds = `170` total validation runs, `0` early shooter violations, Beginner Med `20,854`, Intermediate Med `22,953`, Advanced Med `41,598`, Expert Med `72,671`, Elite Human-Like Med `73,968`).
- Default agent `.asset` profiles can be re-verified/created via **`Tree Climb > Create Default Agent Profiles`** (includes `EliteHumanLike`, `EliteAnalytical`, and preserves calibrated `Calibrated_*.asset` assets).

## 3. Architecture Summary

| Layer | Files (`Scripts/Playtesting/` & `Editor/BalanceLab/`) | Role |
| --- | --- | --- |
| **Input Abstraction** | `ClimbInputSources.cs`, `PlayerController.SetExternalInputSource` | `IClimbInputSource` routes `Human`, `Agent`, or `Replay` horizontal steering directly into `PlayerController.FixedUpdate` without touching `Time.fixedDeltaTime`, acceleration, or collision logic. |
| **Skill Profiles** | `ClimbAgentProfile.cs`, `Playtesting/Agents/*.asset` | Configurable `ScriptableObject` presets (`Beginner`, `Intermediate`, `Advanced`, `Expert`, `EliteHumanLike`, `EliteAnalytical`, `Oracle`, `Cautious`, `Speedrunner`, `EnemyHunter`, `PowerupCollector`, `RiskTaker`, `RandomizedNovice`). Includes `useLegacyPlanner` & `CreateOriginalBaseline(...)` for apples-to-apples comparisons. Approximate skill models only. |
| **Perception** | `ClimbAgentPerception.cs` | Zero-alloc `PerceptionSnapshot` via `PlatformGenerator.TryGetLiveBranch` & `EnemyProjectilePool.ActiveProjectiles`. Supports `HumanLike` (camera/distance bounded, inferred motion), `Analytical` (exact local predictions), and `Oracle` (diagnostic access to `plannedQueue` and shooter timers). |
| **Strategic Planner & MPC** | `ClimbTrajectoryPredictor.cs`, `ClimbHazardEvaluator.cs`, `ClimbTargetEvaluator.cs`, `ClimbMovementController.cs`, `ClimbPlaytestAgent.cs` | Discrete fixed-step trajectory integration, multi-interception moving-platform solver, swept mid-flight collision/projectile checks, zero-GC bounded multi-step beam search (depth 1–5 with exit-velocity carry, revisit ring-buffer, `StallEscape`, and `EmergencyRecovery`), 20-policy discrete MPC steering, rocket exit column pre-positioning, and `AgentStrategyMode` / 18 `ClimbAgentState` states. |
| **Previous-Run Ghost** | `ClimbGhostModels.cs`, `ClimbGhostController.cs`, `TreeClimbUI.cs`, `PatternDebugOverlay.cs` | Optional cosmetic-only ghost (`Enabled = false` by default) toggleable in the Pause -> Debug menu, `F9` overlay, and Balance Lab Spectator. 25 Hz sampling with 2x uniform decimation (`<= 12,000` samples), separate `LastHuman`/`LastAutomated`/`BestRecorded`/`SavedRecording` slots, wrap-safe trail/interpolation, fade-out on completion, and `Retry Seed`. |
| **Calibration & Analytics** | `ClimbAgentCalibrator.cs`, `ClimbAnalyticsModels.cs`, `ClimbGameplayAnalytics.cs`, `ClimbFailureClassifier.cs`, `ClimbStatistics.cs`, `ClimbBalanceRecommender.cs` | Disjoint Train/Validation/Unseen composite multi-seed calibration, landing X/time error, planned vs incidental stomp metrics, breakable continuation/failure & biome-split enemy telemetry, expanded `DeathCauseCategory` (`20..28`), `CompactAnalyticsMode`, deduplicated event tracking, Wilson CIs, and 180-tick pre-death ring buffer classification. |
| **Recording & Replay** | `ClimbRunRecorder.cs`, `ClimbReplayController.cs` | Version `2` JSON recordings (`generationRulesVersion = 2`, `biomeContractVersion = 1` mismatch warnings, backwards-compatible `<= 2` load), live Input Replay with `maxTicks` support & 10-tick checkpoint divergence detection, and Recorded-State Playback. |
| **Orchestration & Export** | `ClimbSimulationRunner.cs`, `ClimbScenarioDefinition.cs`, `ClimbDataExporter.cs`, `ClimbDefectDiscovery.cs` | Fixed-step run lifecycle isolation (`TriggerPendingStop`), bounded `MaxRetainedRecordings`, `21+` diagnostic/pattern/difficulty scenarios, global state restoration, and CSV/JSON/MD exports under `PlaytestResults/` (gitignored). |
| **Balance Lab UI** | `ClimbBalanceLabWindow.cs`, `BalanceLab*Tab.cs`, `BalanceLabCharts.cs` | Custom Editor window with Overview, Spectator (+ Ghost comparison), Agent Designer (`Undo`/`Redo`), Experiment Runner (with multi-seed calibration & `Save Calibrated Profile As New Asset...`), Analytics/Heatmaps, and Failure/Replay Inspector. |

## 4. Key Contracts & Limitations

Enemy close-ups are off for batch/headless runs, verification, calibration and replays. **Game Manager → Death Cinematic → Preview In Live Spectator** enables them for interactive Balance Lab spectator launches. The runner closes the recording and analytics at its usual death handoff. Only the next spectator run waits for the optional close-up.

- **Practice Protection**: `GameManager.SetForcedPractice(true)` and `SetExternalRunProfile(..., seed)` lock every automated, replay, scenario, mixed-control, or ghost-seed-retry run to `Practice` (`0 XP`, zero high-score / collectible writes to `PlayerPrefs`).
- **Disabled-State & Ghost Non-Interference**: When `PlayerController.ExternalInputSource == null` and `ClimbGhostSettings.Enabled == false`, zero agent logic runs. With Ghost enabled, verified identical input-replay results (`scoreOff=1115 == scoreOn=1115`, `dPos=0.00000`, zero `Collider2D`/`Rigidbody2D`).
- **Simulation Determinism Across Speeds**: Moving `PlatformerBreakablePlatform`, `PlatformGenerator.StepGenerationAndCleanup`, `GameManager` score/fall checks, `CameraController.StepFixedFollow` (`FixedFollowManagedExternally`), `PlayerController` fixed-time knockback timers, and `ClimbSimulationRunner.TriggerPendingStop` onto `FixedUpdate` yielded exact `0` drift across `1x`, `2x`, `4x`, and `8x` on `Seed 4242` (`600` ticks: `Score=8786`, `Alt=87.86m`, `15` landings at every speed).
- **Analytical vs Human-Like Separation**: `EliteAnalytical` and `Oracle` runs are explicitly tagged and separated in UI tables; `isDiagnosticScenario`, `isInitializedDifficultyScenario`, and `isMixedControl` runs are separated from natural full-run statistics.
