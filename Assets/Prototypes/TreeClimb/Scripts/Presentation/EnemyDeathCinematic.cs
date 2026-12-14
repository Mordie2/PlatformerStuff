using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TreeClimb
{
    /// <summary>
    /// Runs the 4-phase unscaled-time death presentation sequence (Impact -> Enemy Reveal ->
    /// Close-up & Cause Banner -> Results Transition) without modifying Time.timeScale.
    /// Automatically bypassed in automated/batch/replay runs unless explicitly enabled.
    /// </summary>
    [Serializable]
    public sealed class EnemyDeathCinematic
    {
        public bool enabled = true;
        public bool previewInLiveSpectator;
        [Tooltip("Open the score screen immediately and suppress the death shake.")]
        public bool reducedMotion;
        [Min(0f)] public float impactFreeze = .08f;
        [Min(0f)] public float zoomDuration = .55f;
        [Range(.15f, 1f), Tooltip("Fraction of the original orthographic size at full zoom.")]
        public float closeUpSize = .5f;
        [Min(0f)] public float closeUpHold = .45f;
        [Min(0f)] public float scoreTransition = .22f;
        [Range(0f, 1f)] public float shakeIntensity = .65f;
        [Range(0f, 1f)] public float darkening = .18f;
        public bool allowSkipping = true;
        [Min(0f)] public float minimumSkipDelay = .18f;

        [Header("Contextual Presentation")]
        [Tooltip("Optionally play a brief sequence for non-enemy falls. Disabled by default so falling opens results immediately.")]
        public bool presentFallCinematic;
        public bool showCauseText = true;
        public bool showFocusAccent = true;
        public bool animateKillerCosmetic = true;
        public bool playEnemyParticles = true;
        public bool playFallParticles = true;
        [Range(0f, .5f)] public float edgeFlashAlpha = .22f;
        [Range(.25f, 2f)] public float focusAccentScale = 1f;
        [Range(0f, 2f)] public float cosmeticAnimationIntensity = 1f;

        internal bool forcePresentInHeadlessForTest;
        internal bool Active { get; private set; }
        internal Vector2 FocusPoint { get; private set; }
        internal bool FocusReached { get; private set; }
        internal bool CauseRevealed { get; private set; }
        internal ClimbDeathContext ActiveContext => context;
        internal string DisplayedCauseText => causeLabel != null && causeBanner != null && causeBanner.activeSelf ? causeLabel.text : string.Empty;
        internal bool IsHighlightActive => focusRing != null && focusRing.enabled;
        internal float Elapsed => elapsed;

        float elapsed;
        ClimbDeathContext context;
        SpriteRenderer portrait;
        Vector3 portraitBasePos, portraitBaseScale;
        Color portraitBaseColor;
        bool hasPortrait;
        Image shade;
        Image flashOverlay;
        GameObject causeBanner;
        CanvasGroup causeCanvasGroup;
        Image causeBackdrop;
        Text causeLabel;
        LineRenderer focusRing;
        LineRenderer shotLine;
        Color scoreBackdrop;
        Material accentMaterial;
        bool revealAccentPlayed;
        bool skipRequested;

        internal void RequestSkip()
        {
            if (Active && allowSkipping && elapsed >= minimumSkipDelay)
                skipRequested = true;
        }

        internal static bool IsEnemyDeath(ClimbDeathOrigin origin) =>
            origin == ClimbDeathOrigin.StaticEnemy || origin == ClimbDeathOrigin.MovingEnemy ||
            origin == ClimbDeathOrigin.ShootingEnemy || origin == ClimbDeathOrigin.Projectile;

        internal bool CanPresent(ClimbDeathOrigin origin, bool automated, bool liveSpectator, bool headless)
        {
            bool eligibleOrigin = IsEnemyDeath(origin) || (presentFallCinematic && origin == ClimbDeathOrigin.Fall);
            bool allowHeadless = !headless || forcePresentInHeadlessForTest;
            return enabled && !reducedMotion && eligibleOrigin && allowHeadless &&
                (!automated || (liveSpectator && previewInLiveSpectator));
        }

        // Preserve overload signature compatibility.
        internal bool CanPresent(bool automated, bool liveSpectator, bool headless) =>
            CanPresent(ClimbDeathOrigin.MovingEnemy, automated, liveSpectator, headless);

        internal void Begin(GameManager game, CameraController follow, in ClimbDeathContext deathContext, PlatformEnemy enemy, EnemyProjectile shot)
        {
            context = deathContext;
            revealAccentPlayed = false;
            skipRequested = false;
            CauseRevealed = false;
            hasPortrait = false;

            bool validEnemy = enemy != null && enemy.IsAlive;
            SpriteRenderer art = validEnemy ? enemy.Artwork : null;
            Vector3 point = deathContext.focusPosition;
            if (shot != null && (!validEnemy || deathContext.usedProjectileFallback))
            {
                var shotArt = shot.GetComponentInChildren<SpriteRenderer>();
                if (shotArt != null) art = shotArt;
                point = deathContext.impactPosition;
            }
            if (art != null && art.enabled && art.sprite != null)
            {
                if (portrait == null)
                    portrait = new GameObject("Death focus sprite", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                portrait.gameObject.layer = art.gameObject.layer;
                portrait.sharedMaterial = art.sharedMaterial;
                portrait.sprite = art.sprite;
                portrait.color = art.color;
                portrait.flipX = art.flipX;
                portrait.flipY = art.flipY;
                portrait.sortingLayerID = art.sortingLayerID;
                portrait.sortingOrder = art.sortingOrder + 2;
                portrait.transform.SetParent(art.transform, false);
                portrait.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                portrait.transform.localScale = Vector3.one;
                portrait.transform.SetParent(game.transform, true);
                portrait.enabled = true;
                portraitBasePos = portrait.transform.localPosition;
                portraitBaseScale = portrait.transform.localScale;
                portraitBaseColor = portrait.color;
                hasPortrait = true;
            }
            else if (portrait != null)
            {
                portrait.enabled = false;
            }

            var results = game.ResultsPanel;
            EnsureOverlays(game, results);
            scoreBackdrop = results != null && results.TryGetComponent<Image>(out var backdrop)
                ? backdrop.color
                : new Color(0f, 0f, 0f, .45f);

            if (shade != null)
            {
                shade.color = Color.clear;
                shade.enabled = true;
                shade.transform.SetAsLastSibling();
            }
            if (flashOverlay != null)
            {
                Color accent = context.AccentColor;
                flashOverlay.color = new Color(accent.r, accent.g, accent.b, edgeFlashAlpha);
                flashOverlay.enabled = edgeFlashAlpha > 0.001f;
                flashOverlay.transform.SetAsLastSibling();
            }
            if (causeBanner != null)
            {
                causeBanner.SetActive(false);
                causeBanner.transform.SetAsLastSibling();
            }
            if (causeLabel != null)
            {
                causeLabel.text = string.IsNullOrEmpty(context.headline)
                    ? ClimbDeathContext.FormatHeadline(context.reason)
                    : context.headline;
            }
            if (causeBackdrop != null)
            {
                Color ac = context.AccentColor;
                causeBackdrop.color = new Color(ac.r * 0.14f + 0.04f, ac.g * 0.14f + 0.05f, ac.b * 0.14f + 0.05f, 0.88f);
            }

            SetupHighlightVisuals(game, point);

            FocusPoint = point;
            FocusReached = false;
            Active = true;
            elapsed = 0f;
            follow.BeginDeathFocus(point, closeUpSize);
        }

        // Preserve overload signature compatibility.
        internal void Begin(GameManager game, CameraController follow, Vector2 hazard, PlatformEnemy enemy, EnemyProjectile shot)
        {
            var fallback = ClimbDeathContext.Capture(
                shot != null ? ClimbDeathOrigin.Projectile : (enemy != null && enemy.Type == PlatformEnemyType.Moving ? ClimbDeathOrigin.MovingEnemy : ClimbDeathOrigin.ShootingEnemy),
                hazard, hazard, game != null ? game.Score : 0, game != null ? game.MaximumHeight : 0f,
                enemy, shot, enemy != null && InView(game != null ? game.viewCamera : null, enemy.transform.position),
                false, Vector2.zero, false, Vector2.zero);
            Begin(game, follow, fallback, enemy, shot);
        }

        void EnsureOverlays(GameManager game, GameObject results)
        {
            var canvas = results != null ? results.GetComponentInParent<Canvas>(true) : UnityEngine.Object.FindFirstObjectByType<Canvas>();
            if (canvas == null) return;

            Transform parentRoot = canvas.transform;
            var safeArea = canvas.GetComponentInChildren<PlatformerSafeArea>(true);

            if (shade == null)
            {
                shade = new GameObject("Death focus shade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                shade.transform.SetParent(parentRoot, false);
                shade.rectTransform.anchorMin = Vector2.zero;
                shade.rectTransform.anchorMax = Vector2.one;
                shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
                shade.raycastTarget = false;
            }
            if (flashOverlay == null)
            {
                flashOverlay = new GameObject("Death impact flash", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                flashOverlay.transform.SetParent(parentRoot, false);
                flashOverlay.rectTransform.anchorMin = Vector2.zero;
                flashOverlay.rectTransform.anchorMax = Vector2.one;
                flashOverlay.rectTransform.offsetMin = flashOverlay.rectTransform.offsetMax = Vector2.zero;
                flashOverlay.raycastTarget = false;
                flashOverlay.enabled = false;
            }
            if (causeBanner == null)
            {
                Transform uiHost = safeArea != null ? safeArea.transform : parentRoot;
                causeBanner = new GameObject("Death cause banner", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
                causeBanner.transform.SetParent(uiHost, false);
                var rect = (RectTransform)causeBanner.transform;
                rect.anchorMin = new Vector2(0.5f, 0.16f);
                rect.anchorMax = new Vector2(0.5f, 0.16f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(540f, 76f);
                rect.anchoredPosition = Vector2.zero;

                causeCanvasGroup = causeBanner.GetComponent<CanvasGroup>();
                causeCanvasGroup.alpha = 0f;
                causeCanvasGroup.blocksRaycasts = false;
                causeCanvasGroup.interactable = false;

                causeBackdrop = causeBanner.GetComponent<Image>();
                causeBackdrop.raycastTarget = false;

                var textObj = new GameObject("Label", typeof(RectTransform), typeof(Text));
                textObj.transform.SetParent(causeBanner.transform, false);
                var tr = (RectTransform)textObj.transform;
                tr.anchorMin = Vector2.zero;
                tr.anchorMax = Vector2.one;
                tr.offsetMin = new Vector2(18f, 8f);
                tr.offsetMax = new Vector2(-18f, -8f);

                causeLabel = textObj.GetComponent<Text>();
                causeLabel.alignment = TextAnchor.MiddleCenter;
                causeLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
                causeLabel.verticalOverflow = VerticalWrapMode.Truncate;
                causeLabel.resizeTextForBestFit = true;
                causeLabel.resizeTextMinSize = 18;
                causeLabel.resizeTextMaxSize = 32;
                causeLabel.fontSize = 30;
                causeLabel.fontStyle = FontStyle.Bold;
                causeLabel.color = Color.white;
                causeLabel.raycastTarget = false;
                var templateText = FindReferenceFontText(game, results);
                if (templateText != null) causeLabel.font = templateText.font;
                else causeLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                causeBanner.SetActive(false);
            }
        }

        static Text FindReferenceFontText(GameManager game, GameObject results)
        {
            if (results != null)
            {
                var t = results.GetComponentInChildren<Text>(true);
                if (t != null && t.font != null) return t;
            }
            if (game != null && game.heightLabel != null && game.heightLabel.font != null) return game.heightLabel;
            return null;
        }

        void SetupHighlightVisuals(GameManager game, Vector3 focusPoint)
        {
            if (!showFocusAccent)
            {
                if (focusRing != null) focusRing.enabled = false;
                if (shotLine != null) shotLine.enabled = false;
                return;
            }

            if (accentMaterial == null)
            {
                var fb = game != null ? game.GetComponent<ClimbFeedback>() : null;
                if (fb != null && fb.RingMaterial != null)
                {
                    accentMaterial = fb.RingMaterial;
                }
                else
                {
                    var shader = Shader.Find("Sprites/Default");
                    if (shader != null)
                        accentMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
            }

            if (focusRing == null && accentMaterial != null)
            {
                var obj = new GameObject("Death focus ring");
                obj.transform.SetParent(game.transform, false);
                focusRing = obj.AddComponent<LineRenderer>();
                focusRing.sharedMaterial = accentMaterial;
                focusRing.sortingOrder = 14;
                focusRing.useWorldSpace = false;
                focusRing.loop = true;
                focusRing.positionCount = 40;
                for (int i = 0; i < focusRing.positionCount; i++)
                {
                    float a = 2f * Mathf.PI * i / focusRing.positionCount;
                    focusRing.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
                }
            }

            if (focusRing != null)
            {
                focusRing.transform.position = new Vector3(focusPoint.x, focusPoint.y, -0.05f);
                focusRing.transform.localScale = Vector3.one * (0.45f * focusAccentScale);
                focusRing.startWidth = focusRing.endWidth = 0.045f;
                focusRing.enabled = true;
            }

            bool drawShotTrail = context.reason == ClimbDeathReason.WaspProjectile &&
                                 !context.usedProjectileFallback &&
                                 Vector2.Distance(context.impactPosition, context.focusPosition) > 0.35f;
            if (drawShotTrail && accentMaterial != null)
            {
                if (shotLine == null)
                {
                    var obj = new GameObject("Death shot line");
                    obj.transform.SetParent(game.transform, false);
                    shotLine = obj.AddComponent<LineRenderer>();
                    shotLine.sharedMaterial = accentMaterial;
                    shotLine.sortingOrder = 11;
                    shotLine.useWorldSpace = true;
                    shotLine.positionCount = 2;
                }
                shotLine.SetPosition(0, new Vector3(context.focusPosition.x, context.focusPosition.y, -0.04f));
                shotLine.SetPosition(1, new Vector3(context.impactPosition.x, context.impactPosition.y, -0.04f));
                shotLine.startWidth = 0.03f;
                shotLine.endWidth = 0.06f;
                Color c = context.AccentColor;
                shotLine.startColor = new Color(c.r, c.g, c.b, 0.2f);
                shotLine.endColor = new Color(c.r, c.g, c.b, 0.72f);
                shotLine.enabled = true;
            }
            else if (shotLine != null)
            {
                shotLine.enabled = false;
            }
        }

        internal static bool InView(Camera camera, Vector3 position)
        {
            if (camera == null) return false;
            Vector3 p = camera.WorldToViewportPoint(position);
            return p.z > 0f && p.x >= 0f && p.x <= 1f && p.y >= 0f && p.y <= 1f;
        }

        // Called in LateUpdate, after the UI input module handled this frame's press.
        internal bool Advance(CameraController follow, ClimbFeedback feedback = null)
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f && Application.isBatchMode) dt = Time.fixedDeltaTime;
            elapsed += Mathf.Clamp(dt, 0f, 0.05f);
            if (allowSkipping && elapsed >= minimumSkipDelay && (skipRequested || SkipPressed())) return true;

            bool done = Sample(elapsed, out float eased, out float fade);
            follow.SetDeathFocus(eased);

            float freeze = Mathf.Max(0f, impactFreeze);
            float zoom = Mathf.Max(0f, zoomDuration);
            float hold = Mathf.Max(0f, closeUpHold);
            FocusReached = elapsed >= freeze + zoom;

            // Phase A: Edge flash decays swiftly into Phase B.
            if (flashOverlay != null && flashOverlay.enabled)
            {
                float flashT = Mathf.Clamp01(elapsed / Mathf.Max(0.08f, freeze + zoom * 0.45f));
                Color ac = context.AccentColor;
                flashOverlay.color = new Color(ac.r, ac.g, ac.b, edgeFlashAlpha * (1f - flashT));
                if (flashT >= 1f) flashOverlay.enabled = false;
            }

            // Phase B: Trigger reveal particles once at focus + update highlight ring.
            if (FocusReached && !revealAccentPlayed)
            {
                revealAccentPlayed = true;
                if (feedback != null) feedback.PlayDeathRevealAccent(context, playEnemyParticles);
            }

            if (focusRing != null && focusRing.enabled)
            {
                float pulse = 0.88f + 0.12f * Mathf.Sin(elapsed * 8f);
                float ringRadius = Mathf.Lerp(0.42f, 0.72f, eased) * focusAccentScale * pulse;
                focusRing.transform.localScale = Vector3.one * ringRadius;
                Color ac = context.AccentColor;
                float ringAlpha = Mathf.Lerp(0.15f, 0.85f, eased) * (1f - fade);
                focusRing.startColor = focusRing.endColor = new Color(ac.r, ac.g, ac.b, ringAlpha);
            }

            if (shotLine != null && shotLine.enabled)
            {
                Color c = context.AccentColor;
                float alpha = (1f - fade) * 0.65f;
                shotLine.startColor = new Color(c.r, c.g, c.b, alpha * 0.35f);
                shotLine.endColor = new Color(c.r, c.g, c.b, alpha);
            }

            // Phase C: Cause banner reveal + subtle cosmetic killer animation.
            if (showCauseText && causeBanner != null)
            {
                float revealStart = freeze + zoom * 0.78f;
                if (elapsed >= revealStart && fade < 0.99f)
                {
                    if (!causeBanner.activeSelf)
                        causeBanner.SetActive(true);
                    if (!CauseRevealed && FocusReached)
                    {
                        CauseRevealed = true;
                        ClimbAudioEvents.RaiseDeathCauseRevealed(context);
                    }
                    float enterT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - revealStart) / 0.18f));
                    float alpha = enterT * (1f - fade);
                    if (causeCanvasGroup != null) causeCanvasGroup.alpha = alpha;
                    causeBanner.transform.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, enterT);
                }
            }
            else if (FocusReached && !CauseRevealed)
            {
                CauseRevealed = true;
                ClimbAudioEvents.RaiseDeathCauseRevealed(context);
            }
            if (FocusReached && !CauseRevealed)
            {
                CauseRevealed = true;
                ClimbAudioEvents.RaiseDeathCauseRevealed(context);
            }

            if (hasPortrait && portrait != null && portrait.enabled && animateKillerCosmetic && cosmeticAnimationIntensity > 0f && elapsed >= freeze)
            {
                ApplyCosmeticKillerAnimation(elapsed - freeze, hold + zoom);
            }

            if (shade != null)
            {
                var holdTint = new Color(.018f, .036f, .028f, Mathf.Clamp01(darkening) * eased);
                shade.color = Color.Lerp(holdTint, scoreBackdrop, fade);
            }

            return done;
        }

        void ApplyCosmeticKillerAnimation(float animTime, float span)
        {
            float amp = cosmeticAnimationIntensity * (context.IsEnemyDeath ? 1f : 0.5f);
            switch (context.reason)
            {
                case ClimbDeathReason.BeeSting:
                {
                    float bob = Mathf.Sin(animTime * 9f) * 0.045f * amp;
                    float flutter = Mathf.Sin(animTime * 38f) * 0.07f * amp;
                    portrait.transform.localPosition = portraitBasePos + new Vector3(0f, bob, 0f);
                    portrait.transform.localScale = Vector3.Scale(portraitBaseScale, new Vector3(1f + flutter, 1f - flutter * 0.8f, 1f));
                    break;
                }
                case ClimbDeathReason.WaspContact:
                case ClimbDeathReason.WaspProjectile:
                {
                    float recoil = Mathf.Sin(Mathf.Min(1f, animTime * 4.5f) * Mathf.PI) * 0.08f * amp;
                    float buzz = Mathf.Sin(animTime * 42f) * 0.025f * amp;
                    portrait.transform.localPosition = portraitBasePos + new Vector3(buzz, recoil, 0f);
                    float pulse = 1f + 0.08f * Mathf.Sin(animTime * 12f) * amp;
                    portrait.transform.localScale = portraitBaseScale * pulse;
                    break;
                }
                case ClimbDeathReason.LethalCaterpillar:
                {
                    float wiggle = Mathf.Sin(animTime * 11f) * 0.09f * amp;
                    portrait.transform.localScale = Vector3.Scale(portraitBaseScale, new Vector3(1f + wiggle, 1f - wiggle * 0.7f, 1f));
                    break;
                }
            }
        }

        internal bool Sample(float elapsed, out float eased, out float fade)
        {
            float travelTime = elapsed - Mathf.Max(0f, impactFreeze);
            float zoom = Mathf.Max(0f, zoomDuration);
            eased = PhaseProgress(travelTime, zoom);
            float transitionTime = travelTime - zoom - Mathf.Max(0f, closeUpHold);
            float transition = Mathf.Max(0f, scoreTransition);
            fade = PhaseProgress(transitionTime, transition);
            return transitionTime >= transition;
        }

        static float PhaseProgress(float time, float duration)
        {
            if (duration <= 0f) return time >= 0f ? 1f : 0f;
            return Mathf.SmoothStep(0f, 1f, time / duration);
        }

        static bool SkipPressed()
        {
            var keyboard = Keyboard.current;
            return (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
                (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) ||
                (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame ||
                                      keyboard.rKey.wasPressedThisFrame));
        }

        internal void Finish()
        {
            Active = false;
            skipRequested = false;
            if (shade != null) shade.enabled = false;
            if (flashOverlay != null) flashOverlay.enabled = false;
            if (causeBanner != null) causeBanner.SetActive(false);
            if (focusRing != null) focusRing.enabled = false;
            if (shotLine != null) shotLine.enabled = false;
        }

        internal void Restore(CameraController follow)
        {
            Finish();
            if (follow != null) follow.EndDeathFocus();
            if (portrait != null)
            {
                if (hasPortrait)
                {
                    portrait.transform.localPosition = portraitBasePos;
                    portrait.transform.localScale = portraitBaseScale;
                    portrait.color = portraitBaseColor;
                }
                portrait.enabled = false;
            }
            hasPortrait = false;
        }

        internal void Dispose()
        {
            if (shade != null) UnityEngine.Object.Destroy(shade.gameObject);
            if (flashOverlay != null) UnityEngine.Object.Destroy(flashOverlay.gameObject);
            if (causeBanner != null) UnityEngine.Object.Destroy(causeBanner);
            if (portrait != null) UnityEngine.Object.Destroy(portrait.gameObject);
            if (focusRing != null) UnityEngine.Object.Destroy(focusRing.gameObject);
            if (shotLine != null) UnityEngine.Object.Destroy(shotLine.gameObject);
        }
    }
}
