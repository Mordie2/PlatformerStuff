using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TreeClimb
{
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
        [Min(0f)] public float closeUpHold = .35f;
        [Min(0f)] public float scoreTransition = .22f;
        [Range(0f, 1f)] public float shakeIntensity = .65f;
        [Range(0f, 1f)] public float darkening = .18f;
        public bool allowSkipping = true;
        [Min(0f)] public float minimumSkipDelay = .18f;

        internal bool Active { get; private set; }
        internal Vector2 FocusPoint { get; private set; }
        internal bool FocusReached { get; private set; }
        double startedAt;
        SpriteRenderer portrait;
        Image shade;
        Color scoreBackdrop;

        internal static bool IsEnemyDeath(ClimbDeathOrigin origin) =>
            origin == ClimbDeathOrigin.StaticEnemy || origin == ClimbDeathOrigin.MovingEnemy ||
            origin == ClimbDeathOrigin.ShootingEnemy || origin == ClimbDeathOrigin.Projectile;

        internal bool CanPresent(bool automated, bool liveSpectator, bool headless) =>
            enabled && !reducedMotion && !headless && (!automated || (liveSpectator && previewInLiveSpectator));

        internal void Begin(GameManager game, CameraController follow, Vector2 hazard, PlatformEnemy enemy, EnemyProjectile shot)
        {
            // EndEncounters can destroy the enemy and return the projectile to its pool
            // synchronously. Keep just the visible sprite, with no physics or behaviour.
            bool validEnemy = enemy != null && enemy.IsAlive;
            SpriteRenderer art = validEnemy ? enemy.Artwork : null;
            Vector3 point = validEnemy ? enemy.transform.position : (Vector3)hazard;
            if (art != null) point = art.bounds.center;
            if (shot != null && (!validEnemy || !InView(game.viewCamera, point)))
            {
                art = shot.GetComponentInChildren<SpriteRenderer>();
                point = hazard;
            }
            if (art != null && art.enabled && art.sprite != null)
            {
                if (portrait == null)
                {
                    portrait = new GameObject("Death focus sprite", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                }
                portrait.gameObject.layer = art.gameObject.layer;
                portrait.sharedMaterial = art.sharedMaterial;
                portrait.sprite = art.sprite;
                portrait.color = art.color;
                portrait.flipX = art.flipX;
                portrait.flipY = art.flipY;
                portrait.sortingLayerID = art.sortingLayerID;
                portrait.sortingOrder = art.sortingOrder + 1;
                // Temporarily inherit the original artwork's exact world transform.
                portrait.transform.SetParent(art.transform, false);
                portrait.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                portrait.transform.localScale = Vector3.one;
                portrait.transform.SetParent(game.transform, true);
                portrait.enabled = true;
            }
            var results = game.ResultsPanel;
            if (shade == null)
            {
                var canvas = results.GetComponentInParent<Canvas>(true);
                shade = new GameObject("Death focus shade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                shade.transform.SetParent(canvas.transform, false);
                shade.rectTransform.anchorMin = Vector2.zero;
                shade.rectTransform.anchorMax = Vector2.one;
                shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
                shade.raycastTarget = false;
            }
            scoreBackdrop = results.TryGetComponent<Image>(out var backdrop) ? backdrop.color : new Color(0f, 0f, 0f, .45f);
            shade.color = Color.clear;
            shade.enabled = true;
            FocusPoint = point;
            FocusReached = false;
            Active = true;
            startedAt = Time.unscaledTimeAsDouble;
            follow.BeginDeathFocus(point, closeUpSize);
        }

        static bool InView(Camera camera, Vector3 position)
        {
            Vector3 p = camera.WorldToViewportPoint(position);
            return p.z > 0f && p.x >= 0f && p.x <= 1f && p.y >= 0f && p.y <= 1f;
        }

        // Called in LateUpdate, after the UI input module handled this frame's press.
        internal bool Advance(CameraController follow)
        {
            float elapsed = (float)(Time.unscaledTimeAsDouble - startedAt);
            if (allowSkipping && elapsed >= minimumSkipDelay && SkipPressed()) return true;
            bool done = Sample(elapsed, out float eased, out float fade);
            follow.SetDeathFocus(eased);
            FocusReached = elapsed >= Mathf.Max(0f, impactFreeze) + Mathf.Max(0f, zoomDuration);
            var holdTint = new Color(.018f, .036f, .028f, Mathf.Clamp01(darkening) * eased);
            shade.color = Color.Lerp(holdTint, scoreBackdrop, fade);
            return done;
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
            if (shade != null) shade.enabled = false;
        }

        internal void Restore(CameraController follow)
        {
            Finish();
            if (follow != null) follow.EndDeathFocus();
            if (portrait != null) portrait.enabled = false;
        }

        internal void Dispose()
        {
            if (shade != null) UnityEngine.Object.Destroy(shade.gameObject);
            if (portrait != null) UnityEngine.Object.Destroy(portrait.gameObject);
        }
    }
}
