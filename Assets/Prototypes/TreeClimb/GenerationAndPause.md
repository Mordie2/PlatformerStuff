# Generation, platform unlocks and pause/debug controls

The existing TreeClimb scene, prefab and runtime systems are retained. No player movement speed, bounce strength or gravity values were changed to reduce platform density.

## Spacing and density

Select **Platforms** in the scene:

| Inspector setting | Default | Effect |
| --- | ---: | --- |
| Minimum Vertical Spacing | 1.8 | Requested minimum world-space gap |
| Maximum Vertical Spacing | 2.15 | Requested maximum world-space gap |
| Minimum Jump Height Fraction | 0.72 | Preferred minimum gap relative to the normal jump |
| Jump Height Safety | 0.88 | Maximum normal-jump fraction used by generation |
| Minimum Horizontal Offset | 1.45 | Preferred minimum center displacement; relaxed only when no safe interval fits |
| Maximum Horizontal Offset | 2.2 | Existing maximumHorizontalStep field, still limited by actual airtime |
| Horizontal Direction Persistence | 0.75 | Favors a sweep across the tree rather than repeatedly returning to the same column |
| Horizontal Reach Safety | 0.85 | Safety margin after reserving reversal time |
| Horizontal Spawn Range | 3.65 | Initial center range, constrained by full branch width; travel is fitted separately |
| Platforms Ahead | 4 | Existing forward-generation setting |
| Generation Distance Ahead | 6 | Additional world-distance setting; generation always covers the camera top |
| Platform Cleanup Distance | 13 | Preserved distance below the highest player Y |

Normal jump height is bounceSpeed² / (2 × gravity). With the unchanged scene settings (bounce 12, gravity scale 3), this is approximately **2.45 world units**. The portrait camera shows approximately **19.56 world units** vertically. Four to six visible branches would require gaps larger than a normal jump, so reachability takes priority. The measured normal-bounce climb showed **11 visible branches**; the denser progression stress fixture showed **14**. These counts prioritize a reachable route over the 4-6 target.

All types now use the same initial position sequence. Each position is calculated from the shared spacing and normal-jump reachability settings before selecting one eligible type. Breakables no longer halve the gap or force a recovery successor. Movers fit their complete travel envelopes between those initial positions rather than shrinking row spacing. Impossible spacing requests are clamped for normal jumps without changing player physics. See [the special-generation fix](SpecialGeneration.md).

Horizontal placement chooses from reachable intervals on both sides instead of uniformly allowing nearly identical X positions. It uses speed, gravity, normal airtime, reversal acceleration and wind. When the preferred lateral step needs more airtime, the gap is reduced to support it instead of demanding a precise edge landing. When wrapping is enabled, neighboring copies of the wrap domain are checked with the actual player wrap width; the generator only uses a seam jump if it is reachable. Full platform widths and moving ranges stay within the play area. If the requested minimum offset cannot fit, it favors an available landing instead of an impossible jump.

The upward route follows consecutive generated slots, including breakables. A consumed breakable is not guaranteed to be bypassable from the branch below; the player must continue to the next slot after bouncing. Adjacent movement envelopes are checked for clearance and normal-jump reachability, allowing a full-width supported landing with an edge inset. Moving platforms retain their one-way collider and normal bounce behavior. Cleanup is still based on the run's highest Y, including a mover's highest possible top. Already-removed platforms are not regenerated below the cursor.

## Score-based platform eligibility

| Platform | Minimum score | Default relative weight |
| --- | ---: | ---: |
| Static | 0 | 55 |
| Breakable | 500 | 25 |
| Moving | 2000 | 20 |

Edit the **Platform Progression** and **Platform Weights** sections on Platforms. Values such as 100 for breakables and 300 for movers can be entered directly in the Inspector.

PlatformGenerator reads the existing local GameManager.Score before selecting each new branch. Score is already the monotonic maximum score for this attempt, so falling never relocks a type. Locked weights are excluded from the total; sampling the remaining total normalizes selection automatically. An all-zero or all-locked selection produces a static branch, never an empty spawn. The existing static fallback for an all-zero/all-locked configuration is retained.

Weights describe normalized probabilities among eligible types, not an exact finite-run percentage. No forced static successors or extra special rows change this distribution. Already-generated branches retain their types. Ahead generation means a newly unlocked type may not appear immediately. Restart clears old objects and starts score eligibility from zero. No enemy/powerup progression, new multiplier, reward system, levels or saved progression was added.

The score source reference is assigned in the scene and refreshed by the existing minigame manager during initialization. It does not reference the main Tree-ma gotchi project.

## Pause and Debug Controls

The gameplay HUD now contains score, **Pause**, and touch arrows only when Touch is selected. Control selection is hidden on the start and game-over screens too; it lives solely in the pause overlay.

Pause opens **Resume**, **Quit Minigame**, and a collapsed **Debug Controls** section. Expand it to choose Keyboard, Tilt or Touch and see the active mode. Tilt mode also exposes neutral calibration. The existing control-selection methods are reused. Resume preserves the selected mode and the same attempt. Escape can also toggle pause in the Editor.

Pause is local to this minigame. It does not change Time.timeScale or stop unrelated host gameplay. Player simulation, velocity-dependent movement, spawning, movers, enemies, camera follow and pending break timers stop. Player velocity, boost and knockback/cooldown timing are preserved for resuming. Menu input continues normally. Restart and Quit clear the local pause flag instead of leaving the game frozen.

On **Game Manager**, **Show Debug Controls** can hide the section entirely. **Hide Debug Controls In Release Builds** hides it when running outside the Editor in a non-development build. Both options leave Resume and Quit available. The latter defaults off so standalone testing can still switch modes; enable it when preparing a release if desired.

All menu buttons are actual Unity Buttons with saved Inspector OnClick bindings. Quit Minigame invokes the existing QuitRun/ExitRequested behavior; it does not load a scene or award an unfinished attempt. The former always-visible Control Mode objects were reparented into the overlay, preserving their original button methods and label references.

## Integration, references and verification

Existing StartRun, RestartRun, QuitRun, Configure, RunFinished and ExitRequested APIs remain. New public methods are PauseRun(), ResumeRun() and ToggleDebugControls(). State remains Playing during a pause; inspect IsPaused when the host needs that distinction.

No manual references are required in the supplied scene. The existing editor upgrade command applies the pause overlay once and serializes the new default spacing/progression values. Later runs of that command preserve Inspector tuning. No prefab was replaced or moved.

**Tree Climb > Verify Progression and Pause** runs focused boundary/UI checks. **Verify in Play Mode** runs the existing controls, physics, score/XP, replay and platform checks followed by the new checks. The latest combined run passed **199 checks** with Android selected and no Play Mode console errors. The report is `Logs/TreeClimbVerification.txt`. Tests include exact 499/500 and 1999/2000 boundaries, custom 100/300 thresholds, excluded locked weights, no retroactive replacement, falling/restart behavior, actual keyboard climbs, envelope reachability over seeded layouts, pause freeze/resume, all debug buttons, hidden debug settings and paused Quit without rewards.

Physical Android testing and a new APK build were not performed in this iteration. Test comfort, touch/tilt, safe areas and performance on a phone. The 4-6 count remains constrained by normal jump height versus viewport height. Extreme wind, very low bounce/acceleration, or custom rotated/scaled gameplay hierarchies can require balancing.

## Scripts changed in this iteration

Modified runtime: PlatformGenerator.cs, GameManager.cs, PlayerController.cs, CameraController.cs.
Modified editor helpers: PlatformerMobileSetup.cs, PrototypeVerification.cs, PlatformerPlatformVerification.cs.
Created editor helper: PlatformerProgressionVerification.cs.
Scene: TreeClimb.unity now contains the wired pause overlay and serialized spacing/unlock defaults. No new runtime framework or asset dependency was added.

**Show Generation Debug**, under Advanced Generation / Reachability, logs each procedural index, selected type, initial position and gap. It defaults off. Position randomness is separate from type/extras randomness, so matching nonzero seeds and spacing settings produce matching positions and counts across platform distributions. A one-position lookahead reserves movement room without spawning another object.
