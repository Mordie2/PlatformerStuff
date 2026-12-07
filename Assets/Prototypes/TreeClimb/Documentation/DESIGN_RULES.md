# TreeClimb Design & Engineering Rules

Follow these hard constraints when modifying code or assets in `Assets/Prototypes/TreeClimb/`.

## 1. Determinism & Pattern System Rules

- **No wall-clock branching in gameplay generation**: `PatternPlanner.PlanSequence` controls retries purely via `retryBudget`. Never introduce `Stopwatch`, `Time.realtimeSinceStartup`, or wall-clock timeouts into seed-driven generation paths.
- **Seed & preview isolation**: `PatternPreviewRenderer` in `GameplayDesigner` renders inspector previews into a dedicated offline context (`PatternPreviewRenderer` hash-cached in `ComputePreviewHash`). Preview rendering must never advance or alter live `PlatformGenerator`, `EncounterDirector`, or `PatternPlanner` PRNG streams.
- **Reachability, biome & breakable fairness guarantees**: Every committed `PlannedPlatformSlot` must satisfy `PatternReachability` vertical/horizontal jump limits (respecting screen wrap rules) and swept moving-platform envelope overlap rejection against `LiveBranchEntry` caches. Natural shooting enemies and `Shooting Corridor` patterns are strictly gated by `ClimbBiomeProgression` (`worldY >= ShooterUnlockY`, with `CanopyHeights` from `SceneryProfile` and lookahead shooters silent while the player is below `SkyEntryY`) so bonus points cannot bypass biome gating. Breakables enforce `BreakableFairnessValidator` continuation/bypass safety per score tier (`StrictEarly < 20k`, `Development 20k-35k`, `Challenge 35k-50k`, `Advanced > 50k`).

## 2. Physics, Controls & Visual Geometry Rules

- **Collider/Sprite alignment**: Platform collider widths and enemy/powerup hitboxes rely on existing `Sprite.bounds.size` and pivot ratios. Any texture import update (resolution, compression, override) must preserve exact sprite `bounds.size` and normalized pivot (verified across all 14 sprites).
- **Quality independence from physics**: `ClimbQualitySettings` (`Low`, `Medium`, `High`) scales particles (`0.45` / `0.80` / `1.0`), branch bend VFX (`false`/`true`), scenery shader passes (`0`/`1`/`2`), and mobile URP `renderScale` (`0.75`/`0.85`/`1.0`). Quality levels must **never** alter `Time.fixedDeltaTime`, player gravity/jump velocity, platform movement speed, spawn spacing, or enemy cooldowns.
- **Pipeline state restoration**: Any runtime modification to `UniversalRenderPipelineAsset.renderScale` is restricted to mobile runtime (`Application.isPlaying && Application.isMobilePlatform`) and restored in `GameManager.OnDisable`/`Quit` via `ClimbQualitySettings.RestorePipelineSettings()`.

## 3. Pooling, Lifetimes & Allocation Rules

- **Enemy projectile pooling (`EnemyProjectilePool`)**:
  - Default bounded capacity is `24`. Projectiles exceeding capacity on return are destroyed rather than growing unboundedly.
  - Every `EnemyProjectile.Configure(...)` binds the shooter's `PlatformEnemy.Generation` token. `PlatformEnemy` increments `Generation` on spawn, death, and `OnDisable`. `EnemyProjectile` validates ownership before applying hit logic and auto-returns to the pool if its owner became stale/recycled.
  - `PlatformGenerator.RestartGeneration()` and `Clear()` / `QuitRun()` must drain active & pooled instances so `ActiveCount == 0` and `InactiveCount == 0` after quit.
- **Per-frame zero-alloc discipline**:
  - Reuse pre-allocated scratch collections (`LiveBranchEntry` list, `contactEnemies`, `clearScratch`, `cleanupPickups`, `plannerContext`).
  - Use cached `Shader.PropertyToID` integers and cached `GUIStyle` / `scoreTextCache` strings instead of runtime string allocation or `JsonUtility.ToJson` inside `OnGUI`.

## 4. Practice Protection & Serialization Rules

- **Practice runs**: Enabling debug overrides (`PatternDebugOverlay` toggles, pattern forcing, `+10k` debug rocket skip) or attaching an automated/replay/scenario source (`GameManager.SetForcedPractice(true)` / `SetExternalRunProfile`) locks the run to Practice mode (`0 XP`, zero collectible/highscore persistence). `ResolveTuning()` preserves `forcedPracticeRun |= ...` cleanly — never weaken this guard.
- **Playtesting & Real Physics**: Agents must interact strictly through `PlayerController.ExternalInputSource` using actual Physics2D, enemies, powerups, and `PlatformGenerator`. Do not add `UnityEditor` dependencies to `Scripts/Playtesting/`, and do not mix `Oracle`, `isDiagnosticScenario`, `isInitializedDifficultyScenario`, or `isMixedControl` results into natural human-proxy comparisons.
- **Authoritative death context capture**: `GameManager.GameOver(...)` captures `ClimbDeathContext` synchronously *before* despawning projectiles, calling `player.Stop()`, or invoking `platformGenerator.EndEncounters()`. `EnemyDeathCinematic` uses `Time.unscaledDeltaTime` (clamped `<= 0.05s`) without modifying `Time.timeScale`, keeps legacy `UnityEngine.UI.Text` safe-area overlays (no TMP migration), displays a persistent `Death summary` in `TreeClimbUI` even when skipped/disabled/reduced-motion/falling, and stays disabled in automated batch/calibration/replay runs unless explicitly previewed via `previewInLiveSpectator`.
