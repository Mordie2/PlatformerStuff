using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public enum PlatformEnemyType { Static, Moving, Shooting }

    /// <summary>
    /// Controls static, moving, and shooting enemies mounted on branches.
    /// Executes at order -40 (after GameManager freeze ticks, before PlatformEnemyShooter).
    /// Increments Generation on spawn, death, and disable so pooled projectiles can detect stale owners.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider2D))]
    public class PlatformEnemy : MonoBehaviour
    {
        public PlatformEnemyType enemyType;
        [Tooltip("Static enemies normally knock the player back. Enable for a lethal static variant.")]
        public bool lethalStaticContact;
        [Min(0f)] public float horizontalKnockback = 6f;
        [Min(0f)] public float verticalKnockback = 4f;
        [Min(0f)] public float knockbackCooldown = 0.8f;
        [Min(0f)] public float steeringSuppression = 0.2f;
        [Header("Moving enemy")]
        public PlatformerMovementAxis movementAxis;
        [Min(0f), Tooltip("Independent movement relative to the supporting platform, in world units/second.")]
        public float movementSpeed = 0.6f;
        [Min(0f), Tooltip("Total horizontal endpoint-to-endpoint distance, fitted inside the platform.")]
        public float horizontalTravelRange = 0.6f;
        [Min(0f), Tooltip("Total rise above the initial position. The lower endpoint stays above the supporting surface.")]
        public float verticalTravelRange = 0.6f;
        [Min(0.1f)] public float stompBounceStrength = 12f;
        [Min(0)] public int killScoreReward = 50;
        public PlatformEnemyType Type => enemyType;
        public bool IsLethal => enemyType != PlatformEnemyType.Static || lethalStaticContact;
        internal SpriteRenderer Artwork => art;
        public bool CanBeStomped => IsAlive;
        public bool IsFrozen { get; private set; }
        public bool IsShowingShotWarning { get; private set; }
        public bool IsAlive => alive && isActiveAndEnabled;
        public int Generation { get; private set; }
        public Vector2 StepVelocity { get; private set; }
        public Bounds StepStartBounds { get; private set; }
        public float StepTime { get; private set; } = float.NegativeInfinity;
        public float ActualTravelRange { get; private set; }
        readonly HashSet<PlayerController> touchingPlayers = new HashSet<PlayerController>();
        BoxCollider2D shape;
        BoxCollider2D supportCollider;
        PlatformGenerator generator;
        PlatformerMovingPlatform platformMover;
        Vector3 originLocal;
        float phase, allocatedTravel = float.PositiveInfinity;
        float configuredFixedTime;
        bool firstStepApplied;
        bool initialized, alive = true;
        SpriteRenderer art;
        Color normalColor;

        void Awake()
        {
            shape = GetComponent<BoxCollider2D>();
            shape.isTrigger = true;
            art = GetComponentInChildren<SpriteRenderer>();
            if (art != null) normalColor = art.color;
        }
        internal void SetFrozen(bool frozen)
        {
            if (IsFrozen == frozen) return;
            IsFrozen = frozen;
            touchingPlayers.Clear();
            if (frozen && TryGetComponent<PlatformEnemyShooter>(out var shooter)) shooter.CancelPendingShot();
            SetShotWarning(false);
        }
        internal void SetShotWarning(bool warning, float pulse = 0f)
        {
            IsShowingShotWarning = !IsFrozen && warning;

            if (art == null)
            {
                return;
            }

            if (IsFrozen)
            {
                art.color = new Color(0.45f, 0.88f, 1f);
            }
            else if (warning)
            {
                art.color = Color.Lerp(new Color(1f, .87f, .35f), new Color(1f, .98f, .88f), pulse);
            }
            else
            {
                art.color = normalColor;
            }
        }
        public Vector2 PredictPositionAfter(float seconds)
        {
            Vector2 currentCenter = CurrentPhysicsBounds.center;
            if (!IsAlive || IsFrozen || seconds <= 0f) return currentCenter;
            Vector2 platformDelta = platformMover != null
                ? (platformMover.PredictPositionAfter(seconds) - platformMover.Body.position)
                : Vector2.zero;
            if (Type != PlatformEnemyType.Moving || transform.parent == null) return currentCenter + platformDelta;
            float range = ActualTravelRange;
            if (range <= 0f) return currentCenter + platformDelta;
            float clampedSpeed = Mathf.Min(movementSpeed, Mathf.Min(StepStartBounds.size.x, StepStartBounds.size.y) * 0.5f / Time.fixedDeltaTime);
            float futurePhase = Mathf.Repeat(phase + clampedSpeed * seconds, range * 2f);
            float offset = movementAxis == PlatformerMovementAxis.Horizontal
                ? Mathf.PingPong(futurePhase + range * 0.5f, range) - range * 0.5f
                : Mathf.PingPong(futurePhase, range);
            Vector3 worldOffset = (movementAxis == PlatformerMovementAxis.Horizontal ? Vector3.right : Vector3.up) * offset;
            // TransformPoint uses the parent's current-step position, so add the parent's predicted future delta below.
            Vector2 predictedCenter = transform.parent.TransformPoint(originLocal + transform.parent.InverseTransformVector(worldOffset));
            if (shape != null) predictedCenter += (Vector2)transform.TransformVector(shape.offset);
            if (platformMover != null) predictedCenter += platformMover.PredictPositionAfter(seconds) - (platformMover.Body != null ? platformMover.Body.position : (Vector2)platformMover.transform.position);
            return predictedCenter;
        }
        void Start() { if (!initialized) CaptureOrigin(); }
        void OnDisable()
        {
            Generation++;
            if (IsFrozen)
            {
                if (generator != null) generator.ForgetFrozenEnemy(this);
                SetFrozen(false);
            }
            touchingPlayers.Clear();
            StepVelocity = Vector2.zero;
        }
        void CaptureOrigin()
        {
            Generation++;
            generator = GetComponentInParent<PlatformGenerator>();
            platformMover = transform.parent != null ? transform.parent.GetComponent<PlatformerMovingPlatform>() : null;
            supportCollider = transform.parent != null ? transform.parent.GetComponent<BoxCollider2D>() : null;
            originLocal = transform.localPosition;
            if (Type != PlatformEnemyType.Static && supportCollider != null)
            {
                float enemyHalfHeight = shape.size.y * Mathf.Abs(transform.lossyScale.y) * 0.5f;
                float minimumY = supportCollider.offset.y + supportCollider.size.y * 0.5f + enemyHalfHeight / Mathf.Max(0.001f, Mathf.Abs(transform.parent.lossyScale.y));
                originLocal.y = Mathf.Max(originLocal.y, minimumY);
                transform.localPosition = originLocal;
            }
            phase = 0f; initialized = true;
            configuredFixedTime = Time.fixedTime;
            firstStepApplied = false;
            if (generator != null && generator.IsRunning) generator.TryFreezeEnemy(this);
        }
        public void Configure(float horizontal, float vertical, float cooldown, float suppression = 0.2f)
        {
            enemyType = PlatformEnemyType.Static;
            horizontalKnockback = Mathf.Max(0f, horizontal);
            verticalKnockback = Mathf.Max(0f, vertical);
            knockbackCooldown = Mathf.Max(0f, cooldown);
            steeringSuppression = Mathf.Max(0f, suppression);
            CaptureOrigin();
        }
        public void ConfigureMoving(PlatformerMovementAxis axis, float speed, float horizontal, float vertical, float bounce, int reward)
        {
            enemyType = PlatformEnemyType.Moving;
            movementAxis = axis;
            movementSpeed = Mathf.Max(0f, speed);
            horizontalTravelRange = Mathf.Max(0f, horizontal);
            verticalTravelRange = Mathf.Max(0f, vertical);
            stompBounceStrength = Mathf.Max(0.1f, bounce);
            killScoreReward = Mathf.Max(0, reward);
            allocatedTravel = axis == PlatformerMovementAxis.Horizontal ? horizontalTravelRange : verticalTravelRange;
            CaptureOrigin();
        }

        public void ConfigureShooting(float bounce, int reward)
        {
            enemyType = PlatformEnemyType.Shooting;
            stompBounceStrength = Mathf.Max(0.1f, bounce);
            killScoreReward = Mathf.Max(0, reward);
            CaptureOrigin();
        }
        internal Bounds CurrentPhysicsBounds => PhysicsBounds();
        Bounds PhysicsBounds()
        {
            Vector3 center = transform.TransformPoint(shape.offset);
            if (platformMover != null) center += (Vector3)platformMover.Body.position - platformMover.transform.position;
            return new Bounds(center, Vector2.Scale(shape.size, new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y))));
        }
        void FixedUpdate()
        {
            using (ClimbProfilerMarkers.EnemyUpdate.Auto())
            {
                if (!initialized) CaptureOrigin();
                StepStartBounds = PhysicsBounds();
                StepTime = Time.fixedTime;
                StepVelocity = Vector2.zero;
                if (!IsAlive || (generator != null && !generator.IsRunning)) return;
                if (generator != null) generator.TryFreezeEnemy(this);
                if (IsFrozen)
                {
                    StepVelocity = platformMover != null ? platformMover.StepVelocity : Vector2.zero;
                    return;
                }
                Vector3 previousLocalPosition = transform.localPosition;
                ActualTravelRange = 0f;
                if (Type == PlatformEnemyType.Moving && transform.parent != null)
                {
                    float range = Mathf.Min(allocatedTravel, movementAxis == PlatformerMovementAxis.Horizontal ? horizontalTravelRange : verticalTravelRange);
                    if (supportCollider != null && movementAxis == PlatformerMovementAxis.Horizontal)
                    {
                        float supportCenterX = transform.parent.TransformPoint(supportCollider.offset).x;
                        float originWorldX = transform.parent.TransformPoint(originLocal).x;
                        float spareHalfWidth = supportCollider.size.x * Mathf.Abs(transform.parent.lossyScale.x) * 0.5f -
                            StepStartBounds.extents.x - Mathf.Abs(originWorldX - supportCenterX);
                        range = Mathf.Min(range, Mathf.Max(0f, spareHalfWidth * 2f));
                    }
                    ActualTravelRange = Mathf.Max(0f, range);
                    if (range > 0f)
                    {
                        // Bound per-step motion for trigger overlap at the supported gameplay speeds.
                        float clampedSpeed = Mathf.Min(movementSpeed, Mathf.Min(StepStartBounds.size.x, StepStartBounds.size.y) * 0.5f / Time.fixedDeltaTime);
                        if (!firstStepApplied)
                        {
                            // Align phase for enemies spawned mid-frame during multi-step (2x..8x) simulation.
                            firstStepApplied = true;
                            int missedTicks = Mathf.Clamp(Mathf.RoundToInt((Time.fixedTime - configuredFixedTime) / Time.fixedDeltaTime) - 1, 0, 16);
                            if (missedTicks > 0) phase += missedTicks * clampedSpeed * Time.fixedDeltaTime;
                        }
                        phase = Mathf.Repeat(phase + clampedSpeed * Time.fixedDeltaTime, range * 2f);
                        float offset = movementAxis == PlatformerMovementAxis.Horizontal
                            ? Mathf.PingPong(phase + range * 0.5f, range) - range * 0.5f
                            : Mathf.PingPong(phase, range);
                        Vector3 worldOffset = (movementAxis == PlatformerMovementAxis.Horizontal ? Vector3.right : Vector3.up) * offset;
                        transform.localPosition = originLocal + transform.parent.InverseTransformVector(worldOffset);
                    }
                }
                Vector2 ownVelocity = transform.parent != null
                    ? (Vector2)transform.parent.TransformVector(transform.localPosition - previousLocalPosition) / Time.fixedDeltaTime
                    : Vector2.zero;
                if (art != null && Type == PlatformEnemyType.Moving && movementAxis == PlatformerMovementAxis.Horizontal && Mathf.Abs(ownVelocity.x) > 0.001f)
                    art.flipX = ownVelocity.x > 0f; // The authored bee faces left.
                StepVelocity = ownVelocity + (platformMover != null ? platformMover.StepVelocity : Vector2.zero);
            }
        }
        void OnTriggerEnter2D(Collider2D other) => HandleContact(GetPlayer(other));
        void OnTriggerStay2D(Collider2D other) => HandleContact(GetPlayer(other));
        void OnTriggerExit2D(Collider2D other)
        {
            var player = GetPlayer(other);
            if (player != null && !player.IsPaused) touchingPlayers.Remove(player);
        }
        // Platform callbacks delegate here too, so stomp priority cannot depend on callback order.
        internal void ResolvePlatformContact(PlayerController player)
        {
            if (IsAlive && shape.isActiveAndEnabled && shape.bounds.Intersects(player.GetComponent<BoxCollider2D>().bounds)) HandleContact(player);
        }
        void HandleContact(PlayerController player)
        {
            bool invalidContact =
                !IsAlive ||
                player == null ||
                !player.IsAlive ||
                player.IsPaused ||
                !player.Body.simulated;

            if (invalidContact)
            {
                return;
            }

            if (generator == null)
            {
                generator = GetComponentInParent<PlatformGenerator>();
            }

            GameManager manager = generator != null ? generator.gameManager : null;

            bool runInactive =
                manager == null ||
                manager.State != PlatformerRunState.Playing ||
                manager.IsPaused ||
                !generator.IsRunning;

            if (runInactive || player.IsFlying)
            {
                return;
            }


            // Resolve top stomp before lethal/knockback damage

            bool playerStompedEnemy =
                StepTime == Time.fixedTime &&
                player.CrossesTop(StepStartBounds, StepVelocity);

            if (playerStompedEnemy)
            {
                // Defeat first: no later trigger/collision callback can damage or reward twice.
                alive = false;
                shape.enabled = false;
                Generation++;

                PlatformEnemyShooter shooter = GetComponent<PlatformEnemyShooter>();

                if (shooter != null)
                {
                    shooter.StopAttacking();
                }

                player.BounceFromEnemy(stompBounceStrength);

                int previousBonus = manager.EnemyBonusScore;
                manager.AwardEnemyBonus(killScoreReward);
                int deltaBonus = manager.EnemyBonusScore - previousBonus;

                player.Feedback?.Stomp(transform.position, deltaBonus);
                player.NotifyEnemyStomped(this, transform.position, deltaBonus);
                ClimbAudioEvents.RaiseEnemyStomp(transform.position, enemyType, deltaBonus);

                Destroy(gameObject);
                return;
            }


            // Check freeze, protection, and overlapping defensive pickups

            generator.TryFreezeEnemy(this);

            if (IsFrozen || player.ProtectedFromEnemies)
            {
                return;
            }

            if (!IsLethal && touchingPlayers.Contains(player))
            {
                return;
            }

            player.CollectOverlappingDefences();

            if (IsFrozen || player.ProtectedFromEnemies)
            {
                return;
            }


            // Apply lethal death or non-lethal knockback

            if (IsLethal)
            {
                ClimbDeathOrigin origin;

                if (Type == PlatformEnemyType.Static)
                {
                    origin = ClimbDeathOrigin.StaticEnemy;
                }
                else if (Type == PlatformEnemyType.Shooting)
                {
                    origin = ClimbDeathOrigin.ShootingEnemy;
                }
                else
                {
                    origin = ClimbDeathOrigin.MovingEnemy;
                }

                manager.GameOver(origin, transform.position, this);
            }
            else if (touchingPlayers.Add(player))
            {
                bool appliedKnockback = player.TryApplyEnemyKnockback(
                    transform.position.x,
                    horizontalKnockback,
                    verticalKnockback,
                    knockbackCooldown,
                    steeringSuppression
                );

                if (appliedKnockback)
                {
                    player.NotifyEnemyKnockback(this, transform.position);
                }
            }
        }
        static PlayerController GetPlayer(Collider2D other) => other.attachedRigidbody != null ?
            other.attachedRigidbody.GetComponent<PlayerController>() : other.GetComponent<PlayerController>();
    }
}
