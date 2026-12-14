# TreeClimb Developer Guide

Practical onboarding guide for developers working on `Assets/Prototypes/TreeClimb/` (`Unity 6000.3.25f1`, URP 2D/3D mixed pipeline targeting portrait Android + Windows desktop).

For exhaustive file inventories, invariants, and benchmark history, see [PROJECT_MAP.md](PROJECT_MAP.md), [ARCHITECTURE.md](ARCHITECTURE.md), and [DESIGN_RULES.md](DESIGN_RULES.md).

---

## 1. Entry Points & Execution Order

- **Scene**: `Scenes/TreeClimb.unity` (single active build scene).
- **Primary runtime coordinator**: `Scripts/Core/GameManager.cs` (`[DefaultExecutionOrder(-100)]`).
- **FixedUpdate execution chain**:
  1. `GameManager` (`-100`): height scoring, freeze timer ticks, lookahead platform generation & cleanup, fall-death check.
  2. `PlatformerMovingPlatform` (`-50`): kinematic oscillation, `StepStartTop` / `StepVelocity` snapshot, pair-specific one-way collision filtering.
  3. `PlatformEnemy` (`-40`): patrol movement, freeze checks, `StepStartBounds` / `StepVelocity` snapshot.
  4. `PlatformEnemyShooter` (`-30`): Sky-biome gating, shot anticipation pulse, pooled projectile firing.
  5. `PlayerController` (`0`): input sampling, horizontal steering, screen wrap, pre-solver bounds snapshot, bounce/stomp resolution.
  6. `ClimbSimulationRunner` (`+50`): automated playtesting, replay verification, and multi-speed (`1x..8x`) synchronization.
- **LateUpdate**: `EnemyDeathCinematic` (unscaled 4-phase death presentation), `CameraController` (1x human follow), `ClimbEnvironment` (`+100`, scenery & bark strip updates), and `ClimbFeedback` (particles, squash/stretch, branch bend, URP render-time camera shake).

---

## 2. Major Systems & Responsibilities

| Area | Key Scripts | What It Does |
| --- | --- | --- |
| **Core & Lifecycle** | `GameManager`, `GameplayProfile`, `ClimbQualitySettings`, `ClimbAudioEvents` | Run state (`NotStarted`/`Playing`/`GameOver`), profile cloning & practice protection, quality tiers (`Low`/`Medium`/`High`), zero-alloc audio hooks. |
| **Audio Implementation** | `ClimbAudioController`, `ClimbAudioProfile`, `ClimbAudioEventConfig`, `ClimbAudioTypes` | Subscribes to `ClimbAudioEvents`, resolves variations/layers/context overrides & response curves on an isolated RNG, manages bounded one-shot voice pool + Rocket/Freeze loops, routes through `TreeClimbAudioMixer` with +12 dB DSP headroom. |
| **Player & Camera** | `PlayerController`, `CameraController` | Bounce physics, keyboard/touch/tilt or `IClimbInputSource` steering, powerup flight/protection, aspect-safe vertical camera follow. |
| **Platform Generation** | `PlatformGenerator`, `PlatformerMovingPlatform`, `PlatformerBreakablePlatform` | Streaming branch placement, `LiveBranchEntry` overlap caching, pickup/enemy spawning, `EnemyProjectilePool` ownership. |
| **Procedural Patterns** | `EncounterDirector`, `PatternPlanner`, `PatternReachability`, `BreakableFairnessValidator` | Score- and biome-paced encounter selection, deterministic slot synthesis, reachability checks, 4-tier breakable fairness enforcement. |
| **Enemies** | `PlatformEnemy`, `PlatformEnemyShooter`, `EnemyProjectile`, `EnemyProjectilePool` | Static/moving/shooting enemies, `Generation` token for stale-projectile detection, bounded projectile pool (capacity `24`). |
| **Scenery & Bark** | `ClimbEnvironment`, `ClimbEnvironment.Bark`, `BarkVariation`, `ClimbBiomeProgression`, `Shaders/TreeScenery.shader`, `Shaders/SkyAtmosphere.cginc` | Altitude-banded parallax forest/canopy/sky backdrop, deterministic hash-based bark tile transitions (`FullTextureBlend` & `ContinuousGrain`), detail overlays, and shared biome thresholds (`SkyEntryY`, `ShooterUnlockY`). |
| **Presentation & UI** | `ClimbFeedback`, `EnemyDeathCinematic`, `ClimbDeathContext`, `TreeClimbUI` | Pooled world-space VFX emitters, authoritative pre-cleanup death context capture, 4-phase unscaled death sequence, legacy `UnityEngine.UI` HUD. |
| **Playtesting & Balance Lab** | `Scripts/Playtesting/*`, `Editor/BalanceLab/*` | Real-physics AI agents via `PlayerController.ExternalInputSource`, deterministic replays, calibration, and analytics dashboards. |

---

## 3. How Gameplay Configuration Works

- Production tuning lives in `Configuration/Gameplay/DefaultGameplay.asset` (`GameplayProfile` ScriptableObject).
- At run start, `GameManager.ResolveTuning()` instantiates a hidden runtime clone (`HideFlags.HideAndDontSave`) of the active profile and applies it to `GameManager`, `PlayerController`, `PlatformGenerator`, and `CameraController`. Runtime overrides never mutate `.asset` files on disk.
- Any debug override (designer difficulty override, `+10k` rocket skip, `PatternDebugOverlay` forcing, external agent/replay profile) sets `IsPractice = true` via OR-accumulation, guaranteeing `0 XP` and zero persistent highscore/collectible writes.

---

## 4. How Procedural Generation Is Structured

1. `PlatformGenerator.StepGenerationAndCleanup()` ensures branches are generated ahead of the camera and cleans up branches behind `platformCleanupDistance`.
2. When patterns are enabled, `EncounterDirector` evaluates score pacing, recovery cadence, and biome eligibility (`ClimbBiomeSnapshot`) to decide whether to start a pattern or place an ordinary branch.
3. `PatternPlanner.PlanSequence()` synthesizes a `PlannedSequence` using caller-owned deterministic `System.Random` streams and a fixed `retryBudget` (never wall-clock timeouts).
4. Every candidate passes `PatternReachability` checks (jump arc + screen wrap) and `BreakableFairnessValidator` checks (tiered continuation/bypass/recovery rules).
5. `PlatformGenerator` commits queued slots into scene objects, tracks them in `LiveBranchEntry` caches, and spawns enemies/pickups using biome-filtered weights.

---

## 5. How the Scenery & Bark System Works

- `ClimbEnvironment` (`[ExecuteAlways]`) reads its active `SceneryProfile` (`Configuration/Environment/Test.asset` by default) and drives `Shaders/TreeScenery.shader` via cached `Shader.PropertyToID` handles.
- **Backdrop (`CLIMB_FOREST`)**: Fullscreen quad rendering sky gradients, clouds, distant canopy crown, haze, motes (`SkyAtmosphere.cginc`), and 3 parallax forest layers. Above the canopy, uniform branching skips forest texture reads.
- **Trunk & Bark (`ClimbEnvironment.Bark.cs` + `BarkVariation.cs`)**:
  - Pooled trunk meshes align to `TrunkProfile` logical rows.
  - `BarkVariation` uses stateless hash-based PRNG (`Roll(seed, index, stream)`) so any altitude can be evaluated in random access with identical results in Edit Mode previews and Play Mode, completely independent of gameplay RNG.
  - `CLIMB_BARK_BLEND` blends adjacent bands (`_MainTex` -> `_NextBark`) along organic grain boundaries, with optional `_BaseBark` anchoring in `ContinuousGrain` mode.
  - `CLIMB_BARK_DETAIL` renders pooled transparent surface marks (knots, moss, lichen) clipped safely inside trunk edges.
- **Biome Contract**: `ClimbBiomeProgression` derives `SkyEntryY` and `ShooterUnlockY` directly from `ClimbEnvironment.EffectiveCanopyHeights` so gameplay shooter gating stays aligned with visual scenery without GPU or Editor dependencies.

---

## 6. Runtime & Editor Tool Interaction

- **Gameplay Designer** (`Tree Climb > Gameplay Designer`): Edits `GameplayProfile` assets and previews patterns offline via `PatternPreviewRenderer` (uses its own `PatternPlanner` + hash cache; never mutates live runtime PRNGs).
- **Scenery View** (`Tree Climb > Scenery View`) & **Artist Tools** (`Tree Climb > Artist Tools`): Preview `SceneryProfile` and bark demos at arbitrary heights via `ClimbEnvironment.previewHeight` / `previewQuality` without modifying gameplay state, and implement/audition/mix gameplay audio via the **Audio** tab (`Documentation/AUDIO_GUIDE.md`).
- **Balance Lab** (`Tree Climb > Balance Lab`): Drives `ClimbSimulationRunner` and `ClimbPlaytestAgent` in Play Mode for multi-seed experiments, calibration, and failure replays.
- **Verification Suites** (`Editor/Verification/`): Headless Edit Mode and Play Mode batchmode regression suites (see `AGENTS.md` for commands).

---

## 7. Where to Add New Functionality

- **New gameplay mechanic / powerup**: `Scripts/Powerups/` or `Scripts/Player/`, wired through `GameplayProfile` + `PlatformGenerator` + `ClimbAudioEvents` + `ClimbFeedback`.
- **New enemy behavior**: `Scripts/Enemies/` (respect `PlatformEnemy.Generation`, freeze hooks, and `ClimbBiomeProgression`).
- **New procedural pattern**: `Scripts/Patterns/PatternData.cs` + `EncounterDirector` + `PatternPlanner` (add verification coverage in `Editor/Verification/PlatformerPatternVerification.cs`).
- **New scenery / bark feature**: `Scripts/Environment/` + `Shaders/TreeScenery.shader` + `Editor/Inspectors/ClimbEnvironmentEditor*.cs` (keep `SceneryProfile` defaults backward-compatible).
- **New gameplay audio cue or playback feature**: Raise events through `ClimbAudioEvents` from the authoritative gameplay script and configure playback in `Scripts/Audio/` + `Configuration/Audio/DefaultAudioProfile.asset` (see [AUDIO_GUIDE.md](AUDIO_GUIDE.md)).
- **New editor tool**: `Editor/<ToolArea>/` in `TreeClimb.Editor` namespace (never reference `UnityEditor` from `Scripts/`).

---

## 8. Coding Conventions, Performance, Determinism & Serialization

### Visual Readability & Formatting Conventions

Enforced where supported by the root `.editorconfig` (scoped to `Assets/Prototypes/TreeClimb/**`). Additional human-readability rules that cannot be enforced automatically:

1. **Visual readability takes priority over compactness** — do not optimize for minimum line count.
2. **Separate logical operations with whitespace** — use one blank line between distinct operations and around control-flow blocks; use two blank lines between major logical sections inside substantial methods.
3. **Always use explicit braces** — wrap single-statement `if`, `else`, `for`, `foreach`, and `while` bodies in `{ }` (including early returns).
4. **Avoid nested ternary expressions** — replace chained or nested `? :` operators with explicit `if`/`else if`/`else` (simple single-condition ternaries remain fine).
5. **Extract descriptive intermediate variables** — name complex boolean conditions and multi-step calculations while preserving short-circuit and floating-point evaluation order.
6. **Keep line lengths comfortable (~100–120 chars)** — format long method calls, constructors, initializers, editor GUI blocks, and shader expressions vertically.
7. **Use concise section comments** — divide substantial methods and field groups with short navigation headings (no decorative banners).
8. **Preserve naming & namespaces** — C# 9.0 max, 4-space indentation, Allman braces, `camelCase` fields (no `_` prefix), `PascalCase` types/methods/properties, `TreeClimb` (runtime) and `TreeClimb.Editor` (editor) namespaces (except `TreeSceneryShaderGUI` and legacy scenery editors kept global for shader/Unity references), no `#region` blocks.
9. **Preserve performance, behaviour, and determinism** — formatting must never add allocations, alter execution order, or change RNG/physics math.

#### Representative Examples

**Separating conditions & replacing nested ternaries:**

```csharp
// Avoid: dense, nested ternary, inline compound boolean
touchControls.SetActive(State == PlatformerRunState.Playing && !IsPaused && player.controlMode == PlatformerControlMode.TouchButtons);
controlModeLabel.text = "Controls: " + (player.controlMode == PlatformerControlMode.Keyboard ? "Keyboard" :
    player.controlMode == PlatformerControlMode.TouchButtons ? "Touch buttons" :
    player.TiltAvailable ? "Device tilt" : "Tilt unavailable - choose Touch");

// Prefer: explicit intermediate boolean and clear control flow
bool showTouchControls =
    State == PlatformerRunState.Playing &&
    !IsPaused &&
    player.controlMode == PlatformerControlMode.TouchButtons;

touchControls.SetActive(showTouchControls);

string controlModeDescription;

if (player.controlMode == PlatformerControlMode.Keyboard)
{
    controlModeDescription = "Keyboard";
}
else if (player.controlMode == PlatformerControlMode.TouchButtons)
{
    controlModeDescription = "Touch buttons";
}
else if (player.TiltAvailable)
{
    controlModeDescription = "Device tilt";
}
else
{
    controlModeDescription = "Tilt unavailable - choose Touch";
}

controlModeLabel.text = "Controls: " + controlModeDescription;
```

**Explicit braces & separated control flow:**

```csharp
// Avoid
if (!IsAlive || IsPaused) return;
if (player.HighestY - player.Body.position.y > deathFallDistance)
    GameOver(ClimbDeathOrigin.Fall, player.Body.position);

// Prefer
if (!IsAlive || IsPaused)
{
    return;
}

float fallDistance = player.HighestY - player.Body.position.y;

if (fallDistance > deathFallDistance)
{
    GameOver(ClimbDeathOrigin.Fall, player.Body.position);
}
```

### Performance, Determinism & Serialization

- **Performance (Android target)**:
  - Keep `Update` / `FixedUpdate` / `LateUpdate` allocation-free (no per-frame LINQ, temporary collections, `GetComponent`, or `string.Format`).
  - Cache `Shader.PropertyToID` values and reuse `MaterialPropertyBlock` and scratch lists.
  - Scale visual cost only through `ClimbQualitySettings`; never let quality settings change physics or generation.
- **Determinism**:
  - Never branch generation logic on wall-clock time (`Stopwatch` in `PatternPlanner` is telemetry-only).
  - Keep bark variation RNG completely separate from gameplay/pattern RNG.
  - Preserve `FixedUpdate` execution order and pre-solver state snapshots so `1x..8x` simulation speeds produce identical scores (`maxDrift == 0`).
- **Unity serialization safety**:
  - Do **not** add `.asmdef` files without migrating all `MonoScript` references across `Scenes/`, `Prefabs/`, and `Configuration/`.
  - Do **not** rename serialized fields, MonoBehaviour/ScriptableObject types, or `.meta` GUIDs without `[FormerlySerializedAs]` migration and inspector/verification checks.
  - Preserve sprite `bounds.size` and pivot ratios when updating textures in `Art/`.
