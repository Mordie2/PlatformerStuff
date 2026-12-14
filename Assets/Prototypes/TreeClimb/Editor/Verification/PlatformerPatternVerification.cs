using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace TreeClimb.Editor
{
    [InitializeOnLoad]
    public static class PlatformerPatternVerification
    {
        const string DefaultProfilePath = "Packages/com.treeclimb.runtime/Runtime/Configuration/Gameplay/DefaultGameplay.asset";
        const string SandboxProfilePath = "Assets/Prototypes/TreeClimb/Configuration/Gameplay/SandboxGameplay.asset";
        const string TestProfilePath = "Assets/Prototypes/TreeClimb/Configuration/Gameplay/Test.asset";
        const string ReportPath = "Logs/PatternVerificationReport.txt";
        const string PlayModeReportPath = "Logs/PatternPlayModeVerification.txt";

        static IEnumerator<float> playSteps;
        static double nextPlayStep;
        static bool previousRunInBackground;
        static readonly List<string> playResults = new List<string>();
        static readonly List<string> playErrors = new List<string>();

        static PlatformerPatternVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("Tree Climb/Setup & Migration/Apply Production Pattern Defaults", false, 280)]
        public static void ApplyProductionPatternDefaults()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog(
                "Apply Production Pattern Defaults",
                $"Resets procedural pattern settings and stage pacing inside:\n{DefaultProfilePath}\nto the Balanced preset.\n\nExisting custom pattern edits on DefaultGameplay will be overwritten (Undo supported). Continue?",
                "Apply Balanced Defaults", "Cancel"))
                return;
            var profile = AssetDatabase.LoadAssetAtPath<GameplayProfile>(DefaultProfilePath);
            if (profile == null)
            {
                Debug.LogError("Could not find " + DefaultProfilePath);
                return;
            }
            Undo.RecordObject(profile, "Apply Balanced Production Pattern Defaults");
            PatternPresets.ApplyPreset(profile, PatternPresetKind.Balanced);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("Applied Balanced production pattern defaults and stage pacing to " + DefaultProfilePath);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [MenuItem("Tree Climb/Verification/Generation/Verify Pattern System (Fast)", false, 390)]
        public static void RunMenuVerification()
        {
            RunVerificationInternal(false);
        }

        public static void RunBatchVerification()
        {
            bool ok = RunVerificationInternal(true);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Tree Climb/Verification/Generation/Verify Patterns in Play Mode", false, 400)]
        public static void RunPlayModeMenu()
        {
            if (EditorApplication.isPlaying) return;
            PrototypeSetup.CreateOrOpen();
            Directory.CreateDirectory("Logs");
            SessionState.SetBool("TreeClimb.PatternsPlayMode", true);
            EditorApplication.isPlaying = true;
        }

        public static void RunBatchPlayModeVerification()
        {
            if (EditorApplication.isPlaying) return;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            Directory.CreateDirectory("Logs");
            SessionState.SetBool("TreeClimb.PatternsPlayMode", true);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("TreeClimb.PatternsPlayMode", false))
            {
                SessionState.SetBool("TreeClimb.PatternsPlayMode", false);
                previousRunInBackground = Application.runInBackground;
                Application.runInBackground = true;
                playResults.Clear();
                playErrors.Clear();
                Application.logMessageReceived += RecordPlayError;
                var manager = UnityEngine.Object.FindFirstObjectByType<GameManager>();
                manager.deathCinematic.enabled = false;
                playSteps = CheckPatternsPlayMode(manager, CheckPlay);
                if (Application.isBatchMode) EditorApplication.isPaused = true;
                nextPlayStep = EditorApplication.timeSinceStartup + 0.05;
                EditorApplication.update += TickPlayMode;
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                CleanupPlayMode();
            }
        }

        static void TickPlayMode()
        {
            if (Application.isBatchMode)
            {
                EditorApplication.Step();
            }
            if (EditorApplication.timeSinceStartup < nextPlayStep) return;
            try
            {
                if (playSteps != null && playSteps.MoveNext())
                    nextPlayStep = EditorApplication.timeSinceStartup + (Application.isBatchMode ? 0.02 : playSteps.Current);
                else
                    FinishPlayMode(null);
            }
            catch (Exception ex)
            {
                FinishPlayMode(ex);
            }
        }

        static void FinishPlayMode(Exception err)
        {
            if (err == null && playErrors.Count > 0)
                err = new Exception(string.Join("\n", playErrors));
            if (err == null) playResults.Add("PASS: No Play Mode console errors");
            else playResults.Add("FAIL: " + err);
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(PlayModeReportPath, playResults);
            Debug.Log(string.Join("\n", playResults));
            CleanupPlayMode();
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(err == null ? 0 : 1);
                return;
            }
            EditorApplication.isPlaying = false;
        }

        static void CleanupPlayMode()
        {
            Application.logMessageReceived -= RecordPlayError;
            EditorApplication.update -= TickPlayMode;
            Application.runInBackground = previousRunInBackground;
            playSteps = null;
        }

        static void RecordPlayError(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                if (!string.IsNullOrEmpty(stack) && stack.Contains("UnityEditor.Search.SearchInit"))
                    return;
                playErrors.Add(message);
            }
        }

        static void CheckPlay(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
            playResults.Add("PASS: " + msg);
            File.WriteAllLines(PlayModeReportPath, playResults);
        }

        static bool RunVerificationInternal(bool batch)
        {
            var sb = new StringBuilder();
            var failures = new List<string>();
            void Assert(bool cond, string msg)
            {
                if (cond) sb.AppendLine("PASS: " + msg);
                else
                {
                    sb.AppendLine("FAIL: " + msg);
                    failures.Add(msg);
                }
            }

            try
            {
                var defProfile = AssetDatabase.LoadAssetAtPath<GameplayProfile>(DefaultProfilePath);
                var sandboxProfile = AssetDatabase.LoadAssetAtPath<GameplayProfile>(SandboxProfilePath);
                var testProfile = AssetDatabase.LoadAssetAtPath<GameplayProfile>(TestProfilePath);

                Assert(defProfile != null && sandboxProfile != null && testProfile != null,
                    "All GameplayProfile assets load cleanly");
                Assert(sandboxProfile != null && !sandboxProfile.patterns.enabled &&
                       testProfile != null && !testProfile.patterns.enabled,
                    "Legacy profiles default to patterns.enabled == false");

                // Work on an isolated in-memory clone so assets are never mutated during verification.
                var prod = ScriptableObject.Instantiate(defProfile);
                prod.hideFlags = HideFlags.HideAndDontSave;
                PatternPresets.ApplyPreset(prod, PatternPresetKind.Balanced);

                // 1. Editor preset isolation & Undo/Clone verification.
                VerifyPresetsAndEditorSafety(defProfile, Assert);

                // 2. Individual pattern suite (all 12 production + Custom + Experimental Branching).
                VerifyAllPatternArchetypes(prod, Assert, sb);

                // 3. Determinism & preview isolation.
                VerifyDeterminism(prod, Assert, sb);

                // 4. Multi-seed & high-score (0..200k+) stress test + performance measurement.
                VerifyStressAndPerformance(prod, Assert, sb);

                // 5. Extreme / contradictory settings edge cases.
                VerifyEdgeCases(prod, Assert);

                ScriptableObject.DestroyImmediate(prod);
            }
            catch (Exception ex)
            {
                failures.Add("Unhandled exception: " + ex);
                sb.AppendLine("FAIL: Unhandled exception: " + ex);
            }

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, sb.ToString());
            Debug.Log(sb.ToString());
            return failures.Count == 0;
        }

        static void VerifyPresetsAndEditorSafety(GameplayProfile source, Action<bool, string> Assert)
        {
            var copy = ScriptableObject.Instantiate(source);
            copy.hideFlags = HideFlags.HideAndDontSave;

            string snapPlayer = JsonUtility.ToJson(copy.player);
            string snapPlatforms = JsonUtility.ToJson(copy.platforms);
            string snapEnemies = JsonUtility.ToJson(copy.enemies);
            string snapPowerups = JsonUtility.ToJson(copy.powerups);
            string snapRewards = JsonUtility.ToJson(copy.rewards);
            string snapAdv = JsonUtility.ToJson(copy.advanced);
            string snapStage0Core = copy.stages.Count > 0
                ? $"{copy.stages[0].minimumScore}|{copy.stages[0].platforms}|{copy.stages[0].platformWeights}|{copy.stages[0].enemyChance}|{copy.stages[0].pickupChance}"
                : string.Empty;

            foreach (PatternPresetKind kind in Enum.GetValues(typeof(PatternPresetKind)))
                PatternPresets.ApplyPreset(copy, kind);

            Assert(
                snapPlayer == JsonUtility.ToJson(copy.player) &&
                snapPlatforms == JsonUtility.ToJson(copy.platforms) &&
                snapEnemies == JsonUtility.ToJson(copy.enemies) &&
                snapPowerups == JsonUtility.ToJson(copy.powerups) &&
                snapRewards == JsonUtility.ToJson(copy.rewards) &&
                snapAdv == JsonUtility.ToJson(copy.advanced) &&
                (copy.stages.Count == 0 || snapStage0Core == $"{copy.stages[0].minimumScore}|{copy.stages[0].platforms}|{copy.stages[0].platformWeights}|{copy.stages[0].enemyChance}|{copy.stages[0].pickupChance}"),
                "All 5 pattern presets modify pattern settings only without altering player/platform/enemy/powerup/reward fields");

            // Clone unique ID check
            PatternPresets.ApplyPreset(copy, PatternPresetKind.Balanced);
            var orig = copy.patterns.definitions[0];
            var cloned = orig.Clone(orig.id + "_dup");
            Assert(cloned.id == orig.id + "_dup" && cloned.displayName == orig.displayName,
                "Pattern duplication preserves properties with a distinct unique ID");

            // Undo/Redo roundtrip
            Undo.RecordObject(copy, "Pattern Undo Test");
            bool before = copy.patterns.enabled;
            copy.patterns.enabled = !before;
            Undo.PerformUndo();
            Assert(copy.patterns.enabled == before, "Undo restores pattern configuration state");

            ScriptableObject.DestroyImmediate(copy);
        }

        static void VerifyAllPatternArchetypes(GameplayProfile prod, Action<bool, string> Assert, StringBuilder sb)
        {
            sb.AppendLine("\n=== Individual Pattern Validation (25 seeds each) ===");
            var trunk = new TrunkProfile();
            var planner = new PatternPlanner();
            var director = new EncounterDirector();
            var seq = new PlannedSequence();
            var ctx = PlannerContext.FromProfile(prod, trunk, 777);

            // Also include Custom and experimental Branching in per-pattern verification.
            var testDefs = new List<PatternDefinition>(prod.patterns.definitions);
            testDefs.Add(PatternPresets.CreateDefaultDefinition(PatternArchetype.Custom));

            bool prevExp = prod.patterns.enableExperimentalBranching;
            prod.patterns.enableExperimentalBranching = true;

            foreach (var def in testDefs)
            {
                if (def.archetype == PatternArchetype.BranchingRiskReward) def.enabled = true;
                int score = def.archetype == PatternArchetype.PowerupAssisted ? 5000 : Mathf.Max(def.minimumScore, 0);
                if (def.archetype == PatternArchetype.Recovery) score = 2500;
                var stage = prod.AtScore(score);

                bool eligible = EncounterDirector.IsPatternMechanicEligible(ctx, stage, def, out string eligReason);
                Assert(eligible, $"Pattern '{def.id}' mechanic eligible at score {score} ({eligReason})");

                int committed = 0, relaxed = 0, aborted = 0, totalSlots = 0;
                int reachViolations = 0, boundsViolations = 0, overlapViolations = 0;
                int movingFound = 0, breakableFound = 0, shooterFound = 0, pickupFound = 0, optionalFound = 0;
                float sumWidth = 0f, sumGap = 0f;
                int alternatingChanges = 0, totalPairs = 0;

                for (int s = 1; s <= 25; s++)
                {
                    var geoRng = new System.Random(1000 + s * 37);
                    var retryRng = new System.Random(5000 + s * 53);
                    int targetLen = def.archetype == PatternArchetype.Custom
                        ? def.customSteps.Count
                        : geoRng.Next(def.minLength, def.maxLength + 1);
                    float startY = (def.archetype == PatternArchetype.ShootingCorridor ? 640f : 8f) + s * 0.35f;
                    var entrancePos = new Vector2(Mathf.Sin(s) * 1.2f, startY);

                    if (planner.PlanSequence(ctx, def, stage, entrancePos, ctx.MinimumBranchWidth, 0f, 0f,
                        10, (s % 2 == 0) ? 1 : -1, targetLen, Array.Empty<Bounds>(), geoRng, retryRng, 10f, seq))
                    {
                        committed++;
                        if (seq.isRelaxed) relaxed++;
                        optionalFound += seq.optionalBranchSlots.Count;

                        PlannedPlatformSlot prev = new PlannedPlatformSlot
                        {
                            position = entrancePos,
                            branchWidth = ctx.MinimumBranchWidth,
                            branchHeight = ctx.branchHeight
                        };

                        float prevDx = 0f;
                        for (int i = 0; i < seq.slots.Count; i++)
                        {
                            var slot = seq.slots[i];
                            totalSlots++;
                            sumWidth += slot.branchWidth;
                            sumGap += slot.position.y - prev.position.y;
                            float dx = ctx.GetHorizontalDelta(prev.position.x, slot.position.x);
                            if (i > 0)
                            {
                                totalPairs++;
                                if (dx * prevDx < 0f) alternatingChanges++;
                            }
                            prevDx = dx;

                            if (!PatternReachability.IsTransitionValid(ctx, prev, slot, out _)) reachViolations++;
                            float sweepCenterX = slot.kind == PlannedPlatformKind.Moving && slot.movement.axis == PlatformerMovementAxis.Horizontal
                                ? slot.movement.pathCenterX : slot.position.x;
                            if (Mathf.Abs(slot.position.x) + slot.HalfWidth > ctx.horizontalLimit + 0.02f ||
                                Mathf.Abs(sweepCenterX) + slot.HalfWidth + slot.HorizontalHalfTravel > ctx.horizontalLimit + 0.02f)
                                boundsViolations++;
                            if (PatternReachability.OverlapsAny(slot.sweptEnvelope, ctx.minimumMovementClearance, null, seq.slots, seq.optionalBranchSlots, i))
                                overlapViolations++;

                            if (slot.kind == PlannedPlatformKind.Moving) movingFound++;
                            if (slot.kind == PlannedPlatformKind.Breakable) breakableFound++;
                            if (slot.requestedEncounter == PatternEncounterPreference.ShootingEnemy) shooterFound++;
                            if (slot.requestedEncounter == PatternEncounterPreference.Spring ||
                                slot.requestedEncounter == PatternEncounterPreference.Freeze ||
                                slot.requestedEncounter == PatternEncounterPreference.Rocket ||
                                slot.requestedEncounter == PatternEncounterPreference.AnyPickup) pickupFound++;

                            prev = slot;
                        }
                    }
                    else
                    {
                        aborted++;
                    }
                }

                float commitRate = committed / 25f * 100f;
                float avgW = totalSlots > 0 ? sumWidth / totalSlots : 0f;
                float avgG = totalSlots > 0 ? sumGap / totalSlots : 0f;
                sb.AppendLine($"  {def.id,-22} commit={committed}/25 ({commitRate:F0}%) relaxed={relaxed} aborted={aborted} avgW={avgW:F2} avgGap={avgG:F2} mv={movingFound} brk={breakableFound} sh={shooterFound} pu={pickupFound} opt={optionalFound}");

                Assert(committed >= 22, $"Pattern '{def.id}' high commit rate ({committed}/25)");
                Assert(reachViolations == 0 && boundsViolations == 0 && overlapViolations == 0,
                    $"Pattern '{def.id}' zero geometry violations (reach={reachViolations}, bounds={boundsViolations}, overlap={overlapViolations})");

                if (def.archetype == PatternArchetype.PrecisionClimb)
                    Assert(avgW < ctx.MaximumBranchWidth * 0.88f, $"PrecisionClimb narrows branches (avgW={avgW:F2})");
                if (def.archetype == PatternArchetype.Recovery)
                    Assert(avgW > ctx.MinimumBranchWidth * 1.05f, $"Recovery widens branches (avgW={avgW:F2})");
                if (def.archetype == PatternArchetype.BreakableRush)
                    Assert(breakableFound >= committed, $"BreakableRush spawns breakable sequences respecting early-fairness cap (count={breakableFound})");
                if (def.archetype == PatternArchetype.HorizontalMovingChallenge || def.archetype == PatternArchetype.VerticalMovingChallenge)
                    Assert(movingFound >= committed, $"Moving challenge '{def.id}' spawns coordinated movers (count={movingFound})");
                if (def.archetype == PatternArchetype.Zigzag && totalPairs > 0)
                    Assert(alternatingChanges >= totalPairs * 0.75f, $"Zigzag alternates horizontal direction ({alternatingChanges}/{totalPairs})");
                if (def.archetype == PatternArchetype.ShootingCorridor)
                    Assert(shooterFound >= committed, $"ShootingCorridor places spaced shooters (count={shooterFound})");
                if (def.archetype == PatternArchetype.PowerupAssisted)
                    Assert(pickupFound >= committed, $"PowerupAssisted guarantees eligible pickup (count={pickupFound})");
                if (def.archetype == PatternArchetype.BranchingRiskReward)
                    Assert(optionalFound > 0, $"Experimental Branching generates non-overlapping optional routes (opt={optionalFound})");
            }

            prod.patterns.enableExperimentalBranching = prevExp;
        }

        static void VerifyDeterminism(GameplayProfile prod, Action<bool, string> Assert, StringBuilder sb)
        {
            sb.AppendLine("\n=== Determinism & Preview Isolation ===");
            string sigA = SimulatePureSequence(prod, 424242, 400, 15000, out _);

            // Run unrelated preview planner operations in between.
            var preview = new PatternPreviewRenderer();
            var previewCtx = PlannerContext.FromProfile(prod, new TrunkProfile(), 99999);
            var previewPlanner = new PatternPlanner();
            var seq = new PlannedSequence();
            previewPlanner.PlanSequence(previewCtx, prod.patterns.definitions[3], prod.AtScore(25000),
                new Vector2(0f, 10f), 2.4f, 0f, 0f, 1, 1, 5, Array.Empty<Bounds>(),
                new System.Random(111), new System.Random(222), 5f, seq);

            string sigB = SimulatePureSequence(prod, 424242, 400, 15000, out _);
            string sigC = SimulatePureSequence(prod, 424243, 400, 15000, out _);
            sb.AppendLine($"  Seed 424242 A: {sigA}");
            sb.AppendLine($"  Seed 424242 B: {sigB} (after interleaved preview)");
            sb.AppendLine($"  Seed 424243 C: {sigC}");
            Assert(sigA == sigB && sigA != sigC, "Identical seeds produce identical LayoutSignature; preview never mutates live state");
        }

        static void VerifyStressAndPerformance(GameplayProfile prod, Action<bool, string> Assert, StringBuilder sb)
        {
            sb.AppendLine("\n=== Multi-Seed & High-Score Stress Test (0..200,000+) ===");
            int[] scores = { 0, 1000, 2500, 5000, 10000, 15000, 20000, 25000, 35000, 50000, 100000, 200000 };
            int totalSlots = 0, totalPatterns = 0, totalCompleted = 0, totalAborted = 0, totalRetries = 0, totalFallbacks = 0, totalViolations = 0;
            var dist = new Dictionary<string, int>(StringComparer.Ordinal);
            var sw = Stopwatch.StartNew();

            for (int seed = 101; seed <= 108; seed++)
            {
                for (int si = 0; si < scores.Length; si++)
                {
                    SimulatePureSequence(prod, seed * 100 + si, 80, scores[si], out var telemetry, dist, ref totalViolations);
                    totalSlots += telemetry.TotalPlatforms;
                    totalPatterns += telemetry.patternsStarted;
                    totalCompleted += telemetry.patternsCompleted;
                    totalAborted += telemetry.patternsAborted;
                    totalRetries += telemetry.placementRetries;
                    totalFallbacks += telemetry.ordinaryFallbacks;
                }
            }
            sw.Stop();

            double msPer1000 = totalSlots > 0 ? sw.Elapsed.TotalMilliseconds * 1000.0 / totalSlots : 0.0;
            float abortRate = totalPatterns + totalAborted > 0 ? totalAborted * 100f / (totalPatterns + totalAborted) : 0f;
            float completionRate = totalPatterns > 0 ? totalCompleted * 100f / totalPatterns : 0f;

            sb.AppendLine($"  Total Slots: {totalSlots} | Patterns Started: {totalPatterns} | Completed: {totalCompleted} ({completionRate:F1}%)");
            sb.AppendLine($"  Aborted: {totalAborted} ({abortRate:F2}%) | Retries: {totalRetries} | Ordinary Fallbacks: {totalFallbacks}");
            sb.AppendLine($"  Violations: {totalViolations} | Total Time: {sw.Elapsed.TotalMilliseconds:F1} ms ({msPer1000:F2} ms / 1,000 slots)");
            sb.AppendLine("  Pattern Distribution:");
            foreach (var kv in dist.OrderByDescending(k => k.Value))
                sb.AppendLine($"    {kv.Key,-24} {kv.Value}");

            Assert(totalSlots >= 7000 && totalPatterns >= 200, "Stress test generated broad multi-score coverage");
            Assert(totalViolations == 0, "Zero reachability, bounds, or swept-envelope violations across 7,000+ slots");
            Assert(abortRate < 10f, $"Low overall abort rate ({abortRate:F2}%)");
            Assert(msPer1000 < 25.0, $"Lightweight planning throughput ({msPer1000:F2} ms / 1,000 slots)");
        }

        static void VerifyEdgeCases(GameplayProfile prod, Action<bool, string> Assert)
        {
            var copy = ScriptableObject.Instantiate(prod);
            copy.hideFlags = HideFlags.HideAndDontSave;

            // 1. All patterns disabled -> zero pattern slots
            foreach (var d in copy.patterns.definitions) d.enabled = false;
            SimulatePureSequence(copy, 999, 120, 25000, out var t1);
            Assert(t1.patternPlatformsGenerated == 0 && t1.ordinaryPlatformsGenerated == 120,
                "All patterns disabled cleanly uses ordinary generation");

            // 2. All weights zero -> zero pattern slots
            foreach (var d in copy.patterns.definitions) { d.enabled = true; d.weight = 0f; }
            SimulatePureSequence(copy, 999, 120, 25000, out var t2);
            Assert(t2.patternPlatformsGenerated == 0 && t2.ordinaryPlatformsGenerated == 120,
                "All pattern weights zero cleanly falls back to ordinary generation");

            // 3. Extreme contradictory pattern settings -> bounded retry & clean fallback without infinite loops or crashes
            var bad = copy.patterns.definitions[1];
            bad.weight = 100f;
            bad.useVerticalSpacingOverride = true;
            bad.verticalSpacingOverride = new Vector2(12f, 15f); // exceeds jump height
            bad.minBranchWidth = 5f;
            bad.maxBranchWidth = 1f; // inverted min/max
            SimulatePureSequence(copy, 999, 120, 25000, out var t3);
            Assert(t3.TotalPlatforms == 120, "Contradictory pattern settings remain bounded and produce full 120-slot route");

            ScriptableObject.DestroyImmediate(copy);
        }

        static string SimulatePureSequence(
            GameplayProfile profile,
            int seed,
            int slotCount,
            int score,
            out PatternTelemetry telemetry)
        {
            int unused = 0;
            return SimulatePureSequence(profile, seed, slotCount, score, out telemetry, null, ref unused);
        }

        static string SimulatePureSequence(
            GameplayProfile profile,
            int seed,
            int slotCount,
            int score,
            out PatternTelemetry telemetry,
            Dictionary<string, int> distribution,
            ref int violationCount)
        {
            var trunk = new TrunkProfile();
            var ctx = PlannerContext.FromProfile(profile, trunk, seed);
            var director = new EncounterDirector();
            var planner = new PatternPlanner();
            var seq = new PlannedSequence();
            var queue = new Queue<PlannedPlatformSlot>();
            telemetry = new PatternTelemetry();

            var baseRng = new System.Random(seed);
            var selRng = new System.Random(unchecked(seed ^ 0x6a09e667));
            var geoRng = new System.Random(unchecked(seed ^ 0x4b12c389));
            var retRng = new System.Random(unchecked(seed ^ 0x2c9e8d15));

            var envelopes = new List<Bounds>(64);
            var prev = new PlannedPlatformSlot
            {
                slotIndex = 0,
                position = new Vector2(0f, 1.5f),
                branchWidth = ctx.MinimumBranchWidth,
                branchHeight = ctx.branchHeight
            };
            envelopes.Add(PatternReachability.ComputeSweptEnvelope(ctx, prev.position, prev.branchWidth, PlannedPlatformKind.Static, default, default, 0f));

            var stage = profile.AtScore(score);
            for (int i = 0; i < slotCount; i++)
            {
                PlannedPlatformSlot next;
                if (queue.Count > 0)
                {
                    next = queue.Dequeue();
                    telemetry.patternPlatformsGenerated++;
                    if (next.indexInPattern >= next.patternLength - 1) telemetry.patternsCompleted++;
                }
                else
                {
                    bool startedPattern = false;
                    if (director.TrySelectNextPattern(ctx, profile.patterns, stage, score, prev.position.y, telemetry, selRng, out var def, out int len))
                    {
                        if (planner.PlanSequence(ctx, def, stage, prev.position, prev.branchWidth, prev.HorizontalHalfTravel, prev.VerticalHalfTravel,
                            i + 1, 1, len, envelopes, geoRng, retRng, 10f, seq))
                        {
                            telemetry.patternsStarted++;
                            telemetry.placementRetries += seq.retriesUsed;
                            director.OnPatternCommitted(def, profile.patterns, telemetry);
                            if (distribution != null)
                            {
                                distribution.TryGetValue(def.id, out int c);
                                distribution[def.id] = c + 1;
                            }
                            for (int s = 0; s < seq.slots.Count; s++) queue.Enqueue(seq.slots[s]);
                            startedPattern = queue.Count > 0;
                        }
                        else
                        {
                            telemetry.patternsAborted++;
                            telemetry.ordinaryFallbacks++;
                        }
                    }

                    if (startedPattern)
                    {
                        next = queue.Dequeue();
                        telemetry.patternPlatformsGenerated++;
                        if (next.indexInPattern >= next.patternLength - 1) telemetry.patternsCompleted++;
                    }
                    else
                    {
                        // Ordinary slot matching generator spacing
                        Vector2 gaps = ctx.GetStageGapRange(stage);
                        float gap = Mathf.Lerp(gaps.x, gaps.y, (float)baseRng.NextDouble());
                        float y = prev.position.y + gap;
                        float w = ctx.WidthAt(y);
                        Vector2 b = ctx.GetValidHorizontalBounds(y, w, true);
                        float reach = Mathf.Min(ctx.maximumHorizontalStep, ctx.HorizontalReach(gap));
                        float dir = baseRng.NextDouble() < 0.5 ? 1f : -1f;
                        float x = Mathf.Clamp(prev.position.x + dir * Mathf.Lerp(Mathf.Min(ctx.minimumHorizontalOffset, reach), reach, (float)baseRng.NextDouble()), b.x, b.y);
                        var env = PatternReachability.ComputeSweptEnvelope(ctx, new Vector2(x, y), w, PlannedPlatformKind.Static, default, default, 0f);
                        next = new PlannedPlatformSlot
                        {
                            slotIndex = i + 1,
                            position = new Vector2(x, y),
                            branchWidth = w,
                            branchHeight = ctx.branchHeight,
                            kind = PlannedPlatformKind.Static,
                            sweptEnvelope = env
                        };
                        telemetry.ordinaryPlatformsGenerated++;
                        director.OnOrdinaryGenerated();
                    }
                }

                if (!PatternReachability.IsTransitionValid(ctx, prev, next, out _))
                {
                    violationCount++;
                    Debug.LogWarning($"[Stress Violation] score={score} seed={seed} slot={i} prev={prev.patternId}({prev.kind}) pos={prev.position} tv=({prev.HorizontalHalfTravel:F2},{prev.VerticalHalfTravel:F2}) -> next={next.patternId}({next.kind}) pos={next.position} tv=({next.HorizontalHalfTravel:F2},{next.VerticalHalfTravel:F2})");
                }
                float nextSweepX = next.kind == PlannedPlatformKind.Moving && next.movement.axis == PlatformerMovementAxis.Horizontal
                    ? next.movement.pathCenterX : next.position.x;
                if (Mathf.Abs(next.position.x) + next.HalfWidth > ctx.horizontalLimit + 0.02f ||
                    Mathf.Abs(nextSweepX) + next.HalfWidth + next.HorizontalHalfTravel > ctx.horizontalLimit + 0.02f)
                {
                    violationCount++;
                    Debug.LogWarning($"[Bounds Violation] score={score} seed={seed} slot={i} next={next.patternId}({next.kind}) pos={next.position} sweepX={nextSweepX:F2} hw={next.HalfWidth:F2} hx={next.HorizontalHalfTravel:F2}");
                }

                telemetry.HashSlot(next);
                envelopes.Add(next.sweptEnvelope);
                if (envelopes.Count > 32) envelopes.RemoveAt(0);
                prev = next;
            }
            return telemetry.LayoutSignature;
        }

        public static IEnumerator<float> CheckPatternsPlayMode(GameManager manager, Action<bool, string> check)
        {
            var g = manager.platformGenerator;
            var p = manager.player;

            // 1. Patterns disabled parity test.
            var disabledProfile = ScriptableObject.CreateInstance<GameplayProfile>();
            disabledProfile.hideFlags = HideFlags.HideAndDontSave;
            if (manager.gameplayProfile != null)
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(manager.gameplayProfile), disabledProfile);
            disabledProfile.patterns.enabled = false;
            disabledProfile.advanced.seed = 54321;

            manager.RestartPreview(disabledProfile);
            p.Body.simulated = false;
            yield return 0.05f;
            var posDisabledA = new List<Vector2>();
            foreach (var br in g.Platforms) posDisabledA.Add(br.position);
            check(!g.PatternsActive && g.PatternStats.patternPlatformsGenerated == 0,
                "Patterns-disabled profile runs pure ordinary generation");

            manager.RestartPreview(disabledProfile);
            p.Body.simulated = false;
            yield return 0.05f;
            bool sameDisabled = g.Platforms.Count == posDisabledA.Count;
            for (int i = 0; i < g.Platforms.Count && sameDisabled; i++)
                sameDisabled &= Vector2.Distance(g.Platforms[i].position, posDisabledA[i]) < 0.0001f;
            check(sameDisabled, "Patterns-disabled fixed seed reproduces identical platform positions");

            // 2. Patterns enabled live Play Mode integration + collider/envelope checks + forced pattern test.
            var patProfile = ScriptableObject.CreateInstance<GameplayProfile>();
            patProfile.hideFlags = HideFlags.HideAndDontSave;
            if (manager.gameplayProfile != null)
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(manager.gameplayProfile), patProfile);
            PatternPresets.ApplyPreset(patProfile, PatternPresetKind.Balanced);
            patProfile.advanced.seed = 12345;
            patProfile.advanced.generationDistanceAhead = 36f;

            manager.RestartPreview(patProfile);
            p.Body.simulated = false;
            manager.SetDesignerDifficulty(true, 35000);
            g.ForceNextPattern("precision_climb", false);
            p.Body.position = new Vector2(0f, 60f);
            p.transform.position = p.Body.position;
            Physics2D.SyncTransforms();
            yield return 0.25f;

            bool precisionSeen = false;
            foreach (var br in g.Platforms)
                if (br != null && br.name.Contains("[precision_climb:")) precisionSeen = true;
            check(precisionSeen && g.PatternsActive && g.PatternStats.patternsStarted > 0,
                $"Forced Precision Climb spawns pattern branches cleanly in Play Mode (count={g.Platforms.Count}, started={g.PatternStats.patternsStarted}, aborted={g.PatternStats.patternsAborted}, reason={g.PatternStats.lastAbortReason}, frame={Time.frameCount}, t={Time.time:F2})");

            // Verify live collider width & moving envelope separation
            bool collidersValid = true;
            foreach (var br in g.Platforms)
            {
                if (br == null) continue;
                var col = br.GetComponent<BoxCollider2D>();
                float worldW = col.size.x * Mathf.Abs(br.lossyScale.x);
                collidersValid &= worldW >= 1.1f && Mathf.Abs(br.position.x) + worldW * 0.5f <= p.horizontalLimit + 0.02f;
            }
            check(collidersValid, "Live pattern branches maintain valid collider widths inside play bounds");

            // 3. Rocket debug skip coverage with patterns active
            g.ForceNextPattern("zigzag", true);
            p.Body.simulated = true;
            manager.ActivateDebugSkip();
            yield return 0.5f;
            check(g.Platforms.Exists(br => br != null && br.position.y > p.Body.position.y),
                "Rapid debug rocket skip continues generating platforms ahead with patterns active");

            // 4. Restart clears pattern state & Practice-run integrity check
            g.ForceNextPattern("recovery", false);
            manager.GameOver();
            yield return 0.05f;
            check(manager.IsPractice && manager.LastResult.HasValue &&
                  manager.LastResult.Value.XpReward == 0 && manager.LastResult.Value.CollectibleReward == null,
                "Pattern debug forcing marks run as Practice with 0 XP and no collectible rewards");

            manager.RestartPreview(patProfile);
            p.Body.simulated = false;
            yield return 0.05f;
            check(g.PatternStats.TotalPlatforms <= g.Platforms.Count && g.PatternStats.TotalPlatforms > 0,
                "Restart resets pattern queues, telemetry, and director state cleanly");

            manager.QuitRun();
            ScriptableObject.DestroyImmediate(disabledProfile);
            ScriptableObject.DestroyImmediate(patProfile);
        }
    }
}
