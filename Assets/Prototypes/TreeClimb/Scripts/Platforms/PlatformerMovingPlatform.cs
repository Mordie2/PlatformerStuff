using UnityEngine;

namespace TreeClimb
{
    public enum MovingReachability { Strict, TimingBased, Unrestricted }

    public enum PlatformerMovementAxis { Horizontal, Vertical }

    /// <summary>
    /// Kinematic horizontally or vertically oscillating platform with smooth horizontal turnaround ramps
    /// and optional vertical landing-window dwell. Runs at execution order -50 so StepStartTop and
    /// StepVelocity are ready before PlayerController and PlatformEnemy resolve contacts.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(PlatformEffector2D))]
    public class PlatformerMovingPlatform : MonoBehaviour
    {
        public PlatformerMovementAxis axis;
        [Min(0f)] public float movementSpeed = 0.7f;
        [Min(0f), Tooltip("Maximum displacement either side of the spawn position (half the full travel range).")]
        public float movementDistance = 0.35f;
        [Min(0.5f), Tooltip("World X boundary, including the platform's full width.")]
        public float horizontalBoundary = 4.7f;
        public Vector2 Origin { get; private set; }
        public Rigidbody2D Body { get; private set; }
        // MovePosition velocities are reset by the physics step; retain the incoming step.
        public Vector2 StepVelocity { get; private set; }
        public float StepStartTop { get; private set; }
        public float TravelRange { get => movementDistance * 2f; set => movementDistance = Mathf.Max(0f, value) * 0.5f; }
        public float RequestedRange { get; private set; }
        public float RequestedSpeed { get; private set; }
        public string RangeConstraint => ActualTravelRange + 0.001f >= RequestedRange ? "None" :
            Mode == MovingReachability.Strict ? "Strict reach, neighbouring branches or spawn bounds" : "Horizontal screen boundary";
        public MovingReachability Mode { get; private set; }
        float landingWindow;
        float configuredFixedTime;
        bool firstStepApplied;
        public float ActualSpeed => Mathf.Min(Mathf.Max(0f, movementSpeed), Mathf.Max(0.01f, HalfHeight) / Time.fixedDeltaTime);
        public float CycleSeconds => ActualSpeed > 0 && TravelDistance > 0 ? (4f * TravelDistance + 4f * TurnDistance) / ActualSpeed + landingWindow : float.PositiveInfinity;
        // A brief ramp on either side of a horizontal reversal keeps the cruise speed intact.
        float TurnDistance => axis == PlatformerMovementAxis.Horizontal
            ? Mathf.Min(TravelDistance * .125f, ActualSpeed * .035f) : 0f;

        public Vector2 PathCenter
        {
            get
            {
                if (axis != PlatformerMovementAxis.Horizontal || Mode == MovingReachability.Strict) return Origin;
                float room = Mathf.Max(0f, horizontalBoundary - HalfWidth - TravelDistance);
                return new Vector2(Mathf.Clamp(Origin.x, -room, room), Origin.y);
            }
        }
        public float ActualTravelRange => TravelDistance * 2f;
        public float TravelDistance
        {
            get
            {
                float distance = Mathf.Min(Mathf.Max(0f, movementDistance), generationTravelLimit);
                if (axis == PlatformerMovementAxis.Horizontal)
                    distance = Mathf.Min(distance, Mathf.Max(0f, horizontalBoundary - HalfWidth - (Mode == MovingReachability.Strict ? Mathf.Abs(Origin.x) : 0f)));
                return distance;
            }
        }
        public float UpperY => Origin.y + (axis == PlatformerMovementAxis.Vertical ? TravelDistance : 0f) + HalfHeight;
        public float HalfWidth => Shape.size.x * Mathf.Abs(transform.lossyScale.x) * 0.5f;
        public float HalfHeight => Shape.size.y * Mathf.Abs(transform.lossyScale.y) * 0.5f;
        BoxCollider2D shape;
        BoxCollider2D Shape => shape != null ? shape : (shape = GetComponent<BoxCollider2D>());
        BoxCollider2D playerShape;
        PlayerController player;
        PlatformGenerator generator;
        PhysicsMaterial2D movementMaterial;
        float phase;
        float generationTravelLimit = float.PositiveInfinity;
        public float CurrentPhase => phase;

        public Vector2 PredictPositionAfter(float seconds)
        {
            float distance = TravelDistance;
            Vector2 current = Body != null ? Body.position : (Vector2)transform.position;

            if (distance <= 0f || movementSpeed <= 0f || seconds <= 0f)
            {
                return current;
            }

            float speed = ActualSpeed;
            Vector2 center = PathCenter;
            float offset;

            if (axis == PlatformerMovementAxis.Horizontal)
            {
                float ramp = TurnDistance;
                float leg = 2f * (distance + ramp);
                float futurePhase = Mathf.Repeat(phase + speed * seconds, 2f * leg);
                float distanceAlongLeg = Mathf.PingPong(futurePhase, leg);
                float remainingInLeg = leg - distanceAlongLeg;

                if (distanceAlongLeg < 2f * ramp)
                {
                    offset = distanceAlongLeg * distanceAlongLeg / (4f * ramp) - distance;
                }
                else if (remainingInLeg < 2f * ramp)
                {
                    offset = distance - remainingInLeg * remainingInLeg / (4f * ramp);
                }
                else
                {
                    offset = distanceAlongLeg - ramp - distance;
                }
            }
            else
            {
                float dwell = landingWindow * speed;
                float futurePhase = Mathf.Repeat(phase + speed * seconds, distance * 4f + dwell);
                offset = Mathf.PingPong(Mathf.Max(0f, futurePhase - dwell) + distance, distance * 2f) - distance;
            }

            Vector2 axisDirection = axis == PlatformerMovementAxis.Horizontal ? Vector2.right : Vector2.up;

            return center + axisDirection * offset;
        }

        void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            shape = GetComponent<BoxCollider2D>();
            generator = GetComponentInParent<PlatformGenerator>();
            Origin = Body.position;
            player = generator != null ? generator.player : null;
            playerShape = player != null ? player.GetComponent<BoxCollider2D>() : null;
            Body.bodyType = RigidbodyType2D.Kinematic;
            Body.gravityScale = 0f;
            Body.freezeRotation = true;
            var gm = generator != null ? generator.gameManager : null;
            Body.interpolation = gm != null && gm.SimulationRunner != null && gm.SimulationRunner.Mode == SimulationRunMode.BatchExperiment
                ? RigidbodyInterpolation2D.None
                : RigidbodyInterpolation2D.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            // Keep horizontal steering independent of friction from a moving surface.
            movementMaterial = new PhysicsMaterial2D("TreeClimb moving surface") { friction = 0f, bounciness = 0f };
            shape.sharedMaterial = movementMaterial;
        }

        public void Configure(PlatformerMovementAxis movementAxis, float speed, float distance, float boundary)
            => Configure(movementAxis, speed, distance, boundary, MovingReachability.Strict, 0f, distance * 2f, speed);

        internal void Configure(PlatformerMovementAxis movementAxis, float speed, float distance, float boundary,
            MovingReachability mode, float bouncePeriod, float requestedRange, float requestedSpeed)
        {
            RequestedRange = requestedRange;
            RequestedSpeed = requestedSpeed;
            Mode = mode;
            landingWindow = mode == MovingReachability.TimingBased && movementAxis == PlatformerMovementAxis.Vertical ? Mathf.Max(0f, bouncePeriod) : 0f;
            axis = movementAxis;
            movementSpeed = Mathf.Max(0f, speed);
            movementDistance = generationTravelLimit = Mathf.Max(0f, distance);
            horizontalBoundary = boundary;
            Origin = Body.position;
            phase = 0f;
            configuredFixedTime = Time.fixedTime;
            firstStepApplied = false;
            float ramp = TurnDistance;

            if (ramp > 0f)
            {
                float length = TravelDistance * 2f;
                float start = Mathf.Clamp(Origin.x - PathCenter.x + TravelDistance, 0f, length);

                // Invert the turnaround curve so a boundary-shifted path starts at the spawn position.
                if (start < ramp)
                {
                    phase = Mathf.Sqrt(4f * ramp * start);
                }
                else if (start > length - ramp)
                {
                    phase = length + 2f * ramp - Mathf.Sqrt(4f * ramp * (length - start));
                }
                else
                {
                    phase = start + ramp;
                }
            }
        }

        void FixedUpdate()
        {
            StepStartTop = Body.position.y + Shape.offset.y * transform.lossyScale.y + HalfHeight;
            StepVelocity = Vector2.zero;

            if (generator != null && !generator.IsRunning)
            {
                Body.linearVelocity = Vector2.zero;
                return;
            }

            float distance = TravelDistance;
            Vector2 target = Body.position;

            if (distance > 0f && movementSpeed > 0f)
            {
                float speed = ActualSpeed;

                if (!firstStepApplied)
                {
                    // Align phase for platforms spawned mid-frame during multi-step (2x..8x) simulation.
                    firstStepApplied = true;
                    int missedTicks = Mathf.Clamp(
                        Mathf.RoundToInt((Time.fixedTime - configuredFixedTime) / Time.fixedDeltaTime) - 1,
                        0,
                        16
                    );

                    if (missedTicks > 0)
                    {
                        phase += missedTicks * speed * Time.fixedDeltaTime;
                    }
                }

                Vector2 center = PathCenter;
                float offset;

                if (axis == PlatformerMovementAxis.Horizontal)
                {
                    float ramp = TurnDistance;
                    float leg = 2f * (distance + ramp);
                    phase = Mathf.Repeat(phase + speed * Time.fixedDeltaTime, 2f * leg);

                    float distanceAlongLeg = Mathf.PingPong(phase, leg);
                    float remainingInLeg = leg - distanceAlongLeg;

                    if (distanceAlongLeg < 2f * ramp)
                    {
                        offset = distanceAlongLeg * distanceAlongLeg / (4f * ramp) - distance;
                    }
                    else if (remainingInLeg < 2f * ramp)
                    {
                        offset = distance - remainingInLeg * remainingInLeg / (4f * ramp);
                    }
                    else
                    {
                        offset = distanceAlongLeg - ramp - distance;
                    }
                }
                else
                {
                    float dwell = landingWindow * speed;
                    phase = Mathf.Repeat(phase + speed * Time.fixedDeltaTime, distance * 4f + dwell);
                    offset = Mathf.PingPong(Mathf.Max(0f, phase - dwell) + distance, distance * 2f) - distance;
                }

                Vector2 axisDirection = axis == PlatformerMovementAxis.Horizontal ? Vector2.right : Vector2.up;
                target = center + axisDirection * offset;
                StepVelocity = (target - Body.position) / Time.fixedDeltaTime;
            }

            UpdatePlayerCollision();
            Body.MovePosition(target);
        }

        void UpdatePlayerCollision()
        {
            if (player == null || playerShape == null || !player.IsAlive || player.IsPaused ||
                !Shape.isActiveAndEnabled || !playerShape.isActiveAndEnabled || !player.Body.simulated) return;
            float feet = player.Body.position.y + playerShape.offset.y * player.transform.lossyScale.y -
                playerShape.size.y * Mathf.Abs(player.transform.lossyScale.y) * 0.5f;
            // Pair-specific one-way filtering BEFORE simulation prevents a moving surface
            // from catching an ascending player or capping their bounce from underneath.
            bool passThrough = player.Body.linearVelocity.y > 0f || feet < StepStartTop - Physics2D.defaultContactOffset * 2f;
            if (Physics2D.GetIgnoreCollision(Shape, playerShape) != passThrough)
                Physics2D.IgnoreCollision(Shape, playerShape, passThrough);
        }

        public void ReleaseBouncingPlayer()
        {
            if (playerShape != null) Physics2D.IgnoreCollision(Shape, playerShape, true);
        }
        void RestorePlayerCollision()
        {
            if (playerShape != null && shape != null && playerShape.isActiveAndEnabled && shape.isActiveAndEnabled && Physics2D.GetIgnoreCollision(shape, playerShape))
                Physics2D.IgnoreCollision(shape, playerShape, false);
        }
        void OnDisable()
        {
            RestorePlayerCollision();
            StepVelocity = Vector2.zero;
            if (Body != null) Body.linearVelocity = Vector2.zero;
        }
        void OnDestroy() { if (movementMaterial != null) Destroy(movementMaterial); }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Vector2 center = Application.isPlaying && Body != null ? Origin : (Vector2)transform.position;
            float distance = Application.isPlaying && Body != null ? TravelDistance : Mathf.Max(0f, movementDistance);
            Vector2 direction = axis == PlatformerMovementAxis.Horizontal ? Vector2.right : Vector2.up;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(center - direction * distance, center + direction * distance);
            Vector3 size = new Vector3(HalfWidth * 2f, HalfHeight * 2f, 0f);
            Gizmos.DrawWireCube(center - direction * distance, size);
            Gizmos.DrawWireCube(center + direction * distance, size);
        }
#endif
    }
}
