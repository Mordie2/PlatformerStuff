# TreeClimb Agent Guide

Primary working root for the endless vertical climbing prototype (`Unity 6000.3.25f1`, URP 2D/3D mixed pipeline targeting portrait Android + Windows desktop): `Assets/Prototypes/TreeClimb/`.

## Essential Rules & Invariants

1. **Preserve serialized assembly & type identities**: All scripts compile into `Assembly-CSharp` and `Assembly-CSharp-Editor` (`C# 9.0` max). **Do not add `.asmdef` files** unless you intentionally migrate every serialized reference in `TreeClimb.unity`, `Prefabs`, and `.asset` ScriptableObjects (see `Documentation/ARCHITECTURE.md`).
2. **Never rename serialized fields or break defaults**: Existing `GameplayProfile`, `SceneryProfile`, `TreeClimb.unity`, and prefabs (`Branch.prefab`, `EnemyProjectile.prefab`, enemies) deserialize legacy fields directly.
3. **Keep pattern generation deterministic & isolated**:
   - Pattern selection (`EncounterDirector`) and slot synthesis (`PatternPlanner`) use deterministic pattern PRNG streams seeded independently of debug preview UI.
   - `PatternPreviewRenderer` must never mutate live runtime state or advance live `PlatformGenerator` PRNGs.
4. **Preserve player feel, reachability, and practice integrity**:
   - Do not alter jump/spring/rocket physics, collider envelopes, sprite pivots, or `PatternReachability` constraints without explicit design approval.
   - Any debug force/skip/preset/visual-override mode (e.g., `+10k` rocket skip, `PatternDebugOverlay` overrides) must mark the run as Practice (`0 XP`, no persistent collectibles/highscores).
5. **Zero-alloc hot paths**: Avoid per-frame LINQ, temporary `List<>`/`Queue<>` allocations, `GetComponent` inside `Update`/`FixedUpdate`, or `string.Format` in hot UI/feedback loops.

## Quick Verification Commands

- **Fast C# 9.0 compile check** (when Unity Editor holds `Temp/UnityLockfile`):
  Run `csc.dll` by enumerating all current `.cs` files under `Scripts/` and `Editor/` (`67` runtime and `41` editor scripts at audited revision `22de693`).
- **Unity batchmode verification** (run against a temporary clone if Unity Editor is open on the main repo; Play Mode invocations must omit `-quit` and rely on `EditorApplication.Exit`):
  1. Pattern unit & 7,680-slot determinism suite: `TreeClimb.Editor.PlatformerPatternVerification.RunBatchVerification`
  2. Play Mode generation, skip, & practice suite: `TreeClimb.Editor.PlatformerPatternVerification.RunBatchPlayModeVerification`
  3. Optimization, pooling, quality, asset integrity & memory suite: `TreeClimb.Editor.TreeClimbOptimizationVerification.RunAfterVerification`
  4. Automated playtesting, physics calibration & replay suite: `TreeClimb.Editor.ClimbPlaytestVerification.RunPlaytestVerification`
  5. Ghost, extended scenarios (Seed 1003), speed parity (`1x..8x`) & endurance memory suite: `TreeClimb.Editor.ClimbAdvancedVerification.RunComprehensiveVerification`
  6. Multi-seed calibration, 20-seed Before/After benchmark & skill ladder: `TreeClimb.Editor.ClimbAdvancedVerification.RunCalibrationAndBeforeAfter`
  7. Organic high-score endurance challenge: `TreeClimb.Editor.ClimbAdvancedVerification.RunHighScoreChallenge`

## Deep-Dive References

- Architecture, call flow, pooling & quality boundaries: [ARCHITECTURE.md](Documentation/ARCHITECTURE.md)
- Non-negotiable gameplay & code invariants: [DESIGN_RULES.md](Documentation/DESIGN_RULES.md)
- Automated playtesting, agents & Balance Lab: [PLAYTESTING.md](Documentation/PLAYTESTING.md)
- Directory & asset ownership map: [PROJECT_MAP.md](Documentation/PROJECT_MAP.md)
- Current state & unused asset candidates: [CURRENT_STATE.md](Documentation/CURRENT_STATE.md)
- Benchmarks, Android ASTC texture setup & profiling guide: [PERFORMANCE.md](Documentation/PERFORMANCE.md)
