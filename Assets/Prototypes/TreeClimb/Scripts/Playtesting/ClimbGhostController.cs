using System;
using UnityEngine;

namespace TreeClimb
{
    public sealed class ClimbGhostController : MonoBehaviour
    {
        public static ClimbGhostController Instance { get; private set; }
        public static bool SuppressBatchGhostRecording { get; set; }

        GameManager gameManager;
        PlayerController player;
        PlatformGenerator generator;
        SpriteRenderer playerSprite;

        GameObject visualRoot;
        SpriteRenderer ghostRenderer;
        LineRenderer trailRenderer;
        Material trailMaterial;

        const int TrailCapacity = 24;
        readonly Vector3[] trailRing = new Vector3[TrailCapacity];
        readonly Vector3[] trailUpload = new Vector3[TrailCapacity];
        int trailHead;
        int trailCount;
        Vector2 lastVisualPos;
        bool hasLastVisualPos;

        readonly ClimbGhostRecording liveCapture = new ClimbGhostRecording();
        bool captureActive;
        bool eventsBound;
        float captureElapsed;

        ClimbGhostRecording activePlayback;
        float playbackElapsed;
        bool playbackFinished;
        float finishFadeElapsed;
        ClimbGhostSample currentPlaybackSample;
        bool hasCurrentSample;

        public bool IsRecording => captureActive;
        public ClimbGhostRecording ActivePlayback => activePlayback;
        public ClimbGhostSample CurrentPlaybackSample => currentPlaybackSample;
        public bool HasCurrentPlaybackSample => hasCurrentSample;
        public bool IsPlaybackFinished => playbackFinished;
        public float PlaybackElapsed => playbackElapsed;
        public int LiveCaptureSampleCount => liveCapture.samples != null ? liveCapture.samples.Count : 0;

        public GameObject VisualRoot => visualRoot;
        public SpriteRenderer GhostSpriteRenderer => ghostRenderer;
        public LineRenderer TrailLineRenderer => trailRenderer;

        public static ClimbGhostController EnsureOn(GameManager gm)
        {
            if (gm == null) return null;
            var ctrl = gm.GetComponent<ClimbGhostController>();
            if (ctrl == null) ctrl = gm.gameObject.AddComponent<ClimbGhostController>();
            ctrl.Bind(gm);
            return ctrl;
        }

        public void Bind(GameManager gm)
        {
            if (gm == null) return;
            if (gameManager == gm && eventsBound) return;
            UnbindEvents();
            gameManager = gm;
            player = gm.player;
            generator = gm.platformGenerator;
            playerSprite = player != null ? player.GetComponentInChildren<SpriteRenderer>() : null;
            Instance = this;
            BindEvents();
        }

        void BindEvents()
        {
            if (eventsBound || gameManager == null) return;
            gameManager.RunStarted += OnRunStarted;
            gameManager.DeathOccurred += OnDeathOccurred;
            eventsBound = true;
        }

        void UnbindEvents()
        {
            if (!eventsBound || gameManager == null) return;
            gameManager.RunStarted -= OnRunStarted;
            gameManager.DeathOccurred -= OnDeathOccurred;
            eventsBound = false;
        }

        void OnDestroy()
        {
            UnbindEvents();
            DestroyVisuals();
            if (Instance == this) Instance = null;
        }

        void OnRunStarted()
        {
            BeginRunCaptureAndPlayback();
        }

        void OnDeathOccurred(ClimbDeathOrigin origin, Vector2 hazardPos)
        {
            FinalizeRunCapture(origin.ToString());
        }

        public void BeginRunCaptureAndPlayback()
        {
            if (gameManager == null || player == null) return;
            if (playerSprite == null) playerSprite = player.GetComponentInChildren<SpriteRenderer>();

            captureElapsed = 0f;
            playbackElapsed = 0f;
            playbackFinished = false;
            finishFadeElapsed = 0f;
            hasCurrentSample = false;
            trailHead = trailCount = 0;
            hasLastVisualPos = false;

            bool isHuman = player.ExternalInputSource == null;
            bool shouldRecord = !SuppressBatchGhostRecording && (isHuman ? ClimbGhostSettings.RecordHumanRuns : true);
            captureActive = shouldRecord;

            if (captureActive)
            {
                int seed = generator != null ? generator.seed : 0;
                string gpName = gameManager.RunProfile != null ? gameManager.RunProfile.name : "SceneDefault";
                string agentName = isHuman ? "Human" : ResolveExternalAgentName();
                liveCapture.ResetForCapture(
                    isHuman ? ClimbGhostRunOrigin.Human : ClimbGhostRunOrigin.Automated,
                    seed,
                    agentName,
                    gpName);
                CaptureSampleNow(0f);
            }

            RefreshPlaybackSource(false);
        }

        public void FinalizeRunCapture(string reason)
        {
            if (!captureActive || gameManager == null || player == null || player.Body == null) return;
            captureActive = false;

            if (captureElapsed < 0.75f && gameManager.Score <= 0)
                return;

            var finalSample = BuildSample(captureElapsed);
            liveCapture.FinalizeCapture(gameManager.Score, gameManager.MaximumHeight, captureElapsed, reason, in finalSample);
            ClimbGhostStorage.StoreCompletedRun(liveCapture, true);
        }

        public void NotifyExternalRunFinished(string reason)
        {
            FinalizeRunCapture(reason);
        }

        public void RefreshPlaybackSource(bool preserveElapsed = true)
        {
            if (!ClimbGhostSettings.Enabled)
            {
                activePlayback = null;
                SetVisualActive(false);
                return;
            }

            activePlayback = ClimbGhostStorage.GetGhostForSource(ClimbGhostSettings.SourceKind);
            if (!preserveElapsed)
            {
                playbackElapsed = 0f;
                playbackFinished = false;
                finishFadeElapsed = 0f;
                trailHead = trailCount = 0;
                hasLastVisualPos = false;
            }

            if (activePlayback != null && activePlayback.IsValid && gameManager != null && gameManager.State == PlatformerRunState.Playing)
            {
                EnsureVisuals();
                UpdatePlaybackVisual(0f);
            }
            else
            {
                SetVisualActive(false);
            }
        }

        public bool RestartWithGhostSeed()
        {
            if (gameManager == null) return false;
            var ghost = activePlayback ?? ClimbGhostStorage.GetGhostForSource(ClimbGhostSettings.SourceKind);
            if (ghost == null || !ghost.IsValid || ghost.seed == 0) return false;

            ClimbGhostSettings.Enabled = true;
            var baseProfile = gameManager.RunProfile ?? gameManager.gameplayProfile;
            gameManager.SetExternalRunProfile(baseProfile, ghost.seed);
            gameManager.RestartRun();
            return true;
        }

        void FixedUpdate()
        {
            if (gameManager == null || player == null || player.Body == null) return;
            if (gameManager.State != PlatformerRunState.Playing || gameManager.IsPaused) return;

            float dt = Time.fixedDeltaTime;
            if (captureActive)
            {
                captureElapsed += dt;
                if (liveCapture.ShouldCaptureAt(captureElapsed))
                    CaptureSampleNow(captureElapsed);
            }

            if (ClimbGhostSettings.Enabled && activePlayback != null && activePlayback.IsValid)
            {
                playbackElapsed += dt;
                UpdatePlaybackVisual(dt);
            }
            else if (visualRoot != null && visualRoot.activeSelf)
            {
                SetVisualActive(false);
            }
        }

        void Update()
        {
            if (gameManager == null) return;
            bool playing = gameManager.State == PlatformerRunState.Playing;

            if (!ClimbGhostSettings.Enabled || !playing || activePlayback == null || !activePlayback.IsValid)
            {
                if (visualRoot != null && visualRoot.activeSelf)
                    SetVisualActive(false);
            }
        }

        void CaptureSampleNow(float simTime)
        {
            liveCapture.AddSampleBounded(BuildSample(simTime));
        }

        ClimbGhostSample BuildSample(float simTime)
        {
            Vector2 pos = player.Body != null ? player.Body.position : (Vector2)player.transform.position;
            Vector2 vel = player.Body != null ? player.Body.linearVelocity : Vector2.zero;
            byte flags = 0;
            if (player.HasBoost || player.LastBounceSpeed > player.bounceSpeed + 0.5f)
                flags |= (byte)ClimbGhostPowerupFlags.Spring;
            if (generator != null && generator.FreezeRemaining > 0.05f)
                flags |= (byte)ClimbGhostPowerupFlags.Freeze;
            if (player.IsFlying)
                flags |= (byte)ClimbGhostPowerupFlags.Rocket;
            if (player.ProtectedFromEnemies)
                flags |= (byte)ClimbGhostPowerupFlags.Protected;

            sbyte facing = (sbyte)(vel.x < -0.15f ? -1 : vel.x > 0.15f ? 1 : (playerSprite != null && playerSprite.flipX ? -1 : 1));
            return new ClimbGhostSample
            {
                simTime = simTime,
                posX = pos.x,
                posY = pos.y,
                velX = vel.x,
                velY = vel.y,
                facingSign = facing,
                score = gameManager.Score,
                maxAltitude = gameManager.MaximumHeight,
                flags = flags,
                squashY = player.transform.localScale.y
            };
        }

        string ResolveExternalAgentName()
        {
            var agent = gameManager.GetComponent<ClimbPlaytestAgent>();
            if (agent != null && agent.Profile != null)
                return agent.Profile.displayName;
            var runner = FindFirstObjectByType<ClimbSimulationRunner>();
            if (runner != null && runner.Agent != null && runner.Agent.Profile != null)
                return runner.Agent.Profile.displayName;
            return "Automated Agent";
        }

        void EnsureVisuals()
        {
            if (visualRoot != null)
            {
                if (!visualRoot.activeSelf) visualRoot.SetActive(true);
                return;
            }

            // Strictly visual-only root: NO Rigidbody2D, NO Collider2D, NO gameplay scripts.
            visualRoot = new GameObject("TreeClimb_PreviousRunGhost");
            ghostRenderer = visualRoot.AddComponent<SpriteRenderer>();

            if (playerSprite == null && player != null)
                playerSprite = player.GetComponentInChildren<SpriteRenderer>();

            if (playerSprite != null)
            {
                ghostRenderer.sprite = playerSprite.sprite;
                ghostRenderer.sharedMaterial = playerSprite.sharedMaterial;
                ghostRenderer.sortingLayerID = playerSprite.sortingLayerID;
                ghostRenderer.sortingOrder = playerSprite.sortingOrder - 1;
                visualRoot.transform.localScale = playerSprite.transform.lossyScale;
            }
            else
            {
                ghostRenderer.sortingOrder = 1;
            }

            trailRenderer = visualRoot.AddComponent<LineRenderer>();
            trailRenderer.useWorldSpace = true;
            trailRenderer.alignment = LineAlignment.View;
            trailRenderer.numCapVertices = 2;
            trailRenderer.startWidth = 0.08f;
            trailRenderer.endWidth = 0.01f;
            trailRenderer.sortingLayerID = ghostRenderer.sortingLayerID;
            trailRenderer.sortingOrder = ghostRenderer.sortingOrder - 1;
            trailRenderer.positionCount = 0;

            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                trailMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                trailRenderer.sharedMaterial = trailMaterial;
            }
        }

        void SetVisualActive(bool active)
        {
            if (visualRoot != null && visualRoot.activeSelf != active)
                visualRoot.SetActive(active);
        }

        void DestroyVisuals()
        {
            if (visualRoot != null)
            {
                Destroy(visualRoot);
                visualRoot = null;
                ghostRenderer = null;
                trailRenderer = null;
            }
            if (trailMaterial != null)
            {
                Destroy(trailMaterial);
                trailMaterial = null;
            }
        }

        void UpdatePlaybackVisual(float dt)
        {
            if (activePlayback == null || player == null) return;
            EnsureVisuals();

            bool found = activePlayback.EvaluateAt(
                playbackElapsed,
                player.horizontalLimit,
                player.screenWrapping,
                out var sample,
                out bool finished);

            if (!found)
            {
                SetVisualActive(false);
                hasCurrentSample = false;
                return;
            }

            currentPlaybackSample = sample;
            hasCurrentSample = true;

            if (finished)
            {
                playbackFinished = true;
                finishFadeElapsed += dt;
            }

            float fadeAlpha = playbackFinished ? Mathf.Clamp01(1f - finishFadeElapsed / 1.5f) : 1f;
            float baseAlpha = ClimbGhostSettings.Opacity * fadeAlpha;
            if (baseAlpha <= 0.005f)
            {
                SetVisualActive(false);
                return;
            }

            SetVisualActive(true);

            Vector3 baseScale = playerSprite != null ? playerSprite.transform.lossyScale : Vector3.one;
            visualRoot.transform.position = new Vector3(sample.posX, sample.posY, 0.05f);
            float sx = Mathf.Abs(baseScale.x) * (sample.facingSign < 0 ? -1f : 1f);
            float sy = baseScale.y * Mathf.Clamp(sample.squashY > 0.1f ? sample.squashY : 1f, 0.7f, 1.35f);
            visualRoot.transform.localScale = new Vector3(sx, sy, 1f);

            Color tint = new Color(0.45f, 0.88f, 1f, baseAlpha);
            var pFlags = (ClimbGhostPowerupFlags)sample.flags;
            if ((pFlags & ClimbGhostPowerupFlags.Rocket) != 0)
                tint = new Color(1f, 0.78f, 0.35f, baseAlpha);
            else if ((pFlags & ClimbGhostPowerupFlags.Freeze) != 0)
                tint = new Color(0.65f, 0.96f, 1f, baseAlpha);
            else if ((pFlags & ClimbGhostPowerupFlags.Spring) != 0)
                tint = new Color(0.55f, 1f, 0.65f, baseAlpha);

            if (ghostRenderer != null)
            {
                if (playerSprite != null && ghostRenderer.sprite != playerSprite.sprite)
                    ghostRenderer.sprite = playerSprite.sprite;
                ghostRenderer.color = tint;
            }

            UpdateTrail(new Vector2(sample.posX, sample.posY), tint, baseAlpha);
        }

        void UpdateTrail(Vector2 pos, Color tint, float alpha)
        {
            if (trailRenderer == null) return;
            bool show = ClimbGhostSettings.ShowTrail && !playbackFinished;
            trailRenderer.enabled = show;
            if (!show) return;

            if (hasLastVisualPos)
            {
                float dx = Mathf.Abs(pos.x - lastVisualPos.x);
                if (dx > Mathf.Max(2f, player != null ? player.horizontalLimit * 1.1f : 4f))
                {
                    // Screen-wrap jump: reset trail buffer so zero line streaks across screen!
                    trailHead = trailCount = 0;
                }
            }
            lastVisualPos = pos;
            hasLastVisualPos = true;

            Vector3 p3 = new Vector3(pos.x, pos.y, 0.06f);
            int writeIdx = (trailHead + trailCount) % TrailCapacity;
            trailRing[writeIdx] = p3;
            if (trailCount < TrailCapacity) trailCount++;
            else trailHead = (trailHead + 1) % TrailCapacity;

            for (int i = 0; i < trailCount; i++)
                trailUpload[i] = trailRing[(trailHead + i) % TrailCapacity];

            trailRenderer.positionCount = trailCount;
            if (trailCount > 0)
                trailRenderer.SetPositions(trailUpload);

            Color cEnd = new Color(tint.r, tint.g, tint.b, alpha * 0.65f);
            Color cStart = new Color(tint.r, tint.g, tint.b, 0f);
            trailRenderer.startColor = cStart;
            trailRenderer.endColor = cEnd;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void OnGUI()
        {
            if (gameManager == null || gameManager.State != PlatformerRunState.Playing || gameManager.IsPaused) return;
            if (!ClimbGhostSettings.Enabled || !ClimbGhostSettings.ShowScoreComparison || activePlayback == null || !activePlayback.IsValid)
                return;

            string origin = activePlayback.runOrigin == ClimbGhostRunOrigin.Human
                ? "Human Ghost"
                : $"Agent Ghost ({activePlayback.agentProfileName})";

            int ghostScore = hasCurrentSample ? currentPlaybackSample.score : activePlayback.finalScore;
            int deltaScore = gameManager.Score - ghostScore;
            float ghostAlt = hasCurrentSample ? currentPlaybackSample.maxAltitude : activePlayback.maxAltitude;
            float deltaAlt = gameManager.MaximumHeight - ghostAlt;
            int curSeed = generator != null ? generator.seed : 0;
            bool diffSeed = activePlayback.seed != 0 && curSeed != activePlayback.seed;

            string line1 = $"{origin} | {(playbackFinished ? $"Finished ({activePlayback.finalScore:N0})" : $"Ghost: {ghostScore:N0}")}";
            string line2 = $"Delta: {(deltaScore >= 0 ? "+" : "")}{deltaScore:N0} pts | {(deltaAlt >= 0f ? "+" : "")}{deltaAlt:F1}m{(diffSeed ? " [Diff Seed]" : "")}";

            float w = 310f;
            Rect boxRect = new Rect(Screen.width - w - 12f, 12f, w, 46f);
            GUI.Box(boxRect, string.Empty);
            GUI.Label(new Rect(boxRect.x + 8f, boxRect.y + 4f, w - 16f, 20f), line1);
            GUI.Label(new Rect(boxRect.x + 8f, boxRect.y + 22f, w - 16f, 20f), line2);
        }
#endif
    }
}
