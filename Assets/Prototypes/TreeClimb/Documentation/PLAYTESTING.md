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
- `TreeClimb.Editor.ClimbPlaytestVerification.RunPlaytestVerification` -> `Logs/PlaytestVerificationReport.txt` (EditMode checks, input takeover, practice protection, 13 real-physics calibration scenarios, v1 JSON replay & divergence detection).
- `TreeClimb.Editor.ClimbPlaytestVerification.RunDemoExperiments` -> `Logs/PlaytestDemoReport.txt` + `PlaytestResults/Demo_*` (Experiments A–F: agent capability, all 12 patterns, high difficulty, reproducibility, `1x`/`4x`/`8x` speed comparison, 10-run endurance).
- Default agent `.asset` profiles can be re-verified/created via **`Tree Climb > Create Default Agent Profiles`**.

## 3. Architecture Summary

| Layer | Files (`Scripts/Playtesting/` & `Editor/BalanceLab/`) | Role |
| --- | --- | --- |
| **Input Abstraction** | `ClimbInputSources.cs`, `PlayerController.SetExternalInputSource` | `IClimbInputSource` routes `Human`, `Agent`, or `Replay` horizontal steering directly into `PlayerController.FixedUpdate` without touching `Time.fixedDeltaTime`, acceleration, or collision logic. |
| **Skill Profiles** | `ClimbAgentProfile.cs`, `Playtesting/Agents/*.asset` | Configurable `ScriptableObject` presets (`Beginner`, `Intermediate`, `Advanced`, `Expert`, `Oracle`, `Cautious`, `Speedrunner`, `EnemyHunter`, `PowerupCollector`, `RiskTaker`, `RandomizedNovice`). Approximate skill models only; not scientific human models. |
| **Perception** | `ClimbAgentPerception.cs` | Zero-alloc `PerceptionSnapshot` via `PlatformGenerator.TryGetLiveBranch` & `EnemyProjectilePool.ActiveProjectiles`. Supports `HumanLike` (camera/distance bounded, inferred motion, no hidden cooldowns or lookahead), `Analytical` (exact local predictions), and `Oracle` (diagnostic access to `plannedQueue` and shooter timers). |
| **Navigation Brain** | `ClimbTrajectoryPredictor.cs`, `ClimbHazardEvaluator.cs`, `ClimbTargetEvaluator.cs`, `ClimbMovementController.cs`, `ClimbPlaytestAgent.cs` | Closed-form ballistic/acceleration/screen-wrap prediction, enemy pocket & lethal approach-corridor risk scoring, powerup hitbox precision aiming, 2-step lookahead, commitment hysteresis, reaction-delay ring buffer, and 18 explicit `ClimbAgentState` states. |
| **Analytics & Failure** | `ClimbAnalyticsModels.cs`, `ClimbGameplayAnalytics.cs`, `ClimbFailureClassifier.cs`, `ClimbStatistics.cs`, `ClimbBalanceRecommender.cs` | Deduplicated event tracking, stage exposure denominators, explicit pattern completion vs `BypassedByRocket`, 180-tick pre-death ring buffer classification, Wilson CIs, and rule-based suggestions. |
| **Recording & Replay** | `ClimbRunRecorder.cs`, `ClimbReplayController.cs` | Version `1` JSON recordings (`SummaryOnly`, `FailureRecording`, `FullRunRecording`, `DiagnosticRecording`), live Input Replay with 10-tick checkpoint divergence detection, and Recorded-State Playback. |
| **Orchestration & Export** | `ClimbSimulationRunner.cs`, `ClimbScenarioDefinition.cs`, `ClimbDataExporter.cs`, `ClimbDefectDiscovery.cs`, `ClimbAgentCalibrator.cs` | Multi-run/multi-seed orchestration, diagnostic/pattern/difficulty scenarios, global state restoration (`Time.timeScale`, `maximumDeltaTime`, profile, scenery/VFX), CSV/JSON/MD exports under `PlaytestResults/` (gitignored). |
| **Balance Lab UI** | `ClimbBalanceLabWindow.cs`, `BalanceLab*Tab.cs`, `BalanceLabCharts.cs` | Custom Editor window with Overview, Spectator, Agent Designer (`Undo`/`Redo`), Experiment Runner (with Parameter Sweeps & Calibration), Analytics/Heatmaps, and Failure/Replay Inspector. |

## 4. Key Contracts & Limitations

- **Practice Protection**: `GameManager.SetForcedPractice(true)` and `SetExternalRunProfile(..., seed)` lock every automated, replay, scenario, or mixed-control run to `Practice` (`0 XP`, zero high-score / collectible writes to `PlayerPrefs`).
- **Disabled-State Zero Overhead**: When `PlayerController.ExternalInputSource == null`, zero perception, trajectory, recording, or analytics code executes.
- **Replay Determinism Scope**: Cross-tick physics parity holds across repeated single-speed runs on identical seeds (`10197` score / `600` ticks across 3/3 repeats in Experiment D, and `<= 60`-tick replay checkpoint sync in verification). However, Unity Physics2D solver state and frame-rate-coupled `Update()` (`GenerateAhead`, `PlatformerBreakablePlatform.Update`) mean accelerated speeds (`4x`/`8x`) can produce slight divergence compared to `1x`; input replay always verifies checkpoints and reports exact first divergent ticks rather than assuming determinism.
- **Analytical vs Human-Like Separation**: `Oracle` runs are explicitly tagged and separated in UI tables; `isDiagnosticScenario`, `isInitializedDifficultyScenario`, and `isMixedControl` runs are separated from natural full-run statistics.
