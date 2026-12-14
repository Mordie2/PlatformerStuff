using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb
{
    public enum PlatformerControlMode { Keyboard, DeviceTilt, TouchButtons }

    /// <summary>
    /// Controls player horizontal steering (keyboard, touch, tilt, or automated agent),
    /// screen wrapping, vertical bouncing, powerup flight/protection, and enemy knockback.
    /// Captures pre-solver step bounds and velocity in FixedUpdate so landing and stomp checks
    /// remain deterministic regardless of Physics2D contact resolution order.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class PlayerController : MonoBehaviour
    {
        // --- Serialized Configuration ---

        [Min(0.1f)] public float moveSpeed = 6f;
        [Min(0.1f)] public float acceleration = 40f;
        [Min(0.1f)] public float deceleration = 48f;
        [InspectorName("Normal Bounce Strength"), Min(0.1f)] public float bounceSpeed = 12f;
        [InspectorName("Boosted Bounce Strength"), Min(0.1f)] public float boostedBounceSpeed = 18f;
        [Min(0.1f)] public float gravityScale = 3f;
        [Min(0.5f)] public float horizontalLimit = 4.7f;
        public bool screenWrapping = true;
        [Tooltip("Optional wind velocity added to horizontal steering.")]
        public float windStrength;
        public PlatformerControlMode controlMode = PlatformerControlMode.Keyboard;
        [Min(0.1f)] public float tiltSensitivity = 3f;
        [Range(0f, 0.9f)] public float tiltDeadZone = 0.08f;
        public bool invertTilt;
        [Min(0f), Tooltip("Response per second; 0 disables smoothing.")]
        public float tiltSmoothing = 10f;

        [Header("Powerups")]
        [Min(1f), Tooltip("Spring takeoff speed relative to a normal bounce. Height scales with its square.")]
        public float springSpeedMultiplier = 1.35f;
        [Min(0.1f)] public float rocketSpeed = 12f;
        [Min(0.1f)] public float rocketDuration = 1.65f;
        [Range(0f, 2f)] public float rocketSteeringMultiplier = 1f;
        [Min(0f)] public float rocketExitProtection = 0.4f;

        // --- Events ---

        public event System.Action<Vector2, float> BranchBounced;
        public event System.Action<Collider2D, Vector2, float, bool> PlatformBounced;
        public event System.Action<Vector2> SpringActivated;
        public event System.Action<ClimbPowerup, Vector2> PowerupActivated;
        public event System.Action<PlatformEnemy, Vector2, int> EnemyStomped;
        public event System.Action<PlatformEnemy, Vector2> EnemyKnockedBack;

        // --- Public & Internal Properties ---

        internal ClimbFeedback Feedback { get; set; }
        public IClimbInputSource ExternalInputSource { get; private set; }
        public Rigidbody2D Body { get; private set; }
        public BoxCollider2D PlayerShape => playerShape != null ? playerShape : (playerShape = GetComponent<BoxCollider2D>());
        public float CurrentHorizontalInput => horizontalInput;
        public float FlightRemaining => flightRemaining;
        public float ProtectionRemaining => protectionRemaining;
        public float KnockbackRemaining => Mathf.Max(0f, knockbackUntil - Time.fixedTime);
        public int BounceCount { get; private set; }
        public bool IsAlive { get; private set; }
        public bool HasBoost { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsFlying => flightRemaining > 0f;
        public bool ProtectedFromEnemies => IsFlying || protectionRemaining > 0f;
        public float HighestY { get; private set; }
        public float LastBounceSpeed { get; private set; }
        public bool LastBouncedWasBreakable { get; private set; }
        public float LastBouncedBreakableTime { get; private set; } = float.NegativeInfinity;
        public Vector2 LastBouncedBreakablePos { get; private set; }
        public int LastBouncedBranchId { get; private set; }
        public bool HasUnrecoveredKnockback { get; private set; }
        public float LastKnockbackTime { get; private set; } = float.NegativeInfinity;
        public Vector2 LastKnockbackPos { get; private set; }
        public float JumpHeight => bounceSpeed * bounceSpeed / (2f * Gravity);
        public float Gravity => Mathf.Max(0.1f, Mathf.Abs(Physics2D.gravity.y) * gravityScale);
        public bool TiltAvailable => GravitySensor.current != null || Accelerometer.current != null;
        public Bounds StepStartBounds { get; private set; }
        public Vector2 StepVelocity { get; private set; }
        public float StepTime { get; private set; } = float.NegativeInfinity;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool DebugFlying { get; private set; }
#endif

        // --- Runtime State ---

        static readonly ContactFilter2D defenceFilter = new ContactFilter2D { useTriggers = true };
        readonly HashSet<Collider2D> bouncedContacts = new HashSet<Collider2D>();
        readonly List<Collider2D> defenceOverlaps = new List<Collider2D>(8);
        readonly List<PlatformEnemy> contactEnemies = new List<PlatformEnemy>(2);

        BoxCollider2D playerShape;
        PlatformGenerator flightGenerator;
        SpriteRenderer powerupVisual;
        SpriteRenderer freezeVisual;
        Sensor ownedSensor;

        Vector2 pausedVelocity;
        float pausedAngularVelocity;
        float pausedAt;
        float flightRemaining;
        float protectionRemaining;
        float horizontalInput;
        float smoothedTilt;
        float neutralTilt;
        float verticalSpeedBeforePhysics;
        float knockbackUntil;
        float enemyKnockbackCooldownUntil;
        float feetBeforePhysics;
        float lastBounceFixedTime = float.NegativeInfinity;
        float lastStompFixedTime = float.NegativeInfinity;
        bool boostBeforeBounce;
        bool touchLeft;
        bool touchRight;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        float debugTargetY;
        float debugClimbSpeed;
#endif

        void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            playerShape = GetComponent<BoxCollider2D>();
            HighestY = Body.position.y;
        }

        void Update()
        {
            if (!IsAlive || IsPaused)
            {
                return;
            }

            if (ExternalInputSource == null)
            {
                horizontalInput = SampleHumanInput(Time.deltaTime);
            }
        }

        public void SetExternalInputSource(IClimbInputSource source)
        {
            ExternalInputSource = source;
            ResetInput();
            source?.Reset();
        }

        public float SampleHumanInput(float deltaTime)
        {
            switch (controlMode)
            {
                case PlatformerControlMode.Keyboard:
                {
                    Keyboard keyboard = Keyboard.current;

                    if (keyboard == null)
                    {
                        return 0f;
                    }

                    float rightInput = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) ? 1f : 0f;
                    float leftInput = (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) ? 1f : 0f;

                    return rightInput - leftInput;
                }

                case PlatformerControlMode.TouchButtons:
                {
                    float rightInput = touchRight ? 1f : 0f;
                    float leftInput = touchLeft ? 1f : 0f;

                    return rightInput - leftInput;
                }

                default:
                {
                    float rawTilt = TiltAvailable ? ReadTilt() - neutralTilt : 0f;
                    float adjustedTilt = Mathf.Max(0f, Mathf.Abs(rawTilt) - tiltDeadZone) / (1f - tiltDeadZone);
                    float direction = Mathf.Sign(rawTilt) * (invertTilt ? -1f : 1f);
                    float targetInput = Mathf.Clamp(adjustedTilt * tiltSensitivity, 0f, 1f) * direction;

                    float blendFactor =
                        tiltSmoothing <= 0f
                            ? 1f
                            : 1f - Mathf.Exp(-tiltSmoothing * deltaTime);

                    smoothedTilt = Mathf.Lerp(smoothedTilt, targetInput, blendFactor);

                    return smoothedTilt;
                }
            }
        }

        float ReadTilt()
        {
            Sensor sensor =
                GravitySensor.current != null
                    ? (Sensor)GravitySensor.current
                    : Accelerometer.current;

            if (sensor == null)
            {
                return 0f;
            }

            if (ownedSensor != null && ownedSensor != sensor)
            {
                ReleaseSensor();
            }

            if (!sensor.enabled)
            {
                InputSystem.EnableDevice(sensor);
                ownedSensor = sensor;
            }

            if (sensor is GravitySensor gravitySensor)
            {
                return gravitySensor.gravity.ReadValue().x;
            }

            return ((Accelerometer)sensor).acceleration.ReadValue().x;
        }

        public void CalibrateTilt()
        {
            neutralTilt = ReadTilt();
            ResetInput();
        }

        public void SetControlMode(PlatformerControlMode mode)
        {
            controlMode = mode;
            ResetInput();

            if (mode == PlatformerControlMode.DeviceTilt)
            {
                ReadTilt();
            }
            else
            {
                ReleaseSensor();
            }
        }

        public void SetTouchLeft(bool held) => touchLeft = held;
        public void SetTouchRight(bool held) => touchRight = held;

        public void ResetInput()
        {
            horizontalInput = 0f;
            smoothedTilt = 0f;
            touchLeft = false;
            touchRight = false;
        }

        void ReleaseSensor()
        {
            if (ownedSensor != null && ownedSensor.added)
            {
                InputSystem.DisableDevice(ownedSensor);
            }

            ownedSensor = null;
        }

        void OnDisable()
        {
            ResetInput();
            ReleaseSensor();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                ResetInput();
            }
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                ResetInput();
            }
        }

        public void SetPaused(bool paused)
        {
            if (IsPaused == paused)
            {
                return;
            }

            IsPaused = paused;
            Feedback?.SetPaused(paused);
            ResetInput();

            if (paused)
            {
                pausedVelocity = Body.linearVelocity;
                pausedAngularVelocity = Body.angularVelocity;
                pausedAt = Time.fixedTime;
                Body.simulated = false;
            }
            else
            {
                float pauseDuration = Time.fixedTime - pausedAt;
                knockbackUntil += pauseDuration;
                enemyKnockbackCooldownUntil += pauseDuration;

                Body.linearVelocity = pausedVelocity;
                Body.angularVelocity = pausedAngularVelocity;
                Body.simulated = IsAlive;
            }
        }

        public void ResetRun(Vector2 position, bool playing)
        {
            IsPaused = false;
            Feedback?.ResetFeedback();

            if (Body == null)
            {
                Body = GetComponent<Rigidbody2D>();
            }


            // Reset body position and velocity

            Body.simulated = false;
            Teleport(position);
            Body.linearVelocity = Vector2.zero;
            Body.angularVelocity = 0f;


            // Reset run statistics and bounce/knockback history

            HighestY = position.y;
            BounceCount = 0;
            LastBounceSpeed = 0f;
            verticalSpeedBeforePhysics = 0f;
            knockbackUntil = 0f;
            enemyKnockbackCooldownUntil = 0f;

            LastBouncedWasBreakable = false;
            HasUnrecoveredKnockback = false;
            LastBouncedBreakableTime = float.NegativeInfinity;
            LastKnockbackTime = float.NegativeInfinity;
            LastBouncedBreakablePos = Vector2.zero;
            LastKnockbackPos = Vector2.zero;
            LastBouncedBranchId = 0;
            HasBoost = false;

            ClearPowerups();

            lastBounceFixedTime = float.NegativeInfinity;
            lastStompFixedTime = float.NegativeInfinity;
            StepTime = float.NegativeInfinity;
            bouncedContacts.Clear();

            ResetInput();


            // Activate simulation when starting play

            IsAlive = playing;
            Body.gravityScale = gravityScale;
            Body.simulated = playing;
        }

        void Teleport(Vector2 position)
        {
            // Reset interpolation history; never sweep a MovePosition across the level.
            RigidbodyInterpolation2D interpolation = Body.interpolation;
            Body.interpolation = RigidbodyInterpolation2D.None;
            Body.position = position;
            transform.position = new Vector3(position.x, position.y, transform.position.z);
            Body.interpolation = interpolation;
        }

        void FixedUpdate()
        {
            if (!IsAlive || IsPaused)
            {
                return;
            }

            HighestY = Mathf.Max(HighestY, Body.position.y);

            Vector2 velocity = Body.linearVelocity;
            float deltaTime = Time.fixedDeltaTime;


            // Update rocket flight and post-flight enemy protection

            if (IsFlying)
            {
                Body.gravityScale = 0f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (DebugFlying)
                {
                    float remainingHeight = debugTargetY - Body.position.y;
                    velocity.y = Mathf.Min(debugClimbSpeed, Mathf.Max(0f, remainingHeight) / deltaTime);
                    flightRemaining = 2f * deltaTime;

                    if (remainingHeight <= .001f)
                    {
                        AlignForLanding();
                        velocity.x = 0f;
                        DebugFlying = false;
                        flightRemaining = deltaTime;
                    }
                }
                else
#endif
                {
                    velocity.y = Mathf.MoveTowards(
                        Mathf.Max(0f, velocity.y),
                        rocketSpeed,
                        rocketSpeed * 6f * deltaTime
                    );
                }

                flightGenerator.EnsureFlightCoverage(Body.position.y + velocity.y * deltaTime);
                flightRemaining = Mathf.Max(0f, flightRemaining - deltaTime);

                if (!IsFlying)
                {
                    protectionRemaining = rocketExitProtection;
                    Body.gravityScale = gravityScale;
                    ClimbAudioEvents.RaiseRocketEnd(Body.position);
                }
            }
            else
            {
                Body.gravityScale = gravityScale;
                protectionRemaining = Mathf.Max(0f, protectionRemaining - deltaTime);
            }

            if (powerupVisual != null)
            {
                powerupVisual.enabled = IsFlying;
            }


            // Apply horizontal steering and screen wrapping

            if (ExternalInputSource != null)
            {
                horizontalInput = Mathf.Clamp(
                    ExternalInputSource.SampleHorizontalInput(this, deltaTime),
                    -1f,
                    1f
                );
            }

            float steeringMultiplier = IsFlying ? rocketSteeringMultiplier : 1f;

            if (Time.fixedTime >= knockbackUntil)
            {
                float targetVelocityX = horizontalInput * moveSpeed * steeringMultiplier + windStrength;
                float responseRate = Mathf.Abs(horizontalInput) < 0.001f ? deceleration : acceleration;

                velocity.x = Mathf.MoveTowards(velocity.x, targetVelocityX, responseRate * Time.fixedDeltaTime);
            }

            if (Mathf.Abs(Body.position.x) > horizontalLimit)
            {
                if (screenWrapping)
                {
                    float wrappedX =
                        Mathf.Repeat(Body.position.x + horizontalLimit, horizontalLimit * 2f) - horizontalLimit;

                    Teleport(new Vector2(wrappedX, Body.position.y));
                }
                else
                {
                    float clampedX = Mathf.Clamp(Body.position.x, -horizontalLimit, horizontalLimit);
                    Teleport(new Vector2(clampedX, Body.position.y));

                    if (Mathf.Sign(velocity.x) == Mathf.Sign(Body.position.x))
                    {
                        velocity.x = 0f;
                    }
                }
            }

            Body.linearVelocity = velocity;


            // Snapshot pre-solver vertical speed and collider bounds so TryBounce and CrossesTop
            // inspect incoming motion before Unity's Physics2D solver modifies velocity.

            verticalSpeedBeforePhysics = velocity.y;

            if (playerShape == null)
            {
                playerShape = GetComponent<BoxCollider2D>();
            }

            Vector3 scale = transform.lossyScale;
            float scaledHalfHeight = playerShape.size.y * Mathf.Abs(scale.y) * 0.5f;
            Vector2 scaledOffset = new Vector2(playerShape.offset.x * scale.x, playerShape.offset.y * scale.y);
            Vector2 scaledSize = new Vector2(
                playerShape.size.x * Mathf.Abs(scale.x),
                playerShape.size.y * Mathf.Abs(scale.y)
            );

            feetBeforePhysics = Body.position.y + scaledOffset.y - scaledHalfHeight;
            StepStartBounds = new Bounds(Body.position + scaledOffset, scaledSize);
            StepVelocity = velocity + Physics2D.gravity * (Body.gravityScale * Time.fixedDeltaTime);
            StepTime = Time.fixedTime;
        }

        void OnCollisionEnter2D(Collision2D collision) => TryBounce(collision);
        void OnCollisionStay2D(Collision2D collision) => TryBounce(collision);
        void OnCollisionExit2D(Collision2D collision) => bouncedContacts.Remove(collision.collider);

        void TryBounce(Collision2D collision)
        {
            bool cannotBounce =
                !IsAlive ||
                IsPaused ||
                IsFlying ||
                lastBounceFixedTime == Time.fixedTime ||
                collision.collider.GetComponent<PlatformEffector2D>() == null;

            if (cannotBounce)
            {
                return;
            }


            // Resolve any enemy standing on this branch before landing bounce

            contactEnemies.Clear();
            collision.collider.GetComponentsInChildren(false, contactEnemies);

            for (int i = 0; i < contactEnemies.Count; i++)
            {
                contactEnemies[i].ResolvePlatformContact(this);
            }

            contactEnemies.Clear();

            bool skipLanding =
                !IsAlive ||
                lastBounceFixedTime == Time.fixedTime ||
                bouncedContacts.Contains(collision.collider) ||
                verticalSpeedBeforePhysics > 0f;

            if (skipLanding)
            {
                return;
            }


            // Validate incoming relative velocity and one-way surface clearance

            PlatformerMovingPlatform mover = collision.collider.GetComponent<PlatformerMovingPlatform>();

            float platformVelocityY;

            if (mover != null)
            {
                platformVelocityY = mover.StepVelocity.y;
            }
            else if (collision.rigidbody != null)
            {
                platformVelocityY = collision.rigidbody.linearVelocity.y;
            }
            else
            {
                platformVelocityY = 0f;
            }

            float incomingVelocityY = verticalSpeedBeforePhysics - Gravity * Time.fixedDeltaTime;

            if (incomingVelocityY - platformVelocityY > 0f)
            {
                return;
            }

            // Use incoming geometry and motion, not velocity already changed by the solver.
            if (mover != null && feetBeforePhysics < mover.StepStartTop - Physics2D.defaultContactOffset * 2f)
            {
                return;
            }

            PlatformerBreakablePlatform breakable = collision.collider.GetComponent<PlatformerBreakablePlatform>();

            if (breakable != null && breakable.IsBreaking)
            {
                return;
            }


            // Apply bounce on first upward-facing contact

            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint2D contact = collision.GetContact(i);

                if (contact.normal.y < 0.5f)
                {
                    continue;
                }

                LeafPowerup pickup = collision.collider.GetComponentInChildren<LeafPowerup>();
                bool springLanding = pickup != null && pickup.TryLandOnBase(this);

                if (!springLanding)
                {
                    float takeoffSpeed = HasBoost ? boostedBounceSpeed : bounceSpeed;
                    ApplyBounce(takeoffSpeed, false);
                }

                bouncedContacts.Add(collision.collider);

                if (mover != null)
                {
                    mover.ReleaseBouncingPlayer();
                }

                HasUnrecoveredKnockback = false;
                LastBouncedBranchId = collision.collider.GetInstanceID();

                if (breakable != null)
                {
                    LastBouncedWasBreakable = true;
                    LastBouncedBreakableTime = Time.fixedTime;
                    LastBouncedBreakablePos = collision.collider.bounds.center;
                }
                else
                {
                    LastBouncedWasBreakable = false;
                }

                float impact = platformVelocityY - incomingVelocityY;

                ClimbAudioEvents.RaiseLand(contact.point, impact, breakable != null);
                Feedback?.Land(contact.point, impact, collision.collider, springLanding);
                BranchBounced?.Invoke(contact.point, impact);
                PlatformBounced?.Invoke(collision.collider, contact.point, impact, springLanding);

                if (breakable != null)
                {
                    breakable.OnPlayerBounce();
                }

                break;
            }
        }

        // One bounce writer, with enemy stomps taking priority over a same-step platform landing.
        void ApplyBounce(float strength, bool stomp)
        {
            if (lastBounceFixedTime != Time.fixedTime)
            {
                boostBeforeBounce = HasBoost;
                BounceCount++;
            }

            if (stomp)
            {
                HasBoost = boostBeforeBounce;
                HasUnrecoveredKnockback = false;
                LastBouncedWasBreakable = false;
            }
            else
            {
                HasBoost = false;
            }

            LastBounceSpeed = Mathf.Max(0.1f, strength);
            Body.linearVelocity = new Vector2(Body.linearVelocity.x, LastBounceSpeed);
            lastBounceFixedTime = Time.fixedTime;

            if (stomp)
            {
                lastStompFixedTime = Time.fixedTime;
            }
        }

        internal bool BounceFromEnemy(float strength)
        {
            if (!IsAlive || IsPaused)
            {
                return false;
            }

            if (lastStompFixedTime == Time.fixedTime)
            {
                return true;
            }

            ApplyBounce(strength, true);

            return true;
        }

        public void CollectBoost()
        {
            if (IsAlive && !IsPaused)
            {
                HasBoost = true;
            }
        }

        // A pickup and a hazard can enter on the same step. Resolve the pickup before damage
        // regardless of the order in which the physics engine dispatches trigger callbacks.
        internal void CollectOverlappingDefences()
        {
            defenceOverlaps.Clear();
            playerShape.Overlap(defenceFilter, defenceOverlaps);

            for (int i = 0; i < defenceOverlaps.Count; i++)
            {
                if (defenceOverlaps[i].TryGetComponent<LeafPowerup>(out LeafPowerup pickup))
                {
                    pickup.TryCollectDefence(playerShape);
                }
            }
        }

        internal void BounceFromSpring()
        {
            ApplyBounce(bounceSpeed * springSpeedMultiplier, false);

            Vector2 point = new Vector2(Body.position.x, playerShape.bounds.min.y);

            ClimbAudioEvents.RaiseSpring(point);
            Feedback?.Spring(point);
            SpringActivated?.Invoke(point);
            PowerupActivated?.Invoke(ClimbPowerup.Spring, point);
        }

        internal void NotifyFreezeActivated(Vector2 point) => PowerupActivated?.Invoke(ClimbPowerup.Freeze, point);
        internal void NotifyEnemyStomped(PlatformEnemy enemy, Vector2 pos, int reward) => EnemyStomped?.Invoke(enemy, pos, reward);
        internal void NotifyEnemyKnockback(PlatformEnemy enemy, Vector2 pos) => EnemyKnockedBack?.Invoke(enemy, pos);

        // Check horizontal overlap at the instant descending feet cross the top.
        internal bool CrossesTop(Bounds target, Vector2 targetVelocity)
        {
            if (StepTime != Time.fixedTime || StepVelocity.y >= 0f)
            {
                return false;
            }

            Vector2 relativeTravel = (StepVelocity - targetVelocity) * Time.fixedDeltaTime;
            float verticalGap = StepStartBounds.min.y - target.max.y;
            float tolerance = Physics2D.defaultContactOffset * 2f;

            bool outOfVerticalWindow =
                relativeTravel.y >= 0f ||
                verticalGap < -tolerance ||
                verticalGap > -relativeTravel.y + 0.001f;

            if (outOfVerticalWindow)
            {
                return false;
            }

            float horizontalTravelAtCrossing = relativeTravel.x * Mathf.Clamp01(verticalGap / -relativeTravel.y);
            float inset = StepStartBounds.size.x * 0.1f;

            float overlapRight = Mathf.Min(StepStartBounds.max.x - inset + horizontalTravelAtCrossing, target.max.x);
            float overlapLeft = Mathf.Max(StepStartBounds.min.x + inset + horizontalTravelAtCrossing, target.min.x);

            return overlapRight - overlapLeft > tolerance;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void StartDebugSkip(float peak, float height, float duration, PlatformGenerator generator)
        {
            float baseHeight =
                DebugFlying
                    ? debugTargetY
                    : Mathf.Max(peak, HighestY, Body.position.y);

            debugTargetY = baseHeight + height;
            debugClimbSpeed = (DebugFlying ? height : debugTargetY - Body.position.y) / duration;

            DebugFlying = true;
            flightGenerator = generator;
            flightRemaining = duration;
            knockbackUntil = 0f;

            ClimbAudioEvents.RaiseRocketStart(Body.position);
            Feedback?.RocketStart();
            ShowPowerup(ref powerupVisual, generator.DebugRocketSprite, Vector3.down, "Active rocket");
        }

        void AlignForLanding()
        {
            float highestBranchTop = float.NegativeInfinity;
            float landingX = Body.position.x;

            foreach (Transform branch in flightGenerator.Platforms)
            {
                if (!branch || !branch.TryGetComponent<BoxCollider2D>(out BoxCollider2D surface) || !surface.isActiveAndEnabled)
                {
                    continue;
                }

                Bounds bounds = surface.bounds;

                if (bounds.max.y >= playerShape.bounds.min.y - .05f || bounds.max.y <= highestBranchTop)
                {
                    continue;
                }

                highestBranchTop = bounds.max.y;
                landingX = bounds.center.x;
            }

            float clampedLandingX = Mathf.Clamp(landingX, -horizontalLimit, horizontalLimit);
            Teleport(new Vector2(clampedLandingX, Body.position.y));
        }
#endif

        internal void StartRocket(Sprite sprite, PlatformGenerator generator)
        {
            flightGenerator = generator;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DebugFlying)
            {
                return;
            }
#endif

            flightRemaining = Mathf.Max(0.1f, rocketDuration);
            knockbackUntil = 0f;
            HasUnrecoveredKnockback = false;
            LastBouncedWasBreakable = false;

            // Start climbing on collection, including when caught on the way down.
            float climbVelocityY = Mathf.Max(rocketSpeed * 0.35f, Body.linearVelocity.y);
            Body.linearVelocity = new Vector2(Body.linearVelocity.x, climbVelocityY);

            ClimbAudioEvents.RaiseRocketStart(Body.position);
            Feedback?.RocketStart();
            ShowPowerup(ref powerupVisual, sprite, Vector3.down, "Active rocket");
            PowerupActivated?.Invoke(ClimbPowerup.Rocket, Body.position);
        }

        internal void ShowFreeze(Sprite sprite) => ShowPowerup(ref freezeVisual, sprite, Vector3.up, "Freeze aura");

        internal void HideFreeze()
        {
            if (freezeVisual != null)
            {
                freezeVisual.enabled = false;
            }
        }

        void ShowPowerup(ref SpriteRenderer visual, Sprite sprite, Vector3 offset, string visualName)
        {
            if (visual == null)
            {
                visual = new GameObject(visualName).AddComponent<SpriteRenderer>();
                visual.transform.SetParent(transform, false);

                SpriteRenderer art = GetComponentInChildren<SpriteRenderer>();

                if (art != null)
                {
                    visual.sharedMaterial = art.sharedMaterial;
                    visual.sortingLayerID = art.sortingLayerID;
                    visual.sortingOrder = art.sortingOrder + 2;
                }

                visual.transform.localPosition = offset * 0.72f;
                visual.transform.localScale = Vector3.one * 0.86f;
            }

            visual.sprite = sprite;
            visual.enabled = true;
        }

        void ClearPowerups()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DebugFlying = false;
#endif

            flightRemaining = 0f;
            protectionRemaining = 0f;
            HideFreeze();
            flightGenerator = null;

            if (powerupVisual != null)
            {
                powerupVisual.enabled = false;
            }

            Body.gravityScale = gravityScale;
        }

        public bool TryApplyEnemyKnockback(
            float enemyX,
            float horizontal,
            float vertical,
            float cooldown,
            float steeringSuppression = 0.2f)
        {
            horizontal = Mathf.Max(0f, horizontal);
            vertical = Mathf.Max(0f, vertical);

            bool cannotApply =
                !IsAlive ||
                IsPaused ||
                !Body.simulated ||
                Time.fixedTime < enemyKnockbackCooldownUntil ||
                (horizontal == 0f && vertical == 0f);

            if (cannotApply)
            {
                return false;
            }

            float direction = Body.position.x < enemyX ? -1f : 1f;

            // An opposing incoming velocity must not cancel the outward hit. Keep
            // faster outward motion, and preserve zero-axis/no-hit behavior.
            Vector2 velocity = Body.linearVelocity;

            if (horizontal > 0f)
            {
                velocity.x = direction * Mathf.Max(horizontal, direction * velocity.x);
            }

            if (vertical > 0f)
            {
                velocity.y -= vertical;
            }

            Body.linearVelocity = velocity;

            if (horizontal > 0f)
            {
                knockbackUntil = Time.fixedTime + Mathf.Max(0f, steeringSuppression);
            }

            enemyKnockbackCooldownUntil = Time.fixedTime + Mathf.Max(0f, cooldown);
            HasUnrecoveredKnockback = true;
            LastKnockbackTime = Time.fixedTime;
            LastKnockbackPos = Body.position;

            ClimbAudioEvents.RaisePlayerKnockback(Body.position);

            return true;
        }

        public void Stop()
        {
            IsAlive = false;
            Feedback?.StopGameplayEffects();
            ClearPowerups();
            ResetInput();

            Body.linearVelocity = Vector2.zero;
            Body.simulated = false;
        }
    }
}
