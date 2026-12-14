# Astra High — TreeClimb Modular UPM Package & Host Integration Implementation Prompt

Use this prompt verbatim to instruct **Astra High** to implement the modular TreeClimb UPM package architecture and Boomluisteraar integration. All baseline paths, Unity versions, GUIDs, dependency blockers, and integration contracts have been verified by a read-only dual-project audit — do **not** repeat the full discovery audit before starting implementation.

---

```markdown
# Task: Package TreeClimb as a Modular Runtime UPM Package (`com.treeclimb.runtime`) and Integrate Cleanly with Project-Boomluisteraar

## 1. Objective & Scope

Refactor **TreeClimb** (`D:\Unity\PlatformerMinigame`) so its complete playable runtime lives in a single, self-contained, embedded Unity Package Manager (UPM) package (`Packages/com.treeclimb.runtime/`) that serves as the **single source of truth** for both:
1. The standalone TreeClimb development project (`D:\Unity\PlatformerMinigame`), which must retain **all** existing editor tools, Artist Tools, Gameplay Designer, Scenery View, Balance Lab, automated playtesting, 20 verification suites, experimental profiles, and Epidemic Sound local audio experiments intact.
2. The receiving host project **Project-Boomluisteraar** (`D:\School\imt&s\Unity\Project-Boomluisteraar`), which installs **only** the clean, distributable runtime package (no dev tooling, no tests, no playtesting bots, no Epidemic Sound audio), retains full standard-Inspector customization of gameplay/scenery/audio/experience profiles, retires its obsolete `Assets/Minigames/JUMPUP/` snapshot, and connects through a thin host-side adapter.

Do **not** over-engineer a multi-package ecosystem or extract `ArtistTools`/`GameplayDesigner`/`SceneryView` into a separate authoring package in this implementation. Prioritize a rock-solid, versioned, validated `com.treeclimb.runtime` package first.

---

## 2. Verified Project Baselines (Do Not Re-Audit From Scratch)

### Source Project — TreeClimb (`PlatformerMinigame`)
- **Path:** `D:\Unity\PlatformerMinigame`
- **Unity:** `6000.3.25f1 (e1dba0a9aba4)` | URP `17.3.0` (3D Forward/Forward+) | Input System `1.20.0` (New only) | uGUI `2.0.0` | 2D Sprite `1.0.0` | `.NET Standard 2.1` | Android IL2CPP ARM64
- **Git Baseline:** Branch `Audio-test`, Commit `f4c82e24f59b468659a33b1440cf52697e543309`
- **Current Layout:** `Assets/Prototypes/TreeClimb/` — 73 runtime `.cs` (49 core + 24 `Scripts/Playtesting/`), 50 editor `.cs`, **zero `.asmdef` files** (everything compiles into `Assembly-CSharp` / `Assembly-CSharp-Editor`).
- **Zero external root references:** Nothing inside `Assets/Prototypes/TreeClimb/` references files outside it (including `Assets/InputSystem_Actions.inputactions`). Zero custom tags, zero custom layers, zero `[SerializeReference]`, zero runtime reflection.
- **Coding Conventions (`AGENTS.md` + `.editorconfig`):** C# 9.0 max, explicit `{ }` braces on all control blocks, no nested ternaries, spacious readable vertical formatting, zero-alloc hot paths, deterministic RNG streams.

### Host Project — Project-Boomluisteraar
- **Path:** `D:\School\imt&s\Unity\Project-Boomluisteraar`
- **Unity:** `6000.3.25f1 (e1dba0a9aba4)` | Resolved packages match TreeClimb (`URP 17.3.0`, `InputSystem 1.20.0`, `uGUI 2.0.0`, `2D Sprite 1.0.0`, `Test Framework 1.6.0`; note `manifest.json` lists `17.6.0`/`2.6.0`/`1.8.0` which Unity overrides with built-ins — do **not** alter unrelated host manifest entries).
- **Git Baseline:** Branch `dataTesting`, Commit `6b9815e5a7233d3ccae8b3a8a6c3dd577cbcd5f3` (branches 2 commits off `origin/feature` `a567f82`; `origin/UIFixes` `e0ede1d` also branches off `feature`).
- **Host Architecture:**
  - Zero `.asmdef` files under `Assets/` (32 host runtime scripts + 5 editor scripts in global namespace + 15 obsolete `JUMPUP` scripts in `namespace TreeClimb`).
  - `GameManager` (`Assets/Scripts/GameplayManagers/GameManager.cs`, `DontDestroyOnLoad`) owns `ProgressionManager`, `TreeSelectionManager`, `GameplayManager`, `inputManager`, `currentCamera`, and switches scenes via `SceneManager.LoadScene(sceneNames[scene])` (`LoadSceneMode.Single`).
  - `InputManager` (`Assets/Scripts/GameplayManagers/InputManager.cs`, `DontDestroyOnLoad`) holds `PlayerInput` (`OnTap`) and `SetUIMode(bool)`.
  - `TreeDataBase` (`Assets/Resources/TreeDataBase.asset`, accessed via `StaticVariables`) defines 7 real trees by string `id` (`"91261114"` Purple Beech/Copper, `"9B261002"` European Beech, `"91261121"` Sweet Chestnut, etc.) and `StaticVariables.SelectedTreeId`.
  - `ProgressionManager` (`Assets/Scripts/GameplayManagers/ProgressionManager.cs`) exposes `AddPoints(int)` and `UnlockCollectible(string)` (both currently have 0 callers; in-memory only, no save system yet).
  - Zero audio system in host (`0` clips, `0` mixers, `0` AudioSources).
  - **Screen Orientation Conflict:** Host `ProjectSettings.asset` uses `AutoRotation` (all 4 orientations), whereas TreeClimb requires Portrait (`720x1280`).
  - **Physics2D Compatibility:** Host has `m_ReuseCollisionCallbacks: 1` (verified safe with `PlayerController.TryBounce`).
- **CRITICAL EXISTING GUID COLLISION (`JUMPUP`):**
  - Boomluisteraar contains an earlier TreeClimb copy at `Assets/Minigames/JUMPUP/` (15 scripts, 5 prefabs, `FlatSprite.mat`, `Square.png`) + `Assets/Scenes/JUMPUP.unity`.
  - **All 23 assets share EXACT GUIDs with TreeClimb**, including `JUMPUP.unity` == `TreeClimb.unity` (`c739cb5857566014eb71fe2e2f094abc`).
  - Only 4 host touchpoints reference `JUMPUP`:
    1. `Assets/Scripts/GameplayManagers/GameManager.cs:29,129` (`[Scene.JumpUpMiniGame] = "JUMPUP"`)
    2. `Assets/Scripts/UI/SceneUI/TreeGameplayUI.cs:43` (`ShowMiniGameMenu() => SwitchScene(Scene.JumpUpMiniGame)`)
    3. `Assets/Prefabs/UIPrefabs/MainUI/TreeViewSceneUI.prefab:795-796` (calls `TreeGameplayUI.ShowMiniGameMenu`)
    4. `ProjectSettings/EditorBuildSettings.asset:17-19` (`Assets/Scenes/JUMPUP.unity`)

---

## 3. Concrete Dependency & Content Blockers You Must Resolve

### Blocker 1 — Audio Licensing Contamination in `TreeClimb.unity` (CRITICAL)
- `Assets/Prototypes/TreeClimb/Scenes/TreeClimb.unity:4380` currently binds `ClimbAudioController.audioProfile` to `Configuration/Audio/AgentSoundDesign.asset` (`5a41a26266f320047a1bdf55bfa74639`), which pulls **54 Epidemic Sound Free Developer Plan `.wav` clips** (`Audio/AgentExperiment/SFX/**/*.wav`) into the scene's transitive closure.
- **Required Fix:**
  - Rebind `ClimbAudioController.audioProfile` in the packaged `TreeClimb.unity` to `DefaultAudioProfile.asset` (`723f31a28f48adb47a3c400cb762eb6a`, 0/19 clips assigned, wired to `TreeClimbAudioMixer.mixer` `69d9f4422def5814fa84f050c3d6be8f`).
  - Keep `Audio/AgentExperiment/`, `Configuration/Audio/AgentSoundDesign.asset`, `Editor/ArtistTools/ClimbAgentAudioProfileBuilder.cs`, and `Tools/SoundSourcing/` strictly inside `D:\Unity\PlatformerMinigame\Assets\Prototypes\TreeClimb\` (never in `Packages/com.treeclimb.runtime/`).

### Blocker 2 — Six Unconditional Runtime -> Playtesting / Diagnostics Compile Couplings
Core runtime scripts currently fail to compile without `Scripts/Playtesting/` and `Scripts/Diagnostics/`:
1. `Scripts/Core/GameManager.cs:93,461-471` -> `ClimbSimulationRunner` (`Replay`, `InteractiveSpectator`)
2. `Scripts/Core/GameManager.cs:797` -> `ClimbGhostController.EnsureOn(this)` (also leaks 25 Hz `.ghost.json` writes to `Application.persistentDataPath/TreeClimbGhosts/` in Release builds!)
3. `Scripts/Player/PlayerController.cs:57,138,144-149,454-461` -> `IClimbInputSource` (currently in `Scripts/Playtesting/ClimbInputSources.cs:5`)
4. `Scripts/Platforms/PlatformGenerator.cs:1148` -> `gameManager.SimulationRunner.Mode != SimulationRunMode.Idle` (and `:447-450` `#if UNITY_EDITOR || DEVELOPMENT_BUILD` `AddComponent<PatternDebugOverlay>()`)
5. `Scripts/Platforms/PlatformerMovingPlatform.cs:136` -> `SimulationRunner.Mode == SimulationRunMode.BatchExperiment`
6. `Scripts/UI/TreeClimbUI.cs:33,48,57-61,215,278` -> `PerformanceMonitor` AND `:64,280-380` `#if UNITY_EDITOR || DEVELOPMENT_BUILD` `ClimbGhostSettings`/`ClimbGhostController`/`ClimbGhostStorage` (**NOTE:** `#if UNITY_EDITOR` STILL compiles inside Boomluisteraar's Editor, so `#if` alone will fail to compile!)
7. `Scenes/TreeClimb.unity:229-269` -> `Game Manager` directly serializes `FPSCounter` (`54a1fea7...`) and `PerformanceMonitor` (`c7c13d5f...`).

**Required Decoupling Design:**
- Move ONLY `IClimbInputSource` into `TreeClimb.Runtime` (`Runtime/Scripts/Player/IClimbInputSource.cs`).
- Keep `ClimbProfilerMarkers.cs` (0-dep `Unity.Profiling` struct) in `TreeClimb.Runtime`.
- Add `public interface IClimbSimulationHook` in `TreeClimb.Runtime` exposing `bool IsSimulationActive`, `bool IsBatchExperiment`, `bool IsReplayActive`, `bool IsInteractiveSpectator`. Replace `GameManager.SimulationRunner` with `internal IClimbSimulationHook SimulationHook { get; set; }`. Have `ClimbSimulationRunner` (in `TreeClimb.Development`) implement `IClimbSimulationHook`.
- Add `internal static event Action<GameManager> ManagerInitialized;` on `GameManager` (cleared via `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`). In `TreeClimb.Development`, add a `[RuntimeInitializeOnLoadMethod]` `ClimbDevelopmentBootstrap` that subscribes to `ManagerInitialized` to attach `ClimbGhostController`, `PatternDebugOverlay`, and `PerformanceMonitor` ONLY when `TreeClimb.Development` is present!
- Add a tiny optional `internal interface IClimbDebugUIContributor` (or delegate hooks) on `TreeClimbUI` so `TreeClimb.Development` injects ghost/performance controls without `TreeClimbUI` referencing any `Playtesting` or `Diagnostics` types.
- Remove `FPSCounter` and `PerformanceMonitor` components from `Game Manager` in the packaged `TreeClimb.unity`.

### Blocker 3 — Assembly Separation & Serialization Safety
- Create 4 clean assembly definitions:
  1. `Packages/com.treeclimb.runtime/Runtime/TreeClimb.Runtime.asmdef` (`name: "TreeClimb.Runtime"`, `rootNamespace: "TreeClimb"`, references: `Unity.InputSystem`, `Unity.RenderPipelines.Universal.Runtime`, `Unity.RenderPipelines.Core.Runtime`).
  2. `Packages/com.treeclimb.runtime/Editor/TreeClimb.Runtime.Editor.asmdef` (`name: "TreeClimb.Runtime.Editor"`, `includePlatforms: ["Editor"]`, references: `TreeClimb.Runtime`). Contains ONLY 4 lightweight files: `TreeSceneryShaderGUI.cs`, `EnemyDifficultyStageDrawer.cs`, `ClimbEnvironmentSaveHandler.cs`, and a tiny `TreeClimbRuntimeInspectorHelpers.cs` (default mixer auto-assignment for `ClimbAudioProfile` + `TreeClimbExperience` validation box).
  3. `Assets/Prototypes/TreeClimb/Scripts/TreeClimb.Development.asmdef` (`name: "TreeClimb.Development"`, references: `TreeClimb.Runtime`, `Unity.InputSystem`). Holds `Scripts/Playtesting/` (remaining 23 scripts), `PerformanceMonitor.cs`, `FPSCounter.cs`, `PatternDebugOverlay.cs`, and `ClimbDevelopmentBootstrap.cs`.
  4. `Assets/Prototypes/TreeClimb/Editor/TreeClimb.Development.Editor.asmdef` (`name: "TreeClimb.Development.Editor"`, `includePlatforms: ["Editor"]`, references: `TreeClimb.Runtime`, `TreeClimb.Runtime.Editor`, `TreeClimb.Development`, `Unity.InputSystem`, `Unity.RenderPipelines.Universal.Runtime`). Holds `ArtistTools`, `BalanceLab`, `GameplayDesigner`, `SceneryDesigner` (`SceneryViewWindow`), remaining `Inspectors`, `Setup`, and `Verification`.
- Move `[assembly: InternalsVisibleTo(...)]` from `ClimbDeathContext.cs:2-4` into `Packages/com.treeclimb.runtime/Runtime/AssemblyInfo.cs`, granting internal visibility to `TreeClimb.Runtime.Editor`, `TreeClimb.Development`, `TreeClimb.Development.Editor`, and `Assembly-CSharp-Editor`.
- **CRITICAL UnityEvent & YAML Migration:**
  - `TreeClimb.unity` has 11 legacy `UnityEvent` calls with `m_TargetAssemblyTypeName: TreeClimb.GameManager, Assembly-CSharp` (lines 734, 867, 1079, 1212, 1712, 2089, 3085, 3280, 3839, 5020, 6180).
  - Add `[UnityEngine.Scripting.APIUpdating.MovedFrom(true, "TreeClimb", "Assembly-CSharp")]` on `GameManager` during migration, move all runtime scripts & assets into `Packages/com.treeclimb.runtime/` **preserving every `.meta` GUID**, open and re-save `TreeClimb.unity`, all 20 prefabs, and all `.asset` profiles in Unity so `m_EditorClassIdentifier` and `m_TargetAssemblyTypeName` update cleanly to `TreeClimb.Runtime`.
- **Unwired Death VFX Slots:** Verify and wire the 4 existing `Prefabs/VFX/Death*.prefab` (`DeathBeeSting`, `DeathWaspBurst`, `DeathCaterpillarLeaves`, `DeathFallLeaves`) onto `ClimbFeedback` in `TreeClimb.unity:307-318` (currently `{fileID: 0}`), and include them in the runtime package.
- **Note on `Editor/Inspectors/PlatformGeneratorEditor.cs`:** Contains stray binary/control bytes; keep it out of `com.treeclimb.runtime` and inspect/clean its UTF-8 encoding if needed in standalone dev.

---

## 4. Target UPM Package Structure (`Packages/com.treeclimb.runtime/`)

```text
Packages/com.treeclimb.runtime/
├── package.json                       # name: com.treeclimb.runtime, version: 1.0.0, unity: 6000.3
├── README.md                          # Concise consumer setup, API, configuration, and update guide
├── CHANGELOG.md
├── Runtime/
│   ├── TreeClimb.Runtime.asmdef
│   ├── AssemblyInfo.cs                # InternalsVisibleTo attributes
│   ├── Scripts/                       # 48 core scripts + IClimbInputSource + new integration/scope files
│   │   ├── Audio/                     # ClimbAudioController, ClimbAudioProfile, ClimbAudioEventConfig, ClimbAudioTypes
│   │   ├── Core/                      # GameManager, GameplayProfile, MobileFrameRate, PlatformerEventSystemScope,
│   │   │                              # PlatformerAudioListenerScope, ClimbQualitySettings, ClimbAudioEvents,
│   │   │                              # IClimbSimulationHook, TreeClimbGlobalStateScope
│   │   ├── Diagnostics/               # ClimbProfilerMarkers.cs only
│   │   ├── Enemies/                   # 5 scripts
│   │   ├── Environment/               # 7 scripts (add ClimbEnvironment.ApplyProfile(SceneryProfile))
│   │   ├── Integration/               # TreeClimbExperience.cs, TreeClimbSession.cs (TreeClimbLaunchRequest)
│   │   ├── Patterns/                  # 7 scripts (excludes PatternDebugOverlay.cs)
│   │   ├── Platforms/                 # 4 scripts
│   │   ├── Player/                    # PlayerController, CameraController, IClimbInputSource
│   │   ├── Powerups/                  # LeafPowerup
│   │   ├── Presentation/              # ClimbFeedback, EnemyDeathCinematic, ClimbDeathContext
│   │   ├── Progression/               # ClimbScores, PlatformerCollectibleRewards, PlatformerRunResult
│   │   └── UI/                        # TreeClimbUI, PlatformerSafeArea, PlatformerTouchButton
│   ├── Scenes/
│   │   └── TreeClimb.unity            # GUID c739cb58... preserved; bound to DefaultAudioProfile + DefaultGameplay + Test2/DefaultScenery
│   ├── Prefabs/                       # 16 core + 4 Death*.prefab (all 20 GUIDs preserved)
│   ├── Art/                           # 34 active textures + FlatSprite.mat + Flecks.mat + Nunito-Regular/ExtraBold.ttf + nunito-License.txt
│   ├── Shaders/                       # TreeScenery.shader + SkyAtmosphere.cginc (exclude TreeScenery_Test.mat)
│   ├── Audio/
│   │   └── Mixers/TreeClimbAudioMixer.mixer
│   └── Configuration/
│       ├── Gameplay/DefaultGameplay.asset           # GUID cdd4170e...
│       ├── Environment/DefaultSceneryProfile.asset  # Moved from Test2.asset, GUID f36696bb... preserved!
│       └── Audio/DefaultAudioProfile.asset          # GUID 723f31a2... (0/19 clips, mixer bound)
├── Editor/
│   ├── TreeClimb.Runtime.Editor.asmdef
│   ├── TreeSceneryShaderGUI.cs
│   ├── EnemyDifficultyStageDrawer.cs
│   ├── ClimbEnvironmentSaveHandler.cs
│   └── TreeClimbRuntimeInspectorHelpers.cs
└── Samples~/
    └── EditableProfiles/              # Editable starter copies (new GUIDs) of Gameplay, Scenery, Audio, and sample TreeClimbExperience
```

**Required `package.json` dependencies:**
- `"com.unity.render-pipelines.universal": "17.3.0"`
- `"com.unity.inputsystem": "1.20.0"`
- `"com.unity.ugui": "2.0.0"`
- `"com.unity.2d.sprite": "1.0.0"`
Declare `"samples"` array pointing to `Samples~/EditableProfiles`.

---

## 5. Required Public Integration API, Global Isolation & Distribution Tooling

### 5.1 `TreeClimbExperience` & `TreeClimbSession`
Implement inside `Packages/com.treeclimb.runtime/Runtime/Scripts/Integration/`:
- **`TreeClimbExperience` (`[CreateAssetMenu(menuName = "Tree Climb/Experience")]`)**: References optional `experienceId`, `displayTitle`, `GameplayProfile`, `SceneryProfile`, `ClimbAudioProfile`, plus optional wind/control-mode overrides. Null profile fields fall back to scene defaults.
- **`TreeClimbLaunchRequest` & `TreeClimbSession`**:
  - `TreeClimbSession.PrepareLaunch(TreeClimbLaunchRequest request)` stores a pending launch request consumed when `TreeClimb.unity` initializes (works seamlessly for both `LoadSceneMode.Single` and `Additive`).
  - Applies `Experience.gameplayProfile` (via `GameManager.SetExternalRunProfile` without marking practice!), `Experience.sceneryProfile` (via `ClimbEnvironment.ApplyProfile`), `Experience.audioProfile` (via `ClimbAudioController.ApplyProfile`), `displayTitle` override, and `GameplayOverrides` (via `GameManager.Configure`).
  - Exposes `SessionReady` (static), `Active` (static), `StartRun()`, `PauseRun()`, `ResumeRun()`, `RestartRun()`, `RequestExit()`, `RunStarted`, `RunFinished`, `ExitRequested`, `SessionDisposed`.
  - Add `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` to clear static fields in `TreeClimbSession`, `ClimbQualitySettings`, `ClimbAudioEvents`, and `GameManager.ManagerInitialized`.

### 5.2 Reward Ownership & Duplicate Claim Prevention
- Add `Guid RunInstanceId`, `bool IsPractice`, and `ClimbDeathReason DeathReason` to `PlatformerRunResult` while retaining existing 3-arg and 4-arg constructors.
- Add `bool ExternalProgression` mode on `GameManager`: when `true`, skip `ClimbScores.Record` and `PlatformerCollectibleRewards.FinishRun` `PlayerPrefs` writes (`CollectibleReward = null`), while still computing `XpReward` and firing `RunFinished` once.
- Add `bool resultDispatchedForCurrentRun` inside `GameManager` (set `false` only in `BeginRun()`, set `true` when `RunFinished` fires) so skipping the death cinematic, calling `GameOver` twice, pressing Retry, or pressing Exit can **never** duplicate `RunFinished`.

### 5.3 Global Settings & Scene Lifecycle Safety
- **`TreeClimbGlobalStateScope`** (on `Game Manager` in `TreeClimb.unity`):
  - Snapshots & restores `Screen.orientation` + all 4 `Screen.autorotateTo*` flags when `LockPortraitOrientation == true`.
  - Snapshots & restores `Application.targetFrameRate` when `ManageFrameRate == true` (replace unconditional `MobileFrameRate` side effect or route it through this reversible scope).
  - Calls `ClimbQualitySettings.RestorePipelineSettings()` on both `OnDisable()` and `OnDestroy()`.
  - Honors `QualityOverride` and `PersistQualityPreference` from `TreeClimbLaunchRequest`.
- **`PlatformerAudioListenerScope`** (`[DefaultExecutionOrder(-200)]`, attached to `Main Camera` in `TreeClimb.unity`): disables local `AudioListener` if another active `AudioListener` exists (mirrors `PlatformerEventSystemScope` for additive safety).
- Ensure `ClimbAudioController.OnDisable()`/`OnDestroy()` halts all persistent loops and unsubscribes from `ClimbAudioEvents`.

### 5.4 Distribution Builder (Standalone Dev Editor Tool)
Add a lightweight Editor menu tool in `Assets/Prototypes/TreeClimb/Editor/` (`Tree Climb -> Distribution -> Build & Validate Runtime Package (.tgz)`):
1. Scans `Packages/com.treeclimb.runtime/` and the transitive GUID closure of `TreeClimb.unity`.
2. **Fails hard** if ANY file or GUID reference touches `AgentExperiment`, `AgentSoundDesign`, `Tools/SoundSourcing`, `TreeClimb.Development`, `Scripts/Playtesting`, `PerformanceMonitor`, `FPSCounter`, or any asset outside `Packages/com.treeclimb.runtime/` and Unity built-ins/packages.
3. Confirms `0` missing scripts in `TreeClimb.unity` and all 20 prefabs, confirms `ClimbAudioController.audioProfile` points to `DefaultAudioProfile.asset`, and confirms `package.json` SemVer is valid.
4. Packs `Packages/com.treeclimb.runtime/` into `Builds/Packages/com.treeclimb.runtime-<version>.tgz` (standard UPM tarball with `package/` root prefix so Unity Package Manager installs it directly via `file:../LocalPackages/com.treeclimb.runtime-<version>.tgz` or "Add package from tarball").

---

## 6. Phased Implementation Sequence & Acceptance Criteria

Execute strictly in order; verify each phase before advancing:

- **Phase 1 — Decouple Core Runtime & Quarantine Restricted Audio (In `PlatformerMinigame`)**
  - Implement `IClimbSimulationHook`, `IClimbInputSource` relocation, `GameManager.ManagerInitialized`, `ClimbDevelopmentBootstrap`, `IClimbDebugUIContributor`, `PlatformerAudioListenerScope`, `TreeClimbGlobalStateScope`, `TreeClimbExperience`, `TreeClimbSession`, and `PlatformerRunResult` `RunInstanceId` + `ExternalProgression`.
  - Rebind `TreeClimb.unity` `audioProfile` -> `DefaultAudioProfile.asset`; remove `PerformanceMonitor` & `FPSCounter` from `TreeClimb.unity`; wire `Death*.prefab` slots on `ClimbFeedback`.
  - *Acceptance:* `PlatformerMinigame` compiles cleanly and existing verification suites pass.
- **Phase 2 — Create Embedded UPM Package & `.asmdef` Boundaries (In `PlatformerMinigame`)**
  - Create `Packages/com.treeclimb.runtime/` with `package.json`, `TreeClimb.Runtime.asmdef`, `TreeClimb.Runtime.Editor.asmdef`, `Runtime/AssemblyInfo.cs`, and `Samples~/EditableProfiles/`.
  - Move runtime scripts, scene, prefabs, artwork, shaders, mixer, and default profiles into `Packages/com.treeclimb.runtime/` **preserving all `.meta` GUIDs**; re-save scene/prefabs/assets in Unity; create `TreeClimb.Development.asmdef` & `TreeClimb.Development.Editor.asmdef` for remaining standalone code.
  - Update any hardcoded `Assets/Prototypes/TreeClimb/...` paths inside standalone `Editor/` verification/tools scripts that load `TreeClimb.unity` or `DefaultGameplay.asset` so they locate the moved package paths cleanly.
  - *Acceptance:* Zero compile errors, zero missing scripts across `TreeClimb.unity` & all 20 prefabs, all standalone verification suites pass, Artist Tools & Balance Lab still work in `PlatformerMinigame`.
- **Phase 3 — Build Distribution Validator & Tarball Exporter (In `PlatformerMinigame`)**
  - Implement `Tree Climb -> Distribution -> Build & Validate Runtime Package (.tgz)` and export `com.treeclimb.runtime-1.0.0.tgz`.
  - *Acceptance:* Validator passes all checks (`0` restricted audio refs, `0` dev deps, `0` missing scripts) and produces a valid `.tgz`.
- **Phase 4 — Clean Receiving Project Isolation Verification**
  - Install `com.treeclimb.runtime-1.0.0.tgz` into a fresh clean Unity `6000.3.25f1` URP project (containing no TreeClimb dev tools).
  - *Acceptance:* Compiles with `0` errors & `0` missing-shader-GUI warnings; `TreeClimb.unity` plays cleanly with silent unassigned audio; `Samples~/EditableProfiles` imports into `Assets/`; newly created `GameplayProfile`, `SceneryProfile`, `ClimbAudioProfile`, and `TreeClimbExperience` assets edit cleanly in standard Inspector and drive runtime gameplay via `TreeClimbSession.PrepareLaunch`.
- **Phase 5 — Project-Boomluisteraar Integration (Minimal Host Footprint)**
  - **Only after Phases 1–4 pass**, in `Project-Boomluisteraar` (confirm target branch with user before touching Boomluisteraar!):
    1. Delete `Assets/Minigames/JUMPUP/` and `Assets/Scenes/JUMPUP.unity` (and `.meta`).
    2. Add `com.treeclimb.runtime-1.0.0.tgz` to `LocalPackages/` and register `"com.treeclimb.runtime": "file:../LocalPackages/com.treeclimb.runtime-1.0.0.tgz"` in `Packages/manifest.json`.
    3. Register `Packages/com.treeclimb.runtime/Scenes/TreeClimb.unity` in `EditorBuildSettings.asset`.
    4. Add thin host adapter under `Assets/Scripts/Minigames/TreeClimb/`: `BoomluisteraarTreeClimbCatalog.cs` (maps `treeId` -> `TreeClimbExperience`) and `BoomluisteraarTreeClimbAdapter.cs` (launches via `TreeClimbSession.PrepareLaunch`, suppresses `InputManager.SetUIMode(true)` while active, deduplicates `RunInstanceId` before calling `ProgressionManager.AddPoints(result.XpReward)`, returns cleanly via `GameManager.Instance.SwitchScene(Scene.TreeView)`).
    5. Update `Assets/Scripts/GameplayManagers/GameManager.cs:29` (`"JUMPUP"` -> `"TreeClimb"`) and `Assets/Scripts/UI/SceneUI/TreeGameplayUI.cs:43` (`ShowMiniGameMenu()` -> adapter launch).
  - *Acceptance:* Full host loop (`TitleScreen`/`WorldMap` -> Copper Beech -> `GameplayScene` -> TreeClimb -> complete run -> XP awarded once -> retry -> abort -> exit back to `GameplayScene` -> repeat 3x) passes with `0` console errors, `0` duplicate `AudioListener`/`EventSystem` warnings, orientation restored, and `InputManager` working normally on return.

---

## 7. Non-Negotiable Safety Requirements

1. **Preserve both existing projects and all user changes.** Never revert or discard unrelated changes.
2. **Preserve asset GUIDs and serialized references.** Move assets via Unity `AssetDatabase.MoveAsset` (or move `.meta` alongside files verbatim); never regenerate GUIDs for moved runtime assets.
3. **Never ship restricted audio.** `Audio/AgentExperiment/` and `AgentSoundDesign.asset` must NEVER enter `Packages/com.treeclimb.runtime/` or any exported `.tgz`.
4. **Never copy `ProjectSettings/` blindly into Boomluisteraar.** Preserve Boomluisteraar's `ProjectSettings`, `manifest.json` package versions, `TreeDataBase`, `ProgressionManager`, and scene organization.
5. **Single authoritative runtime.** Never maintain two copies of TreeClimb runtime scripts.
6. **Do not alter gameplay physics, feel, reachability, or pattern determinism.** Keep `AGENTS.md` invariants intact.
7. **Do not automatically commit, merge, switch branches, or push** in either Git repository unless explicitly instructed by the user.

---

## 8. Targeted Validation Procedures

### A. Standalone Project (`D:\Unity\PlatformerMinigame`)
Run fast C# compile check (`dotnet build`) plus these Unity `-batchmode` verification suites (using a temporary clone if Unity Editor holds `Temp/UnityLockfile`; omit `-quit` on Play Mode suites):
1. `TreeClimb.Editor.PlatformerPatternVerification.RunBatchVerification`
2. `TreeClimb.Editor.TreeClimbOptimizationVerification.RunAfterVerification` (assert `Missing Scripts: 0`, `Pool 24/24 PASS`, restart Mono delta clean)
3. `TreeClimb.Editor.ClimbAudioVerification.RunEditModeVerification` & `RunBatchPlayModeVerification`
4. `TreeClimb.Editor.EnemyDeathCinematicVerification.RunDeathFocusVerification`
5. `TreeClimb.Editor.ClimbPlaytestVerification.RunPlaytestVerification`
6. New Distribution Validator check (`0` restricted audio refs, `0` dev-assembly leaks, clean `.tgz` build)

### B. Clean Receiving Unity `6000.3.25f1` Project
1. Install `com.treeclimb.runtime-1.0.0.tgz` only.
2. Verify `0` compile errors and `0` console warnings on scene open and Play Mode start.
3. Verify `TreeClimb.unity` renders `TreeScenery.shader`, spawns branches/enemies/powerups, handles pause/resume/death/restart with `DefaultAudioProfile` (0 clips assigned -> `0` audio errors).
4. Import `Samples~/EditableProfiles/`, create and assign a custom `TreeClimbExperience` in `Assets/`, and confirm overrides apply at runtime without modifying package cache assets.

### C. Host Project (`D:\School\imt&s\Unity\Project-Boomluisteraar`)
1. Verify `Assets/Minigames/JUMPUP/` and `Assets/Scenes/JUMPUP.unity` are gone (`0` duplicate GUID warnings).
2. Verify `0` compile errors across all host scenes (`TitleScreen`, `WorldMap`, `GameplayScene`, `DataTesting`, `TreeClimb`).
3. Verify `3` consecutive enter -> play/finish -> retry -> exit cycles from `GameplayScene`:
   - `ProgressionManager.playerExperience` increments by `result.XpReward` exactly once per completed non-practice run (and `0` on abort/exit).
   - `Screen.orientation` locks to Portrait inside TreeClimb and restores to host settings on exit.
   - `Application.targetFrameRate` and URP `renderScale` restore on exit.
   - `WorldMap` / `GameplayScene` cameras, `InputManager`, and UI remain fully responsive after return.
```
