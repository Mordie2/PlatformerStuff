using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TreeClimb
{
    // One world-space emitter per effect. Bursts can overlap and outlive their source.
    [DisallowMultipleComponent, RequireComponent(typeof(GameManager))]
    public sealed class ClimbFeedback : MonoBehaviour
    {
        [Serializable]
        class Flecks
        {
            public ParticleSystem prefab;
            [Range(0f, 3f)] public float intensity = 1f;
            ParticleSystem emitter;
            float fraction;

            public void Burst(Transform owner, Vector2 position, float count)
            {
                Emit(owner, position, Mathf.RoundToInt(count * intensity));
            }

            public void Stream(Transform owner, Vector2 position, float rate, float dt)
            {
                fraction += rate * intensity * Mathf.Min(.06f, dt);
                int count = Mathf.FloorToInt(fraction);
                fraction -= count;
                Emit(owner, position, count);
            }

            void Emit(Transform owner, Vector2 position, int count)
            {
                if (prefab == null || count <= 0) return;
                if (emitter == null)
                {
                    emitter = Instantiate(prefab, owner);
                    var main = emitter.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    var emission = emitter.emission;
                    emission.enabled = false; // Manual bursts only, including for replacement prefabs.
                }
                emitter.transform.position = position;
                if (!emitter.isPlaying) emitter.Play(false);
                emitter.Emit(count);
            }

            public void SetPaused(bool paused)
            {
                if (emitter == null) return;
                if (paused && emitter.isPlaying) emitter.Pause(false);
                else if (!paused && emitter.isPaused) emitter.Play(false);
            }

            public void Clear()
            {
                fraction = 0f;
                if (emitter != null) emitter.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        public bool feedbackEnabled = true;
        [Header("Particles (zero intensity disables an emitter)")]
        [SerializeField] Flecks landing = new Flecks();
        [SerializeField] Flecks splinters = new Flecks(), spring = new Flecks();
        [SerializeField] Flecks rocket = new Flecks(), slipstream = new Flecks(), frost = new Flecks();
        [SerializeField] Flecks stomp = new Flecks(), muzzle = new Flecks();
        [Header("Motion")]
        [SerializeField] SpriteRenderer playerArt;
        [Range(0f, 2f)] public float squashAndStretch = 1f;
        [Min(.05f)] public float animationDuration = .19f;
        public bool bendBranches = true;
        public bool pulseShooters = true;
        [Header("Freeze wave")]
        public bool showFreezeRing = true;
        [SerializeField] Material ringMaterial;
        [Header("Enemy score")]
        public bool showEnemyScore = true;
        [SerializeField] Font scoreFont;
        [Min(.1f)] public float floatingScoreDuration = .64f;
        [Header("Camera")]
        public bool cameraShake = true;
        [Range(0f, .12f), Tooltip("Maximum render offset in world units.")] public float shakeIntensity = .055f;

        GameManager manager;
        Flecks[] emitters;
        Vector3 artScale, branchScale, branchPosition;
        Transform branchArt;
        float branchAnchorY, branchTime, poseTime, poseStrength;
        float waveTime, waveRadius, streamTime, shakeTime, shakeStrength;
        const float WaveDuration = .30f, ShakeDuration = .15f;
        LineRenderer ring;
        readonly TextMesh[] scores = new TextMesh[4];
        readonly float[] scoreAge = new float[4];
        int nextScore;
        bool dirty, viewOffsetApplied;
        internal bool Active => feedbackEnabled && isActiveAndEnabled;

        void Awake()
        {
            manager = GetComponent<GameManager>();
            emitters = new[] { landing, splinters, spring, rocket, slipstream, frost, stomp, muzzle };
            if (playerArt != null)
            {
                Transform root = manager.player.transform;
                if (playerArt.transform == root || !playerArt.transform.IsChildOf(root)) playerArt = null;
                else artScale = playerArt.transform.localScale;
            }
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeRender;
            RenderPipelineManager.endCameraRendering += AfterRender;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeRender;
            RenderPipelineManager.endCameraRendering -= AfterRender;
            ResetFeedback();
        }

        internal void Land(Vector2 point, float impact, Collider2D support, bool springLanding)
        {
            if (!Active) return;
            dirty = true;
            if (!springLanding)
            {
                float weight = Mathf.Clamp01(impact / Mathf.Max(1f, manager.player.bounceSpeed));
                landing.Burst(transform, point, Mathf.Lerp(3f, 6f, weight));
                StartPose(Mathf.Lerp(.7f, 1f, weight));
            }
            if (support.TryGetComponent<PlatformerBreakablePlatform>(out _))
            {
                splinters.Burst(transform, point, 11);
                landing.Burst(transform, point, 3);
            }
            else if (bendBranches && !support.TryGetComponent<PlatformerMovingPlatform>(out _))
            {
                RestoreBranch();
                // Only the prefab's decoration is animated. Pin its authored trunk socket.
                branchArt = support.transform.Find("Branch Art");
                if (branchArt == null) return;
                branchScale = branchArt.localScale;
                branchPosition = branchArt.localPosition;
                branchAnchorY = manager.platformGenerator.branchRoot.y;
                branchTime = animationDuration;
            }
        }

        internal void Spring(Vector2 point)
        {
            if (!Active) return;
            dirty = true;
            spring.Burst(transform, point, 15);
            StartPose(1.75f);
            Shake(.7f);
        }

        internal void RocketStart()
        {
            if (!Active) return;
            dirty = true;
            Vector2 point = manager.player.transform.position;
            rocket.Burst(transform, point + Vector2.down * .36f, 7);
            slipstream.Burst(transform, point + new Vector2(-.36f, .12f), 1);
            slipstream.Burst(transform, point + new Vector2(.36f, .12f), 1);
            Shake(.85f);
        }

        internal void FreezeStart(float radius)
        {
            if (!Active) return;
            dirty = true;
            frost.Burst(transform, manager.player.transform.position, 12);
            if (!showFreezeRing || ringMaterial == null) return;
            if (ring == null)
            {
                var obj = new GameObject("Freeze wave");
                obj.transform.SetParent(transform, false);
                ring = obj.AddComponent<LineRenderer>();
                ring.sharedMaterial = ringMaterial;
                ring.sortingOrder = 1;
                ring.useWorldSpace = false;
                ring.loop = true;
                ring.positionCount = 56;
                for (int i = 0; i < ring.positionCount; i++)
                {
                    float angle = 2f * Mathf.PI * i / ring.positionCount;
                    ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f));
                }
            }
            waveTime = WaveDuration;
            waveRadius = radius;
            ring.enabled = true;
            DrawWave();
        }

        internal void Stomp(Vector2 point, int reward)
        {
            if (!Active) return;
            dirty = true;
            stomp.Burst(transform, point, 11);
            StartPose(.8f);
            Shake(.6f);
            if (!showEnemyScore) return;
            int slot = nextScore;
            nextScore = (nextScore + 1) % scores.Length;
            if (scores[slot] == null)
            {
                var obj = new GameObject("Enemy score");
                obj.transform.SetParent(transform, false);
                var label = obj.AddComponent<TextMesh>();
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.fontSize = 48;
                label.characterSize = .075f;
                var renderer = obj.GetComponent<MeshRenderer>();
                if (scoreFont != null) { label.font = scoreFont; renderer.sharedMaterial = scoreFont.material; }
                renderer.sortingOrder = 8;
                scores[slot] = label;
            }
            var score = scores[slot];
            score.text = "+" + reward;
            score.color = new Color(1f, .94f, .68f);
            score.transform.position = new Vector3(point.x, point.y + .38f, -.1f);
            scoreAge[slot] = 0f;
            score.gameObject.SetActive(true);
        }

        internal void Fire(Vector2 point)
        {
            if (!Active) return;
            dirty = true;
            muzzle.Burst(transform, point, 6);
        }

        void StartPose(float strength)
        {
            poseTime = animationDuration;
            poseStrength = strength;
        }

        internal void Shake(float strength)
        {
            if (!Active || !cameraShake) return;
            dirty = true;
            shakeStrength = strength;
            shakeTime = ShakeDuration;
        }

        void LateUpdate()
        {
            if (!feedbackEnabled) { if (dirty) ResetFeedback(); return; }
            if (manager.IsPaused) return;
            float dt = Time.deltaTime;
            shakeTime = Mathf.Max(0f, shakeTime - dt);
            if (manager.State != PlatformerRunState.Playing) return;
            var player = manager.player;
            Vector2 point = player.transform.position;
            if (player.IsFlying || manager.platformGenerator.FreezeRemaining > 0f)
            {
                dirty = true;
                streamTime += dt;
                if (player.IsFlying)
                {
                    rocket.Stream(transform, point + Vector2.down * .42f, 45f, dt);
                    float side = Mathf.Sin(streamTime * 24f) < 0f ? -.36f : .36f;
                    slipstream.Stream(transform, point + new Vector2(side, .12f), 18f, dt);
                }
                if (manager.platformGenerator.FreezeRemaining > 0f)
                {
                    Vector2 orbit = new Vector2(Mathf.Cos(streamTime * 9f), Mathf.Sin(streamTime * 9f));
                    frost.Stream(transform, point + orbit * .46f, 11f, dt);
                }
            }
            if (poseTime > 0f && playerArt != null)
            {
                poseTime = Mathf.Max(0f, poseTime - dt);
                float t = 1f - poseTime / Mathf.Max(.05f, animationDuration);
                float stretch = (t < .25f ? -.15f * (1f - t * 4f) :
                    .13f * Mathf.Sin(Mathf.PI * (t - .25f) / .75f)) * poseStrength * squashAndStretch;
                playerArt.transform.localScale = Vector3.Scale(artScale, new Vector3(1f / (1f + stretch), 1f + stretch, 1f));
            }
            if (branchArt != null)
            {
                branchTime = Mathf.Max(0f, branchTime - dt);
                float bend = bendBranches ? .12f * Mathf.Sin(Mathf.PI * branchTime / Mathf.Max(.05f, animationDuration)) : 0f;
                branchArt.localScale = Vector3.Scale(branchScale, new Vector3(1f, 1f - bend, 1f));
                branchArt.localPosition = branchPosition + Vector3.up * (branchScale.y * branchAnchorY * bend);
                if (branchTime <= 0f) RestoreBranch();
            }
            if (waveTime > 0f)
            {
                waveTime = Mathf.Max(0f, waveTime - dt);
                DrawWave();
            }
            for (int i = 0; i < scores.Length; i++)
            {
                var label = scores[i];
                if (label == null || !label.gameObject.activeSelf) continue;
                scoreAge[i] += dt;
                float t = Mathf.Clamp01(scoreAge[i] / Mathf.Max(.1f, floatingScoreDuration));
                label.transform.position += Vector3.up * (1.45f * dt);
                label.color = new Color(1f, .94f, .68f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, 1f, t)));
                if (t >= 1f || !showEnemyScore) label.gameObject.SetActive(false);
            }
        }

        void DrawWave()
        {
            float t = 1f - waveTime / WaveDuration;
            ring.enabled = showFreezeRing && waveTime > 0f;
            ring.transform.position = manager.player.transform.position;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(.35f, waveRadius, 1f - (1f - t) * (1f - t));
            ring.startWidth = ring.endWidth = .045f;
            ring.startColor = ring.endColor = new Color(.65f, .93f, 1f, .64f * (1f - t));
        }

        void RestoreBranch()
        {
            if (branchArt == null) return;
            branchArt.localScale = branchScale;
            branchArt.localPosition = branchPosition;
            branchArt = null;
        }

        // URP brackets rendering after gameplay updates. The follow transform never moves.
        void BeforeRender(ScriptableRenderContext context, Camera camera)
        {
            if (!Active || !cameraShake || shakeTime <= 0f || manager.IsPaused || camera != manager.viewCamera) return;
            float t = 1f - shakeTime / ShakeDuration;
            float amplitude = shakeIntensity * shakeStrength * (1f - t);
            Vector3 offset = new Vector3(Mathf.Sin(t * 18f), Mathf.Cos(t * 21f) * .68f) * amplitude;
            camera.worldToCameraMatrix = Matrix4x4.Translate(offset) * camera.worldToCameraMatrix;
            viewOffsetApplied = true;
        }

        void AfterRender(ScriptableRenderContext context, Camera camera)
        {
            if (viewOffsetApplied && camera == manager.viewCamera) RestoreView();
        }

        void RestoreView()
        {
            if (viewOffsetApplied && manager != null && manager.viewCamera != null) manager.viewCamera.ResetWorldToCameraMatrix();
            viewOffsetApplied = false;
        }

        internal void SetPaused(bool paused)
        {
            if (emitters != null) foreach (var effect in emitters) effect.SetPaused(paused);
        }

        internal void ResetFeedback()
        {
            RestoreView();
            RestoreBranch();
            if (dirty && playerArt != null) playerArt.transform.localScale = artScale;
            if (emitters != null) foreach (var effect in emitters) effect.Clear();
            if (ring != null) ring.enabled = false;
            foreach (var score in scores) if (score != null) score.gameObject.SetActive(false);
            poseTime = waveTime = shakeTime = streamTime = 0f;
            dirty = false;
        }
    }
}
