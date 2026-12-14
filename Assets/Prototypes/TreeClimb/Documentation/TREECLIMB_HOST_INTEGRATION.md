# TreeClimb — Project-Boomluisteraar Host Integration Design & Contract

**Audit Date:** 2026-12-14  
**Host Repository:** `D:\School\imt&s\Unity\Project-Boomluisteraar` (`dataTesting`, commit `6b9815e5a7233d3ccae8b3a8a6c3dd577cbcd5f3`, Unity `6000.3.25f1`)  
**Source Repository:** `D:\Unity\PlatformerMinigame` (`Audio-test`, commit `f4c82e24f59b468659a33b1440cf52697e543309`, Unity `6000.3.25f1`)  
**Companion Documents:** [TREECLIMB_PACKAGE_AUDIT.md](TREECLIMB_PACKAGE_AUDIT.md) | [ASTRA_PACKAGE_IMPLEMENTATION_PROMPT.md](ASTRA_PACKAGE_IMPLEMENTATION_PROMPT.md)

---

## 1. Host Project Architecture (`Project-Boomluisteraar`)

### 1.1 Branch Context: Is `dataTesting` Representative of the Integration Target?

Read-only Git branch inspection (`origin/feature`, `origin/dataTesting`, `origin/UIFixes`, `origin/dev`, `origin/PlatformerTest`) shows:

- **`origin/feature` (`a567f82`, 2026-11-27)** is the shared integration branch combining `UIImplementing` (`1c0410f`), `import` (`238ccc5`), `collectibleAdding`, `importingTransitions`, and `testing`.
- **`origin/dataTesting` (`6b9815e`, 2026-12-14, current checkout)** branches 2 commits ahead of `feature` (`fd24523`, `6b9815e`). It adds real-world sensor benchmarking (`DataTesting.unity`, `DataGetter.cs`, `DataManager.cs`, `DataTestDisplay.cs`), touches `GameManager.cs` (+4 lines), and **temporarily modifies `ProjectSettings/EditorBuildSettings.asset`** (enabling **only** `DataTesting.unity`, disabling `WorldMap`, `GameplayScene`, and `JUMPUP`) and **`ProjectSettings/QualitySettings.asset`** (removing the `PC` quality tier).
- **`origin/UIFixes` (`e0ede1d`, 2026-12-14)** branches 1 commit ahead of `feature` on the same day with UI prefab updates (`MainTitleScreenUI`, `TreeViewSceneUI`, `WorldMapSceneUI`, `dialogueScreen`) and Copper Beech character sprites.

**Conclusion**: `dataTesting` represents the latest gameplay/UI codebase from `feature` plus isolated sensor-testing work, **not** a clean release branch. TreeClimb's host integration should assume `feature` + `UIFixes` + `dataTesting` will converge, avoid depending on `dataTesting`'s temporary `EditorBuildSettings`/`QualitySettings` state, and minimize edits inside Boomluisteraar to avoid merge conflicts with teammates.

### 1.2 Scene Organization & Lifecycle

| Scene | Role | Persistent Objects / Key Components | Build Settings (`dataTesting`) |
|---|---|---|---|
| `Assets/Scenes/TitleScreen.unity` | Intended entry point ("Park Pals"), intro dialogue with Copper, Play button -> `WorldMap` | `GameManager` (`DontDestroyOnLoad`), `Input` (`InputManager` + `PlayerInput`, `DontDestroyOnLoad`), `TitleScreenUI`, `Main Camera` (`AudioListener` + `CameraRegistrar`) | **Missing from Build Settings & `GameManager.sceneNames`** |
| `Assets/Scenes/WorldMap.unity` | 3D park hub with 6 placed `TreeWorldMap` nodes, drag-pan `WorldMapCamera`, XP bar (`WorldMapUI`) | Duplicate `GameManager` + `Input` (destroyed if arrived from TitleScreen), `WorldTreeManager`, `Main Camera` + `TerrainRenderCamera` | Disabled (index 1) |
| `Assets/Scenes/GameplayScene.unity` | 3D selected tree view (`GamePlayTreeInitializer` spawns 3D model for `StaticVariables.SelectedTreeId`), `TreeGameplayUI` (Back, Collectibles, Talk, Minigame) | Requires `GameManager.Instance` from prior scene; `Main Camera` + `TerrainRenderCamera` | Disabled (index 2) |
| `Assets/Scenes/JUMPUP.unity` | **Older snapshot of TreeClimb** (GUID `c739cb5857566014eb71fe2e2f094abc`) | Orthographic `Main Camera` (`CameraController` + host `CameraRegistrar`, no `AudioListener`), `TreeClimb.GameManager` | Disabled (index 3) |
| `Assets/Scenes/DataTesting.unity` | Standalone sensor API latency benchmark scene (`DataManager` + `DataGetter` + `DataTestDisplay`) | Completely disconnected from `TitleScreen`/`WorldMap`/`GameplayScene` | **Enabled (index 0)** |

**Scene Loading Mechanism**: `GameManager.SwitchScene(Scene)` (`Assets/Scripts/GameplayManagers/GameManager.cs:57-104`) uses synchronous `SceneManager.LoadScene(sceneNames[scene])` (`LoadSceneMode.Single`), clears `currentCamera`, disables `worldMapManagers` (`TreeSelectionManager`) and `treeViewManagers` (`GameplayManager`), loads the scene, and enables the target scene's managers. Screen transition clips (`Assets/AnimationClips/screenTransitionIn/Out.anim`) exist on disk but are unimplemented.

### 1.3 Tree Data Model (`Assets/Resources/TreeDataBase.asset`)

Boomluisteraar already has an authoritative tree data model loaded via `StaticVariables` (`Resources.Load<ScriptableObjectDataBase>("ScriptableObjectDataBase")`):

| Tree ID | Latin Name | English Name | `requiredExp` | Sensor `DataType` | Model Prefab |
|---|---|---|---:|---|---|
| `91261114` | `Fagus sylvatica 'Atropurpunicea'` | Purple Beech ("Copper") | `0` | `CyberSensor` | `Copper_Beech.prefab` |
| `9B261002` | `Fagus sylvatica` | European Beech ("Arson Annie") | `100` | `CarbonSensor` | `Fagus_Sylvatica Model.prefab` |
| `91261121` | `Castanea sativa` | Sweet Chestnut | `200` | `CyberSensor` | `Castanae_Sativa.prefab` |
| `9B261005` | `Sequoiadendron giganteum` | Giant Redwood | `999` | `CarbonSensor` | `Default_Tree.prefab` |
| `91261120` | `Quercus robur` | Oak | `999` | `CyberSensor` | `Default_Tree.prefab` |
| `91261115` | `Broussonetia papyrifera` | Paper Mulberry | `999` | `CyberSensor` | `Default_Tree.prefab` |
| `9B261009` | `Carpinus betulus` | European Hornbeam | `999` | `CarbonSensor` | `Default_Tree.prefab` *(not placed in `WorldMap.unity`)* |

The active selected tree is passed across scenes via `StaticVariables.SelectedTreeId` (set in `TreeWorldMap.TrySelectTree`, read in `GamePlayTreeInitializer.Awake` and `CollectibleUI`).

### 1.4 Existing Progression, Collectibles, Audio & Save State

- **Progression (`Assets/Scripts/GameplayManagers/ProgressionManager.cs`)**: In-memory only (attached to `DontDestroyOnLoad` `GameManager`). Exposes `AddPoints(int points)` (`:64`, currently **0 callers**), `UnlockCollectible(string collectibleID)` (`:70`, currently **0 callers**), `CollectibleIsUnlocked(string)`, `treeIsUnlocked(string)`, and `UnityEvent onPointsUpdate`.
- **Save System**: **None.** Zero `PlayerPrefs`, zero JSON save files. Progression resets on app restart.
- **Audio System**: **None.** Zero `AudioClip`s, zero `AudioMixer`s, zero `AudioSource`s, zero AudioManager.
- **Real-World Sensor Data**: `DataGetter` fetches Firebase RTDB (`https://boomluisteraareu-default-rtdb.europe-west1.firebasedatabase.app/feed/latest/...`) using blocking `.Result` calls, currently isolated inside `DataTesting.unity` with zero links to gameplay scenes.

### 1.5 Known Host Gaps & Bugs (Documented Honestly — Do Not Silently Rewrite)

1. `TitleScreen.unity` is missing from `EditorBuildSettings.asset` and `GameManager.sceneNames`.
2. `ProgressionManager.SetUnlockedTrees()` (`:93-106`) never recalculates `nextExperienceTarget` after unlocking a tree (stays stuck at `100`).
3. `WorldMapUI.cs:50` computes `experienceSlider.value = points / goal;` using integer division (always `0` until `points >= goal`).
4. `CollectibleDataBase.allCollectibles` is populated only inside `#if UNITY_EDITOR void OnValidate()` — empty in mobile/standalone builds.
5. Purple Beech (`91261114`, the only starting unlocked tree) has `0` entries in `CollectibleDataBase.asset`.
6. `WorldMap.unity` has a serialized `TreeSelectionManager` component on `GameManager`, causing `GameManager.InitializeManagers()` to add a duplicate component.

---

## 2. Existing Platformer (`Assets/Minigames/JUMPUP/`) & Replacement Plan

### 2.1 What `JUMPUP` Currently Is

`Assets/Minigames/JUMPUP/` is an **earlier snapshot of TreeClimb** (`15` scripts in `namespace TreeClimb`, `Branch.prefab`, `StaticEnemy`/`MovingEnemy`/`ShootingEnemy`/`EnemyProjectile`, `FlatSprite.mat`, `Square.png`, plus `Assets/Scenes/JUMPUP.unity`).

**All 23 assets share identical GUIDs with `D:\Unity\PlatformerMinigame\Assets\Prototypes\TreeClimb\`:**
- `Assets/Scenes/JUMPUP.unity` == `TreeClimb.unity` (`c739cb5857566014eb71fe2e2f094abc`)
- All 5 prefabs (`2a154e29...`, `ced0b4ab...`, `5e2cf2f9...`, `ccc3d863...`, `b9dc0181...`)
- `FlatSprite.mat` (`c8a7681b...`), `Square.png` (`2e664404...`)
- All 15 scripts (`b7428ccb...`, `64edc573...`, `e6de945c...`, `c578e4ef...`, `7e298406...`, `c0a556b0...`, `26f2f1b9...`, `24d0b23c...`, `9d0cabce...`, `52f99555...`, `8c79c47d...`, `54683675...`, `1c65e0a9...`, `8334377b...`, `b541003b...`)

### 2.2 All Host References & Modifications to `JUMPUP`

| File | Current Usage / Modification | Impact of Replacing `JUMPUP` |
|---|---|---|
| `Assets/Scripts/GameplayManagers/GameManager.cs:29,129` | `[Scene.JumpUpMiniGame] = "JUMPUP"` | Update scene name to `"TreeClimb"` (or route through `BoomluisteraarTreeClimbAdapter.LaunchForCurrentTree()`). |
| `Assets/Scripts/UI/SceneUI/TreeGameplayUI.cs:43` | `ShowMiniGameMenu() => SwitchScene(Scene.JumpUpMiniGame)` | Delegate to `BoomluisteraarTreeClimbAdapter.LaunchForSelectedTree()` (1-line change). |
| `Assets/Prefabs/UIPrefabs/MainUI/TreeViewSceneUI.prefab:795-796` | Minigame button calls `TreeGameplayUI.ShowMiniGameMenu` | **No change required** if `ShowMiniGameMenu()` calls the adapter! |
| `ProjectSettings/EditorBuildSettings.asset:17-19` | `Assets/Scenes/JUMPUP.unity` (`enabled: 0`) | Replace entry with `Packages/com.treeclimb.runtime/Scenes/TreeClimb.unity` (enabled). |
| `Assets/Minigames/JUMPUP/Scripts/GameManager.cs:216-220` | Host-added `ReturnToWorldMap()` calling `SceneManager.LoadScene("WorldMap")` (bug: bypassed `GameManager.SwitchScene`) | Deleted with `JUMPUP`; replaced cleanly by `ExitRequested` -> host adapter -> `GameManager.Instance.SwitchScene(Scene.TreeView)` (or `Scene.WorldMap`). |
| `Assets/Scenes/JUMPUP.unity:4025-4035` | Host-added `CameraRegistrar` on `Main Camera` (bug: threw NRE standalone) | Deleted with `JUMPUP`; not needed in `TreeClimb.unity`. |

**Progression Impact**: **Zero breakage.** `RunFinished`, `ExitRequested`, `Configure`, `ProgressionManager.AddPoints`, and `ProgressionManager.UnlockCollectible` were never wired to `JUMPUP`. Replacing `JUMPUP` strictly *adds* working XP/progression handoff.

### 2.3 Safe Retirement Sequence (Inside Boomluisteraar Integration Branch)

1. Delete `Assets/Minigames/JUMPUP/` (and `.meta`) and `Assets/Scenes/JUMPUP.unity` (and `.meta`) **first**.
2. Install `com.treeclimb.runtime` (via `.tgz` tarball or Git subpath URL in `Packages/manifest.json`).
3. Register `Packages/com.treeclimb.runtime/Scenes/TreeClimb.unity` in `EditorBuildSettings.asset`.
4. Add the thin host adapter under `Assets/Scripts/Minigames/TreeClimb/` and update the 2 lines in `GameManager.cs` / `TreeGameplayUI.cs`.

---

## 3. Experience-Based Configuration (`TreeClimbExperience`)

### 3.1 Ownership Split vs. Boomluisteraar's `TreeDataBase`

TreeClimb **must not** introduce a competing tree database. Ownership splits cleanly along domain boundaries:

| Owned by Boomluisteraar (`TreeDataBase` / Host) | Owned by TreeClimb (`TreeClimbExperience` / Runtime) |
|---|---|
| Canonical tree IDs (`"91261114"`, `"9B261002"`, ...), Latin/English names, 3D models, park placement | `GameplayProfile` (physics, patterns, difficulty stages, XP bands, powerups) |
| Tree unlock thresholds (`requiredExp`), player XP total, unlocked collectibles, dialogue, save data | `SceneryProfile` (bark textures/variations/details, forest parallax, canopy/sky heights, colors) |
| Real-world sensor fetching (`DataGetter`/`DataManager`), mapping tree ID -> experience asset | `ClimbAudioProfile` (SFX variations, layers, curves, mixer routing) |
| Policy for awarding XP, unlocking host collectibles, navigation & scene transitions | Optional display title override, default control mode, default `PlatformerGameplaySettings` overrides |

### 3.2 `TreeClimbExperience` ScriptableObject (`TreeClimb.Runtime`)

```csharp
namespace TreeClimb
{
    [CreateAssetMenu(
        fileName = "NewTreeClimbExperience",
        menuName = "Tree Climb/Experience",
        order = 0)]
    public sealed class TreeClimbExperience : ScriptableObject
    {
        [Header("Identity (Optional)")]
        [Tooltip("Optional opaque key matched by the host (e.g., Boomluisteraar tree ID).")]
        public string experienceId;
        [Tooltip("Optional start-screen title override. Empty retains the scene default.")]
        public string displayTitle;

        [Header("Profiles (Null = Keep Scene Default)")]
        public GameplayProfile gameplayProfile;
        public SceneryProfile sceneryProfile;
        public ClimbAudioProfile audioProfile;

        [Header("Optional Overrides")]
        public bool overrideWindStrength;
        public float windStrength;
        public bool overrideControlMode;
        public PlatformerControlMode defaultControlMode = PlatformerControlMode.DeviceTilt;
    }
}
```

In Boomluisteraar (host-side only, never inside `com.treeclimb.runtime`), a tiny `BoomluisteraarTreeClimbCatalog` ScriptableObject holds a list of `(string treeId, TreeClimbExperience experience)` pairs plus a `defaultExperience`. Adding a unique Copper Beech, Oak, or Chestnut climb requires **zero code changes** — just creating editable profile assets in `Assets/` and assigning them in the catalog.

---

## 4. Public Integration Contract (Minimal Facade)

Boomluisteraar scripts should interact **only** with `TreeClimbSession`, `TreeClimbLaunchRequest`, `TreeClimbExperience`, and `PlatformerRunResult` (never touching `PlatformGenerator`, `PlayerController`, `ClimbEnvironment`, or `ClimbAudioController` directly).

### 4.1 Launch Request & Session Facade (`TreeClimb.Runtime`)

```csharp
namespace TreeClimb
{
    public sealed class TreeClimbLaunchRequest
    {
        public Guid SessionId { get; } = Guid.NewGuid();
        public TreeClimbExperience Experience { get; set; }
        public PlatformerGameplaySettings GameplayOverrides { get; set; } // e.g., real-time sensor wind
        public bool AutoStartRun { get; set; } = false;
        public bool ExternalProgression { get; set; } = true;  // Suppresses local PlayerPrefs scores/collectibles
        public bool LockPortraitOrientation { get; set; } = true;
        public bool ManageFrameRate { get; set; } = true;
        public ClimbQualityLevel? QualityOverride { get; set; } // Null = use existing ClimbQualitySettings
        public bool PersistQualityPreference { get; set; } = false;
    }

    public sealed class TreeClimbSession
    {
        public static TreeClimbSession Active { get; }
        public static event Action<TreeClimbSession> SessionReady;

        // Pending handoff consumed automatically when TreeClimb.unity initializes
        public static void PrepareLaunch(TreeClimbLaunchRequest request);
        public static void ClearPendingLaunch();

        // Read-only state
        public Guid SessionId { get; }
        public TreeClimbLaunchRequest Request { get; }
        public PlatformerRunState State { get; }
        public bool IsPaused { get; }
        public int Score { get; }
        public float MaximumHeight { get; }
        public PlatformerRunResult? LastResult { get; }

        // Lifecycle control (delegates to GameManager)
        public void StartRun();
        public void PauseRun();
        public void ResumeRun();
        public void RestartRun();
        public void RequestExit(); // Stops run cleanly, restores global state, fires ExitRequested

        // Events (forwarded from GameManager with single-emission guarantees)
        public event Action RunStarted;
        public event Action<PlatformerRunResult> RunFinished; // Fires at most ONCE per non-practice RunInstanceId
        public event Action ExitRequested;                    // Never awards XP
        public event Action SessionDisposed;
    }
}
```

### 4.2 Updated `PlatformerRunResult` (Backward-Compatible)

```csharp
public readonly struct PlatformerRunResult
{
    public Guid RunInstanceId { get; }   // Unique per completed run (for host deduplication)
    public int FinalScore { get; }
    public float MaxHeightReached { get; }
    public int XpReward { get; }
    public string CollectibleReward { get; } // Null when ExternalProgression == true
    public bool IsPractice { get; }
    public ClimbDeathReason DeathReason { get; }
    // Keep existing 3-arg and 4-arg constructors for full backward compatibility
}
```

### 4.3 Ownership & Duplicate Reward Claim Prevention

| Responsibility | Owner | Guarantee |
|---|---|---|
| Score, height, death reason, suggested `XpReward` calculation | **TreeClimb** | Pure per-run computation via `GameplayProfile.XpAtScore(Score)`. |
| Persistent XP, tree unlocking, host collectibles, personal bests, save data | **Boomluisteraar** | When `ExternalProgression == true`, TreeClimb performs **zero** `PlayerPrefs` writes for `ClimbScores` and `PlatformerCollectibleRewards`. |
| Navigation & scene loading/unloading | **Boomluisteraar** | TreeClimb never calls `SceneManager.LoadScene`; it only raises `ExitRequested`. |
| Preventing duplicate reward claims | **Both (Defense-in-Depth)** | 1) `GameManager.GameOver` guards `State == Playing` + `bool resultDispatchedForCurrentRun` (reset only in `BeginRun()`), emitting `RunFinished` at most once per `RunInstanceId`.<br>2) Practice runs never fire `RunFinished`.<br>3) `QuitRun()` and mid-run `RestartRun()` never fire `RunFinished`.<br>4) Skipping death cinematic or pressing Retry/Exit on Game Over never re-fires `RunFinished`.<br>5) Host adapter tracks `HashSet<Guid> claimedRunIds` per session before calling `ProgressionManager.AddPoints(result.XpReward)`. |

---

## 5. Scene Integration & Global State Isolation

### 5.1 Recommended Scene Loading Strategy: `LoadSceneMode.Single` (With Additive Readiness)

| Option | Fit for Current Boomluisteraar | Verdict |
|---|---|---|
| **Dedicated `LoadSceneMode.Single`** | Matches `GameManager.SwitchScene` (`GameManager.cs:102`). Cleanly unloads 3D park/tree cameras, `TerrainRenderCamera`, lighting, and `EventSystem`. Zero camera-stack or lighting interference. | **Recommended Primary Mode** |
| **Additive Scene Loading** | Host has no additive manager, no loading-screen pause for 3D scene cameras/audio, and `SwitchScene` is Single-only. | **Supported by Package (`PlatformerEventSystemScope` + `PlatformerAudioListenerScope`), Not Required Today** |
| **Prefab-Based Embedding** | Requires recreating camera, UI Canvas, EventSystem, and environment inside host 3D scenes; high coupling & lighting/camera conflicts. | **Not Recommended** |

### 5.2 Global State Restoration Contract (`TreeClimbGlobalStateScope`)

When `TreeClimb.unity` initializes with a `TreeClimbLaunchRequest`, a lightweight `TreeClimbGlobalStateScope` component on `Game Manager` snapshots and restores all global mutations deterministically in `OnDestroy()` (and `RequestExit()`):

1. **Screen Orientation** (when `LockPortraitOrientation == true`):
   - Snapshot `Screen.orientation`, `Screen.autorotateToPortrait`, `autorotateToPortraitUpsideDown`, `autorotateToLandscapeLeft`, `autorotateToLandscapeRight`.
   - Set `Screen.orientation = ScreenOrientation.Portrait` (disabling landscape autorotation).
   - Restore exact snapshot on exit/destroy.
2. **Target Frame Rate** (when `ManageFrameRate == true`, Android/iOS):
   - Snapshot `Application.targetFrameRate` before applying `60`.
   - Restore previous value on exit/destroy.
3. **URP `renderScale`**:
   - Already snapshotted/restored by `ClimbQualitySettings.ApplyActivePipelineSettings()` / `RestorePipelineSettings()`. Ensure `RestorePipelineSettings()` runs on both `OnDisable()` and `OnDestroy()`, and add `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` to clear all static fields in `ClimbQualitySettings`, `ClimbAudioEvents`, and `TreeClimbSession`.
4. **Time Scale**:
   - TreeClimb runtime **never modifies `Time.timeScale`** (`PauseRun()` pauses simulation locally).
5. **Audio & Persistent Loops**:
   - `ClimbAudioController.OnDisable()` / `OnDestroy()` calls `StopAllPlayback(immediate: true)` and unsubscribes all 19 `ClimbAudioEvents`.
   - `PlatformerAudioListenerScope` (`[DefaultExecutionOrder(-200)]`) disables `Main Camera`'s `AudioListener` if another active `AudioListener` already exists (additive safety).
6. **Repeated Launch / Exit Safety**:
   - `TreeClimbSession.Active` is cleared on `GameManager.OnDestroy()`, firing `SessionDisposed` so the host adapter unsubscribes all delegates cleanly. Static event lists never leak across repeated sessions.

---

## 6. Thin Boomluisteraar Host Adapter Design

All Boomluisteraar-specific code lives in **one small folder inside Boomluisteraar** (`Assets/Scripts/Minigames/TreeClimb/`, ~2 tiny scripts + 1 catalog SO), keeping `com.treeclimb.runtime` 100% independent of Boomluisteraar:

1. **`BoomluisteraarTreeClimbCatalog.cs` (ScriptableObject)**: Maps `treeId` (from `TreeDataBase`) -> `TreeClimbExperience`, plus a `defaultExperience` fallback.
2. **`BoomluisteraarTreeClimbAdapter.cs` (attached to Boomluisteraar's `DontDestroyOnLoad` `GameManager` GO or lazy-added on launch)**:
   - `LaunchForSelectedTree(Scene returnScene = Scene.TreeView)`:
     1. Resolves `TreeClimbExperience` for `StaticVariables.SelectedTreeId` from catalog.
     2. Builds `TreeClimbLaunchRequest` (`ExternalProgression = true`, `LockPortraitOrientation = true`, optional sensor `WindStrength` override later).
     3. Calls `TreeClimbSession.PrepareLaunch(request)`.
     4. Subscribes once to `TreeClimbSession.SessionReady`.
     5. Calls `GameManager.Instance.inputManager?.SetUIMode(true)` so host `PlayerInput` doesn't raycast during TreeClimb.
     6. Calls `GameManager.Instance.SwitchScene(Scene.JumpUpMiniGame)` (whose `sceneNames` entry points to `"TreeClimb"`).
   - `OnSessionReady(TreeClimbSession session)`:
     - Subscribes to `session.RunFinished`, `session.ExitRequested`, `session.SessionDisposed`.
   - `OnRunFinished(PlatformerRunResult result)`:
     - Checks `!result.IsPractice && claimedRunIds.Add(result.RunInstanceId)`.
     - Calls `GameManager.Instance.progressionManager.AddPoints(result.XpReward)`.
     - *(Future hook: host collectible unlock policy using `CollectibleDataBase` once host fixes `OnValidate`-only build dictionary.)*
   - `OnExitRequested()`:
     - Unsubscribes from session, calls `GameManager.Instance.inputManager?.SetUIMode(false)`, and calls `GameManager.Instance.SwitchScene(returnScene)` (`Scene.TreeView` or `Scene.WorldMap` — properly re-enabling `treeViewManagers` or `worldMapManagers`!).

**Total edits to existing Boomluisteraar files**:
- `Assets/Scripts/GameplayManagers/GameManager.cs`: change `[Scene.JumpUpMiniGame] = "JUMPUP"` -> `"TreeClimb"`.
- `Assets/Scripts/UI/SceneUI/TreeGameplayUI.cs`: change `ShowMiniGameMenu()` to call `BoomluisteraarTreeClimbAdapter.LaunchForSelectedTree()`.
- `ProjectSettings/EditorBuildSettings.asset`: replace `Assets/Scenes/JUMPUP.unity` with `Packages/com.treeclimb.runtime/Scenes/TreeClimb.unity`.
- `Packages/manifest.json`: add 1 line for `com.treeclimb.runtime`.
- Remove obsolete `Assets/Minigames/JUMPUP/` and `Assets/Scenes/JUMPUP.unity`.

Zero reorganization of Boomluisteraar, zero edits to `TreeDataBase`/`ProgressionManager`/`WorldMap`/`TitleScreen` required, and minimal merge surface for teammates.
