using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace TreeClimb.Editor
{
    [InitializeOnLoad]
    public static class TreeClimbOptimizationVerification
    {
        const string AfterReportPath = "Logs/BaselineMetrics_After.txt";
        const string TextureReportPath = "Logs/TextureOptimizationReport.txt";

        static bool active;
        static int phase;
        static int stepCount;
        static readonly List<double> stepTimesMs = new List<double>(256);
        static readonly List<long> stepAllocBytes = new List<long>(256);
        static readonly Stopwatch stepSw = new Stopwatch();
        static readonly StringBuilder report = new StringBuilder(4096);
        static GameManager mgr;
        static PlatformGenerator gen;
        static PlayerController plr;
        static long allocBeforeRun;
        static int gc0BeforeRun;
        static int peakPlatforms, peakEnemies, peakProjectiles, peakPickups;
        static bool prevRunInBg;

        static TreeClimbOptimizationVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        [MenuItem("Tree Climb/Build/Apply Recommended Android Texture Settings", false, 210)]
        public static void ApplyRecommendedAndroidTextureSettings()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog(
                "Apply Recommended Android Texture Settings",
                "Reimports TreeClimb textures with Android ASTC_6x6 overrides and role-based maxTextureSize caps (1024/512/256) and modifies texture .meta files.\n\nContinue?",
                "Apply Overrides", "Cancel"))
                return;
            bool ok = ApplyAndroidTextureOverridesInternal(out string summary);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(TextureReportPath, summary);
            Debug.Log(summary);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Tree Climb/Verification/Build & Release/Verify Runtime Optimization")]
        public static void RunAfterVerification()
        {
            Directory.CreateDirectory("Logs");
            report.Clear();
            report.AppendLine("=== TreeClimb Post-Optimization Benchmark & Verification ===");
            report.AppendLine($"Unity: {Application.unityVersion} | Platform: {Application.platform} | Target: {EditorUserBuildSettings.activeBuildTarget}");
            report.AppendLine();

            RunPlannerBenchmark();
            RunTextureAudit();
            RunAssetIntegrityAudit();

            File.WriteAllText(AfterReportPath, report.ToString());

            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            SessionState.SetBool("TreeClimb.RunAfterPlayVerification", true);
            EditorApplication.isPlaying = true;
        }

        static bool ApplyAndroidTextureOverridesInternal(out string logText)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Android Texture Import Optimization & Sprite Geometry Integrity ===");

            var targets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "Branch platform broken.png", 1024 },
                { "Branch platform normal.png", 1024 },
                { "Branch platform weak.png", 1024 },
                { "moving platform sketch.png", 1024 },
                { "Bark.png", 1024 },
                { "testcanopy.png", 1024 },
                { "testcanopy2.png", 1024 },
                { "Layered Misty Forest Canopy.png", 1024 },
                { "FlyingEnemy.png", 512 },
                { "PlatformEnemy.png", 512 },
                { "ShootingEnemy.png", 512 },
                { "cloud day.png", 512 },
                { "CanopyFronds.png", 512 },
                { "DistantWoods.png", 512 },
                { "ForestTrunks.png", 512 },
                { "Spring powerup.png", 256 },
                { "Freeze powerup.png", 256 },
                { "Rocket powerup.png", 256 },
                { "LeafButton.png", 256 }
            };

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Packages/com.treeclimb.runtime/Runtime" });
            var beforeBounds = new Dictionary<string, Vector2>();
            var beforePivot = new Dictionary<string, Vector2>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp != null)
                {
                    beforeBounds[path] = sp.bounds.size;
                    beforePivot[path] = sp.pivot / sp.rect.size;
                }
            }

            int updated = 0;
            long estimatedAndroidBytes = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileName(path);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                if (targets.TryGetValue(fileName, out int androidMaxSize))
                {
                    bool changed = false;
                    if (string.Equals(fileName, "testcanopy2.png", StringComparison.OrdinalIgnoreCase) &&
                        importer.textureCompression != TextureImporterCompression.Compressed)
                    {
                        importer.textureCompression = TextureImporterCompression.Compressed;
                        changed = true;
                    }

                    var android = importer.GetPlatformTextureSettings("Android");
                    if (!android.overridden || android.maxTextureSize != androidMaxSize ||
                        android.format != TextureImporterFormat.ASTC_6x6)
                    {
                        android.name = "Android";
                        android.overridden = true;
                        android.maxTextureSize = androidMaxSize;
                        android.format = TextureImporterFormat.ASTC_6x6;
                        android.compressionQuality = 50;
                        importer.SetPlatformTextureSettings(android);
                        changed = true;
                    }

                    if (changed)
                    {
                        importer.SaveAndReimport();
                        updated++;
                    }
                }

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex != null)
                {
                    var androidSettings = importer.GetPlatformTextureSettings("Android");
                    int effMax = androidSettings.overridden ? androidSettings.maxTextureSize : importer.maxTextureSize;
                    int effW = Mathf.Min(tex.width, effMax);
                    int effH = Mathf.Min(tex.height, effMax);
                    if (effW > 0 && effH > 0)
                    {
                        if (tex.width >= tex.height && tex.width > effMax)
                        {
                            effH = Mathf.Max(1, Mathf.RoundToInt(tex.height * (effMax / (float)tex.width)));
                        }
                        else if (tex.height > tex.width && tex.height > effMax)
                        {
                            effW = Mathf.Max(1, Mathf.RoundToInt(tex.width * (effMax / (float)tex.height)));
                        }
                    }
                    // ASTC 6x6 uses 128 bits (16 bytes) per 6x6 block = ~0.444 bytes/pixel (+33% if mipmapped)
                    double bpp = androidSettings.overridden && androidSettings.format == TextureImporterFormat.ASTC_6x6 ? (16.0 / 36.0) : 4.0;
                    double mipFactor = importer.mipmapEnabled ? 1.333 : 1.0;
                    estimatedAndroidBytes += (long)(effW * effH * bpp * mipFactor);
                }
            }

            AssetDatabase.SaveAssets();

            bool allBoundsMatch = true;
            foreach (var kv in beforeBounds)
            {
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(kv.Key);
                if (sp == null)
                {
                    allBoundsMatch = false;
                    sb.AppendLine($"FAIL: Missing sprite after reimport: {kv.Key}");
                    continue;
                }
                Vector2 newBounds = sp.bounds.size;
                Vector2 newPivot = sp.pivot / sp.rect.size;
                if (Vector2.Distance(kv.Value, newBounds) > 0.001f || Vector2.Distance(beforePivot[kv.Key], newPivot) > 0.001f)
                {
                    allBoundsMatch = false;
                    sb.AppendLine($"FAIL: Sprite geometry shifted for {kv.Key}: bounds {kv.Value} -> {newBounds}, pivot {beforePivot[kv.Key]} -> {newPivot}");
                }
            }

            sb.AppendLine($"Updated Textures: {updated}");
            sb.AppendLine($"Sprite Geometry Preserved ({beforeBounds.Count} sprites): {(allBoundsMatch ? "PASS" : "FAIL")}");
            sb.AppendLine($"Estimated Android ASTC 6x6 Texture Memory (all TreeClimb textures): {estimatedAndroidBytes / (1024.0 * 1024.0):F2} MB");
            logText = sb.ToString();
            return allBoundsMatch;
        }

        static void RunPlannerBenchmark()
        {
            var profile = AssetDatabase.LoadAssetAtPath<GameplayProfile>("Packages/com.treeclimb.runtime/Runtime/Configuration/Gameplay/DefaultGameplay.asset");
            var trunk = new TrunkProfile();
            var director = new EncounterDirector();
            var planner = new PatternPlanner();
            var seq = new PlannedSequence();
            var queue = new Queue<PlannedPlatformSlot>(16);
            var envelopes = new List<Bounds>(64);
            var telemetry = new PatternTelemetry();

            int[] scores = { 0, 1000, 2500, 5000, 10000, 15000, 20000, 25000, 35000, 50000, 100000, 200000 };
            SimulatePlannerPass(profile, trunk, director, planner, seq, queue, envelopes, telemetry, 99, 50, 15000);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            int gc0Start = GC.CollectionCount(0);
            long allocStart = GC.GetTotalMemory(false);
            var sw = Stopwatch.StartNew();

            int totalSlots = 0, started = 0, completed = 0, aborted = 0, retries = 0, fallbacks = 0;
            for (int seed = 101; seed <= 108; seed++)
            {
                for (int si = 0; si < scores.Length; si++)
                {
                    SimulatePlannerPass(profile, trunk, director, planner, seq, queue, envelopes, telemetry, seed * 100 + si, 80, scores[si]);
                    totalSlots += telemetry.TotalPlatforms;
                    started += telemetry.patternsStarted;
                    completed += telemetry.patternsCompleted;
                    aborted += telemetry.patternsAborted;
                    retries += telemetry.placementRetries;
                    fallbacks += telemetry.ordinaryFallbacks;
                }
            }
            sw.Stop();
            long allocDelta = Math.Max(0L, GC.GetTotalMemory(false) - allocStart);
            int gc0Delta = GC.CollectionCount(0) - gc0Start;

            SimulatePlannerPass(profile, trunk, director, planner, seq, queue, envelopes, telemetry, 424242, 400, 15000);
            string sig424242 = telemetry.LayoutSignature;

            report.AppendLine("[1] Planner & Pattern Stress Benchmark (8 seeds x 12 scores = 7,680 slots)");
            report.AppendLine($"  Total Slots: {totalSlots} | Time: {sw.Elapsed.TotalMilliseconds:F2} ms ({sw.Elapsed.TotalMilliseconds * 1000.0 / totalSlots:F2} ms / 1,000 slots)");
            report.AppendLine($"  Managed Alloc: {allocDelta / 1024.0:F1} KB | GC Gen0: {gc0Delta}");
            report.AppendLine($"  Patterns Started: {started} | Completed: {completed} | Aborted: {aborted} ({aborted * 100f / Mathf.Max(1, started + aborted):F2}%)");
            report.AppendLine($"  Retries: {retries} | Ordinary Fallbacks: {fallbacks}");
            report.AppendLine($"  Seed 424242 Signature: {sig424242}");
            report.AppendLine();
        }

        static void SimulatePlannerPass(
            GameplayProfile profile, TrunkProfile trunk, EncounterDirector director, PatternPlanner planner,
            PlannedSequence seq, Queue<PlannedPlatformSlot> queue, List<Bounds> envelopes, PatternTelemetry telemetry,
            int seed, int slotCount, int score)
        {
            var ctx = PlannerContext.FromProfile(profile, trunk, seed);
            director.Reset();
            telemetry.Reset();
            queue.Clear();
            envelopes.Clear();

            var baseRng = new System.Random(seed);
            var selRng = new System.Random(unchecked(seed ^ 0x6a09e667));
            var geoRng = new System.Random(unchecked(seed ^ 0x4b12c389));
            var retRng = new System.Random(unchecked(seed ^ 0x2c9e8d15));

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
                    bool started = false;
                    if (director.TrySelectNextPattern(ctx, profile.patterns, stage, score, prev.position.y, telemetry, selRng, out var def, out int len))
                    {
                        if (planner.PlanSequence(ctx, def, stage, prev.position, prev.branchWidth, prev.HorizontalHalfTravel, prev.VerticalHalfTravel,
                            i + 1, 1, len, envelopes, geoRng, retRng, 10f, seq))
                        {
                            telemetry.patternsStarted++;
                            telemetry.placementRetries += seq.retriesUsed;
                            director.OnPatternCommitted(def, profile.patterns, telemetry);
                            for (int s = 0; s < seq.slots.Count; s++) queue.Enqueue(seq.slots[s]);
                            started = queue.Count > 0;
                        }
                        else
                        {
                            telemetry.patternsAborted++;
                            telemetry.ordinaryFallbacks++;
                        }
                    }

                    if (started)
                    {
                        next = queue.Dequeue();
                        telemetry.patternPlatformsGenerated++;
                        if (next.indexInPattern >= next.patternLength - 1) telemetry.patternsCompleted++;
                    }
                    else
                    {
                        Vector2 gaps = ctx.GetStageGapRange(stage);
                        float gap = Mathf.Lerp(gaps.x, gaps.y, (float)baseRng.NextDouble());
                        float y = prev.position.y + gap;
                        float w = ctx.WidthAt(y);
                        Vector2 b = ctx.GetValidHorizontalBounds(y, w, true);
                        float reach = Mathf.Min(ctx.maximumHorizontalStep, ctx.HorizontalReach(gap));
                        float dir = baseRng.NextDouble() < 0.5 ? 1f : -1f;
                        float x = Mathf.Clamp(prev.position.x + dir * Mathf.Lerp(Mathf.Min(ctx.minimumHorizontalOffset, reach), reach, (float)baseRng.NextDouble()), b.x, b.y);
                        next = new PlannedPlatformSlot
                        {
                            slotIndex = i + 1,
                            position = new Vector2(x, y),
                            branchWidth = w,
                            branchHeight = ctx.branchHeight,
                            kind = PlannedPlatformKind.Static,
                            sweptEnvelope = PatternReachability.ComputeSweptEnvelope(ctx, new Vector2(x, y), w, PlannedPlatformKind.Static, default, default, 0f)
                        };
                        telemetry.ordinaryPlatformsGenerated++;
                        director.OnOrdinaryGenerated();
                    }
                }
                telemetry.HashSlot(next);
                envelopes.Add(next.sweptEnvelope);
                if (envelopes.Count > 32) envelopes.RemoveAt(0);
                prev = next;
            }
        }

        static void RunTextureAudit()
        {
            report.AppendLine("[2] Texture Runtime Memory Audit (Current Active Target)");
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Packages/com.treeclimb.runtime/Runtime" });
            long totalBytes = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex == null) continue;
                totalBytes += Profiler.GetRuntimeMemorySizeLong(tex);
            }
            report.AppendLine($"  Editor-Target Texture Memory (all assets loaded): {totalBytes / (1024.0 * 1024.0):F2} MB");
            if (File.Exists(TextureReportPath))
            {
                foreach (string line in File.ReadAllLines(TextureReportPath))
                    if (line.StartsWith("Estimated") || line.StartsWith("Sprite Geometry"))
                        report.AppendLine("  " + line);
            }
            report.AppendLine();
        }

        static void RunAssetIntegrityAudit()
        {
            report.AppendLine("[3] Asset Integrity Audit (Post-Organization)");
            var scene = EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            int missingScene = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                    missingScene += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject);

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Packages/com.treeclimb.runtime/Runtime" });
            int missingPrefabs = 0;
            foreach (string guid in prefabGuids)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go == null) continue;
                foreach (var tr in go.GetComponentsInChildren<Transform>(true))
                    missingPrefabs += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject);
            }
            var defProf = AssetDatabase.LoadAssetAtPath<GameplayProfile>("Packages/com.treeclimb.runtime/Runtime/Configuration/Gameplay/DefaultGameplay.asset");
            report.AppendLine($"  Missing Scripts -> Scene: {missingScene} | Prefabs ({prefabGuids.Length}): {missingPrefabs} | DefaultProfile: {(defProf != null ? "OK" : "MISSING")}");
            report.AppendLine();
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("TreeClimb.RunAfterPlayVerification", false))
            {
                SessionState.SetBool("TreeClimb.RunAfterPlayVerification", false);
                prevRunInBg = Application.runInBackground;
                Application.runInBackground = true;
                EditorApplication.isPaused = true;
                report.Clear();

                mgr = UnityEngine.Object.FindFirstObjectByType<GameManager>();
                mgr.deathCinematic.enabled = false;
                gen = mgr.platformGenerator;
                plr = mgr.player;

                var swInit = Stopwatch.StartNew();
                var prof = ScriptableObject.Instantiate(mgr.gameplayProfile);
                prof.hideFlags = HideFlags.HideAndDontSave;
                prof.advanced.seed = 12345;
                mgr.RestartPreview(prof);
                swInit.Stop();

                report.AppendLine("[4] Play Mode Runtime After-Benchmark & Pooling Verification");
                report.AppendLine($"  Initial RestartPreview Time: {swInit.Elapsed.TotalMilliseconds:F2} ms | Initial Platforms: {gen.Platforms.Count}");

                mgr.SetDesignerDifficulty(true, 35000);
                gen.ForceNextPattern("shooting_corridor", false);
                plr.Body.simulated = false;
                plr.Body.position = new Vector2(0f, 30f);
                plr.transform.position = plr.Body.position;
                plr.Body.simulated = true;

                for (int w = 0; w < 10; w++) EditorApplication.Step();

                stepTimesMs.Clear();
                stepAllocBytes.Clear();
                peakPlatforms = peakEnemies = peakProjectiles = peakPickups = 0;
                active = true;
                phase = 0;
                stepCount = 0;

                GC.Collect();
                gc0BeforeRun = GC.CollectionCount(0);
                allocBeforeRun = GC.GetTotalMemory(false);
                EditorApplication.update += TickAfter;
            }
            else if (state == PlayModeStateChange.ExitingPlayMode && active)
            {
                active = false;
                EditorApplication.update -= TickAfter;
                Application.runInBackground = prevRunInBg;
            }
        }

        static void TickAfter()
        {
            if (!active) return;

            stepSw.Restart();
            long allocA = GC.GetTotalMemory(false);
            EditorApplication.Step();
            long allocB = GC.GetTotalMemory(false);
            stepSw.Stop();

            stepTimesMs.Add(stepSw.Elapsed.TotalMilliseconds);
            stepAllocBytes.Add(Math.Max(0L, allocB - allocA));

            peakPlatforms = Mathf.Max(peakPlatforms, gen.Platforms.Count);
            peakEnemies = Mathf.Max(peakEnemies, gen.GetComponentsInChildren<PlatformEnemy>().Length);
            peakProjectiles = Mathf.Max(peakProjectiles, gen.GetComponentsInChildren<EnemyProjectile>().Length);
            peakPickups = Mathf.Max(peakPickups, gen.GetComponentsInChildren<LeafPowerup>().Length);

            stepCount++;
            if (phase == 0 && stepCount == 40)
            {
                gen.ForceNextPattern("horizontal_moving", false);
            }
            else if (phase == 0 && stepCount == 80)
            {
                gen.ForceNextPattern("enemy_gauntlet", false);
            }
            else if (phase == 0 && stepCount >= 120)
            {
                phase = 1;
                stepCount = 0;
                mgr.ActivateDebugSkip();
            }
            else if (phase == 1 && stepCount >= 40)
            {
                phase = 2;
                stepCount = 0;
                typeof(PlatformGenerator).GetMethod("ActivateFreeze", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(gen, new object[] { null });
            }
            else if (phase == 2 && stepCount >= 20)
            {
                FinishAfterVerification();
            }
        }

        static void FinishAfterVerification()
        {
            active = false;
            EditorApplication.update -= TickAfter;

            long totalAlloc = Math.Max(0L, GC.GetTotalMemory(false) - allocBeforeRun);
            int gc0Delta = GC.CollectionCount(0) - gc0BeforeRun;

            var sorted = new List<double>(stepTimesMs);
            sorted.Sort();
            double avg = sorted.Average();
            double median = sorted[sorted.Count / 2];
            double p95 = sorted[Mathf.Clamp((int)(sorted.Count * 0.95), 0, sorted.Count - 1)];
            double p99 = sorted[Mathf.Clamp((int)(sorted.Count * 0.99), 0, sorted.Count - 1)];
            double max = sorted[sorted.Count - 1];
            double avgAllocPerStep = stepAllocBytes.Average();

            var pool = gen.ProjectilePool;
            report.AppendLine($"  Measured Steps: {sorted.Count} (120 climb/combat + 40 rocket skip + 20 freeze)");
            report.AppendLine($"  Step CPU Time -> Avg: {avg:F3} ms | Median: {median:F3} ms | P95: {p95:F3} ms | P99: {p99:F3} ms | Max: {max:F3} ms");
            report.AppendLine($"  Step Managed Alloc -> Avg: {avgAllocPerStep:F0} B/step | Total Window: {totalAlloc / 1024.0:F1} KB | GC Gen0: {gc0Delta}");
            report.AppendLine($"  Unity Profiler Memory -> Allocated: {Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0):F2} MB | Mono Used: {Profiler.GetMonoUsedSizeLong() / (1024.0 * 1024.0):F2} MB");
            report.AppendLine($"  Peak Active -> Platforms: {peakPlatforms} | Enemies: {peakEnemies} | Projectiles: {peakProjectiles} | Pickups: {peakPickups}");
            report.AppendLine($"  Total Spawned: {gen.TotalSpawned} | Total Removed: {gen.TotalRemoved} | Patterns Started: {gen.PatternStats.patternsStarted}");
            report.AppendLine($"  Projectile Pool -> Capacity: {pool.Capacity} | Created: {pool.CreatedCount} | Reused: {pool.ReusedCount} | Misses: {pool.PoolMisses} | PeakActive: {pool.PeakActiveCount}");

            // Quality level switching safety check (verifying physics remain unchanged)
            float bounceBefore = plr.bounceSpeed;
            float gravBefore = plr.Gravity;
            float speedBefore = plr.moveSpeed;
            ClimbQualitySettings.SetLevel(ClimbQualityLevel.Low, false);
            ClimbQualitySettings.SetLevel(ClimbQualityLevel.High, false);
            bool physicsIntact = Mathf.Approximately(bounceBefore, plr.bounceSpeed) &&
                                 Mathf.Approximately(gravBefore, plr.Gravity) &&
                                 Mathf.Approximately(speedBefore, plr.moveSpeed);
            report.AppendLine($"  Quality Switch Preserves Physics: {(physicsIntact ? "PASS" : "FAIL")}");

            // Explicit EnemyProjectilePool capacity, reuse, and stale-owner generation guard test
            bool poolStressPass = false;
            var projectilePrefab = gen.enemyProjectilePrefab;
            if (projectilePrefab != null)
            {
                var poolScratch = new System.Collections.Generic.List<EnemyProjectile>(32);
                for (int i = 0; i < 30; i++)
                {
                    var p = pool.Acquire(projectilePrefab, Vector3.zero, gen.transform);
                    if (p != null)
                    {
                        p.Configure(null, null, gen, Vector2.right, 5f, 0.18f);
                        poolScratch.Add(p);
                    }
                }
                for (int i = 0; i < poolScratch.Count; i++)
                {
                    poolScratch[i].Despawn();
                }
                poolScratch.Clear();

                bool capHeld = pool.InactiveCount <= pool.Capacity && pool.ActiveCount == 0;
                int reusedBefore = pool.ReusedCount;
                for (int i = 0; i < 10; i++)
                {
                    var p = pool.Acquire(projectilePrefab, Vector3.zero, gen.transform);
                    if (p != null)
                    {
                        p.Configure(null, null, gen, Vector2.right, 5f, 0.18f);
                        poolScratch.Add(p);
                    }
                }
                bool reuseWorked = (pool.ReusedCount - reusedBefore) >= 10 && pool.ActiveCount == 10;
                for (int i = 0; i < poolScratch.Count; i++)
                {
                    poolScratch[i].Despawn();
                }
                poolScratch.Clear();

                bool staleGuardPass = false;
                var dummyGo = new GameObject("PoolStaleOwnerTest");
                try
                {
                    dummyGo.AddComponent<BoxCollider2D>();
                    var dummyEnemy = dummyGo.AddComponent<PlatformEnemy>();
                    var ownedProj = pool.Acquire(projectilePrefab, Vector3.zero, gen.transform);
                    if (ownedProj != null)
                    {
                        ownedProj.Configure(null, dummyEnemy, gen, Vector2.right, 5f, 0.18f);
                        dummyGo.SetActive(false);
                        for (int st = 0; st < 4 && pool.ActiveCount > 0; st++) EditorApplication.Step();
                        if (pool.ActiveCount > 0 && ownedProj != null) ownedProj.SendMessage("FixedUpdate");
                        staleGuardPass = pool.ActiveCount == 0;
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(dummyGo);
                }

                poolStressPass = capHeld && reuseWorked && staleGuardPass;
            }
            report.AppendLine($"  Pooling Stress & Stale-Owner Guard: {(poolStressPass ? "PASS" : "FAIL")} (Inactive: {pool.InactiveCount}/{pool.Capacity} | Reused: {pool.ReusedCount})");

            // 5x Restart cycle + Pool cleanup check
            long monoBeforeRestarts = Profiler.GetMonoUsedSizeLong();
            var swRestart = Stopwatch.StartNew();
            for (int r = 0; r < 5; r++)
            {
                mgr.RestartRun();
                EditorApplication.Step();
            }
            swRestart.Stop();
            long monoAfterRestarts = Profiler.GetMonoUsedSizeLong();
            report.AppendLine($"  5x Restart Cycles -> Avg Time: {swRestart.Elapsed.TotalMilliseconds / 5.0:F2} ms | Mono Delta: {(monoAfterRestarts - monoBeforeRestarts) / 1024.0:F1} KB | Final Platforms: {gen.Platforms.Count} | Pool Active After Restart: {pool.ActiveCount}");

            mgr.QuitRun();
            bool poolCleanOnQuit = pool.ActiveCount == 0 && pool.InactiveCount == 0;
            report.AppendLine($"  Pool Clean On Quit: {(poolCleanOnQuit ? "PASS" : "FAIL")}");

            File.AppendAllText(AfterReportPath, report.ToString());
            Debug.Log("BaselineMetrics_After written to " + AfterReportPath);
            Application.runInBackground = prevRunInBg;
            bool passed = physicsIntact && poolStressPass && poolCleanOnQuit;
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(passed ? 0 : 1);
            }
            else
            {
                EditorApplication.isPaused = false;
                EditorApplication.isPlaying = false;
                if (!passed)
                {
                    Debug.LogError("Runtime optimization verification failed. See " + AfterReportPath);
                }
            }
        }
    }
}
