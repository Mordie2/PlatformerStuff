# TreeClimb Audio Implementation & Mixing Guide

Practical reference for technical sound designers and developers implementing, layering, auditioning, and mixing gameplay audio in `Assets/Prototypes/TreeClimb/` (`Unity 6000.3.25f1`, Android + Windows desktop).

---

## 1. Audio System Architecture

Gameplay scripts never call `AudioSource.Play()` directly. Instead, authoritative gameplay systems raise zero-allocation static events on `ClimbAudioEvents`, and `ClimbAudioController` reacts to them using the active `ClimbAudioProfile` and `TreeClimbAudioMixer`.

```text
Authoritative Gameplay Systems
(PlayerController, PlatformGenerator, PlatformEnemy,
 PlatformEnemyShooter, PlatformerBreakablePlatform,
 GameManager, EnemyDeathCinematic)
        |
        v
ClimbAudioEvents (static C# event bus — engine/backend agnostic)
        |
        v
ClimbAudioController (scene runtime controller)
        |-- ClimbAudioProfile (ScriptableObject sound & mix configuration)
        |-- Contextual override & curve evaluation
        |-- Independent System.Random stream (never touches gameplay RNG)
        |-- Bounded one-shot AudioSource pool (default 16 voices)
        +-- Dedicated persistent loop voices (RocketLoop, FreezeLoop)
        |
        v
TreeClimbAudioMixer (native Unity AudioMixer)
```

Key architectural guarantees:
- **Audio is strictly optional**: missing `AudioClip`s, an unassigned `ClimbAudioProfile`, or a missing `AudioMixer` never break or stall gameplay.
- **Gameplay determinism is preserved**: audio variation and pitch/gain randomization run on a dedicated `System.Random` stream inside `ClimbAudioController` and never consume `PlatformGenerator` or `UnityEngine.Random` state.
- **No duplicate subscriptions**: `ClimbAudioController` guards against repeated enables, scene reloads, and disabled domain reload (`SubsystemRegistration`).

---

## 2. Opening the Audio Workspace

1. In Unity's top menu bar, open **`Tree Climb > Artist Tools`**.
2. Select the **`Audio`** tab (or pick **`Audio`** from the top-right page menu when the window is docked narrow).
3. You can also open this guide anytime from **`Tree Climb > Help > Audio Guide`** or the **`Guides`** tab in Artist Tools.

The Audio page contains three sub-tabs under the collapsible Overview header:
- **Events & Design**: browse all 17 gameplay events and 2 persistent loops, drag-and-drop clips, configure variations, layers, curves, and context overrides, and audition sounds.
- **Mixer**: adjust category faders in dB, mute/solo buses, inspect real measured Master peak/RMS levels during Play Mode, and explicitly save Play Mode mix adjustments.
- **Live Monitor**: inspect real-time incoming gameplay events, payloads, resolved clips, gain/pitch values, and skip reasons during Play Mode.

---

## 3. Creating, Duplicating, and Switching Audio Profiles

Audio configurations live in `Assets/Prototypes/TreeClimb/Configuration/Audio/` (default: `DefaultAudioProfile.asset`).

- **Create Profile**: click **`Create Profile`** in the Audio Overview header to save a new `ClimbAudioProfile` asset pre-populated with all 17 gameplay events, 2 loops, and default mixer routing.
- **Duplicate Profile**: click **`Duplicate`** to clone the active profile before experimenting with an alternate mix or sound palette.
- **Switch & Restore**: assign another profile via the **`Audio Profile`** object field or **`Switch`** button. Use **`Restore <Previous Profile>`** (or Unity Undo) to switch back cleanly.
- **Save Profile**: click **`Save Profile`** (or `Ctrl+S`) to flush changes to disk. All clip references are serialized Unity asset references (GUID-backed) so they version-control safely in Git.

---

## 4. Importing Sounds & Assigning Clips via Drag-and-Drop

Recommended audio folder structure (created on demand via **`Locate Audio`** or external drops):

```text
Assets/Prototypes/TreeClimb/
├── Audio/
│   ├── SFX/
│   │   ├── Player/
│   │   ├── Platforms/
│   │   ├── Enemies/
│   │   ├── Powerups/
│   │   └── Death/
│   ├── UI/
│   ├── Ambience/
│   ├── Music/
│   └── Mixers/TreeClimbAudioMixer.mixer
└── Configuration/Audio/DefaultAudioProfile.asset
```

### Assigning clips
1. Select an event in the left **Event Browser** (e.g., `Landing`).
2. **From Unity's Project window** (primary workflow): drag one or multiple `AudioClip` assets directly into the **`Drop AudioClips here`** box to append variations, or drop a clip onto an existing variation's object slot to replace it.
3. **From Windows Explorer** (optional convenience): drag `.wav`, `.ogg`, `.mp3`, `.aiff`, or `.flac` files directly onto the drop zone. Files are copied into `Audio/SFX/<Category>/` using unique filenames (`AssetDatabase.GenerateUniqueAssetPath`) so existing assets are never silently overwritten.
4. Use **`▲` / `▼`** to reorder variations, **`◎`** to locate the source clip in the Project window, **`▶`** to preview an individual clip, and **`×`** to remove the reference (the source file on disk is never deleted). Every edit supports **Undo / Redo** (`Ctrl+Z` / `Ctrl+Y`).

---

## 5. Variations vs. Layers

- **Variations** select **one alternative clip** each time the event triggers:
  - **Random**: uniform selection across enabled variations.
  - **Weighted Random**: proportional selection using each variation's `Weight`.
  - **Sequential**: cycles through enabled variations in order.
  - **Prevent Repeats**: avoids picking the exact same variation twice in a row when two or more valid clips exist.
  - Each variation has its own **Enabled** toggle, **Weight**, **Gain Offset (dB)**, and **Pitch Offset (st)**.
- **Layers** play **simultaneously** on a single event trigger (for example, `Branch Break` = Layer 1 *Wood Crack* + Layer 2 *Leaf Rustle* + Layer 3 *Low Impact*):
  - Single-layer events show a streamlined variation list with zero extra clutter.
  - Click **`+ Add Layer`** to add simultaneous layers. Each layer has its own name, enabled toggle, gain + random gain, pitch + random pitch, probability, delay (`PlayScheduled`), variation list, and individual `▶` layer audition button.

---

## 6. Gain (dB), Headroom, and Pitch (Semitones)

### Event Gain (`-60 dB` to `+12 dB`)
- All event, layer, variation, and mixer controls use **decibels (dB)** rather than raw `0–1` sliders.
- Because Unity's `AudioSource.volume` clamps at `1.0` (`0 dB`), TreeClimb implements explicit **+12 dB internal DSP headroom**:
  - When `TreeClimbAudioMixer` is assigned, each `AudioSource` plays at `eventGainDb - 12 dB` (so `+12 dB` maps cleanly to `AudioSource.volume = 1.0` with no silent clamping).
  - `TreeClimbAudioMixer` restores `+6 dB` makeup on each leaf bus (`Player`, `Platforms`, `Enemies`, `Powerups`, `Death & Cinematics`, `UI`, `Ambience`, `Music`) and `+6 dB` makeup on `Master` inside Unity's 32-bit float DSP graph — yielding exact unity (`0 dB`) at `0 dB` faders and genuine `+12 dB` amplification when requested.
  - Mixer category faders span **`-60 dB` to `+6 dB`** (keeping total mixer attenuation safely below Unity's `+20 dB` bus cap).
  - If no `AudioMixer` is assigned, playback safely falls back to direct `AudioSource` volume clamped at `0 dB`, and the Audio page displays a warning whenever positive event gain is dialed in.

### Pitch (Semitones)
- Base pitch (`-24 st` to `+24 st`) and random pitch range (`Min / Max st`) are authored in **semitones** with the resulting playback ratio shown inline (`2^(semitones / 12)`, clamped to Unity's `0.25x .. 3.0x` range).

---

## 7. Contextual Playback & Response Curves

Several gameplay events pass rich payload data that can drive curves or specialized sound overrides:

| Event | Parameter Curve | Context Overrides |
|---|---|---|
| **Landing** (`OnLand`) | **Impact Velocity** (`0..25 u/s`, positive downward closing speed; normal bounce ≈ `12 u/s`) -> Gain & optional Pitch | **Breakable Branch** (`isBreakable == true`) |
| **Enemy Stomp** (`OnEnemyStomp`) | — | **Caterpillar (`Static`)**, **Bee (`Moving`)**, **Wasp (`Shooting`)** — unassigned types fall back to base layers |
| **Freeze Start** (`OnFreezeStart`) | **Freeze Radius** (`1..10 u`) -> optional Gain & Pitch | — |
| **Death Events** (`PlayerDeath`, `DeathImpact`, `DeathCauseRevealed`, `DeathResultsPresented`) | — | All 7 real `ClimbDeathReason` causes: `BeeSting`, `WaspContact`, `WaspProjectile`, `LethalCaterpillar`, `BreakableBranchFall`, `KnockbackFall`, `OrdinaryFall` |
| **Pattern Entered** (`OnPatternEntered`) | **Pattern Intensity** (`0..1`) -> optional Gain & Pitch | Addable per-`PatternArchetype` overrides (silent by default until clips are assigned) |

**Accidental Death Duplicate Protection**: Because `OnPlayerDeath` and `OnDeathImpact` fire on the same frame when a death cinematic starts, `ClimbAudioController` checks if `OnDeathImpact` resolves the exact same `AudioClip` asset that `OnPlayerDeath` just played (within 60 ms). If identical, the duplicate clip is skipped (`Skipped: Duplicate death clip`). Assigning **different** clips to `PlayerDeath` and `DeathImpact` layers both intentionally.

---

## 8. Persistent Loops (`Rocket Loop` & `Freeze Loop`)

Persistent loops are owned by dedicated, non-pooled `AudioSource`s separate from the one-shot voice pool:
- **Rocket Loop**: starts on `OnRocketStart` (including Debug Rocket Skip), stops on `OnRocketEnd`, `OnPlayerDeath`, or run restart/quit (`OnRunLifecycleReset`).
- **Freeze Loop**: starts on `OnFreezeStart`, stops on `OnFreezeEnd`, `OnPlayerDeath`, or run restart/quit.
- **No overlapping loops**: collecting another Rocket or Freeze while already active keeps the single persistent loop running seamlessly (or restarts it from `0.0 s` if **Restart on Extension** is enabled).
- **Smooth fades**: configure **Fade-In Duration (s)** and **Fade-Out Duration (s)** (evaluated in unscaled time) to prevent clicks and abrupt cutoffs.
- **Pause Behavior**: choose `Pause`, `FadeOutAndPause`, or `KeepPlaying` independently per loop.

---

## 9. Mixing Categories & Saving Play Mode Adjustments

The native Unity AudioMixer (`Assets/Prototypes/TreeClimb/Audio/Mixers/TreeClimbAudioMixer.mixer`) defines:

```text
Master (MasterVolume, default -2.0 dB headroom)
├── SFX (SFXVolume)
│   ├── Player (PlayerVolume)
│   ├── Platforms (PlatformsVolume)
│   ├── Enemies (EnemiesVolume)
│   ├── Powerups (PowerupsVolume)
│   └── Death & Cinematics (DeathVolume)
├── UI (UIVolume)
├── Ambience (AmbienceVolume)
└── Music (MusicVolume)
```

### Play Mode Mixing Workflow
1. Enter **Play Mode** and open **Artist Tools > Audio > Mixer**.
2. Adjust faders, **Mute (`M`)**, and **Solo (`S`)** live while playing. Play Mode adjustments modify runtime mixer state only — they do **not** silently overwrite your `.asset` file.
3. Click **`Save Live Mix to Profile`** when happy, or **`Revert to Profile`** to undo experiments.
4. If you exit Play Mode with unsaved mix changes, Artist Tools captures the mix snapshot and displays a top banner offering **`Save Captured Mix to Profile`** or **`Discard`** — so useful Play Mode adjustments are never silently lost, and accidental tweaks never auto-overwrite your profile.
5. Enable **Master Output Meter (Measured)** in Play Mode to view real `AudioListener.GetOutputData` peak/RMS dBFS levels, peak hold, clipping indicator, and active voice counts. Click **`Open Unity AudioMixer`** for per-group VU meters in Unity's native Audio Mixer window.

---

## 10. Auditioning Sounds Safely

- **Audition Event / Audition Layer / `▶` Clip / Audition Loop**: uses a dedicated audition path that never raises gameplay events or alters game state.
- Use the **Audition Simulator Parameters** foldout to test landing impact velocities, breakable branches, specific enemy stomp types, freeze radius, death causes, or pattern archetypes.
- **Play Mode vs. Edit Mode**:
  - **Play Mode auditioning** routes directly through `ClimbAudioController` and `TreeClimbAudioMixer` with full live category mix and `+12 dB` headroom.
  - **Edit Mode preview** uses an isolated `HideFlags.HideAndDontSave` preview host for direct unmixed clip/layer playback (clamped at `0 dB` since Unity's AudioMixer does not run in Edit Mode). Preview hosts are automatically cleaned up on window close, Stop, scene switch, Play Mode transition, and script reload.

---

## 11. Live Audio Event Monitor

Open **Artist Tools > Audio > Live Monitor** during Play Mode:
- Check **`Enable Monitoring`** (disabled by default so release/unmonitored runs pay zero formatting or logging cost).
- Every incoming `ClimbAudioEvents` callback appears in the bounded 128-entry ring buffer — **even when no `AudioClip` is assigned** (`Skipped: No clip`).
- Inspect timestamp, event name, payload summary, resolved clip/layers, applied gain/pitch, playback result, and per-event session trigger counts (**`Counts`**).
- Use **`Pause`**, **`Auto-Scroll`**, **`Clear`**, and the Event / Outcome filters to verify gameplay event wiring rapidly.

---

## 12. Complete Audio Event Wiring Reference

| Event | Authoritative Source | Exact Trigger Condition | Payload | Notes / Edge Cases |
|---|---|---|---|---|
| `OnLand` | `PlayerController.TryBounce` | Valid descending top-contact bounce on normal, moving, or breakable branch | `contact.point`, `impactVelocity` (`>= 0 u/s`), `isBreakable` | Guarded per `fixedTime` & contact collider. Intentionally co-fires with `OnSpring` on base spring landing (`TryLandOnBase`) and with `OnBranchBreak` on breakable landing. Suppressed on enemy stomp. |
| `OnSpring` | `PlayerController.BounceFromSpring` | Spring powerup triggers launch (air trigger or base landing) | `feetPoint` | `LeafPowerup.Consume()` prevents duplicate triggers. Air trigger fires only `OnSpring`; base landing fires `OnSpring` then `OnLand`. |
| `OnRocketStart` | `PlayerController.StartRocket`, `StartDebugSkip` | Rocket pickup collected or Debug Rocket Skip activated | `Body.position` | Starts/continues persistent `RocketLoop` without creating duplicate overlapping loops on extension. |
| `OnRocketEnd` | `PlayerController.FixedUpdate` | Rocket flight timer naturally reaches `0` during active play | `Body.position` | Stops `RocketLoop`. Does **not** fire on reset/quit/death (those stop `RocketLoop` via lifecycle reset / death handler). |
| `OnFreezeStart` | `PlatformGenerator.ActivateFreeze` | Freeze pickup collected | `playerPosition`, `freezeRadius` | Starts/continues persistent `FreezeLoop` without stacking loops on extension. |
| `OnFreezeEnd` | `PlatformGenerator.TickFreeze` -> `EndFreeze(true)` | Freeze timer naturally expires to `0` during active play | *(none)* | Stops `FreezeLoop`. Does **not** fire during death, restart, or quit (`EndFreeze(false)` clears silently while lifecycle hooks stop `FreezeLoop`). |
| `OnBranchBreak` | `PlatformerBreakablePlatform.OnPlayerBounce` | Breakable branch snaps right after valid top bounce | `branch.position` | Guarded by `IsBreaking`. Fires once immediately after `OnLand(..., isBreakable: true)`. |
| `OnEnemyStomp` | `PlatformEnemy.HandleContact` | Player descending feet cross enemy top bounds | `enemy.position`, `PlatformEnemyType`, `deltaBonus` | `alive = false` & collider disabled before raise; fires once per stomp. |
| `OnEnemyAnticipation` | `PlatformEnemyShooter.FixedUpdate` | Sky-biome Wasp enters shot telegraph window (`remaining <= anticipation`) | `shooterOrigin` | Guarded per shot cycle (`anticipationRaised`) so temporary range/screen boundary dips never spam duplicate cues for the same shot. |
| `OnProjectileFired` | `PlatformEnemyShooter.FixedUpdate` | Wasp spawns pooled `EnemyProjectile` | `muzzlePosition` | Fires once per actual pooled projectile spawn. |
| `OnPlayerKnockback` | `PlayerController.TryApplyEnemyKnockback` | Non-lethal static enemy applies knockback impulse | `Body.position` | Guarded by `enemyKnockbackCooldownUntil` and `touchingPlayers`. Subsequent fall death captures `ClimbDeathReason.KnockbackFall`. |
| `OnPlayerDeath` | `GameManager.GameOver` | Guarded `Playing -> GameOver` transition | `Score`, `MaximumHeight` | `ClimbAudioController` also inspects `GameManager.LastDeathContext` for cause-specific overrides. Stops persistent loops. |
| `OnDeathImpact` | `GameManager.GameOver` | Death cinematic begins (`IsDeathCinematicActive`) | `ClimbDeathContext` | Duplicate clip guard prevents accidental double playback if wired to the same clip as `OnPlayerDeath`. |
| `OnDeathCauseRevealed` | `EnemyDeathCinematic.Advance` | Camera zoom reaches focus point (`FocusReached`) | `ClimbDeathContext` | Guarded by `CauseRevealed`; skipped cleanly if player skips cinematic early. |
| `OnDeathResultsPresented` | `GameManager.LateUpdate` / `GameOver` | Results screen becomes visible (after cinematic or immediately on fall/reduced motion) | `ClimbDeathContext` | Guarded by `resultsPresentedRaised`. Restarting mid-cinematic never falsely fires it. |
| `OnPatternEntered` | `PlatformGenerator.UpdatePlayerPatternProgress` | Player `HighestY` enters spawned pattern's vertical span | `patternId`, `PatternArchetype`, `intensity` | Never fires during `ResetRun()` lookahead generation or Debug Rocket Skip. |
| `OnPatternCompleted` | `PlatformGenerator.UpdatePlayerPatternProgress` | Player `HighestY` clears spawned pattern's final slot | `patternId` | Fires once per entered pattern when cleared. Suppressed during Debug Rocket Skip. |
| `OnPauseStateChanged` | `GameManager.PauseRun` / `ResumeRun` | Gameplay paused or resumed | `isPaused` | Lifecycle hook controlling loop pause behavior and gameplay one-shot pause/resume. |
| `OnRunLifecycleReset` | `GameManager.BeginRun` / `QuitRun` | Run restarted or returned to start screen | *(none)* | Lifecycle hook cleanly halting persistent loops and lingering gameplay one-shots. |

---

## 13. Recommended Unity Audio Import Settings & Android Performance

Do **not** destructively normalize or modify source `.wav` masters on disk; configure per-clip import settings in Unity's AudioClip Inspector instead.

| Sound Category | Force To Mono | Load Type | Compression Format | Quality | Preload Audio Data |
|---|---|---|---|---|---|
| **Short SFX** (< 1 s: landings, clicks, branch crack, stomp, shot) | On (unless stereo design needed) | `Decompress On Load` | `ADPCM` (or `PCM` for ultra-short transients) | N/A | On |
| **Medium SFX / Loops** (1–5 s: rocket loop, freeze loop, death stingers) | Off / As authored | `Compressed In Memory` | `Vorbis` | `70%` | On |
| **Ambience / Music** (long streaming beds) | Off (Stereo) | `Streaming` | `Vorbis` | `60–70%` | Off |

### Android Performance Guidelines
- Keep **One-Shot Voice Pool Size** between `12` and `16` (default `16`) in `ClimbAudioProfile` to stay comfortably within Android's real voice budget (`ProjectSettings/AudioManager.asset`: 32 real voices).
- Use `Min Retrigger Interval` (`0.04–0.08 s`) and `Max Simultaneous Voices` (`2–4`) on frequent events (`Land`, `ProjectileFired`, `EnemyAnticipation`) to prevent voice starvation and phase muddiness.
- Assign lower numeric **Voice Priority** (`0–32`) to critical moments (`PlayerDeath`, `DeathImpact`) so high-frequency sounds (`Land` = `160`) never steal them.
- Keep **Live Monitor** disabled during performance benchmarks (`MonitoringEnabled = false` guarantees zero string allocations per event).

---

## 14. Troubleshooting Missing Audio

1. **Check Artist Tools > Audio > Overview**: confirm a `ClimbAudioProfile` is assigned, `Audio Controller` is present in `TreeClimb.unity`, and `TreeClimbAudioMixer` is assigned.
2. **Check `Main Camera`**: verify exactly one active `AudioListener` exists in `TreeClimb.unity` and Unity's Game view **Mute Audio** toggle is off.
3. **Use the Live Monitor**: enable **Live Monitor** in Play Mode and trigger the gameplay action. If the event appears as `Skipped: No clip`, `Skipped: Disabled`, `Skipped: Muted`, `Skipped: Cooldown`, or `Skipped: Voice limit`, the reason is shown directly.
4. **Check Mixer Mute/Solo**: open the **Mixer** sub-tab and ensure neither the target category nor `SFX`/`Master` is muted, and no unrelated bus is left **Soloed (`S`)**.

---

## 15. Future FMOD Integration Notes

The gameplay layer (`ClimbAudioEvents`) is completely decoupled from `UnityEngine.AudioSource`, `AudioClip`, and `AudioMixer`. When migrating to FMOD Studio in the future:
1. Keep every gameplay script and `ClimbAudioEvents` call site unchanged.
2. Replace or disable `ClimbAudioController` with an `FmodClimbAudioController` subscribing to the exact same `ClimbAudioEvents` hooks (including `OnPauseStateChanged` and `OnRunLifecycleReset`).
3. Map `ClimbAudioEventId` entries to FMOD `EventReference`s, feed `impactVelocity`, `freezeRadius`, and `patternIntensity` into FMOD continuous parameters, and route `PlatformEnemyType`, `ClimbDeathReason`, and `PatternArchetype` into FMOD labeled parameters.
