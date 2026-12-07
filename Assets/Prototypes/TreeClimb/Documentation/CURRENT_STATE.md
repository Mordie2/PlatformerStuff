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
- **Advanced Death Presentation & Contextual Feedback (`EnemyDeathCinematic.cs`, `ClimbDeathContext.cs`, `ClimbFeedback.cs`, `TreeClimbUI.cs`)**:
  - Added authoritative `ClimbDeathContext` capture at `GameOver(...)` before projectile despawn/pooling, distinguishing `BeeSting`, `WaspContact`, `WaspProjectile` (live in-view shooter focus vs offscreen impact fallback), `LethalCaterpillar`, `BreakableBranchFall`, `KnockbackFall`, `OrdinaryFall`, and `Unknown`.
  - Upgraded `EnemyDeathCinematic` to a 4-phase unscaled sequence (`Impact -> Enemy Reveal -> Close-up with safe-area legacy UnityEngine.UI.Text cause banner & cosmetic killer animation -> Results transition`), `RequestSkip()` enforcing `minimumSkipDelay`, and `ClimbAudioEvents` hooks (`OnDeathImpact`, `OnDeathCauseRevealed`, `OnDeathResultsPresented`).
  - Added 4 unscaled (`useUnscaledTime: 1`) particle prefabs under `Feedback/` (`DeathBeeSting.prefab`, `DeathWaspBurst.prefab`, `DeathCaterpillarLeaves.prefab`, `DeathFallLeaves.prefab`) wired into `ClimbFeedback` on `TreeClimb.unity`.
  - Added persistent `Death summary` label inside `TreeClimbUI.resultDialog` retained even when the cinematic is skipped, disabled, reduced-motion, or triggered by a fall.
- **Biome-Aware Shooter Progression (`ClimbBiomeProgression.cs`)**:
  - Shared runtime contract derived from `SceneryProfile.canopyHeights` (`Test.asset`: `500..600m`), gating natural shooters & `Shooting Corridor` & shooter-requesting custom steps strictly to Sky (`SkyEntryY = 600m`, `ShooterUnlockY = 625m` with smooth ramp), silencing lookahead shooters while the player is below `SkyEntryY`, ensuring bonus points in Forest never unlock shooters early, and preserving lower-biome Bee density (`16.10%`).
- **Tiered Breakable Fairness (`BreakableFairnessValidator.cs`, `PlatformerBreakablePlatform.cs`, `PlatformGenerator.cs`, `PatternPlanner.cs`)**:
  - Enforced 4 score-tiered fairness rules (`StrictEarly < 20k`, `Development 20k-35k`, `Challenge 35k-50k`, `Advanced > 50k`) across ordinary generation, procedural patterns, custom patterns, and pattern boundaries; added weathered visual tint + pre-break micro-shake/sag.
- **Fixed-Step Determinism Across `1x..8x` (`ClimbAgentPerception.cs`, `PlatformerMovingPlatform.cs`, `PlatformEnemy.cs`, `ClimbSimulationRunner.cs`, `PlatformGenerator.cs`)**:
  - Fixed `RigidbodyInterpolation2D.Interpolate` read-back in `ClimbAgentPerception` & `BatchExperiment`, newly-spawned mover/enemy initial phase alignment across multi-step frames, `Update()` score/HighestY removal, and deterministic planner budget bypass during automated/batch runs -> verified **exact `maxDrift = 0`** across `1x/2x/4x/8x` (`Seed 4242`, `8786`) and `1x/4x/8x` (`Seed 1007`, `22039`).
- **Evidence-Driven Balancing (`DefaultGameplay.asset` updated from `CandidateB_StrictEarlyFairness.asset`, GUID `cdd4170e29524cc184650ae39040f3bc` preserved)**:
  - Preserved exact pre-change baseline in `Gameplay/BaselineOriginalGameplay.asset` (`120` baseline runs -> `49/100` natural runs had early `<600m` shooters).
  - Screened & compared candidates (`CandidateB`, `CandidateC`, `CandidateD`); selected `CandidateB_StrictEarlyFairness` and validated on `30` unseen seeds (`2001..2030`) + `10` diagnostic seeds (`170` total runs): Beginner Med `20,854` (`99.0%` post-brk continuation), Intermediate Med `22,953` (`100.0%`), Advanced Med `41,598` (`99.9%`), Expert Med `72,671` (`99.9%`), Elite Human-Like Med `73,968` (`100.0%`), with **0 early shooter violations** and **0 console errors**. (Diagnostic agents separately: Elite Analytical Med `75,655`, Oracle Med `67,423`.)
- **Verification (7/7 Unity batchmode suites Exit `0`)**:
  - `ClimbGameplayBalanceVerification.RunBalanceVerification`: Exit `0` (58/58 assertions + 0 console errors: 28 death checks, 12 shooter biome scenarios, 20 breakable scenarios, `26,057` stress slots in `83.0 ms` with `0` violations, `Seed 4242` `1x..8x` `maxDrift=0`, `Seed 1007` `1x/4x/8x` exact `22039`, MonoDelta `+4.0 KB`).
  - `EnemyDeathCinematicVerification.RunDeathFocusVerification`: Exit `0` (13/13 checks, `TreeClimbVerification.txt`).
  - `ClimbPlaytestVerification.RunPlaytestVerification`: Exit `0` (`PlaytestVerificationReport.txt`).
  - `ClimbAdvancedVerification.RunComprehensiveVerification`: Exit `0` (Seed 4242 `maxScoreDrift=0`, Seed 1003 PASS, `-4.0 KB` Mono delta).
  - `PlatformerPatternVerification.RunBatchVerification`: Exit `0` (`7,680` slots, `0` violations).
  - `PlatformerPatternVerification.RunBatchPlayModeVerification`: Exit `0`.
  - `TreeClimbOptimizationVerification.RunAfterVerification`: Exit `0` (`35.57 ms / 7,680 slots`, `0 GC0`, Missing Scripts `0`, Pool `24/24` PASS, Restart Delta `12.0 KB`).

## 2. Asset & Profile Status (Production vs. Unused Candidates)

Nothing was destructively deleted during reorganization. The following distinction was verified by GUID reference checks across `TreeClimb.unity`, all prefabs, materials, and `.asset` files:

| Asset | GUID | Reference Status | Notes |
| --- | --- | --- | --- |
| `Gameplay/DefaultGameplay.asset` | `cdd4170e29524cc184650ae39040f3bc` | Active production profile | Updated with `CandidateB_StrictEarlyFairness` balanced tuning, biome shooter gating, and breakable fairness settings. |
| `Gameplay/BaselineOriginalGameplay.asset` | Preserved baseline | Pre-balance snapshot | Exact snapshot of pre-balance `DefaultGameplay.asset` used for comparative regression runs. |
| `Gameplay/Candidates/*.asset` | Candidate presets | Balancing candidates | `CandidateB_StrictEarlyFairness`, `CandidateC_GradualFairness`, `CandidateD_ConservativeBreakables`. |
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
