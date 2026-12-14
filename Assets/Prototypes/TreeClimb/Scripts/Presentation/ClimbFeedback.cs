using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TreeClimb
{
    /// <summary>
    /// Manages cosmetic gameplay and death presentation feedback: shared world-space
    /// particle emitters, player squash-and-stretch, branch bend deformation, freeze
    /// shockwave ring, pooled floating stomp scores, and render-time camera shake.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(GameManager))]
    public sealed class ClimbFeedback : MonoBehaviour
    {
        // One world-space emitter per effect so overlapping bursts outlive their source.
        [Serializable]
        class Flecks
        {
            [Tooltip("ParticleSystem prefab from Prefabs/VFX/ spawned as a shared world-space emitter.")]
            public ParticleSystem prefab = null;
            [Range(0f, 3f), Tooltip("Particle emission count multiplier (0 disables this effect without removing the prefab).")]
            public float intensity = 1f;
            ParticleSystem emitter;
            float fractionalCount;

            public void Burst(Transform owner, Vector2 position, float count, float qualityScale, bool unscaled = false)
            {
                Emit(owner, position, Mathf.RoundToInt(count * intensity * qualityScale), unscaled);
            }

            public void Stream(Transform owner, Vector2 position, float rate, float deltaTime, float qualityScale)
            {
                fractionalCount += rate * intensity * qualityScale * Mathf.Min(.06f, deltaTime);
                int count = Mathf.FloorToInt(fractionalCount);
                fractionalCount -= count;
                Emit(owner, position, count, false);
            }

            void Emit(Transform owner, Vector2 position, int count, bool unscaled)
            {
                if (prefab == null || count <= 0)
                {
                    return;
                }

                using (ClimbProfilerMarkers.FeedbackEmit.Auto())
                {
                    if (emitter == null)
                    {
                        emitter = Instantiate(prefab, owner);

                        ParticleSystem.MainModule main = emitter.main;
                        main.simulationSpace = ParticleSystemSimulationSpace.World;
                        main.useUnscaledTime = unscaled;

                        // Manual bursts only, including for replacement prefabs.
                        ParticleSystem.EmissionModule emission = emitter.emission;
                        emission.enabled = false;
                    }
                    else
                    {
                        ParticleSystem.MainModule main = emitter.main;

                        if (main.useUnscaledTime != unscaled)
                        {
                            main.useUnscaledTime = unscaled;
                        }
                    }

                    emitter.transform.position = position;

                    if (!emitter.isPlaying)
                    {
                        emitter.Play(false);
                    }

                    emitter.Emit(count);
                }
            }

            public void SetPaused(bool paused)
            {
                if (emitter == null)
                {
                    return;
                }

                if (paused && emitter.isPlaying)
                {
                    emitter.Pause(false);
                }
                else if (!paused && emitter.isPaused)
                {
                    emitter.Play(false);
                }
            }

            public void Clear()
            {
                fractionalCount = 0f;

                if (emitter != null)
                {
                    emitter.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        public bool feedbackEnabled = true;
        [Header("Particles (zero intensity disables an emitter)")]
        [SerializeField] Flecks landing = new Flecks();
        [SerializeField] Flecks splinters = new Flecks();
        [SerializeField] Flecks spring = new Flecks();
        [SerializeField] Flecks rocket = new Flecks();
        [SerializeField] Flecks slipstream = new Flecks();
        [SerializeField] Flecks frost = new Flecks();
        [SerializeField] Flecks stomp = new Flecks();
        [SerializeField] Flecks muzzle = new Flecks();
        [Header("Death Presentation Particles (Unscaled Time)")]
        [Tooltip("Optional unscaled particle burst for BeeSting deaths (Prefabs/VFX/DeathBeeSting.prefab).")]
        [SerializeField] Flecks deathBee = new Flecks();
        [Tooltip("Optional unscaled particle burst for Wasp contact/projectile deaths (Prefabs/VFX/DeathWaspBurst.prefab).")]
        [SerializeField] Flecks deathWasp = new Flecks();
        [Tooltip("Optional unscaled particle burst for lethal Caterpillar deaths (Prefabs/VFX/DeathCaterpillarLeaves.prefab).")]
        [SerializeField] Flecks deathCaterpillar = new Flecks();
        [Tooltip("Optional unscaled particle burst for Fall deaths (Prefabs/VFX/DeathFallLeaves.prefab).")]
        [SerializeField] Flecks deathFallLeaves = new Flecks();
        [Header("Visual Motion & Squash/Stretch")]
        [Tooltip("Child SpriteRenderer of the Player used for cosmetic squash-and-stretch (never alters collider).")]
        [SerializeField] SpriteRenderer playerArt;
        [Range(0f, 2f), Tooltip("Strength of cosmetic squash-and-stretch on bounce and landing (0 disables).")]
        public float squashAndStretch = 1f;
        [Min(.05f), Tooltip("Duration in seconds of each squash-and-stretch bounce animation.")]
        public float animationDuration = .19f;
        [Tooltip("Cosmetically flexes branch sprites downward when the player lands.")]
        public bool bendBranches = true;
        [Tooltip("Pulses shooting enemies visually before they fire.")]
        public bool pulseShooters = true;
        [Header("Freeze Wave Visual")]
        public bool showFreezeRing = true;
        [Tooltip("Material used by the expanding Freeze shockwave ring.")]
        [SerializeField] Material ringMaterial;
        [Header("Floating Enemy Score")]
        public bool showEnemyScore = true;
        [Tooltip("Font used for floating +50/+100 stomp score popups (Art/UI/Nunito-ExtraBold.ttf).")]
        [SerializeField] Font scoreFont;
        [Min(.1f), Tooltip("Lifetime in seconds of floating score popups.")]
        public float floatingScoreDuration = .64f;
        [Header("Camera Feedback")]
        public bool cameraShake = true;
        [Range(0f, .12f), Tooltip("Maximum render offset in world units.")] public float shakeIntensity = .055f;

        GameManager manager;
        Flecks[] gameplayEmitters;
        Flecks[] deathEmitters;
        Vector3 artScale, branchScale, branchPosition;
        Transform branchArt;
        float branchAnchorY, branchTime, poseTime, poseStrength, deathPoseTime;
        float waveTime, waveRadius, streamTime, shakeTime, shakeStrength;
        const float WaveDuration = .30f, ShakeDuration = .18f, DeathPoseDuration = .26f;
        LineRenderer ring;
        readonly TextMesh[] scores = new TextMesh[4];
        readonly float[] scoreAge = new float[4];
        readonly Dictionary<int, string> scoreTextCache = new Dictionary<int, string>(8)
        {
            { 25, "+25" },
            { 50, "+50" },
            { 100, "+100" }
        };
        int nextScore;
        bool dirty, viewOffsetApplied;
        internal bool Active => feedbackEnabled && isActiveAndEnabled;
        internal Material RingMaterial => ringMaterial;
        static float QualityParticleScale => ClimbQualitySettings.CurrentConfig.particleMultiplier;
        static bool QualityBranchBend => ClimbQualitySettings.CurrentConfig.allowBranchBend;

        void Awake()
        {
            manager = GetComponent<GameManager>();
            gameplayEmitters = new[] { landing, splinters, spring, rocket, slipstream, frost, stomp, muzzle };
            deathEmitters = new[] { deathBee, deathWasp, deathCaterpillar, deathFallLeaves };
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
            bool isBreakable = support != null && support.TryGetComponent<PlatformerBreakablePlatform>(out _);
            ClimbAudioEvents.RaiseLand(point, impact, isBreakable);
            if (!Active) return;
            dirty = true;
            float qualityScale = QualityParticleScale;
            if (!springLanding)
            {
                float impactWeight = Mathf.Clamp01(impact / Mathf.Max(1f, manager.player.bounceSpeed));
                landing.Burst(transform, point, Mathf.Lerp(3f, 6f, impactWeight), qualityScale);
                StartPose(Mathf.Lerp(.7f, 1f, impactWeight));
            }
            if (isBreakable)
            {
                splinters.Burst(transform, point, 11, qualityScale);
                landing.Burst(transform, point, 3, qualityScale);
            }
            else if (bendBranches && QualityBranchBend && support != null && !support.TryGetComponent<PlatformerMovingPlatform>(out _))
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
            ClimbAudioEvents.RaiseSpring(point);
            if (!Active) return;
            dirty = true;
            spring.Burst(transform, point, 15, QualityParticleScale);
            StartPose(1.75f);
            Shake(.7f);
        }

        internal void RocketStart()
        {
            Vector2 point = manager != null && manager.player != null ? (Vector2)manager.player.transform.position : Vector2.zero;
            ClimbAudioEvents.RaiseRocketStart(point);
            if (!Active) return;
            dirty = true;
            float qScale = QualityParticleScale;
            rocket.Burst(transform, point + Vector2.down * .36f, 7, qScale);
            slipstream.Burst(transform, point + new Vector2(-.36f, .12f), 1, qScale);
            slipstream.Burst(transform, point + new Vector2(.36f, .12f), 1, qScale);
            Shake(.85f);
        }

        internal void FreezeStart(float radius)
        {
            Vector2 pos = manager != null && manager.player != null ? (Vector2)manager.player.transform.position : Vector2.zero;
            ClimbAudioEvents.RaiseFreezeStart(pos, radius);
            if (!Active) return;
            dirty = true;
            frost.Burst(transform, pos, 12, QualityParticleScale);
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
            stomp.Burst(transform, point, 11, QualityParticleScale);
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
            if (!scoreTextCache.TryGetValue(reward, out string cachedText))
            {
                cachedText = "+" + reward;
                scoreTextCache[reward] = cachedText;
            }
            score.text = cachedText;
            score.color = new Color(1f, .94f, .68f);
            score.transform.position = new Vector3(point.x, point.y + .38f, -.1f);
            scoreAge[slot] = 0f;
            score.gameObject.SetActive(true);
        }

        internal void Fire(Vector2 point)
        {
            ClimbAudioEvents.RaiseProjectileFired(point);
            if (!Active) return;
            dirty = true;
            muzzle.Burst(transform, point, 6, QualityParticleScale);
        }

        internal void PlayDeathImpact(in ClimbDeathContext deathContext, bool reducedMotion, bool playEnemyParticles, bool playFallParticles)
        {
            if (!Active) return;
            dirty = true;
            float qualityScale = QualityParticleScale;
            if (deathContext.IsEnemyDeath)
            {
                if (playEnemyParticles)
                {
                    Vector2 offset = (deathContext.impactPosition - deathContext.focusPosition).sqrMagnitude > 0.001f
                        ? (deathContext.impactPosition - deathContext.focusPosition).normalized * 0.14f
                        : Vector2.zero;
                    EmitEnemyBurst(deathContext.reason, deathContext.impactPosition + offset, 12, qualityScale);
                }
                if (!reducedMotion && playerArt != null)
                    deathPoseTime = DeathPoseDuration;
            }
            else if (playFallParticles)
            {
                if (deathContext.reason == ClimbDeathReason.BreakableBranchFall && deathContext.hasConsumedBreakable)
                    splinters.Burst(transform, deathContext.consumedBreakablePosition, 8, qualityScale, true);
                deathFallLeaves.Burst(transform, deathContext.impactPosition, 8, qualityScale, true);
            }
        }

        internal void PlayDeathRevealAccent(in ClimbDeathContext deathContext, bool playEnemyParticles)
        {
            if (!Active || !playEnemyParticles || !deathContext.IsEnemyDeath) return;
            dirty = true;
            EmitEnemyBurst(deathContext.reason, deathContext.focusPosition, 16, QualityParticleScale);
        }

        void EmitEnemyBurst(ClimbDeathReason reason, Vector2 point, int baseCount, float qualityScale)
        {
            switch (reason)
            {
                case ClimbDeathReason.BeeSting:
                    deathBee.Burst(transform, point, baseCount, qualityScale, true);
                    break;
                case ClimbDeathReason.WaspContact:
                case ClimbDeathReason.WaspProjectile:
                    deathWasp.Burst(transform, point, baseCount, qualityScale, true);
                    break;
                case ClimbDeathReason.LethalCaterpillar:
                    deathCaterpillar.Burst(transform, point, baseCount, qualityScale, true);
                    break;
                default:
                    deathFallLeaves.Burst(transform, point, baseCount, qualityScale, true);
                    break;
            }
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
            if (!feedbackEnabled)
            {
                if (dirty)
                {
                    ResetFeedback();
                }

                return;
            }

            if (manager.IsPaused)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            float unscaledDeltaTime = Time.unscaledDeltaTime;

            float shakeDelta = manager.IsDeathCinematicActive ? unscaledDeltaTime : deltaTime;
            shakeTime = Mathf.Max(0f, shakeTime - shakeDelta);


            // Death recoil squash animation (runs in unscaled time during death cinematic)

            if (manager.IsDeathCinematicActive && deathPoseTime > 0f && playerArt != null)
            {
                deathPoseTime = Mathf.Max(0f, deathPoseTime - unscaledDeltaTime);

                float progress = 1f - deathPoseTime / DeathPoseDuration;
                float recoil = -.24f * Mathf.Sin(Mathf.PI * (1f - progress)) * squashAndStretch;
                Vector3 scaleMultiplier = new Vector3(1f / (1f + recoil), 1f + recoil, 1f);

                playerArt.transform.localScale = Vector3.Scale(artScale, scaleMultiplier);

                if (deathPoseTime <= 0f)
                {
                    playerArt.transform.localScale = artScale;
                }
            }

            if (manager.State != PlatformerRunState.Playing)
            {
                return;
            }

            PlayerController player = manager.player;
            bool isStreaming = player.IsFlying || manager.platformGenerator.FreezeRemaining > 0f;

            bool nothingActive =
                !dirty &&
                !isStreaming &&
                poseTime <= 0f &&
                branchArt == null &&
                waveTime <= 0f &&
                shakeTime <= 0f;

            if (nothingActive)
            {
                return;
            }

            using (ClimbProfilerMarkers.FeedbackUpdate.Auto())
            {
                Vector2 playerPosition = player.transform.position;


                // Continuous flight and freeze particle streams

                if (isStreaming)
                {
                    dirty = true;
                    streamTime += deltaTime;

                    float qualityScale = QualityParticleScale;

                    if (player.IsFlying)
                    {
                        rocket.Stream(transform, playerPosition + Vector2.down * .42f, 45f, deltaTime, qualityScale);

                        float sideOffset = Mathf.Sin(streamTime * 24f) < 0f ? -.36f : .36f;
                        slipstream.Stream(transform, playerPosition + new Vector2(sideOffset, .12f), 18f, deltaTime, qualityScale);
                    }

                    if (manager.platformGenerator.FreezeRemaining > 0f)
                    {
                        Vector2 orbit = new Vector2(Mathf.Cos(streamTime * 9f), Mathf.Sin(streamTime * 9f));
                        frost.Stream(transform, playerPosition + orbit * .46f, 11f, deltaTime, qualityScale);
                    }
                }


                // Player bounce squash-and-stretch

                if (poseTime > 0f && playerArt != null)
                {
                    poseTime = Mathf.Max(0f, poseTime - deltaTime);

                    float safeDuration = Mathf.Max(.05f, animationDuration);
                    float progress = 1f - poseTime / safeDuration;

                    float curveValue;

                    if (progress < .25f)
                    {
                        curveValue = -.15f * (1f - progress * 4f);
                    }
                    else
                    {
                        curveValue = .13f * Mathf.Sin(Mathf.PI * (progress - .25f) / .75f);
                    }

                    float stretch = curveValue * poseStrength * squashAndStretch;
                    Vector3 scaleMultiplier = new Vector3(1f / (1f + stretch), 1f + stretch, 1f);

                    playerArt.transform.localScale = Vector3.Scale(artScale, scaleMultiplier);
                }


                // Branch landing flex

                if (branchArt != null)
                {
                    branchTime = Mathf.Max(0f, branchTime - deltaTime);

                    float safeDuration = Mathf.Max(.05f, animationDuration);
                    float bend = bendBranches
                        ? .12f * Mathf.Sin(Mathf.PI * branchTime / safeDuration)
                        : 0f;

                    branchArt.localScale = Vector3.Scale(branchScale, new Vector3(1f, 1f - bend, 1f));
                    branchArt.localPosition = branchPosition + Vector3.up * (branchScale.y * branchAnchorY * bend);

                    if (branchTime <= 0f)
                    {
                        RestoreBranch();
                    }
                }


                // Freeze shockwave ring

                if (waveTime > 0f)
                {
                    waveTime = Mathf.Max(0f, waveTime - deltaTime);
                    DrawWave();
                }


                // Floating enemy stomp score popups

                for (int i = 0; i < scores.Length; i++)
                {
                    TextMesh label = scores[i];

                    if (label == null || !label.gameObject.activeSelf)
                    {
                        continue;
                    }

                    scoreAge[i] += deltaTime;

                    float safeLifetime = Mathf.Max(.1f, floatingScoreDuration);
                    float progress = Mathf.Clamp01(scoreAge[i] / safeLifetime);
                    float alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, 1f, progress));

                    label.transform.position += Vector3.up * (1.45f * deltaTime);
                    label.color = new Color(1f, .94f, .68f, alpha);

                    if (progress >= 1f || !showEnemyScore)
                    {
                        label.gameObject.SetActive(false);
                    }
                }
            }
        }

        void DrawWave()
        {
            float progress = 1f - waveTime / WaveDuration;
            ring.enabled = showFreezeRing && waveTime > 0f;
            ring.transform.position = manager.player.transform.position;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(.35f, waveRadius, 1f - (1f - progress) * (1f - progress));
            ring.startWidth = ring.endWidth = .045f;
            ring.startColor = ring.endColor = new Color(.65f, .93f, 1f, .64f * (1f - progress));
        }

        void RestoreBranch()
        {
            if (branchArt == null) return;
            branchArt.localScale = branchScale;
            branchArt.localPosition = branchPosition;
            branchArt = null;
        }

        // Apply camera shake only to the render view matrix during URP rendering so the
        // camera transform and gameplay follow math remain completely unaffected.
        void BeforeRender(ScriptableRenderContext context, Camera camera)
        {
            if (!Active || !cameraShake || shakeTime <= 0f || manager.IsPaused || camera != manager.viewCamera) return;
            float progress = 1f - shakeTime / ShakeDuration;
            float amplitude = shakeIntensity * shakeStrength * (1f - progress);
            Vector3 offset = new Vector3(Mathf.Sin(progress * 18f), Mathf.Cos(progress * 21f) * .68f) * amplitude;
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
            if (gameplayEmitters != null) foreach (var effect in gameplayEmitters) effect.SetPaused(paused);
            if (deathEmitters != null) foreach (var effect in deathEmitters) effect.SetPaused(paused);
        }

        internal void StopGameplayEffects()
        {
            RestoreBranch();
            if (gameplayEmitters != null) foreach (var effect in gameplayEmitters) effect.Clear();
            if (ring != null) ring.enabled = false;
            foreach (var score in scores) if (score != null) score.gameObject.SetActive(false);
            poseTime = waveTime = streamTime = 0f;
            if (deathPoseTime <= 0f && dirty && playerArt != null) playerArt.transform.localScale = artScale;
        }

        internal void ClearDeathEffects()
        {
            RestoreView();
            deathPoseTime = shakeTime = 0f;
            if (deathEmitters != null) foreach (var effect in deathEmitters) effect.Clear();
            if (dirty && playerArt != null) playerArt.transform.localScale = artScale;
        }

        internal void ResetFeedback()
        {
            StopGameplayEffects();
            ClearDeathEffects();
            dirty = false;
        }
    }
}
