# Enemy difficulty stages and spawn fairness (part 4)

## Primary configuration and migration

Select **Platforms > Enemy Generation > Difficulty Stages**. The serializable `EnemyDifficultyStage` list is now the only runtime source of enemy spawn probability and availability. Each row contains Min Score, Enemy Chance, and relative Static/Moving/Shooting weights. A positive weight makes that type eligible in that stage; zero excludes it. Missing required prefabs are excluded too. All-zero weights produce no enemy.

| Minimum score | Enemy chance | Static | Moving | Shooting |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 0% | 0 | 0 | 0 |
| 500 | 0% | 0 | 0 | 0 |
| 1000 | 8% | 100 | 0 | 0 |
| 2000 | 12% | 70 | 30 | 0 |
| 3000 | 16% | 50 | 35 | 15 |

The supplied scene's old 12% global chance, 60/40/20 global weights and separate 1000/2000/3000 unlock fields are removed and replaced with this requested table. There are no hidden runtime legacy overrides. An Editor-only migration command preserves custom legacy tuning as equivalent milestones if it encounters a scene whose previous settings differ from the known defaults. The pre-change scene/configuration is saved under `Logs/EnemyDifficultyReview`.

The existing `GameManager.Configure(PlatformerGameplaySettings)` interface is preserved. Its optional EnemySpawnChance value now edits the chance on stage rows with positive enemy weights, leaving zero-weight stages unavailable. It writes the primary stage data rather than installing another global override. No score, height, XP, reward or integration-event behavior changes.

## Progression

Each newly generated platform evaluates the highest eligible minimum score, using the run's monotonic actual score (including existing enemy bonuses). Falling cannot lower the stage. Existing actors are never reconfigured at a stage transition. Restart clears enemy progression, counters and lethal-spacing history. Quit clears them too.

List order does not need to be sorted. The highest minimum not exceeding the progression score wins; the last row wins a tied minimum. An empty list or no eligible row means no enemies. The default final 3000 stage remains unchanged at every higher score. Add a 5000 row through the Inspector whenever desired; no code change is required. The initial 0-score row is recommended.

## Spawn sequence and restrictions

On each new eligible platform, the generator samples the active stage's chance, checks the common supporting space, selects an available type with normalized positive stage weights, then validates the selected prefab's specific fit and safety constraints. Invalid selections are skipped without substitution or extra rows. One chance sample is still consumed in zero-chance stages so the existing platform/type random sequence is preserved.

**Spawn Safety > Min Safe Between Lethals** defaults to **1**. It counts generated platform indices, requiring at least one intervening platform without a moving or shooting enemy. A static enemy counts as non-lethal and may occupy that intervening row. Zero allows consecutive lethal enemies; two requires two intervening rows. This rule skips selected lethal encounters and never creates recovery platforms.

Existing full-sweep movement bounds, platform/play-area fit, safe landing strip, normal-jump reachability, powerup separation and one-enemy-per-platform checks remain. Static enemies may share a platform with a vertically separated powerup; lethal placements with powerups are skipped. The original first-few-jumps safety height is retained.

Only successful lethal spawns advance the lethal cursor. Rejected placements still occupy their normal sequence row and can provide a safe gap. Stage chance/weights describe attempts; physical-fit and safety rejections reduce actual frequency and can shift the final type proportions. Read the Inspector counters for generated S/M/Sh, fit skips and safety skips. Optional per-attempt logs are disabled by default.

## Editor-only testing

Under Enemy Generation, enable **Override Difficulty Score** and enter **Test Difficulty Score** (for example 3000), then Replay for a fresh layout. This value affects enemy stage selection only: actual score, HeightScore, EnemyBonusScore, MaximumHeight, XP, platform-type unlocks and integration events are untouched. Changing it during a run affects future rows, not existing enemies. Disabling it restores actual progression; a high debug score is not retained as real progress.

The override toggle, test value, log toggle and their selection code are wrapped in `UNITY_EDITOR`. They are absent from compiled player scripts, not merely disabled by a runtime Boolean. Both toggles default off in the saved scene. Replay normally returns to stage 0; when the override is deliberately enabled, Replay uses the selected test stage.

**Tree Climb > Verify Difficulty Release Isolation** compiles non-development player scripts and checks their metadata. The Android script compilation passed: EnemyDifficultyStage exists, while the override/test-score/log field names are absent from `Assembly-CSharp.dll`. This is a managed script check, not an APK/device gameplay test.

## Observed distribution

The seeded sample uses mixed static/moving/breakable platforms, the normal 18% powerup setting, existing travel limits and one safe row between lethal enemies. The first few guaranteed-safe rows are excluded from the eligible denominator; the CSV also records all procedural rows for comparison.

| Stage | Configured chance | Eligible rows | Candidate rate | Observed enemy rate | Final Static / Moving / Shooting | Fit / safety skips |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 0% | 504 | 0% | 0% | 0 / 0 / 0 | 0 / 0 |
| 500 | 0% | 504 | 0% | 0% | 0 / 0 / 0 | 0 / 0 |
| 1000 | 8% | 3014 | 8.20% | 8.20% | 247 / 0 / 0 | 0 / 0 |
| 2000 | 12% | 3014 | 11.98% | 10.42% | 251 / 63 / 0 | 46 / 1 |
| 3000 | 16% | 3014 | 15.93% | 12.91% | 230 / 97 / 62 | 82 / 9 |

Across **10,050 eligible rows** (**10,210 procedural rows** total), the candidate rates match the configured probabilities within normal seeded-sample variation. Observed all-row frequencies for stages 1000/2000/3000 are approximately **8.07% / 10.25% / 12.70%**. These are measurements of spawning, not evidence that touch/tilt gameplay feels balanced.

## Scripts and serialized data

Modified runtime: `PlatformGenerator.cs` (stage selection, safety gap, counters and Editor-only override) and the one Configure assignment in `GameManager.cs`.

New runtime: `EnemyDifficultyStage.cs`.

Modified Editor: `PlatformGeneratorEditor.cs`, `PrototypeVerification.cs` and the earlier physical verification fixtures. New Editor scripts: `EnemyDifficultyStageDrawer.cs`, `EnemyDifficultySetup.cs`, `EnemyDifficultyBuildVerification.cs`, `PlatformerEnemyDifficultyVerification.cs`, and `EnemyVerificationSettings.cs`. The last file is an Editor-only fixture adapter: old physical tests now build stage lists to isolate their subjects; it is not another game configuration source.

The enemy collision, movement, shooting, projectile and player scripts are unchanged byte-for-byte. Platform placement/reachability code is unchanged. Existing scene values and prefab/player/UI references are unchanged after accounting for removal of the seven obsolete enemy generation fields and addition of stages, safety and disabled Editor-debug fields. No prefab or manual assignment changes are required.

## Verification and balancing limits

- **Verification and balancing limits**:
- Latest Biome-Aware Progression (`ClimbBiomeProgression` + `DefaultGameplay.asset`): Shooting enemies (`PlatformEnemyType.Shooting`), `ShootingCorridor` patterns, and custom steps requesting shooters are gated naturally to the **Sky** biome (`worldY >= ShooterUnlockY`, where `Test.asset` `CanopyHeights = 500..600m`, `SkyEntryY = 600m`, `ShooterUnlockY = 625m` with smooth ramp). Lookahead shooters stay silent while the player's body Y is below `SkyEntryY`, bonus score from stomps in the forest never unlocks shooters prematurely, and lower-biome Bee encounter rate (`16.10%`) is preserved verbatim. Verified across `12` controlled biome scenarios (`ShooterBiomeVerification.txt`), `26,057` stress slots (`0` early shooter violations), and `170` unseen-seed validation runs (`0` early shooter violations).
- Original focused stage suite history: passed **39 Play Mode checks** (under `Logs/EnemyDifficultyReview`). Automated checks cannot replace physical Android gameplay testing with touch and tilt on target phones.

The gap means no lethal enemy is stationed on the intervening row; it does not prevent an existing projectile from crossing it, and a static obstacle can still disrupt movement. The existing five-eligible-second firing interval, visibility/range rules and moderate projectile speeds remain unchanged. Some requested enemy placements are intentionally rejected. Custom high travel, narrow platforms, denser stages or different powerup chances can change actual frequencies substantially.

Automated checks cannot establish reaction comfort, aiming fairness or difficulty feel. Physical Android gameplay testing with touch and tilt remains necessary before claiming balance. No new enemy mechanics, configuration assets, menus, powerups, animations or audio were added.

## Completed full-suite result

The full run passed **359 Play Mode checks** with no console errors, including all earlier static/moving/shooting enemy, projectile, scoring/XP, input, wrap, pause, replay/quit, 65-metre climb and vertical-platform bounce regressions. The 39-check stage suite sampled 10,050 eligible rows and verified boundaries, safe-gap values, debug isolation and serialized editing. Non-development Android scripts also compiled, with Editor-only debug fields and the obsolete global generation fields absent from player metadata. Saved defaults, disabled debug settings and preserved references were audited. Reports: `FullVerification.txt`, `FocusedVerification.txt`, `Distribution.csv`, `ReleaseIsolation.txt`, `SettingsAudit.txt`, `SceneChanges.diff` and `Result.txt` under `Logs/EnemyDifficultyReview`. No physical Android gameplay test or APK build was performed.
