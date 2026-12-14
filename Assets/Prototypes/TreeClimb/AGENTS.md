# TreeClimb Agent Guide

Primary working root for the endless vertical climbing prototype (`Unity 6000.3.25f1`, URP 2D/3D mixed pipeline targeting portrait Android + Windows desktop): `Assets/Prototypes/TreeClimb/`.

## Essential Rules & Invariants

1. **Preserve serialized assembly & type identities**: All scripts compile into `Assembly-CSharp` and `Assembly-CSharp-Editor` (`C# 9.0` max). **Do not add `.asmdef` files** unless you intentionally migrate every serialized reference in `Scenes/TreeClimb.unity`, `Prefabs/`, and `Configuration/` ScriptableObjects (see `Documentation/ARCHITECTURE.md`).
2. **Never rename serialized fields or break defaults**: Existing `GameplayProfile` (`Configuration/Gameplay/`), `SceneryProfile` (`Configuration/Environment/`), `Scenes/TreeClimb.unity`, and prefabs (`Prefabs/Platforms/Branch.prefab`, `Prefabs/Enemies/`, `Prefabs/UI/`, `Prefabs/VFX/`) deserialize legacy fields directly.
3. **Preserve reorganized artist-facing layout**: Keep production artwork in `Art/`, prefabs in `Prefabs/`, profiles/presets in `Configuration/`, the scene in `Scenes/`, and shaders in `Shaders/`. Do **not** recreate legacy folders (`Assets/`, `Environment/`, `Feedback/`, `Gameplay/`, `UI/`) or move assets back to the TreeClimb root.
4. **Keep pattern generation deterministic & isolated**:
   - Pattern selection (`EncounterDirector`) and slot synthesis (`PatternPlanner`) use deterministic pattern PRNG streams seeded independently of debug preview UI.
   - `PatternPreviewRenderer` must never mutate live runtime state or advance live `PlatformGenerator` PRNGs.
5. **Preserve player feel, reachability, and practice integrity**:
   - Do not alter jump/spring/rocket physics, collider envelopes, sprite pivots, or `PatternReachability` constraints without explicit design approval.
   - Any debug force/skip/preset/visual-override mode (e.g., `+10k` rocket skip, `PatternDebugOverlay` overrides) must mark the run as Practice (`0 XP`, no persistent collectibles/highscores).
6. **Zero-alloc hot paths**: Avoid per-frame LINQ, temporary `List<>`/`Queue<>` allocations, `GetComponent` inside `Update`/`FixedUpdate`, or `string.Format` in hot UI/feedback loops.
7. **Visual readability over compactness** (see `.editorconfig` and `Documentation/DEVELOPER_GUIDE.md`):
   - Prefer spacious vertical formatting; never compress code to reduce line count.
   - Separate distinct logical operations with one blank line and major sections inside substantial methods with two blank lines and concise section comments.
   - Always use explicit `{ }` braces for `if`/`else`/`for`/`foreach`/`while`, including single-statement early returns.
   - Avoid nested ternary expressions; use explicit `if`/`else if`/`else`.
   - Extract descriptive intermediate booleans and variables for long conditions or multi-step expressions (preserving short-circuit and float evaluation order), and wrap long calls cleanly (~100–120 char guideline).

## Quick Verification Commands

- **Fast C# 9.0 compile check** (when Unity Editor holds `Temp/UnityLockfile`):
  Run `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:minimal` (or `csc.dll` enumerating all `.cs` files under `Scripts/` and `Editor/` — currently `69` runtime and `45` editor scripts). Coding style is enforced by the root `.editorconfig`.
- **Unity batchmode verification** (run against a temporary clone if Unity Editor is open on the main repo; Play Mode invocations must omit `-quit` and rely on `EditorApplication.Exit`):
  1. Pattern unit & 7,680-slot determinism suite: `TreeClimb.Editor.PlatformerPatternVerification.RunBatchVerification`
  2. Play Mode generation, skip, & practice suite: `TreeClimb.Editor.PlatformerPatternVerification.RunBatchPlayModeVerification`
  3. Optimization, pooling, quality, asset integrity & memory suite: `TreeClimb.Editor.TreeClimbOptimizationVerification.RunAfterVerification`
  4. Automated playtesting, physics calibration & replay suite: `TreeClimb.Editor.ClimbPlaytestVerification.RunPlaytestVerification`
  5. Ghost, extended scenarios (Seed 1003), speed parity (`1x..8x`) & endurance memory suite: `TreeClimb.Editor.ClimbAdvancedVerification.RunComprehensiveVerification`
  6. Multi-seed calibration, 20-seed Before/After benchmark & skill ladder: `TreeClimb.Editor.ClimbAdvancedVerification.RunCalibrationAndBeforeAfter`
  7. Organic high-score endurance challenge: `TreeClimb.Editor.ClimbAdvancedVerification.RunHighScoreChallenge`
  8. Audio assets, playback, event wiring & editor verification: `TreeClimb.Editor.ClimbAudioVerification.RunEditModeVerification` and `TreeClimb.Editor.ClimbAudioVerification.RunBatchPlayModeVerification`

## Bark variation

Keep bark selection and placement independent of gameplay RNG. Use logical rows from `TrunkProfile` for both preview and runtime. Keep `Test.asset` assigned unless an artist opts into a demo. Check the original path and all demos with **Tree Climb → Verification → Environment → Verify Bark and Capture** in Edit Mode.

## Deep-Dive References

- Developer onboarding, systems overview & conventions: [DEVELOPER_GUIDE.md](Documentation/DEVELOPER_GUIDE.md)
- Audio implementation, mixing, auditioning & event wiring: [AUDIO_GUIDE.md](Documentation/AUDIO_GUIDE.md)
- Bark textures, overlays and regions: [BARK_ARTWORK_GUIDE.md](Documentation/BARK_ARTWORK_GUIDE.md)

- Artist onboarding & safe artwork replacement guide: [ARTIST_QUICK_START.md](Documentation/ARTIST_QUICK_START.md)
- Architecture, call flow, pooling & quality boundaries: [ARCHITECTURE.md](Documentation/ARCHITECTURE.md)
- Non-negotiable gameplay & code invariants: [DESIGN_RULES.md](Documentation/DESIGN_RULES.md)
- Automated playtesting, agents & Balance Lab: [PLAYTESTING.md](Documentation/PLAYTESTING.md)
- Directory & asset ownership map: [PROJECT_MAP.md](Documentation/PROJECT_MAP.md)
- Current state & unused asset candidates: [CURRENT_STATE.md](Documentation/CURRENT_STATE.md)
- Benchmarks, Android ASTC texture setup & profiling guide: [PERFORMANCE.md](Documentation/PERFORMANCE.md)
