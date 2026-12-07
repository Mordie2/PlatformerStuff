# TreeClimb minigame integration

Open `Assets/Prototypes/TreeClimb/TreeClimb.unity`. The original scene, Branch prefab, sprite, material, script GUIDs, authored starting branches, and gameplay tuning are retained. All minigame assets live under this folder; no assets were moved.

## Running and controls

Play opens the start screen. Start begins an attempt. Replay resets the existing scene without scene loading. R also replays from Game Over. Quit/Back returns to Start and raises an exit request; it does not complete an unfinished attempt.

During a run, open Pause and expand Debug Controls to choose Keyboard, Tilt, or Touch. A/D and arrow keys remain available in Keyboard mode. Touch arrows support held mouse input in the Editor and multiple pointers on a phone. Sliding off or releasing an arrow cancels its input. Both arrows held together produce zero input. The manager's SetControlMode method is the supported way to change mode during a run.

Android defaults to Tilt; the Inspector mode is used in the Editor. Hold the phone in the desired neutral position and tap **Calibrate neutral tilt**. GravitySensor is preferred, with Accelerometer fallback, using the installed Input System. Player Inspector fields expose tilt sensitivity, dead zone, inversion, smoothing, wind, and optional screen wrapping. No sensor hardware is required for touch mode. Device absence is shown on the mode label.

## Public API (namespace TreeClimb)

Use the scene's existing `TreeClimb.GameManager` reference; do not create another manager. Subscribe before starting:

```csharp
void Connect(TreeClimb.GameManager minigame)
{
    minigame.RunFinished += HandleResult;
    minigame.ExitRequested += HandleExit;
    minigame.Configure(new TreeClimb.PlatformerGameplaySettings
    {
        MoveSpeed = 6f,
        WindStrength = 0f,
        EnemySpawnChance = 0.12f,
        PowerupSpawnChance = 0.18f,
        ControlMode = TreeClimb.PlatformerControlMode.DeviceTilt,
        ScreenWrapping = true
    });
    minigame.StartRun();
}

void HandleResult(TreeClimb.PlatformerRunResult result)
{
    // Host decides whether/how to apply and persist result.XpReward.
    // result.FinalScore is an integer.
    // result.MaxHeightReached is world units above the authored player start.
}

void HandleExit()
{
    // Host returns to its appropriate UI and handles scene ownership.
}
```

Unsubscribe the same handlers when your host releases the minigame. No save system, PlayerPrefs, scene names, progression references, or scene loading exist in the runtime manager.

- `StartRun()` starts from Start or Game Over; calling while Playing does nothing.
- `RestartRun()` starts a fresh attempt from any state; aborting a current attempt gives no result.
- `QuitRun()` stops/resets the run, clears generated objects, shows Start, and invokes `ExitRequested`.
- `RunFinished(PlatformerRunResult)` fires once at death for a legitimate run. `LastResult` also contains the result for practice runs. The score screen can appear later.
- `ExitRequested` is separate from completion and never awards XP.
- `Configure(PlatformerGameplaySettings)` applies only supplied nullable overrides, preserving other Inspector values. Call before StartRun; calling during Playing throws InvalidOperationException. Overrides include movement speed, wind, bounce strength, min/max platform spacing, enemy/powerup chances, control mode and wrapping.
- `SetControlMode(...)`, `UseKeyboard()`, `UseDeviceTilt()`, `UseTouchButtons()`, and `CalibrateTilt()` can also be called publicly.
- `State`, `Score`, `MaximumHeight`, `LastResult`, and `IsGameOver` are read-only run status.
- `CalculateXp(score)` exposes the five reward bands (5/10/15/20/30 XP).

## Scoring and reset behavior

Score is floor(new highest rising height above start × Score Scale), default 100 points per world unit. It never decreases or awards points for repeating lower jumps, falling, or horizontal movement. The upper-quarter scoring gate is deliberately not enforced: this camera's look-ahead and downward follow otherwise keep the player out of that region. The upper HUD keeps score visible without changing camera behavior. MaximumHeight tracks the absolute run-relative peak independently of scoring samples.

Death still occurs when the player falls more than Death Fall Distance below their highest world Y. Platform cleanup still uses that highest Y, not the camera or current falling position. Restart clears player velocity, boost, knockback timers, high-water marks, score, camera smoothing, runtime branches and their enemies/seeds. Original starting branches are retained as inactive runtime templates and recreated with their authored overrides each run. No global Time.timeScale changes are made.

## Inspector and UI

### Enemy death close-up

**Tree Climb → Verify Enemy Death Cinematic** exercises direct contacts, projectile attribution, falling, practice results and headless bypass. A graphical Editor session also checks full zoom, skip and restart.

In the TreeClimb scene, select **Game Manager → Game Manager (component) → Death Cinematic**. The 4-phase sequence (`EnemyDeathCinematic.cs` + `ClimbDeathContext.cs`) captures authoritative death attribution *before* projectile pooling/cleanup (`BeeSting`, `WaspContact`, `WaspProjectile` focusing the visible shooter or falling back to projectile impact, `LethalCaterpillar`, `BreakableBranchFall`, `KnockbackFall`, `OrdinaryFall`, `Unknown`) and plays unscaled (`Time.unscaledDeltaTime`, clamped `<= 0.05s`) impact/reveal particles (`Feedback/Death*.prefab`), focus ring + shot line, a safe-area legacy `UnityEngine.UI.Text` cause banner, cosmetic killer animation, and transition to results. **Results UI (`TreeClimbUI.cs`)** retains the persistent **Death summary** label even when skipped, reduced-motion, disabled, or falling. `RequestSkip()` enforces `minimumSkipDelay`, and `ClimbAudioEvents` emits `OnDeathImpact(ctx)`, `OnDeathCauseRevealed(ctx)`, and `OnDeathResultsPresented(ctx)`.

The score, rewards, death classification and ghost finish at impact. The camera centres a visual copy of the killer on its actual side of the tree. A confirmed projectile kill uses the visible shooter's sprite or the projectile at impact when the shooter is outside the camera. The existing owner-generation check still discards stale shots. Static caterpillars normally cause knockback. A static variant can opt into **Lethal Static Contact** on its Platform Enemy component. Falling still opens results immediately.

Audio integrations can subscribe to `GameManager.DeathCinematicStarted(origin, focusPosition)`, `EnemyFocusReached(focusPosition)` and `DeathCinematicCompleted()`. The existing player-death audio event remains at impact. Skipping before the close-up omits the focus cue. Completion also releases listeners when a restart, quit or disable interrupts an active presentation. Hosts that show the built-in close-up should leave the scene loaded on `RunFinished`.

To check the framing in Play Mode, use **Pause → Debug** to spawn a moving enemy or shooter. Resume and touch its side or fly into a shot. Check both edges of the screen and compare a body hit with a shot from across the screen. For a lethal static test, toggle **Lethal Static Contact** on a spawned caterpillar in Play Mode. Tap, click or press **Space**, **Esc** or **R** after 0.18 s to skip. The score screen should stay open until a fresh input. Retry and check the initial camera framing, then compare a normal fall and a reduced-motion enemy death. Debug-spawned attempts award zero XP.

All references and button actions are already assigned in the scene. No manual assignments are required. Existing score/result Unity UI Text references were retained; the project has no imported TMP font resources, so no font-package import was added. New buttons have Unity Button components and saved Inspector OnClick handlers; directional buttons additionally use PlatformerTouchButton pointer down/up/exit handlers for continuous movement.

The control selection is now inside a collapsed pause-menu debug section. PauseRun()/ResumeRun() freeze this minigame locally without changing Time.timeScale; State remains Playing and IsPaused exposes the pause flag. See [generation, unlocks and pause](GenerationAndPause.md).

UI/Canvas Scaler uses 720×1280, with anchored layouts inside a PlatformerSafeArea root that follows Screen.safeArea. The scene contains an InputSystemUIInputModule and default Input System UI actions. PlatformerEventSystemScope yields to an existing enabled host EventSystem when loaded additively. The host's EventSystem must support the configured Input System. The host should manage other cameras, canvases, input and visibility when presenting the minigame; the minigame does not load/unload scenes or disable unrelated host gameplay.

Existing components remain in the TreeClimb namespace to avoid global GameManager/PlayerController name collisions. Use qualified names in host scripts if needed.

## Android and export

The build scene list points to TreeClimb rather than SampleScene. Player orientation is portrait. The active build target is Android, using the installed Android Build Support. **Tree Climb > Switch to Android** can restore that target if changed later. The host project's build settings and Input System configuration must be retained when importing: this prototype uses Active Input Handling = Input System Package (New), Unity UI and URP.

Export `Assets/Prototypes/TreeClimb` with dependencies. Runtime assets are entirely inside this folder, apart from installed Unity package/builtin resources. Retain Unity Input System, Unity UI and a compatible URP configuration in the importing project. Editor helpers remain in the Editor subfolder and are excluded from a player build. The main project owns scene loading and reward persistence.

## Verification

Use **Tree Climb > Verify in Play Mode** for the editor-only smoke test. It writes `Logs/TreeClimbVerification.txt` and gameplay/game-over screenshots. The check exercises actual mouse states through the Input System UI module, a simulated gravity sensor, keyboard input, wrapping, bounce, powerups, enemies, procedural generation/cleanup, downward recovery, scoring, XP boundaries, result events, replay and quit.

The latest full verification pass exited **0 across all 7 Unity batchmode suites** (`ClimbGameplayBalanceVerification.RunBalanceVerification`, `EnemyDeathCinematicVerification.RunDeathFocusVerification`, `ClimbPlaytestVerification.RunPlaytestVerification`, `ClimbAdvancedVerification.RunComprehensiveVerification`, `PlatformerPatternVerification.RunBatchVerification` & `RunBatchPlayModeVerification`, `TreeClimbOptimizationVerification.RunAfterVerification`), alongside `170` unseen-seed validation runs (`GameplayBalanceBeforeAfter.txt`) with `0` console errors and `0` early shooter violations. An APK build and physical Android phone test remain manual follow-ups.

A simulated sensor is not a physical Android test. Still test on a real device: tilt direction and calibration at natural grip angles, sensor availability/noise, comfortable sensitivity and smoothing, multitouch and app focus changes, cutouts/gesture-navigation insets, different portrait aspect ratios, performance and final Android installation/build behavior. No actual phone was connected during this change.

## Changed scripts

Modified runtime scripts: GameManager.cs, PlayerController.cs, PlatformGenerator.cs, CameraController.cs, PlatformEnemy.cs. LeafPowerup.cs and the existing enemy/powerup mechanics are retained.

Created runtime scripts: PlatformerRunResult.cs (also contains optional PlatformerGameplaySettings), PlatformerTouchButton.cs, PlatformerSafeArea.cs, PlatformerEventSystemScope.cs.

Modified editor helpers: PrototypeSetup.cs, PrototypeVerification.cs. Created editor helper: PlatformerMobileSetup.cs. The temporary local verification command runner was removed.

## Additional platform types

The current generator supports static, moving and breakable branches using the existing Branch prefab. See [Platform behavior, Inspector settings and generation rules](Platforms.md). The latest combined Play Mode verification passed 172 checks, including the existing game systems and the new platform cases. No manual prefab or scene references are needed.

## Vertical platform reliability and Inspector

See [the collision investigation, grouped Inspector and preserved travel data](VerticalPlatforms.md). Existing integration methods/events remain unchanged.

Enemy defeats now add an independent EnemyBonusScore to HeightScore; GameManager.Score, final results and XP use their total. MaximumHeight remains height-only. The existing Configure/StartRun/RestartRun/QuitRun/events are unchanged. See [moving enemies](MovingEnemies.md) for prefabs, defaults and verification.

Enemy generation now uses the [difficulty stage list](EnemyDifficulty.md). The existing optional Configure EnemySpawnChance setting edits chances on stage rows with positive weights; it does not unlock zero-weight types or create a second global override. Score, platform unlocks, XP and events are unchanged.
