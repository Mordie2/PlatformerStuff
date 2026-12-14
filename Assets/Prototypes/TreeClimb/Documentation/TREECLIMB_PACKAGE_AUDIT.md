# TreeClimb — Modular Package Architecture & Dual-Project Compatibility Audit

**Audit Date:** 2026-12-14  
**Mode:** Strictly read-only technical audit (no project code, scenes, prefabs, packages, or settings modified)  
**Companion Documents:**
- [TREECLIMB_HOST_INTEGRATION.md](TREECLIMB_HOST_INTEGRATION.md) — Boomluisteraar host architecture, `JUMPUP` retirement plan, integration contract, and thin host adapter design.
- [ASTRA_PACKAGE_IMPLEMENTATION_PROMPT.md](ASTRA_PACKAGE_IMPLEMENTATION_PROMPT.md) — Self-contained implementation handoff prompt for Astra High.

---

## A. Executive Summary

Extracting **TreeClimb** (`D:\Unity\PlatformerMinigame`) into a reusable, configurable Unity package for **Project-Boomluisteraar** (`D:\School\imt&s\Unity\Project-Boomluisteraar`) is **highly feasible and low-risk once six concrete blockers are resolved**.

### Key Audit Findings

1. **Engine & Pipeline Parity Is Strong**: Both projects run **Unity `6000.3.25f1 (e1dba0a9aba4)`** with identical resolved versions of URP (`17.3.0`), Input System (`1.20.0`, New Input System only), uGUI (`2.0.0`), 2D Sprite (`1.0.0`), Test Framework (`1.6.0`), Linear color space, Android IL2CPP ARM64, and the exact same URP 3D Forward/Forward+ pipeline assets (`Mobile_RPAsset`, `PC_RPAsset`).
2. **Zero External Root-Asset Coupling in TreeClimb**: Nothing inside `Assets/Prototypes/TreeClimb/` references any file outside that folder (not even `Assets/InputSystem_Actions.inputactions`). TreeClimb uses zero custom tags, zero custom layers, zero `[SerializeReference]` fields, and zero runtime reflection.
3. **Six Unconditional Compile Blockers Into Development Code**: Core playable scripts cannot compile without `Scripts/Playtesting/` and `Scripts/Diagnostics/` today due to direct references to `ClimbSimulationRunner`, `SimulationRunMode`, `ClimbGhostController`, `IClimbInputSource`, and `PerformanceMonitor` (plus `#if UNITY_EDITOR` ghost references in `TreeClimbUI.cs` that still compile inside the host's Unity Editor!). Furthermore, `GameManager.cs:797` currently attaches `ClimbGhostController` in Release builds, recording 25 Hz samples and writing `.ghost.json` files to `Application.persistentDataPath/TreeClimbGhosts/`.
4. **Critical Audio Licensing Contamination in Active Scene**: Contrary to `AGENT_SOUND_DESIGN_REPORT.md`, `Scenes/TreeClimb.unity:4380` currently binds `ClimbAudioController.audioProfile` to `Configuration/Audio/AgentSoundDesign.asset` (`5a41a26266f320047a1bdf55bfa74639`), pulling **54 Epidemic Sound Free Developer Plan `.wav` clips** (strictly local prototyping only; non-distributable) directly into the scene's transitive closure.
5. **Critical GUID Collision With Boomluisteraar's Existing `JUMPUP` Copy**: Boomluisteraar already contains an older snapshot of TreeClimb under `Assets/Minigames/JUMPUP/` (15 `namespace TreeClimb` scripts + 5 prefabs + 1 material + 1 sprite) and `Assets/Scenes/JUMPUP.unity`. **All 23 assets share identical Unity GUIDs with TreeClimb** (including `TreeClimb.unity` / `JUMPUP.unity` = `c739cb5857566014eb71fe2e2f094abc`). Installing a TreeClimb package without first retiring `JUMPUP` will cause immediate duplicate-GUID and duplicate-type failures. Fortunately, only 3 host files plus `EditorBuildSettings` reference `JUMPUP`, and no progression/XP/collectible system is wired to it yet.
6. **Orientation & Lifecycle Conflict**: Boomluisteraar uses `AutoRotation` (all 4 orientations), while TreeClimb requires Portrait (`720x1280`). TreeClimb also mutates `Application.targetFrameRate` without restoring it, writes prototype `PlayerPrefs` keys for scores/collectibles, and has an unguarded `AudioListener` on its camera.

### Recommended Architecture (Summary)

Adopt **Option B + Validated Export (Element of Option E)**:
- **Single Runtime UPM Package (`com.treeclimb.runtime`)** embedded directly inside `D:\Unity\PlatformerMinigame\Packages\com.treeclimb.runtime\` as the **single source of truth** (zero duplicated runtime code).
- **Clean Assembly Boundary**: `TreeClimb.Runtime.asmdef` (core playable runtime + minimal integration API + `TreeClimbExperience` + `ClimbProfilerMarkers`) and a tiny `TreeClimb.Runtime.Editor.asmdef` (~4 lightweight inspector/shader helpers, zero dependency on Artist Tools or Balance Lab).
- **Development Infrastructure Retained in Standalone Project**: `Scripts/Playtesting/` (24 scripts), `PerformanceMonitor`, `FPSCounter`, `PatternDebugOverlay`, `Editor/ArtistTools/`, `Editor/GameplayDesigner/`, `Editor/SceneryDesigner/`, `Editor/BalanceLab/`, `Editor/Setup/`, `Editor/Verification/`, `Audio/AgentExperiment/`, `AgentSoundDesign.asset`, `Tools/SoundSourcing/`, and dev presets remain in `D:\Unity\PlatformerMinigame\Assets\Prototypes\TreeClimb\` under `TreeClimb.Development.asmdef` + `TreeClimb.Development.Editor.asmdef` (referencing `TreeClimb.Runtime`).
- **Editable Host Configuration via Standard Inspector + UPM `Samples~`**: `GameplayProfile`, `SceneryProfile`, `ClimbAudioProfile`, and the new `TreeClimbExperience` all support `[CreateAssetMenu]` and full standard-Inspector customization. Editable starter copies ship in `Packages/com.treeclimb.runtime/Samples~/EditableProfiles/` so Boomluisteraar never modifies immutable package cache files.
- **Distribution for Academic Collaboration**: Versioned `.tgz` tarball exported via a lightweight Editor Distribution Builder (with automated transitive dependency & Epidemic Sound licensing validation) as the zero-auth default for teammates, with Git subpath URL (`?path=/Packages/com.treeclimb.runtime#vX.Y.Z`) supported from the exact same folder.
- **Option C (Optional Authoring Tools Package)** is deferred cleanly as a non-blocking Phase 2 option rather than over-engineering Phase 1.

---

## B. Dual-Project Compatibility Report

### B.1 Project Baselines

| Property | Source — TreeClimb (`PlatformerMinigame`) | Host — Boomluisteraar (`Project-Boomluisteraar`) |
|---|---|---|
| **Absolute Local Path** | `D:\Unity\PlatformerMinigame` | `D:\School\imt&s\Unity\Project-Boomluisteraar` |
| **Unity Version** | `6000.3.25f1 (e1dba0a9aba4)` | `6000.3.25f1 (e1dba0a9aba4)` |
| **Git Remote** | `https://github.com/Mordie2/PlatformerStuff.git` | `https://github.com/JorisWassink/Project-Boomluisteraar.git` |
| **Current Branch** | `Audio-test` (tracks `origin/Audio-test`) | `dataTesting` (tracks `origin/dataTesting`) |
| **Current Commit** | `f4c82e24f59b468659a33b1440cf52697e543309` | `6b9815e5a7233d3ccae8b3a8a6c3dd577cbcd5f3` |
| **Working Tree Status** | Clean (baseline before audit docs) | Clean (remains 100% untouched) |
| **Render Pipeline** | URP 3D (`PC_RPAsset` Forward+ / `Mobile_RPAsset` Forward) | URP 3D (`PC_RPAsset` Forward+ / `Mobile_RPAsset` Forward) |
| **Target Platforms** | Android (ARM64 IL2CPP) + Windows Desktop | Android (ARM64 IL2CPP) + Windows Desktop |
| **Assembly Definitions** | None under `Assets/` (`Assembly-CSharp` / `-Editor`) | None under `Assets/` (`Assembly-CSharp` / `-Editor`) |
| **Scripts Count** | 123 `.cs` (`73` runtime: `49` core + `24` playtesting; `50` editor) | 52 `.cs` (`32` host runtime + `15` `JUMPUP` + `5` editor) |
| **Relevant Docs** | `AGENTS.md`, `Documentation/*.md` (20 files), `AGENT_SOUND_DESIGN_REPORT.md`, `Tools/SoundSourcing/README.md` | `README.md` (1-line title only) |

### B.2 Unity Package & Manifest Discrepancy Comparison

| Package | TreeClimb (`manifest` / `lock`) | Boomluisteraar (`manifest` / `lock`) | Compatibility Assessment |
|---|---|---|---|
| `com.unity.render-pipelines.universal` | `17.3.0` / `17.3.0` (builtin) | `17.6.0` / `17.3.0` (builtin) | **Match at runtime.** See discrepancy note below. |
| `com.unity.inputsystem` | `1.20.0` / `1.20.0` | `1.20.0` / `1.20.0` | **Exact match.** |
| `com.unity.ugui` | `2.0.0` / `2.0.0` (builtin) | `2.6.0` / `2.0.0` (builtin) | **Match at runtime.** |
| `com.unity.2d.sprite` | `1.0.0` / `1.0.0` (builtin) | `1.0.0` / `1.0.0` (builtin) | **Exact match.** |
| `com.unity.test-framework` | `1.6.0` / `1.6.0` (builtin) | `1.8.0` / `1.6.0` (builtin) | **Match at runtime.** |
| `com.unity.ai.navigation` | `2.0.14` | `2.0.14` | Exact match (not used by TreeClimb). |
| `com.unity.collab-proxy` | `2.13.6` | `2.13.6` | Exact match (editor only). |
| `com.unity.visualscripting` | `1.9.12` | `1.9.12` | Exact match (not used by TreeClimb). |
| `com.unity.ide.rider` / `visualstudio` | `3.0.40` / `2.0.26` | `3.0.38` / `2.0.26` | Editor-only IDE packages; irrelevant to runtime. |
| `com.unity.timeline` | `1.8.13` | *Not installed* | Not used by TreeClimb runtime. |
| `com.unity.multiplayer.center` | `1.0.1` | *Not installed* | Not used by TreeClimb runtime. |
| `com.unity.nuget.newtonsoft-json` | *Not installed* | `3.2.2` | Used by Boomluisteraar `DataGetter`; not needed by TreeClimb. |
| `com.unity.sdk.linux-x86_64` + toolchain | *Not installed* | `1.1.1` | Host build toolchain; irrelevant to TreeClimb. |
| Built-in `com.unity.modules.*` | 34 modules (includes `vr`) | 33 modules (omits `vr`) | TreeClimb uses `physics2d`, `audio`, `particlesystem`, `ui`, `imageconversion`, `jsonserialize` — all present in both. |

**Why Boomluisteraar's `manifest.json` Requests Higher Versions Than `packages-lock.json`**:
In Unity `6000.3.25f1`, `com.unity.render-pipelines.universal`, `com.unity.ugui`, and `com.unity.test-framework` are `source: "builtin"` packages pinned to the Editor installation (`17.3.0`, `2.0.0`, `1.6.0`). Boomluisteraar's `manifest.json` was previously touched by a newer Unity 6.x editor (or manual edit) requesting `17.6.0` / `2.6.0` / `1.8.0`. When Unity `6000.3.25f1` resolves packages, it overrides those built-in packages back to `17.3.0` / `2.0.0` / `1.6.0` in `packages-lock.json`.  
**Package Manifest Guidance**: Declare conservative minimum dependencies in `com.treeclimb.runtime/package.json`:
- `"com.unity.render-pipelines.universal": "17.3.0"`
- `"com.unity.inputsystem": "1.20.0"` (or `"1.11.0"`)
- `"com.unity.ugui": "2.0.0"`
- `"com.unity.2d.sprite": "1.0.0"`  
Do **not** modify Boomluisteraar's `manifest.json` versions for unrelated packages.

### B.3 Technical Subsystem Compatibility Matrix

| Domain | TreeClimb Standalone | Boomluisteraar Host | Conflict? | Severity & Handling |
|---|---|---|---|---|
| **Scripting & API** | `.NET Standard 2.1` (`apiCompatibilityLevel: 6`), empty `scriptingDefineSymbols`, `allowUnsafeCode: 0`, C# 9.0 | Identical (`apiCompatibilityLevel: 6`, empty defines, `allowUnsafeCode: 0`) | No | None. |
| **Android Build** | IL2CPP, ARM64, Vulkan + GLES3 (`Automatic: 0`), `MinSdk: 25`, `androidUseSwappy: 1`, ASTC default | IL2CPP, ARM64, Vulkan + GLES3 (`Automatic: 0`), `MinSdk: 26`, `androidUseSwappy: 0`, ASTC default | Minor (`MinSdk 26 > 25`, Swappy off) | **Low.** `MinSdk 26` is strictly compatible; ASTC overrides on TreeClimb `.png` assets remain valid. |
| **Color Space & URP** | Linear (`1`). `Mobile_RPAsset` (`5e6cbd92...`, Forward, `renderScale: 0.8`, HDR on), `PC_RPAsset` (`4b83569d...`, Forward+) | Linear (`1`). Exact same `Mobile_RPAsset` (`5e6cbd92...`) & `PC_RPAsset` (`4b83569d...`, `GPUResidentDrawerMode: 1`) | No | **Low.** `TreeScenery.shader` and URP sprite/particle shaders (`13c02b14...`, `0406db5a...`) work on both renderers. |
| **Quality Levels** | 2 levels: `0: Mobile`, `1: PC` | `dataTesting` has only `0: Mobile` (excludes Standalone); Graphics fallback uses `PC_RPAsset` | Minor | **Low.** `ClimbQualitySettings` reads `GraphicsSettings.currentRenderPipeline`, not quality indices. |
| **Physics2D & Time** | Gravity `(0, -9.81)`, `Fixed Timestep ≈ 0.02` (`2822399/141120000`), `AutoSyncTransforms: 0`, `ReuseCollisionCallbacks: 0`, all-layer collision matrix | Gravity `(0, -9.81)`, `Fixed Timestep: 0.02`, `AutoSyncTransforms: 0`, `ReuseCollisionCallbacks: 1`, all-layer collision matrix | No | **Safe.** Verified `PlayerController.TryBounce` (`PlayerController.cs:521-659`) never caches `Collision2D` across frames, so host `ReuseCollisionCallbacks: 1` is 100% safe and reduces GC. |
| **Tags & Layers** | Tags: `[]`, Layers: built-in `0..5` only, Sorting: `Default` | Tags: `[]`, Layers: built-in `0..5` + Layer `6: Terrain`, Sorting: `Default` | No | **Zero conflict.** TreeClimb uses zero custom tags/layers. |
| **Input System** | `activeInputHandler: 1` (New only). Polls `Keyboard.current`, `GravitySensor.current`, `Accelerometer.current` + UI `PlatformerTouchButton`. Inline `DefaultInputActions` on `EventSystem` | `activeInputHandler: 1` (New only). `DontDestroyOnLoad` `InputManager` + `PlayerInput` (`Assets/Input/InputActions.inputactions` `OnTap`), package `EventSystem` actions | **Yes (Host `DontDestroyOnLoad` `InputManager`)** | **Medium.** Host adapter must call `InputManager.SetUIMode(true)` while TreeClimb is active so host pointer raycasts don't fire against a null camera. `PlatformerEventSystemScope` handles additive `EventSystem` yielding. |
| **UI & Fonts** | Legacy `UnityEngine.UI.Text`, `Nunito-Regular.ttf` / `Nunito-ExtraBold.ttf`, `CanvasScaler` `ScaleWithScreenSize` (`720x1280`), `PlatformerSafeArea` | `TMPro` (`TextMeshProUGUI`), `CanvasScaler` `ConstantPixelSize` | No | **Zero conflict.** TreeClimb UI is self-contained inside its own Canvas; no TMP dependency required. |
| **Audio** | `ClimbAudioEvents` -> `ClimbAudioController` -> `TreeClimbAudioMixer.mixer` (10 buses, +12 dB headroom). `Main Camera` has enabled `AudioListener`. `AudioManager`: 32 real / 512 virtual voices, DSP 1024 | **No audio system exists** (0 clips, 0 mixers, 0 AudioSources). Host `Main Camera`s have `AudioListener`. Identical `AudioManager.asset`. | **Additive `AudioListener` risk** | **Low (Single) / Medium (Additive).** Add `PlatformerAudioListenerScope` to disable local `AudioListener` if another active one exists. Future FMOD migration is clean via `ClimbAudioEvents`. |
| **Screen Orientation** | Portrait locked (`defaultScreenOrientation: 0`, Portrait only) | AutoRotation (`defaultScreenOrientation: 4`, all 4 orientations enabled) | **YES — Conflict** | **High.** Host adapter / optional global scope must lock `Screen.orientation = ScreenOrientation.Portrait` on enter and restore prior orientation & autorotate flags on exit. |
| **Global State Side Effects** | `MobileFrameRate` & `ClimbQualitySettings` set `Application.targetFrameRate = 60` (unrestored); `ClimbQualitySettings` mutates URP `renderScale` (restored on `OnDestroy`); `PlayerPrefs` writes for scores, collectibles, quality, ghost; `ClimbGhostController` writes `.ghost.json` to `persistentDataPath` | Does not set `targetFrameRate`, `orientation`, `QualitySettings`, or `PlayerPrefs` | **Yes — Side-effect leakage** | **High.** Must restore `targetFrameRate` & `renderScale`, gate `PlayerPrefs` behind host-managed progression mode, and remove `ClimbGhostController` from `TreeClimb.Runtime`. |
| **Existing Minigame GUIDs** | `TreeClimb.unity` (`c739cb58...`), 5 prefabs, 1 mat, 1 sprite, 15 core scripts | `Assets/Scenes/JUMPUP.unity` (`c739cb58...`) + `Assets/Minigames/JUMPUP/` (**exact same 23 GUIDs!**) | **YES — Critical Blocker** | **Critical.** Must delete `Assets/Minigames/JUMPUP/` and `Assets/Scenes/JUMPUP.unity` in Boomluisteraar before installing `com.treeclimb.runtime`. |

---

## C. Runtime Dependency Inventory (`com.treeclimb.runtime`)

### C.1 Transitive Closure & Classification Summary

All assets required for playable runtime live exclusively under `Assets/Prototypes/TreeClimb/` (zero references outside it).

#### 1. Required Runtime Scripts (`TreeClimb.Runtime.asmdef` — 48 existing + ~6 small new integration/decoupling files)

| Subsystem | Scripts Included in `TreeClimb.Runtime` | Notes / Required Changes |
|---|---|---|
| **Core (6)** | `GameManager.cs`, `GameplayProfile.cs`, `MobileFrameRate.cs`, `PlatformerEventSystemScope.cs`, `ClimbQualitySettings.cs`, `ClimbAudioEvents.cs` | Decouple `GameManager` from `ClimbSimulationRunner` & `ClimbGhostController` via `IClimbSimulationHook` & `ManagerInitialized`; add `SubsystemRegistration` reset to `ClimbQualitySettings`; make `targetFrameRate` reversible; gate `PlayerPrefs` behind `ExternalProgression`. |
| **Audio (4)** | `ClimbAudioController.cs`, `ClimbAudioProfile.cs`, `ClimbAudioEventConfig.cs`, `ClimbAudioTypes.cs` | Clean as-is. Zero editor/playtesting dependencies. |
| **Player (2 + 1 moved)** | `PlayerController.cs`, `CameraController.cs`, + moved `IClimbInputSource.cs` (extracted from `Playtesting/ClimbInputSources.cs`) | Keeps zero-overhead external input hook for standalone Playtesting without referencing `TreeClimb.Development`. |
| **Platforms (4)** | `PlatformGenerator.cs`, `PlatformerMovingPlatform.cs`, `PlatformerBreakablePlatform.cs`, `MovingBranchSocket.cs` | Replace `SimulationRunner.Mode` checks (`PlatformGenerator.cs:1148`, `PlatformerMovingPlatform.cs:136`) with `IClimbSimulationHook`; remove direct `AddComponent<PatternDebugOverlay>()` (`PlatformGenerator.cs:447-450`) in favor of `ManagerInitialized` hook. |
| **Patterns (7)** | `EncounterDirector.cs`, `PatternPlanner.cs`, `PatternReachability.cs`, `BreakableFairnessValidator.cs`, `PatternData.cs`, `PlannedSlot.cs`, `PlannerContext.cs` | Pure runtime, zero dev dependencies. (`PatternDebugOverlay.cs` excluded -> `TreeClimb.Development`.) |
| **Enemies (5)** | `PlatformEnemy.cs`, `PlatformEnemyShooter.cs`, `EnemyDifficultyStage.cs`, `EnemyProjectile.cs`, `EnemyProjectilePool.cs` | Pure runtime. |
| **Powerups (1)** | `LeafPowerup.cs` | Pure runtime. |
| **Environment (7)** | `ClimbEnvironment.cs`, `ClimbEnvironment.Bark.cs`, `BarkVariation.cs`, `ClimbBiomeProgression.cs`, `SceneryAtmosphere.cs`, `SceneryProfile.cs`, `TrunkProfile.cs` | Keep `#if UNITY_EDITOR` preview hooks lightweight (zero external editor deps; uses `UnityEditor.Undo`/`SceneView` only under `#if UNITY_EDITOR`). Add public `ApplyProfile(SceneryProfile)` helper for runtime experience switching. |
| **Presentation (3)** | `ClimbFeedback.cs`, `EnemyDeathCinematic.cs`, `ClimbDeathContext.cs` | Move `[assembly: InternalsVisibleTo(...)]` from `ClimbDeathContext.cs:2-4` into `Runtime/AssemblyInfo.cs`. |
| **Progression (3)** | `ClimbScores.cs`, `PlatformerCollectibleRewards.cs`, `PlatformerRunResult.cs` | Add `RunInstanceId` (`Guid`) and `IsPractice` to `PlatformerRunResult` (keep existing constructors); allow suppressing `PlayerPrefs` in `ClimbScores` and `PlatformerCollectibleRewards` when `ExternalProgression == true`. |
| **UI (3)** | `TreeClimbUI.cs`, `PlatformerSafeArea.cs`, `PlatformerTouchButton.cs` | Decouple `TreeClimbUI.cs` from `PerformanceMonitor` (`lines 33,48,57-61,215,278`) and `ClimbGhost*` (`lines 64,280-380`) via optional runtime debug/diagnostics delegate hooks registered by `TreeClimb.Development`. |
| **Diagnostics (1 tiny)** | `ClimbProfilerMarkers.cs` | Pure `Unity.Profiling.ProfilerMarker` struct (~25 lines, zero dependencies, zero runtime cost when profiler detached). Keeps 7 core scripts unchanged. |
| **New Integration & Scope Files (~5)** | `AssemblyInfo.cs`, `IClimbSimulationHook.cs`, `PlatformerAudioListenerScope.cs`, `TreeClimbExperience.cs`, `TreeClimbSession.cs` (`TreeClimbLaunchRequest`, `TreeClimbGlobalStateScope`) | Minimal public integration facade, experience asset, additive `AudioListener` guard, and reversible global state scope. |

#### 2. Optional Lightweight Runtime Editor Scripts (`TreeClimb.Runtime.Editor.asmdef` — 4 small files)

These are **not required for runtime compilation**, contain zero Artist Tools/Balance Lab dependencies, and preserve clean standard-Inspector ergonomics in the host project:
- `TreeSceneryShaderGUI.cs` — prevents Unity's missing `CustomEditor "TreeSceneryShaderGUI"` console warning if a host developer inspects a `TreeScenery` material.
- `EnemyDifficultyStageDrawer.cs` — clean percentage slider & foldout for difficulty stages in Inspector.
- `ClimbEnvironmentSaveHandler.cs` — keeps `[ExecuteAlways]` scenery preview fresh on scene save.
- `TreeClimbRuntimeInspectorHelpers.cs` (new, tiny) — auto-populates `TreeClimbAudioMixer.mixer` default when creating a new `ClimbAudioProfile` via `Create > Tree Climb > Audio Profile` and adds a one-click validation readout on `TreeClimbExperience`.

#### 3. Required Runtime Assets (Transitive Closure of `TreeClimb.unity`, Cleaned of Restricted Audio)

| Category | Asset Path (Current Source) | GUID | Classification & Notes |
|---|---|---|---|
| **Scene (1)** | `Scenes/TreeClimb.unity` | `c739cb5857566014eb71fe2e2f094abc` | **Required Runtime.** Must rebind `ClimbAudioController.audioProfile` from `AgentSoundDesign.asset` -> `DefaultAudioProfile.asset`, remove `PerformanceMonitor`/`FPSCounter` components, add `PlatformerAudioListenerScope`, wire `Death*.prefab` slots if intended, and update legacy `UnityEvent` assembly type names. |
| **Configuration (3)** | `Configuration/Gameplay/DefaultGameplay.asset` | `cdd4170e29524cc184650ae39040f3bc` | **Required Runtime** (default `GameplayProfile`). |
| | `Configuration/Environment/Test2.asset` | `f36696bb4f5a2384eaabb23d952f679b` | **Required Runtime** (active `SceneryProfile` bound in `TreeClimb.unity`; consider renaming to `DefaultSceneryProfile.asset` preserving GUID). |
| | `Configuration/Audio/DefaultAudioProfile.asset` | `723f31a28f48adb47a3c400cb762eb6a` | **Required Runtime** (clean 0/19 empty clip scaffold wired to `TreeClimbAudioMixer.mixer`). |
| **Audio Mixer (1)** | `Audio/Mixers/TreeClimbAudioMixer.mixer` | `69d9f4422def5814fa84f050c3d6be8f` | **Required Runtime** (first-party generated 10-bus mixer with +12 dB headroom). |
| **Prefabs — Core (16)** | `Prefabs/Platforms/Branch.prefab` | `2a154e29f146c5142afbebb46fa75e32` | **Required Runtime.** |
| | `Prefabs/Enemies/StaticEnemy.prefab`, `MovingEnemy.prefab`, `ShootingEnemy.prefab`, `EnemyProjectile.prefab` | `ced0b4ab...`, `5e2cf2f9...`, `ccc3d863...`, `b9dc0181...` | **Required Runtime** (`Moving`/`Shooting` are prefab variants of `StaticEnemy`). |
| | `Prefabs/UI/TreeClimb Interface.prefab`, `Primary Button.prefab`, `Secondary Button.prefab` | `8f702189...`, `da072402...`, `e28b8279...` | **Required Runtime.** |
| | `Prefabs/VFX/`: `Landing`, `Splinters`, `Spring`, `Rocket`, `Slipstream`, `Frost`, `Stomp`, `Muzzle` (8 prefabs) | `32ca62b8...` et al. | **Required Runtime** (all 8 bound on `ClimbFeedback`). |
| **Prefabs — Optional VFX (4)** | `Prefabs/VFX/`: `DeathBeeSting.prefab`, `DeathWaspBurst.prefab`, `DeathCaterpillarLeaves.prefab`, `DeathFallLeaves.prefab` | — | **Optional Runtime Feature.** Currently unassigned (`{fileID: 0}`) at `TreeClimb.unity:307-318`. Include in runtime package and wire slots on `ClimbFeedback` (verified unscaled death bursts). |
| **Shaders & Materials (4)** | `Shaders/TreeScenery.shader` + `Shaders/SkyAtmosphere.cginc` | `475e8967...` | **Required Runtime.** `#include "SkyAtmosphere.cginc"` is relative — keep sibling in same folder. |
| | `Art/Shared/FlatSprite.mat`, `Art/VFX/Flecks.mat` | `c8a7681b...`, `73bc7979...` | **Required Runtime** (reference URP built-in shaders `13c02b14...` and `0406db5a...`). |
| **Artwork / Textures (34)** | Shared (`Square.png`), Platforms (4), Enemies (3), Powerups (3), UI (3), VFX (`Fleck.png`), Forest (4), Sky (`cloud day.png`), Canopy (`testcanopy2.png`), Bark Variations (5), Bark Details (8) | All 34 GUIDs preserved | **Required Runtime** (retaining Android ASTC `6x6` overrides & sprite pivots in `.meta` files). |
| **Fonts & License (3)** | `Art/UI/Nunito-Regular.ttf`, `Nunito-ExtraBold.ttf`, `nunito-License.txt` | `3cb8e810...`, `ad33590f...` | **Required Runtime.** SIL OFL 1.1 permits bundling; retain license file. |

---

## D. Development-Only & Excluded Content Inventory

Everything below **stays inside `D:\Unity\PlatformerMinigame`** (`Assets/Prototypes/TreeClimb/` or `Tools/`) and is **strictly excluded from `Packages/com.treeclimb.runtime/`**:

| Category | Exact Paths / Files | Classification | Evidence / Reason for Exclusion |
|---|---|---|---|
| **Restricted Audio (CRITICAL)** | `Audio/AgentExperiment/SFX/**/*.wav` (54 files), `Configuration/Audio/AgentSoundDesign.asset` (`5a41a262...`), `Editor/ArtistTools/ClimbAgentAudioProfileBuilder.cs`, `Tools/SoundSourcing/` | **Restricted Experimental Content** | Epidemic Sound Free Developer Plan prohibits redistribution (`AGENT_SOUND_DESIGN_REPORT.md:203-204`). Already gitignored in standalone repo. |
| **Playtesting & Bots (24 scripts + 14 assets)** | `Scripts/Playtesting/*.cs` (except moved `IClimbInputSource`), `Playtesting/Agents/*.asset` (14 bot profiles) | **Development-Only Infrastructure** | Bot AI, trajectory prediction, calibration, replay, ghost recorder/playback, simulation runner. Not needed for human gameplay; ghost recorder caused unwanted `persistentDataPath` disk writes in Release builds. |
| **Diagnostics & Debug Overlay (3 scripts)** | `Scripts/Diagnostics/PerformanceMonitor.cs`, `FPSCounter.cs`, `Scripts/Patterns/PatternDebugOverlay.cs` | **Development-Only Infrastructure** | On-device perf benchmarking, file export (`Logs/TreeClimbPerfSnapshot.txt`), F9 pattern/ghost debug overlay. |
| **Verification Suites (20 editor scripts)** | `Editor/Verification/*.cs` (all 20 suites) | **Development-Only Infrastructure** | Batchmode regression, pattern stress, optimization, playtest, audio, bark, death cinematic tests. Remain active in standalone project! |
| **Balance Lab (9 editor scripts)** | `Editor/BalanceLab/*.cs` | **Development-Only Infrastructure** | Multi-seed bot experiments, charts, failure replay, agent designer. |
| **Artist / Designer Authoring Windows (12 editor scripts)** | `Editor/ArtistTools/*` (5 remaining), `Editor/GameplayDesigner/*` (3), `Editor/SceneryDesigner/SceneryViewWindow.cs`, `Editor/Inspectors/PlatformGeneratorEditor.cs`, `PlatformEnemyShooterEditor.cs`, `ClimbEnvironmentEditor.cs`, `ClimbEnvironmentEditor.Bark.cs` | **Optional Authoring Tools (Deferred Phase 2)** | Heavy editor windows with hardcoded `Assets/Prototypes/TreeClimb/` paths and internal reflection (`ClimbAudioAssetUtility`). Standard Inspector editing of profiles satisfies Boomluisteraar's customization requirements without shipping these windows. *(Note: `PlatformGeneratorEditor.cs` also contains stray binary bytes that prevented UTF-8 text reads.)* |
| **Setup & Migration Helpers (4 scripts + 3 presets)** | `Editor/Setup/*.cs` (`PrototypeSetup`, `PlatformerMobileSetup`, `StaticEnemySetup`, `EnemyDifficultySetup`), `Configuration/LegacyPresets/*.preset` | **Development-Only Infrastructure** | Legacy prototype scaffolding, Android target switching, and `ClimbEnvironment` preset migrations. |
| **Dev/Candidate/Test Profiles (11 assets)** | `Configuration/Gameplay/`: `BaselineOriginalGameplay`, `SandboxGameplay`, `Test`, `Candidates/CandidateB..D`; `Configuration/Environment/`: `Test`, `Init`, `Bark Variation Demo`, `Organic Bark Demo`, `Height-Based Bark Demo` | **Development / Verification Fixtures** | Used by verification suites (`Test.asset`, `Init.asset`) and balancing comparisons in standalone project. |
| **Unused Alt Art & Test Assets (5 files)** | `Art/Environment/Canopy/testcanopy.png`, `Layered Misty Forest Canopy.png`; `Art/UI/Numans-Regular.ttf`, `numans-License.txt`; `Shaders/TreeScenery_Test.mat` | **Unused / Unresolved Candidates** | Zero references in `TreeClimb.unity` or active profiles (`testcanopy.png` & `Layered Misty Forest Canopy.png` are referenced only in `TreeClimbOptimizationVerification.cs`). |
| **Internal Dev Docs (21 files)** | `AGENTS.md`, `AGENT_SOUND_DESIGN_REPORT.md`, `Documentation/*.md` | **Development Documentation** | Replace inside the package with a concise consumer `README.md` + `CHANGELOG.md`. |

---

## E. Package Architecture Options Evaluation

| Criterion | Option A: `.unitypackage` | Option B: Single UPM Runtime Package (`Samples~`) | Option C: Runtime + Authoring UPM Packages | Option D: 3+ Specialized UPM Packages | Option E: Reproducible Export From `Assets/` | **Recommended: Embedded UPM (`B`) + Validated Tarball Builder (`E`)** |
|---|---|---|---|---|---|---|
| **Implementation Effort** | Low | Medium (1 `.asmdef` migration + 6 decouplings) | High (refactor hardcoded paths in 12+ editor windows) | Very High | Medium | **Medium (Lowest viable)** |
| **Single Source of Truth (No Divergence)** | Poor (copies into host `Assets/`) | **Excellent** (embedded in dev repo) | Excellent | Excellent | Fair (exported copy can drift) | **Excellent** |
| **Dependency & Licensing Isolation** | Weak (manual export list) | **Compiler-enforced** (`.asmdef` + package boundary) | Compiler-enforced | Compiler-enforced | Script-enforced | **Compiler + Script-enforced** |
| **Serialization / GUID Safety** | High risk of duplicate GUIDs | **High** (1 authoritative GUID per asset) | High | Medium (cross-package refs) | Medium (duplicate GUIDs if both open) | **High** |
| **Ease of Install / Update / Rollback** | Poor (stale files remain on update) | **1-line `manifest.json`** (tarball or Git tag) | 2-package version lockstep | Complex version matrix | Good if tarball | **1-line `manifest.json` (offline-safe `.tgz`)** |
| **Configuration Flexibility in Host** | Good | **Full Inspector + `Samples~` editable copies** | Best (adds custom windows) | Best | Good | **Full Inspector + `Samples~` editable copies** |
| **Fit for University Team** | Fragile | **Ideal** | Premature complexity | Over-engineered | Acceptable | **Optimal simplicity + safety** |

### Why This Architecture Fits These Exact Projects

1. **Zero Over-Engineering**: One runtime UPM package (`com.treeclimb.runtime`) embedded at `D:\Unity\PlatformerMinigame\Packages\com.treeclimb.runtime\`. The standalone project runs directly against it, keeping all 20 verification suites, Balance Lab, Artist Tools, and Epidemic Sound experiments intact in `Assets/Prototypes/TreeClimb/`.
2. **Compiler-Enforced Cleanliness**: Moving runtime scripts into `TreeClimb.Runtime.asmdef` makes it impossible for future TreeClimb work to accidentally reintroduce dependencies on `Playtesting`, `PerformanceMonitor`, or `Editor/`.
3. **Immutable Cache Solved Cleanly**: `GameplayProfile`, `SceneryProfile`, `ClimbAudioProfile`, and `TreeClimbExperience` all have `[CreateAssetMenu]`, and `Samples~/EditableProfiles/` provides one-click importable copies into Boomluisteraar's `Assets/Samples/...` directory.
4. **Zero-Auth Academic Distribution**: A lightweight Editor tool (`Tree Climb -> Distribution -> Build Runtime Package (.tgz)`) validates zero restricted audio references, zero missing scripts, zero broken GUIDs, bumps/checks `package.json` SemVer, and packs `com.treeclimb.runtime-<version>.tgz` (standard gzip tar, zero Node/npm requirement using C#/.NET `System.IO.Compression` or `tar.exe` on Windows). Teammates drop the `.tgz` into `Project-Boomluisteraar/LocalPackages/` (or install via Package Manager -> Add package from tarball) and reference `"com.treeclimb.runtime": "file:../LocalPackages/com.treeclimb.runtime-1.0.0.tgz"` in `Packages/manifest.json` — working 100% offline with trivial Git-tracked updates and rollbacks. If all teammates have GitHub access to `PlatformerStuff`, Git subpath URL (`https://github.com/Mordie2/PlatformerStuff.git?path=/Packages/com.treeclimb.runtime#v1.0.0`) works from the exact same package without changes.

---

## F. Risk Register

| ID | Risk | Severity | Concrete Evidence | Mitigation |
|---|---|---|---|---|
| **R1** | **Duplicate Asset GUID & Type Collisions with Boomluisteraar `JUMPUP`** | **Critical** | `Assets/Scenes/JUMPUP.unity` (`c739cb58...`), 5 prefabs, `FlatSprite.mat`, `Square.png`, and all 15 scripts in `Assets/Minigames/JUMPUP/` have **identical GUIDs** and `TreeClimb.*` class names to TreeClimb. | Remove `Assets/Minigames/JUMPUP/` and `Assets/Scenes/JUMPUP.unity` from Boomluisteraar **before** installing `com.treeclimb.runtime`; update the 3 host references (`GameManager.cs`, `TreeGameplayUI.cs`, `EditorBuildSettings.asset`). |
| **R2** | **Accidental Redistribution of Epidemic Sound Free Developer Audio** | **Critical** | `TreeClimb.unity:4380` currently serializes `AgentSoundDesign.asset` (`5a41a262...`), pulling 54 non-commercial `.wav` files into the scene's transitive closure. | Rebind `TreeClimb.unity` to `DefaultAudioProfile.asset` (`723f31a2...`); keep `Audio/AgentExperiment/` outside `Packages/com.treeclimb.runtime/`; enforce an automated pre-pack licensing check in the Distribution Builder. |
| **R3** | **Runtime Compile Failures When Playtesting/Diagnostics Are Excluded** | **High** | 6 unconditional references (`GameManager.cs:93,461-471,797`, `PlayerController.cs:57,138,454`, `PlatformGenerator.cs:1148`, `PlatformerMovingPlatform.cs:136`, `TreeClimbUI.cs:33,48,57-61`) + `#if UNITY_EDITOR` `ClimbGhost*` refs in `TreeClimbUI.cs` (which still compile in host Editor!). | Extract `IClimbInputSource` into runtime; add `IClimbSimulationHook`, `GameManager.ManagerInitialized`, and optional UI diagnostics/debug contributor hooks; remove `PerformanceMonitor`/`FPSCounter` from packaged `TreeClimb.unity`. |
| **R4** | **Broken Legacy `UnityEvent` Calls & `m_EditorClassIdentifier` on `.asmdef` Migration** | **High** | `TreeClimb.unity` has 11 legacy `UnityEvent` entries referencing `TreeClimb.GameManager, Assembly-CSharp`; Unity 6 YAML stores `Assembly-CSharp::TreeClimb.<Type>`. | Move files via Unity `AssetDatabase.MoveAsset` preserving `.meta` GUIDs; add `[MovedFrom(true, "TreeClimb", "Assembly-CSharp")]` on `GameManager` during migration; open & re-save `TreeClimb.unity`, all prefabs, and all `.asset` profiles in Unity; verify `0` missing scripts via `TreeClimbOptimizationVerification`. |
| **R5** | **Screen Orientation & Global State Leakage into Boomluisteraar** | **High** | Boomluisteraar uses `AutoRotation` (all 4 orientations); TreeClimb assumes Portrait (`720x1280`), sets `Application.targetFrameRate = 60` without restoring, and writes `PlayerPrefs` (`TopTen`, `PrototypeRewards`, `QualityLevel`, `Ghost`). | Add reversible `TreeClimbGlobalStateScope` (snapshot/restore orientation, autorotate flags, `targetFrameRate`, URP `renderScale`); gate `PlayerPrefs` behind `ExternalProgression`; remove `ClimbGhostController` from runtime. |
| **R6** | **Broken `InternalsVisibleTo` for Standalone Editor & Verification Suites** | **Medium** | `ClimbDeathContext.cs:2-4` grants `InternalsVisibleTo("Assembly-CSharp-Editor")`; `GameplayDesignerWindow`, `SceneryViewWindow`, and `Editor/Verification/*` access `internal` members on `GameManager`, `GameplayProfile`, `ClimbEnvironment`, `ClimbScores`, `PlatformGenerator`. | Move assembly attributes to `Runtime/AssemblyInfo.cs` granting `InternalsVisibleTo` to `TreeClimb.Runtime.Editor`, `TreeClimb.Development`, `TreeClimb.Development.Editor`, and `Assembly-CSharp-Editor`. |
| **R7** | **Boomluisteraar Host Branch Divergence (`dataTesting` vs `feature` / `UIFixes`)** | **Medium** | `dataTesting` (`6b9815e`) and `UIFixes` (`e0ede1d`) both diverge from `feature` (`a567f82`); `dataTesting` temporarily disabled all main scenes in `EditorBuildSettings` and removed the `PC` quality tier. | Target a clean integration branch off `feature` (once `UIFixes`/`dataTesting` settle) rather than hard-coupling to `dataTesting`'s temporary `EditorBuildSettings` or `QualitySettings`. |
| **R8** | **Unwired `ClimbFeedback` Death VFX Prefabs & Binary-Corrupted `PlatformGeneratorEditor.cs`** | **Low** | `TreeClimb.unity:307-318` has all 4 `death*` VFX prefab slots set to `{fileID: 0}` while `Death*.prefab` exist on disk; `Editor/Inspectors/PlatformGeneratorEditor.cs` rejected UTF-8 read due to stray binary bytes. | Wire or explicitly confirm the 4 `Death*.prefab` slots when preparing the runtime scene; keep `PlatformGeneratorEditor.cs` out of the runtime package and sanitize its encoding in standalone dev. |
| **R9** | **Host Progression & Collectible Bugs Masking Valid TreeClimb Rewards** | **Medium** | In Boomluisteraar: `WorldMapUI.cs:50` uses integer division `points / goal`, `ProgressionManager.SetUnlockedTrees()` never updates `nextExperienceTarget`, `CollectibleDataBase.allCollectibles` is Editor-only (`OnValidate`), and Purple Beech (`91261114`) has 0 collectibles. | Document clearly for the Boomluisteraar team; keep TreeClimb's integration adapter strictly calling `ProgressionManager.AddPoints(xp)` and logging/surfacing rewards without silently rewriting unrelated host databases. |
| **R10** | **Additive `AudioListener` / `DontDestroyOnLoad` `InputManager` Conflicts** | **Medium** | `TreeClimb.unity` `Main Camera` has an unguarded `AudioListener`; Boomluisteraar keeps `InputManager` (`PlayerInput`) alive via `DontDestroyOnLoad` across scenes. | Add `PlatformerAudioListenerScope` to `TreeClimb.unity` for additive safety; have the host adapter call `InputManager.SetUIMode(true)` while TreeClimb is active and return via `GameManager.Instance.SwitchScene(...)`. |

---

## G. Validation Strategy

Validation runs in **three tiers** without inventing duplicate test frameworks:

1. **Tier 1 — Standalone Development Project (`D:\Unity\PlatformerMinigame`)**:
   - Confirm `dotnet build` / Unity compilation succeeds with **zero errors** across `TreeClimb.Runtime`, `TreeClimb.Runtime.Editor`, `TreeClimb.Development`, and `TreeClimb.Development.Editor`.
   - Re-run existing Unity batchmode suites against the embedded-package workspace:
     - `TreeClimb.Editor.PlatformerPatternVerification.RunBatchVerification`
     - `TreeClimb.Editor.TreeClimbOptimizationVerification.RunAfterVerification` (verifies `0` missing scripts across `TreeClimb.unity` and all prefabs, `0` leaks, pool `24/24`)
     - `TreeClimb.Editor.ClimbAudioVerification.RunEditModeVerification` & `RunBatchPlayModeVerification`
     - `TreeClimb.Editor.EnemyDeathCinematicVerification.RunDeathFocusVerification`
     - `TreeClimb.Editor.ClimbPlaytestVerification.RunPlaytestVerification`
   - Run the new Distribution Builder validation check verifying: `0` Epidemic Sound / `AgentExperiment` / `AgentSoundDesign` refs, `0` dev-assembly refs, `DefaultAudioProfile` bound in packaged `TreeClimb.unity`.
2. **Tier 2 — Clean Receiving Unity `6000.3.25f1` Project (Runtime Isolation)**:
   - Install **only** `com.treeclimb.runtime-<version>.tgz` (no development project, no Artist Tools, no Balance Lab).
   - Verify clean compile (`0` errors, `0` missing `TreeSceneryShaderGUI` warnings), add `Packages/com.treeclimb.runtime/Scenes/TreeClimb.unity` to Build Settings, enter Play Mode, confirm gameplay, shaders (`TreeScenery.shader`), UI, pause/resume, death cinematic, and **silent error-free execution with unassigned audio clips**.
   - Import `Samples~/EditableProfiles/`, create new `GameplayProfile`, `SceneryProfile`, `ClimbAudioProfile`, and `TreeClimbExperience` assets inside `Assets/` via standard Inspector, assign 1 test clip, launch via `TreeClimbSession.PrepareLaunch(...)`, and verify profile overrides take effect without touching package cache files.
3. **Tier 3 — Actual Host Project (`Project-Boomluisteraar`, on a dedicated integration branch)**:
   - Retire `Assets/Minigames/JUMPUP/` and `Assets/Scenes/JUMPUP.unity`, install `com.treeclimb.runtime-<version>.tgz`, add thin host adapter.
   - Verify full loop: `TitleScreen` -> `WorldMap` -> select Copper Beech (`91261114`) -> `GameplayScene` -> launch TreeClimb -> verify Portrait lock & `InputManager` UI-mode suppression -> complete a run -> verify `RunFinished` awards XP once (`ProgressionManager.playerExperience` increments) -> retry -> exit mid-run (`0` extra XP) -> return to `GameplayScene`/`WorldMap` -> verify orientation restored, host camera/input functional, and repeat **3 consecutive launch/exit cycles** with zero duplicate rewards, zero duplicate `AudioListener`/`EventSystem` warnings, and zero console errors.
