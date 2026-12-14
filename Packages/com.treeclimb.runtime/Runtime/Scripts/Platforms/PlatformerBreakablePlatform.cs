using UnityEngine;

namespace TreeClimb
{
    [RequireComponent(typeof(BoxCollider2D), typeof(PlatformEffector2D))]
    public class PlatformerBreakablePlatform : MonoBehaviour
    {
        [Min(0f), Tooltip("Seconds the consumed platform remains visible after the successful bounce.")]
        public float breakDelay = 0.12f;
        public bool IsBreaking { get; private set; }
        float remaining;
        PlatformGenerator generator;
        SpriteRenderer visual;
        Sprite brokenSprite;
        Vector3 visualBaseLocalPos;
        bool hasVisualBase;

        void Awake() => generator = GetComponentInParent<PlatformGenerator>();

        internal void SetBrokenVisual(SpriteRenderer renderer, Sprite sprite)
        {
            visual = renderer;
            brokenSprite = sprite;
            if (visual != null)
            {
                visualBaseLocalPos = visual.transform.localPosition;
                hasVisualBase = true;
            }
        }

        // Called only by PlayerController AFTER it has applied a valid top-contact bounce.
        // Enemy/seed triggers and underside crossings never call this method.
        public void OnPlayerBounce()
        {
            if (IsBreaking) return;
            IsBreaking = true;
            ClimbAudioEvents.RaiseBranchBreak(transform.position);
            remaining = Mathf.Max(0f, breakDelay);
            GetComponent<BoxCollider2D>().enabled = false;
            if (visual != null && brokenSprite != null) visual.sprite = brokenSprite;
            if (remaining <= 0f) Break();
        }

        void FixedUpdate()
        {
            if (!IsBreaking || (generator != null && !generator.IsRunning)) return;
            remaining -= Time.fixedDeltaTime;
            if (visual != null && hasVisualBase && breakDelay > 0.001f && ClimbQualitySettings.CurrentConfig.allowBranchBend)
            {
                float progress = 1f - Mathf.Clamp01(remaining / Mathf.Max(0.01f, breakDelay));
                float shakeX = Mathf.Sin(progress * 42f) * 0.045f * (1f - progress * 0.4f);
                float sagY = -0.14f * progress * progress;
                visual.transform.localPosition = visualBaseLocalPos + new Vector3(shakeX, sagY, 0f);
            }
            if (remaining <= 0f) Break();
        }

        void Break()
        {
            gameObject.SetActive(false);
            Destroy(gameObject); // Attached enemies and seeds share this lifetime.
        }
    }
}
