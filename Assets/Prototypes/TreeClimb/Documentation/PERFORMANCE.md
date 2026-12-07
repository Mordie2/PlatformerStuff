# TreeClimb Performance Report & Profiling Guide

## 1. Before vs. After Benchmark Comparison

**Environment**: Unity `6000.3.25f1` (`WindowsEditor`, active build target `StandaloneWindows64`, headless `-batchmode`).
**Reports**: Before -> `Logs/BaselineMetrics_Before.txt` (commit `0a23fbd`) | After -> `Logs/BaselineMetrics_After.txt` (post-optimization).

| Metric | Before (`0a23fbd`) | After (`Optimize-and-refactor`) | Delta / Outcome |
| --- | --- | --- | --- |
| **Planner 7,680 Slots Time** | `36.04 ms` (`4.69 ms` / 1k slots) | `35.59 ms` (`4.63 ms` / 1k slots) | `-0.45 ms` (`-1.2%`), `0.0 KB` alloc, `0` GC0 |
| **Determinism (`Seed 424242` Signature)** | `D753F7EE905D4838` | `D753F7EE905D4838` | Exact parity (`731` started, `701` completed, `0.41%` aborted) |
| **Editor-Target Texture Memory (23 assets)** | `113.45 MB` | `113.45 MB` (desktop unchanged) | Android target ASTC `6x6` below |
| **Estimated Android ASTC 6x6 Texture Memory** | `113.45 MB` (unoverridden base) | `2.28 MB` (`19` textures updated) | **`-98.0%`** estimated runtime texture memory; `14/14` sprite bounds/pivots `PASS` |
| **Play Mode Window Managed Alloc (`180` steps)** | `2292.0 KB` (`6849 B/step` avg) | `1060.0 KB` (`0 B/step` avg logged) | **`-53.8%`** window managed delta, `0` GC Gen0 |
| **5x Restart Cycles Mono Delta** | `36.0 KB` (`1.51 ms` avg) | `4.0 KB` (`1.54 ms` avg) | **`-88.9%`** restart Mono allocation growth |
| **Play Mode Step CPU Time (Headless Editor)** | Avg `0.490 ms`, Med `0.369 ms`, P95 `0.961 ms` | Avg `0.547 ms`, Med `0.363 ms`, P95 `1.450 ms` | Median stable (`0.363 ms`), ~`0.5 ms` scale in headless batchmode |
| **Projectile Pool (`EnemyProjectilePool`)** | Unpooled `Instantiate`/`Destroy` | `Capacity: 24`, `PeakActive: 2`, `Clean On Quit: PASS` | Stress test (`30` spawn, `13` reused) & stale-owner generation guard `PASS` |
| **Asset Integrity (Scene + `16` Prefabs)** | `0` missing scripts | `0` missing scripts (`DefaultProfile: OK`) | `PASS` |
| **GPU Frame / Draw Calls / SetPass / Android FPS** | `N/A` (headless batchmode) | `N/A` (headless batchmode) | Not measurable without a GPU display / Android device; see Section 4 |

> **Methodology note**: Headless `-batchmode` executes CPU simulation ticks (`EditorApplication.Step()` across 120 climb/combat + 40 debug rocket skip + 20 freeze steps) without interactive GPU rasterization or Android Mali/Adreno shader execution. GPU metrics and real thermal/battery behavior on mobile are marked `N/A` above.

## 2. Implemented Optimizations

1. **Zero-Alloc Hot Loops & Cached Lookups**:
   - `PlatformGenerator`: Cached `LiveBranchEntry` metadata (eliminates per-call `GetComponent` in overlap/envelope/cleanup checks), cached `plannerContext`, and reused pickup/cleanup scratch lists.
   - `PlayerController`: Reused `contactEnemies` list + cached `defenceFilter` in enemy stomp/bounce collision handling; single `lossyScale` read in `FixedUpdate`.
   - `PlatformEnemy` & `PlatformEnemyShooter`: Cached `BoxCollider2D supportCollider`; replaced per-clear `new List<EnemyProjectile>(...)` with reusable `clearScratch`.
   - `ClimbEnvironment` & `SceneryAtmosphere`: Cached all `Shader.PropertyToID` IDs as `static readonly int`.
   - `CameraController`: Skips redundant `orthographicSize` writes unless aspect ratio or camera bounds actually change.
   - `ClimbFeedback`: Pre-caches popup score strings (`scoreTextCache`), gates particle counts and branch bend by `ClimbQualitySettings`, and returns early in `LateUpdate` when no feedbacks are animating.
   - `PatternPreviewRenderer`: Uses `ComputePreviewHash` instead of per-`OnGUI` `JsonUtility.ToJson` allocations.
2. **Enemy Projectile Pooling (`EnemyProjectilePool`)**:
   - Pre-allocates stack on demand up to `Capacity = 24`, resets `linearVelocity = Vector2.zero` on return, destroys overflow rather than growing heap, and validates `PlatformEnemy.Generation` each update so projectiles spawned by a recycled/disabled shooter return cleanly.
3. **Android Texture Compression (`TextureOptimizationReport.txt`)**:
   - Configured Android platform overrides across `19` textures using `ASTC_6x6` (compression quality `50`) and per-role `maxTextureSize` caps (`1024` for branch/trunk/canopy textures, `512` for enemies/clouds/scenery fronds, `256` for powerups & UI button). Verified zero change to all `14` sprite `bounds.size` and pivot values.
4. **Tiered Quality Profiles & Shader Pruning (`ClimbQualitySettings` + `TreeScenery.shader`)**:
   - `Low` / `Medium` / `High` control `particleMultiplier` (`0.45` / `0.80` / `1.0`), `allowBranchBend` (`false` on Low), shader `_SceneryQuality` (`0` / `1` / `2`), and mobile URP `renderScale` (`0.75` / `0.85` / `1.0`). Default initializes to `Medium` on mobile (`Application.isMobilePlatform`) and `High` on desktop, persisted via `PlayerPrefs`.
   - `TreeScenery.shader` early-skips `_Near` samples behind the opaque trunk center, skips `_Far`/`_Middle` when layer opacity `<= 0.001`, and disables `_UVBend`, `Haze`, and `Motes` when `_SceneryQuality < 0.5`.

5. **Playtesting, MPC & Endurance Overhead (`BeforeAfterBenchmarkReport.txt` / `ComprehensiveVerificationReport.txt`)**:
   - **Disabled state (`ExternalInputSource == null`, `ClimbGhostSettings.Enabled == false`)**: `0` agent ticks, `0` snapshot allocations, `0` event subscriptions; Ghost playback spawns zero colliders/`Rigidbody2D`s and limits long runs to `<= 12,000` samples via 2x uniform decimation.
   - **Upgraded strategic agent CPU cost (headless `6000.3.25f1`, `20` shared seeds)**: Mean decision time per physics step is **`0.154 ms`** (`Expert`), **`0.151 ms`** (`Elite Human-Like`, depth 4 beam + MPC + swept checks), **`0.194 ms`** (`Elite Analytical`, depth 5), and **`0.199 ms`** (`Oracle`), well under `2.0 ms/tick` with zero per-tick allocations.
   - **Fixed-step parity & Endurance memory**: `1x`, `2x`, `4x`, and `8x` produce bit-identical `8786` score (`87.86m`, `15` landings, `0` drift) over `600` ticks (`Seed 4242`). `12` consecutive high-speed (`8x`) endurance runs with `CompactAnalyticsMode = true` measured **`-8.0 KB`** net Mono heap delta (`0` leaks).
   - **Planner post-integration check (`BaselineMetrics_After.txt` & `GameplayBalancePerformance.txt`)**:
     - `7,680` pattern stress slots in `35.57 ms` (`4.63 ms / 1,000` slots, `0` GC0, `Missing Scripts: 0`, `Pool 24/24 PASS`, `5x Restart MonoDelta = 12.0 KB`).
     - `26,057`-slot Biome + Breakable Fairness stress suite ran in `83.0 ms` (`3.19 ms / 1,000` slots, `0` fairness or early-shooter violations).
     - `10` endurance `8x` runs under final `DefaultGameplay`: `MaxLiveBranches = 15`, net Mono heap delta **`+4.0 KB`** (`0` leaks), and bit-exact **`maxDrift = 0`** across `1x/2x/4x/8x` on `Seed 4242` (`Score = 8786`, `15` landings) and `1x/4x/8x` on `Seed 1007` (`Score = 22039`, `52` landings).
     - **Death presentation overhead**: Zero-alloc `ClimbDeathContext` value struct, pooled UI overlays, lazy-instantiated banner/highlight/shot-line (`0` idle cost in `LateUpdate`), and 4 reusable unscaled (`useUnscaledTime: 1`) `Death*.prefab` particle bursts scaled by `ClimbQualitySettings.ActiveParticleMultiplier`.

## 3. Project-Wide Recommendations (Out-of-Prototype Scope)

These settings live outside `Assets/Prototypes/TreeClimb/` (and were left untouched so sibling prototypes remain unaffected), but are recommended before shipping a standalone TreeClimb Android build:
- **URP Asset (`Mobile_RPAsset.asset`)**: Currently sets `m_SupportsHDR: 1` and `m_RenderScale: 0.8`. If bloom/HDR tone mapping is unnecessary for TreeClimb's stylized 2D look, setting `m_SupportsHDR: 0` saves mobile framebuffer bandwidth and half-float render target memory.
- **Physics2D Settings (`Physics2DSettings.asset`)**: Currently has `m_ReuseCollisionCallbacks: 0` and an all-layer `ffffffff...` collision matrix. Enabling `Reuse Collision Callbacks` (`true`) reduces Physics2D managed allocations per collision, and pruning unused layer-pair collisions reduces broadphase work.

## 4. Physical Android Profiling Workflow

1. Enable **Development Build** and **Autoconnect Profiler** in `File -> Build Profiles -> Android`, build an `.apk` targeting `TreeClimb.unity`, and install on a mid/low-end target phone.
2. In-game, open the debug overlay (`PatternDebugOverlay`) and test each quality tier (`Low` / `Medium` / `High`) plus `Scenery` and `Feedback VFX` isolation toggles during both steady climbing and high-speed `+10k` / rocket flight bursts.
3. Read live `PerformanceMonitor` metrics (`Avg FPS`, `1% Low FPS`, `Median / P95 / P99 ms`, `Spikes > 33.3ms`, `GC0`, `Managed / Allocated MB`, active `Platforms`, `ProjPool`). Reset stats (`Reset Perf`) after the first 2 seconds of scene load, play 60 seconds, and export (`Export Perf`).
4. Attach **Unity Profiler** (CPU Usage, Rendering, Memory -> `Take Sample`) and capture a **Frame Debugger** snapshot at altitude transitions (`Forest -> Canopy -> Sky`) to confirm draw calls, URP render passes, and actual Mali/Adreno ASTC memory footprint.
