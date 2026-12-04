#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.Rendering;

namespace TreeClimb
{
    public sealed class ClimbAgentDebugVisualizer : MonoBehaviour
    {
        public bool enabledVisualization = false;
        public bool drawInGameView = true;
        public bool showSelectedTarget = true;
        public bool showCandidates = true;
        public bool showRejected = false;
        public bool showPredictedTrajectory = true;
        public bool showActualTrail = true;
        public bool showLandingInterval = true;
        public bool showHazards = true;
        public bool showProjectiles = true;
        public bool showMovingPrediction = true;
        public bool showWrapPath = true;
        public bool showPerceptionBounds = false;

        ClimbPlaytestAgent agent;
        Material lineMaterial;
        bool pipelineSubscribed;

        public void Bind(ClimbPlaytestAgent targetAgent)
        {
            agent = targetAgent;
            if (agent != null) agent.BuildVisualTrajectory = enabledVisualization && showPredictedTrajectory;
        }

        public void SetEnabled(bool active)
        {
            enabledVisualization = active;
            if (agent != null) agent.BuildVisualTrajectory = active && showPredictedTrajectory;
            SyncPipelineSubscription();
        }

        void OnEnable() => SyncPipelineSubscription();

        void OnDisable()
        {
            if (pipelineSubscribed)
            {
                RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
                pipelineSubscribed = false;
            }
            if (lineMaterial != null)
            {
                Destroy(lineMaterial);
                lineMaterial = null;
            }
        }

        public void SyncPipelineSubscription()
        {
            bool want = isActiveAndEnabled && enabledVisualization && drawInGameView;
            if (want == pipelineSubscribed) return;
            if (want) RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            else RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            pipelineSubscribed = want;
        }

        void Update()
        {
            if (agent != null)
                agent.BuildVisualTrajectory = enabledVisualization && showPredictedTrajectory;
            SyncPipelineSubscription();
        }

        void EnsureMaterial()
        {
            if (lineMaterial != null) return;
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return;
            lineMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            lineMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            lineMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            lineMaterial.SetInt("_Cull", (int)CullMode.Off);
            lineMaterial.SetInt("_ZWrite", 0);
        }

        void OnEndCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            if (!enabledVisualization || !drawInGameView || agent == null || cam == null) return;
            if (cam.cameraType != CameraType.Game) return;
            EnsureMaterial();
            if (lineMaterial == null) return;

            GL.PushMatrix();
            lineMaterial.SetPass(0);
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview = cam.worldToCameraMatrix;
            GL.Begin(GL.LINES);
            DrawVisualLinesGL();
            GL.End();
            GL.PopMatrix();
        }

        void DrawVisualLinesGL()
        {
            var snap = agent.Snapshot;
            var evals = agent.Evaluator.LastEvaluations;
            var selected = agent.Evaluator.SelectedCandidate;
            bool hasSelected = agent.Evaluator.HasSelectedCandidate;

            if (showPerceptionBounds)
            {
                float hw = snap.player.horizontalLimit;
                DrawRectGL(new Vector2(-hw, snap.perceptionMinY), new Vector2(hw, snap.perceptionMaxY), new Color(0.75f, 0.75f, 0.85f, 0.35f));
            }

            for (int i = 0; i < evals.Count; i++)
            {
                var e = evals[i];
                bool isSel = hasSelected && e.branchId == selected.branchId;
                if (isSel && !showSelectedTarget) continue;
                if (!isSel && e.isReachable && !showCandidates) continue;
                if (!e.isReachable && !showRejected) continue;

                Color c = isSel ? new Color(0.25f, 0.65f, 1f, 0.95f) :
                    !e.isReachable ? new Color(0.55f, 0.55f, 0.55f, 0.45f) :
                    e.hazardRisk >= 0.4f ? new Color(1f, 0.25f, 0.25f, 0.85f) :
                    e.kind == PlannedPlatformKind.Moving ? new Color(1f, 0.85f, 0.2f, 0.85f) :
                    new Color(0.25f, 0.92f, 0.4f, 0.75f);

                DrawBoxGL(e.position, new Vector2(e.width, 0.34f), c);

                if (showLandingInterval && (isSel || e.isReachable))
                {
                    Color lc = isSel ? Color.cyan : new Color(0.3f, 0.9f, 0.5f, 0.55f);
                    DrawLineGL(new Vector2(e.safeMinX, e.topY + 0.05f), new Vector2(e.safeMaxX, e.topY + 0.05f), lc);
                    if (isSel)
                        DrawCrossGL(new Vector2(e.aimX, e.topY + 0.08f), 0.14f, Color.white);
                }
            }

            if (showMovingPrediction)
            {
                for (int i = 0; i < snap.platforms.Count; i++)
                {
                    var p = snap.platforms[i];
                    if (p.kind != PlannedPlatformKind.Moving || p.mover == null) continue;
                    Vector2 pred = p.mover.PredictPositionAfter(hasSelected ? Mathf.Clamp(selected.landingTime, 0.1f, 0.8f) : 0.35f);
                    DrawLineGL(p.position, pred, new Color(1f, 0.8f, 0.2f, 0.75f));
                    DrawBoxGL(pred, new Vector2(p.width, 0.28f), new Color(1f, 0.8f, 0.2f, 0.55f));
                }
            }

            if (showHazards)
            {
                for (int i = 0; i < snap.enemies.Count; i++)
                {
                    var en = snap.enemies[i];
                    Color ec = en.isFrozen ? new Color(0.45f, 0.85f, 1f, 0.65f) : new Color(1f, 0.22f, 0.22f, 0.85f);
                    DrawBoxGL(en.position, en.extents * 2f + new Vector2(0.16f, 0.16f), ec);
                }
            }

            if (showProjectiles)
            {
                for (int i = 0; i < snap.projectiles.Count; i++)
                {
                    var pr = snap.projectiles[i];
                    DrawLineGL(pr.position, pr.position + pr.velocity * 0.6f, new Color(1f, 0.45f, 0.15f, 0.9f));
                    DrawCrossGL(pr.position, Mathf.Max(0.12f, pr.radius), Color.red);
                }
            }

            if (showPredictedTrajectory && agent.Predictor.hasSelectedArc)
            {
                var pts = agent.Predictor.selectedArcPoints;
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    if (Mathf.Abs(pts[i + 1].x - pts[i].x) > snap.player.horizontalLimit * 1.1f)
                    {
                        if (showWrapPath)
                            DrawCrossGL(pts[i], 0.12f, Color.magenta);
                        continue;
                    }
                    DrawLineGL(pts[i], pts[i + 1], new Color(0.35f, 0.85f, 1f, 0.95f));
                }

                // Desired exit velocity vector & multi-step beam route (Steps 2..N speculative)
                if (hasSelected && Mathf.Abs(selected.desiredExitVx) > 0.25f)
                {
                    Vector2 landAnchor = new Vector2(selected.aimX, selected.topY + 0.1f);
                    Vector2 exitEnd = landAnchor + new Vector2(Mathf.Clamp(selected.desiredExitVx * 0.14f, -1.2f, 1.2f), 0.35f);
                    DrawLineGL(landAnchor, exitEnd, Color.yellow);
                }

                int routeLen = agent.Evaluator.PlannedRouteLength;
                if (routeLen >= 2)
                {
                    for (int s = 0; s < routeLen - 1; s++)
                    {
                        var aStep = agent.Evaluator.GetPlannedStep(s);
                        var bStep = agent.Evaluator.GetPlannedStep(s + 1);
                        Vector2 pA = new Vector2(aStep.aimX, aStep.topY + 0.08f);
                        Vector2 pB = new Vector2(bStep.aimX, bStep.topY + 0.08f);
                        if (Mathf.Abs(pB.x - pA.x) <= snap.player.horizontalLimit * 1.1f)
                            DrawLineGL(pA, pB, new Color(0.95f, 0.35f, 0.95f, 0.65f));
                        DrawCrossGL(pB, 0.11f, new Color(0.95f, 0.35f, 0.95f, 0.85f));
                    }
                }
            }

            if (showActualTrail && agent.TrailCount > 1)
            {
                for (int i = 0; i < agent.TrailCount - 1; i++)
                {
                    Vector2 a = agent.GetTrailPoint(i);
                    Vector2 b = agent.GetTrailPoint(i + 1);
                    if (Mathf.Abs(b.x - a.x) > snap.player.horizontalLimit * 1.1f) continue;
                    DrawLineGL(a, b, new Color(0.95f, 0.95f, 0.35f, 0.7f));
                }
            }
        }

        static void DrawLineGL(Vector2 a, Vector2 b, Color c)
        {
            GL.Color(c);
            GL.Vertex3(a.x, a.y, 0f);
            GL.Vertex3(b.x, b.y, 0f);
        }

        static void DrawBoxGL(Vector2 center, Vector2 size, Color c)
        {
            Vector2 ext = size * 0.5f;
            DrawRectGL(center - ext, center + ext, c);
        }

        static void DrawRectGL(Vector2 min, Vector2 max, Color c)
        {
            DrawLineGL(new Vector2(min.x, min.y), new Vector2(max.x, min.y), c);
            DrawLineGL(new Vector2(max.x, min.y), new Vector2(max.x, max.y), c);
            DrawLineGL(new Vector2(max.x, max.y), new Vector2(min.x, max.y), c);
            DrawLineGL(new Vector2(min.x, max.y), new Vector2(min.x, min.y), c);
        }

        static void DrawCrossGL(Vector2 c, float r, Color col)
        {
            DrawLineGL(c + new Vector2(-r, -r), c + new Vector2(r, r), col);
            DrawLineGL(c + new Vector2(-r, r), c + new Vector2(r, -r), col);
        }

        void OnDrawGizmos()
        {
            if (!enabledVisualization || agent == null) return;
            var snap = agent.Snapshot;
            var evals = agent.Evaluator.LastEvaluations;
            var selected = agent.Evaluator.SelectedCandidate;
            bool hasSel = agent.Evaluator.HasSelectedCandidate;

            for (int i = 0; i < evals.Count; i++)
            {
                var e = evals[i];
                bool isSel = hasSel && e.branchId == selected.branchId;
                if (isSel && !showSelectedTarget) continue;
                if (!isSel && e.isReachable && !showCandidates) continue;
                if (!e.isReachable && !showRejected) continue;
                Gizmos.color = isSel ? Color.blue : !e.isReachable ? Color.gray : e.hazardRisk >= 0.4f ? Color.red : Color.green;
                Gizmos.DrawWireCube(e.position, new Vector3(e.width, 0.34f, 0f));
            }

            if (showPredictedTrajectory && agent.Predictor.hasSelectedArc)
            {
                Gizmos.color = Color.cyan;
                var pts = agent.Predictor.selectedArcPoints;
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    if (Mathf.Abs(pts[i + 1].x - pts[i].x) <= snap.player.horizontalLimit * 1.1f)
                        Gizmos.DrawLine(pts[i], pts[i + 1]);
                }
            }
        }
    }
}
#endif
