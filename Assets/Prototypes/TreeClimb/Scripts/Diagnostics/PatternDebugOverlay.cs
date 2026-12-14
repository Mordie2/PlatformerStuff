#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb
{
    [RequireComponent(typeof(PlatformGenerator))]
    public sealed class PatternDebugOverlay : MonoBehaviour
    {
        PlatformGenerator generator;
        readonly StringBuilder sb = new StringBuilder(512);
        int selectedPatternIdx;
        bool repeatForced;
        float nextTextRefresh;
        string cachedTelemetry = string.Empty;
        Rect panelRect = new Rect(12f, 64f, 340f, 470f);
        Vector2 scroll;

        void Awake()
        {
            generator = GetComponent<PlatformGenerator>();
        }

        void Update()
        {
            if (generator == null || generator.gameManager == null || !generator.gameManager.DebugControlsAvailable)
                return;

            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
                generator.showPatternDiagnosticsOverlay = !generator.showPatternDiagnosticsOverlay;
        }

        void OnGUI()
        {
            if (generator == null || !generator.showPatternDiagnosticsOverlay) return;
            if (generator.gameManager == null || !generator.gameManager.DebugControlsAvailable) return;

            if (Time.unscaledTime >= nextTextRefresh)
            {
                nextTextRefresh = Time.unscaledTime + 0.2f;
                RebuildTelemetryText();
            }

            panelRect = GUI.Window(94821, panelRect, DrawWindow, "TreeClimb Pattern Diagnostics (F9)");
        }

        void DrawWindow(int id)
        {
            var stats = generator.PatternStats;
            var dir = generator.Director;
            var profile = generator.gameManager.RunProfile;

            GUILayout.Label(cachedTelemetry);

            GUILayout.Space(4);
            GUILayout.Label("<b>Test Controls (Practice Run)</b>");
            if (profile != null && profile.patterns != null)
            {
                profile.patterns.EnsureInitialized();
                var defs = profile.patterns.definitions;
                if (defs != null && defs.Count > 0)
                {
                    selectedPatternIdx = Mathf.Clamp(selectedPatternIdx, 0, defs.Count - 1);
                    var currentDef = defs[selectedPatternIdx];
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("<", GUILayout.Width(28)))
                        selectedPatternIdx = (selectedPatternIdx - 1 + defs.Count) % defs.Count;
                    GUILayout.Label(currentDef.displayName, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(">", GUILayout.Width(28)))
                        selectedPatternIdx = (selectedPatternIdx + 1) % defs.Count;
                    GUILayout.EndHorizontal();

                    repeatForced = GUILayout.Toggle(repeatForced, "Repeat forced pattern");

                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Force Pattern"))
                    {
                        generator.ForceNextPattern(currentDef.id, repeatForced);
                        nextTextRefresh = 0f;
                    }
                    if (GUILayout.Button("Force Recovery"))
                    {
                        generator.ForceRecoveryNextPattern();
                        nextTextRefresh = 0f;
                    }
                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.BeginHorizontal();
            bool forceOrd = dir.ForceOrdinaryOverride;
            if (GUILayout.Button(forceOrd ? "Ordinary Only: ON" : "Force Ordinary"))
            {
                generator.SetForceOrdinaryGeneration(!forceOrd);
                nextTextRefresh = 0f;
            }
            bool disabled = dir.DisablePatternsOverride;
            if (GUILayout.Button(disabled ? "Patterns: OFF" : "Disable Patterns"))
            {
                generator.SetPatternsDisabledOverride(!disabled);
                nextTextRefresh = 0f;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Clear Overrides"))
            {
                generator.ClearPatternDebugOverrides();
                nextTextRefresh = 0f;
            }
            generator.showPatternGizmos = GUILayout.Toggle(generator.showPatternGizmos, "Gizmos");
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("<b>Quality & Profiling Controls</b>");
            GUILayout.BeginHorizontal();
            var q = ClimbQualitySettings.CurrentLevel;
            if (GUILayout.Toggle(q == ClimbQualityLevel.Low, "Low", "Button") && q != ClimbQualityLevel.Low)
                ClimbQualitySettings.SetLevel(ClimbQualityLevel.Low);
            if (GUILayout.Toggle(q == ClimbQualityLevel.Medium, "Medium", "Button") && q != ClimbQualityLevel.Medium)
                ClimbQualitySettings.SetLevel(ClimbQualityLevel.Medium);
            if (GUILayout.Toggle(q == ClimbQualityLevel.High, "High", "Button") && q != ClimbQualityLevel.High)
                ClimbQualitySettings.SetLevel(ClimbQualityLevel.High);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (generator.environment != null)
            {
                bool nextScenery = GUILayout.Toggle(generator.environment.sceneryRenderingEnabled, "Scenery", "Button");
                if (nextScenery != generator.environment.sceneryRenderingEnabled)
                {
                    generator.environment.sceneryRenderingEnabled = nextScenery;
                    generator.gameManager.MarkPractice();
                }
            }
            var fb = generator.gameManager.GetComponent<ClimbFeedback>();
            if (fb != null)
            {
                bool nextFb = GUILayout.Toggle(fb.feedbackEnabled, "Feedback VFX", "Button");
                if (nextFb != fb.feedbackEnabled)
                {
                    fb.feedbackEnabled = nextFb;
                    generator.gameManager.MarkPractice();
                }
            }
            GUILayout.EndHorizontal();

            var mon = generator.gameManager.GetComponent<PerformanceMonitor>();
            if (mon != null)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Reset Perf")) mon.ResetMetrics();
                if (GUILayout.Button("Export Perf"))
                    mon.ExportReport("Logs/TreeClimbPerfSnapshot.txt");
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(4);
            GUILayout.Label("<b>Previous-Run Ghost</b>");
            var activeGhost = ClimbGhostStorage.GetGhostForSource(ClimbGhostSettings.SourceKind);
            GUILayout.BeginHorizontal();
            bool nextGhost = GUILayout.Toggle(ClimbGhostSettings.Enabled, ClimbGhostSettings.Enabled ? "Ghost: ON" : "Ghost: OFF", "Button");
            if (nextGhost != ClimbGhostSettings.Enabled)
            {
                ClimbGhostSettings.Enabled = nextGhost;
                ClimbGhostController.Instance?.RefreshPlaybackSource();
            }
            if (GUILayout.Button($"Src: {ClimbGhostSettings.SourceKind}"))
            {
                ClimbGhostSettings.CycleSourceKind();
                ClimbGhostController.Instance?.RefreshPlaybackSource();
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Alpha {ClimbGhostSettings.Opacity:F2}", GUILayout.Width(68));
            float nextAlpha = GUILayout.HorizontalSlider(ClimbGhostSettings.Opacity, 0.15f, 0.85f);
            if (Mathf.Abs(nextAlpha - ClimbGhostSettings.Opacity) > 0.01f) ClimbGhostSettings.Opacity = nextAlpha;
            ClimbGhostSettings.ShowTrail = GUILayout.Toggle(ClimbGhostSettings.ShowTrail, "Trail", GUILayout.Width(48));
            ClimbGhostSettings.ShowScoreComparison = GUILayout.Toggle(ClimbGhostSettings.ShowScoreComparison, "HUD", GUILayout.Width(48));
            GUILayout.EndHorizontal();

            if (activeGhost != null && activeGhost.IsValid)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{activeGhost.runOrigin} {activeGhost.finalScore:N0} (Seed {activeGhost.seed})");
                if (activeGhost.seed != 0 && GUILayout.Button("Play Seed", GUILayout.Width(76)))
                    ClimbGhostController.Instance?.RestartWithGhostSeed();
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label("No ghost recorded yet.");
            }

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 22f));
        }

        void RebuildTelemetryText()
        {
            sb.Clear();
            var stats = generator.PatternStats;
            var dir = generator.Director;
            bool active = generator.PatternsActive;
            sb.AppendLine($"State: {(active ? "Active" : "Disabled")} | {(generator.gameManager.IsPractice ? "Practice" : "Ranked")}");
            sb.AppendLine($"Effective Score: {generator.EnemyProgressionScore:N0} | Start%: {dir.LastEvaluatedStartChance * 100f:F0}%");

            string ahead = string.IsNullOrEmpty(stats.currentGeneratedPatternId)
                ? "Ordinary"
                : $"{stats.currentGeneratedPatternName} ({stats.currentGeneratedStep}/{stats.currentGeneratedLength})";
            sb.AppendLine($"Ahead: {ahead} | Intensity: {stats.currentChallengeIntensity:F2}");

            if (generator.player != null && generator.TryGetTraversedPattern(generator.player.Body.position.y, out var trav) && !string.IsNullOrEmpty(trav.patternId))
                sb.AppendLine($"Traversed: {trav.patternDisplayName} ({trav.indexInPattern + 1}/{trav.patternLength})");
            else
                sb.AppendLine("Traversed: Ordinary / Start");

            sb.AppendLine($"Coverage: {stats.PatternCoveragePercent:F1}% ({stats.patternPlatformsGenerated}/{stats.TotalPlatforms})");
            sb.AppendLine($"Started: {stats.patternsStarted} | Done: {stats.patternsCompleted} | Aborted: {stats.patternsAborted}");
            sb.AppendLine($"Retries: {stats.placementRetries} | Fallbacks: {stats.ordinaryFallbacks} | Relaxed: {stats.patternsRelaxed}");
            var pool = generator.ProjectilePool;
            sb.AppendLine($"ProjPool: {pool.ActiveCount}/{pool.Capacity} (Peak {pool.PeakActiveCount}, Reused {pool.ReusedCount}, Created {pool.CreatedCount})");

            if (stats.recentPatternIds.Count > 0)
            {
                sb.Append("Recent: ");
                int start = Mathf.Max(0, stats.recentPatternIds.Count - 4);
                for (int i = start; i < stats.recentPatternIds.Count; i++)
                {
                    if (i > start) sb.Append(", ");
                    sb.Append(stats.recentPatternIds[i]);
                }
                sb.AppendLine();
            }

            if (stats.countsByPattern.Count > 0)
            {
                sb.Append("Counts: ");
                int shown = 0;
                foreach (var kv in stats.countsByPattern)
                {
                    if (shown > 0) sb.Append(", ");
                    sb.Append(kv.Key).Append(':').Append(kv.Value);
                    if (++shown >= 6) { sb.Append("…"); break; }
                }
                sb.AppendLine();
            }

            sb.Append($"Signature: {stats.LayoutSignature}");
            cachedTelemetry = sb.ToString();
        }
    }
}
#endif
