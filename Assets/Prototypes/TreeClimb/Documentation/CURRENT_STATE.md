# TreeClimb Current State

**Active Branch**: `Optimize-and-refactor` (branched from `0a23fbd Gameplay patterns`)
**Unity Version**: `6000.3.25f1`

## 1. Completed & Verified in Current Pass

- **Directory & `.meta` cleanup**: Runtime scripts grouped into 11 domain subfolders under `Scripts/`, editor scripts grouped into 5 subfolders under `Editor/`, and documentation consolidated in `Documentation/` with Unity `.meta` GUIDs intact.
- **Hot-path optimization & pooling**:
  - `PlatformGenerator` uses `LiveBranchEntry` caching, reusable `plannerContext`, and reusable cleanup collections.
  - `EnemyProjectilePool` pools enemy projectiles (capacity `24`) with `PlatformEnemy.Generation` stale-owner validation.
  - `PlayerController`, `PlatformEnemy`, `PlatformEnemyShooter`, `CameraController`, `ClimbFeedback`, `ClimbEnvironment`, and `SceneryAtmosphere` eliminate per-frame allocations and redundant lookups/material updates.
  - `PatternPlanner.PlanSequence` uses deterministic `retryBudget` without wall-clock `Stopwatch` branching; `PatternPreviewRenderer` uses hash caching (`ComputePreviewHash`).
- **Quality & audio boundaries**:
  - `ClimbQualitySettings` (`Low`/`Medium`/`High`) scales particles, branch bend, scenery shader quality (`_SceneryQuality`), and mobile URP `renderScale` cleanly while leaving physics untouched.
  - `ClimbAudioEvents` provides 14 static zero-alloc gameplay events.
- **Android texture import settings**: `19` TreeClimb `.png` assets configured with explicit Android `ASTC_6x6` + capped `maxTextureSize` (`1024`/`512`/`256` by role), verified to preserve exact `bounds.size` and pivot on all `14` sprites.
- **Playtesting, Intelligent Agents, Calibration & Ghost (`PLAYTESTING.md`)**:
  - `IClimbInputSource` abstraction (`Human`, `Agent`, `Replay`, live manual takeover) wired into `PlayerController` with strict Practice protection (`GameManager.SetForcedPractice` / `SetExternalRunProfile(..., seed)`).
  - Upgraded strategic agents (`Beginner..Expert`, `EliteHumanLike`, `EliteAnalytical`, `Oracle`, and 6 behavior presets + calibrated assets under `Playtesting/Agents/*.asset`): discrete fixed-step ballistic/MPC trajectory controller, multi-interception moving-platform solver, swept mid-flight enemy & projectile hazard avoidance, zero-GC depth 1–5 beam search with revisit ring-buffer & `StallEscape` loop escape, and disjoint Train/Validation/Unseen automated calibration (`ClimbAgentCalibrator`).
  - Cosmetic-only Previous-Run Ghost (`ClimbGhostModels`, `ClimbGhostController`, default `OFF`) integrated into Pause -> Debug UI (`TreeClimbUI`), `F9` (`PatternDebugOverlay`), and Balance Lab Spectator.
  - Fixed-step speed synchronization across `GameManager`, `PlatformGenerator`, `PlatformerBreakablePlatform`, `CameraController`, `PlayerController`, and `ClimbSimulationRunner` (`CompactAnalyticsMode`, bounded `MaxRetainedRecordings`).
- **Verification**:
  - `ClimbAdvancedVerification.RunComprehensiveVerification`: Exit `0` (Ghost decimation, wrap interpolation, zero-interference `scoreOff=1115 == scoreOn=1115` `dPos=0.00000`, pause/fade PASS; `21/21` scenarios + Seed `1003` loop escape `26,380` Expert / `27,247` Oracle PASS; `1x/2x/4x/8x` `0` drift `Score=8786` PASS; 12-run Mono delta `-8.0 KB` PASS).
  - `ClimbAdvancedVerification.RunCalibrationAndBeforeAfter`: Exit `0` (`Expert` Med `28,326 -> 45,357`, `EliteHumanLike` Med `52,493`, `EliteAnalytical` Med `62,587`, `Oracle` Med `28,235 -> 51,781` on 20 shared seeds `180s`; disjoint Unseen calibration `43,497 -> 51,593`).
  - `ClimbAdvancedVerification.RunHighScoreChallenge`: Exit `0` (`EliteAnalytical` peak `197,952`, `Oracle` peak `187,797`, `EliteHumanLike` peak `125,776` on 360s unseen seeds).
  - `ClimbPlaytestVerification.RunPlaytestVerification`: Exit `0` (all 13 calibrations, manual takeover, Practice protection, v1 replay sync + divergence detection, 0 Play Mode errors).
  - `PlatformerPatternVerification.RunBatchVerification`: Exit `0` (exact `Seed 424242` layout signature parity `D753F7EE905D4838`, `7,680` slots, `0` violations).
  - `PlatformerPatternVerification.RunBatchPlayModeVerification`: Exit `0` (all Play Mode pattern checks passed, zero console errors).
  - `TreeClimbOptimizationVerification.RunAfterVerification`: Exit `0` (`34.33 ms / 7,680 slots`, `0` GC0, missing scripts `0` across scene & all `16` prefabs, `DefaultProfile: OK`).

## 2. Asset & Profile Status (Production vs. Unused Candidates)

Nothing was destructively deleted during reorganization. The following distinction was verified by GUID reference checks across `TreeClimb.unity`, all prefabs, materials, and `.asset` files:

| Asset | GUID | Reference Status | Notes |
| --- | --- | --- | --- |
| `Gameplay/DefaultGameplay.asset` | Active | Active production profile | Referenced by scene/verification as the Balanced pattern preset. |
| `Environment/Profiles/Test.asset` | `d75c34bf56f5aa14fbcc37b62751bb78` | **Active** (`TreeClimb.unity: sceneryProfile`) | Despite its name, this is the active `SceneryProfile` bound in the scene (`cloud day.png` and `testcanopy2.png` are referenced by it). Do not delete. |
| `Gameplay/SandboxGameplay.asset` | `6b1e4841...` | Dev preset (unreferenced by scene) | Intentional designer/sandbox testing asset. Keep. |
| `Gameplay/Test.asset` | `0037b18639edf574c8fd01378e889c53` | Candidate cleanup | Zero scene/prefab/material references found (legacy `GameplayProfile` test asset). |
| `Environment/Profiles/Init.asset` | `d9a2d24d...` | Candidate cleanup | Zero scene/prefab/material references found. |
| `Environment/TreeScenery_Test.mat` | `97c0205b...` | Candidate cleanup | Zero scene/prefab references found. |
| `Assets/testcanopy.png` | `838cc5be...` | Candidate cleanup | Zero scene/prefab/material/asset references found. |
| `Assets/Layered Misty Forest Canopy.png` | `1527746c...` | Candidate cleanup | Zero scene/prefab/material/asset references found (keep unless user confirms removal of source art). |

## 3. Open Items & Manual Follow-Ups

- **Physical Android profiling**: All verification ran in `WindowsEditor` (`StandaloneWindows64`) `-batchmode`. Frame pacing, GPU shader pass timings (`_SceneryQuality`), URP `renderScale`, and real ASTC GPU memory residency must still be verified on target Android hardware (see `PERFORMANCE.md`).
- **Project-wide URP / Physics2D tuning**: Repo-level assets (`Mobile_RPAsset`, `Physics2DSettings.asset`) are documented as recommendations in `PERFORMANCE.md` and left untouched so sibling prototypes remain unaffected.
