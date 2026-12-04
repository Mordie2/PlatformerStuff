#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using UnityEngine;

namespace TreeClimb
{
    public sealed class ClimbSpectatorOverlay : MonoBehaviour
    {
        public bool visible = true;
        GameManager gameManager;
        ClimbPlaytestAgent agent;
        AgentClimbInputSource inputSource;
        ClimbAgentDebugVisualizer visualizer;

        readonly StringBuilder sb = new StringBuilder(640);
        string cachedText = string.Empty;
        float nextRefreshTime;
        Rect windowRect = new Rect(12f, 12f, 345f, 440f);

        public string CurrentRunId { get; set; } = "-";
        public float RequestedSpeed { get; set; } = 1f;
        public float AchievedSpeed { get; set; } = 1f;
        public int FixedStepsProcessed { get; set; }
        public System.Action<float> OnSpeedRequested;
        public System.Action OnPauseToggleRequested;
        public System.Action OnRestartSameSeedRequested;
        public System.Action OnTakeoverToggled;
        public System.Action OnStopRequested;

        public void Bind(GameManager gm, ClimbPlaytestAgent playtestAgent, AgentClimbInputSource source, ClimbAgentDebugVisualizer debugVis)
        {
            gameManager = gm;
            agent = playtestAgent;
            inputSource = source;
            visualizer = debugVis;
            nextRefreshTime = 0f;
        }

        void OnGUI()
        {
            if (!visible || agent == null || gameManager == null) return;
            if (Time.unscaledTime >= nextRefreshTime)
            {
                nextRefreshTime = Time.unscaledTime + 0.18f;
                RebuildText();
            }
            windowRect = GUI.Window(87319, windowRect, DrawWindow, "TreeClimb Spectator");
        }

        void DrawWindow(int id)
        {
            GUILayout.Label(cachedText);

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(gameManager.IsPaused ? "Resume" : "Pause"))
                OnPauseToggleRequested?.Invoke();
            if (GUILayout.Button("Same Seed"))
                OnRestartSameSeedRequested?.Invoke();
            if (inputSource != null)
            {
                string takeLabel = inputSource.ManualTakeoverActive ? "Return Bot" : "Take Over";
                if (GUILayout.Button(takeLabel))
                    OnTakeoverToggled?.Invoke();
            }
            if (GUILayout.Button("Stop"))
                OnStopRequested?.Invoke();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            DrawSpeedButton(0.5f);
            DrawSpeedButton(1f);
            DrawSpeedButton(2f);
            DrawSpeedButton(4f);
            DrawSpeedButton(8f);
            if (visualizer != null)
            {
                bool next = GUILayout.Toggle(visualizer.enabledVisualization, "Lines", "Button");
                if (next != visualizer.enabledVisualization) visualizer.SetEnabled(next);
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow();
        }

        void DrawSpeedButton(float s)
        {
            bool active = Mathf.Abs(RequestedSpeed - s) < 0.05f;
            if (GUILayout.Toggle(active, s + "x", "Button") && !active)
                OnSpeedRequested?.Invoke(s);
        }

        void RebuildText()
        {
            sb.Clear();
            var prof = agent.Profile;
            var p = agent.Snapshot.player;
            var eval = agent.Evaluator;
            var sel = eval.SelectedCandidate;

            sb.Append("Agent: ").Append(prof != null ? prof.displayName : "None")
              .Append(" | Mode: ").Append(prof != null ? prof.perceptionMode.ToString() : "-")
              .Append(" | Seed: ").Append(gameManager.platformGenerator != null ? gameManager.platformGenerator.CurrentLayoutSeed : 0).Append('\n');
            sb.Append("Run: ").Append(CurrentRunId)
              .Append(" | Score: ").Append(gameManager.Score)
              .Append(" | MaxY: ").Append(gameManager.MaximumHeight.ToString("F1")).Append('\n');

            string patternName = gameManager.platformGenerator != null ? gameManager.platformGenerator.PatternStats.currentGeneratedPatternName : "-";
            sb.Append("Pattern: ").Append(string.IsNullOrEmpty(patternName) ? "Ordinary" : patternName)
              .Append(" | Practice: ").Append(gameManager.IsPractice ? "YES" : "NO").Append('\n');

            sb.Append("State: ").Append(agent.State).Append(" [").Append(eval.StrategyMode).Append("] (").Append(agent.TimeInState.ToString("F2")).Append("s)\n");
            sb.Append("Plan: Depth ").Append(eval.PlannedRouteLength).Append(" Exp=").Append(eval.LastSearchExpansions)
              .Append(" MPC=").Append(agent.Movement.LastMpcPoliciesEvaluated)
              .Append(" Stag=").Append(eval.StagnationSeconds.ToString("F1")).Append("s\n");
            sb.Append("Pos: (").Append(p.position.x.ToString("F2")).Append(", ").Append(p.position.y.ToString("F2"))
              .Append(") Vel: (").Append(p.velocity.x.ToString("F1")).Append(", ").Append(p.velocity.y.ToString("F1")).Append(")\n");
            sb.Append("Input: ").Append(p.currentInput.ToString("F2"))
              .Append(" | Flight: ").Append(p.isFlying ? p.flightRemaining.ToString("F2") + "s" : "No")
              .Append(" | Freeze: ").Append(p.freezeRemaining > 0f ? p.freezeRemaining.ToString("F1") + "s" : "No").Append('\n');

            if (eval.HasSelectedCandidate)
            {
                sb.Append("Target #").Append(sel.branchId).Append(" (").Append(sel.kind).Append(") Score=")
                  .Append(sel.totalScore.ToString("F2")).Append(" Risk=").Append(sel.hazardRisk.ToString("F2"))
                  .Append(" t=").Append(sel.landingTime.ToString("F2")).Append("s\n");
            }
            else
            {
                sb.Append("Target: NONE | Cands: ").Append(eval.LastEvaluations.Count).Append('\n');
            }
            sb.Append("Reason: ").Append(eval.LastDecisionReason).Append('\n');
            sb.Append("Land=").Append(agent.SuccessfulLandings)
              .Append(" Miss=").Append(agent.MissedTargets)
              .Append(" Stomp=").Append(agent.EnemyStomps)
              .Append(" PU=").Append(agent.PowerupsCollected)
              .Append(" Sw=").Append(eval.TargetSwitchCount).Append('\n');
            sb.Append("Decision=").Append(agent.LastDecisionMs.ToString("F3"))
              .Append("ms | Speed ").Append(AchievedSpeed.ToString("F2")).Append("/").Append(RequestedSpeed.ToString("F1")).Append("x | Steps=").Append(FixedStepsProcessed);

            cachedText = sb.ToString();
        }
    }
}
#endif
