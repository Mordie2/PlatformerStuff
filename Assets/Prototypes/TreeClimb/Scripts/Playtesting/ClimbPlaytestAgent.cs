using System;
using System.Diagnostics;
using UnityEngine;

namespace TreeClimb
{
    public enum ClimbAgentState
    {
        Initializing = 0,
        Observing = 1,
        SelectingTarget = 2,
        Ascending = 3,
        ApproachingApex = 4,
        Descending = 5,
        CorrectingTrajectory = 6,
        AvoidingHazard = 7,
        PreparingStomp = 8,
        CollectingPowerup = 9,
        SpringTraversal = 10,
        RocketFlight = 11,
        RocketExitRecovery = 12,
        EmergencyLanding = 13,
        RecoveringMissedTarget = 14,
        Falling = 15,
        Dead = 16,
        WaitingForRestart = 17
    }

    public sealed class ClimbPlaytestAgent : MonoBehaviour, IClimbAgentBrain
    {
        [SerializeField] ClimbAgentProfile profile;
        GameManager gameManager;
        PlayerController player;
        PlatformGenerator generator;

        readonly PerceptionSnapshot snapshot = new PerceptionSnapshot();
        readonly ClimbAgentPerception perception = new ClimbAgentPerception();
        readonly ClimbTrajectoryPredictor predictor = new ClimbTrajectoryPredictor();
        readonly ClimbTargetEvaluator evaluator = new ClimbTargetEvaluator();
        readonly ClimbMovementController movement = new ClimbMovementController();

        System.Random agentRandom = new System.Random(1);
        int agentSeed = 1;
        float decisionTimer;
        bool forceNextDecision;
        bool springActiveThisJump;
        bool wasFlyingLastTick;
        float rocketExitRecoveryTimer;
        int missedTargetBranchId;
        bool eventsBound;
        float simulatedTime;
        float stateStartTime;
        bool visualArcEnabled;

        public const int MaxTrailPoints = 64;
        readonly Vector2[] trailRing = new Vector2[MaxTrailPoints];
        int trailHead;
        int trailCount;

        public ClimbAgentProfile Profile => profile;
        public PerceptionSnapshot Snapshot => snapshot;
        public ClimbTrajectoryPredictor Predictor => predictor;
        public ClimbTargetEvaluator Evaluator => evaluator;
        public ClimbMovementController Movement => movement;
        public ClimbAgentState State { get; private set; } = ClimbAgentState.Initializing;
        public string StateEntryReason { get; private set; } = "Created";
        public float TimeInState => Mathf.Max(0f, simulatedTime - stateStartTime);
        public bool IsDynamicallyConfigured { get; private set; }
        public int AgentSeed => agentSeed;

        // Per-tick profiling metrics (ms)
        public double LastPerceptionMs { get; private set; }
        public double LastTrajectoryMs { get; private set; }
        public double LastDecisionMs { get; private set; }

        // Live run counters
        public int SuccessfulLandings { get; private set; }
        public int MissedTargets { get; private set; }
        public int EmergencyRecoveries { get; private set; }
        public int EnemyStomps { get; private set; }
        public int PowerupsCollected { get; private set; }
        public int NearMisses { get; private set; }
        public int LastPredictedBranchId { get; private set; }
        public float LastPredictedLandX { get; private set; }
        public float LastPredictedLandTime { get; private set; }
        public bool HasLaunchPrediction => LastPredictedBranchId != 0 && LastPredictedLandTime > 0.02f;
        bool captureNextLaunchPrediction;

        public bool BuildVisualTrajectory { get => visualArcEnabled; set => visualArcEnabled = value; }
        public int TrailCount => trailCount;

        public Vector2 GetTrailPoint(int index)
        {
            if (index < 0 || index >= trailCount) return Vector2.zero;
            int idx = (trailHead + index) % MaxTrailPoints;
            return trailRing[idx];
        }

        public void Configure(GameManager gm, ClimbAgentProfile agentProfile, int seed)
        {
            gameManager = gm;
            player = gm != null ? gm.player : null;
            generator = gm != null ? gm.platformGenerator : null;
            profile = agentProfile != null ? agentProfile : ClimbAgentProfile.CreateRuntimePreset(AgentPresetKind.Expert);
            agentSeed = seed == 0 ? 1 : seed;
            IsDynamicallyConfigured = false;
            BindGameplayEvents();
            ResetRunState();
        }

        public void NotifyDynamicProfileEdit() => IsDynamicallyConfigured = true;

        void BindGameplayEvents()
        {
            if (eventsBound || player == null) return;
            player.PlatformBounced += OnPlayerBounced;
            player.PowerupActivated += OnPowerupActivated;
            player.EnemyStomped += OnEnemyStomped;
            if (gameManager != null) gameManager.DeathOccurred += OnPlayerDeath;
            eventsBound = true;
        }

        void UnbindGameplayEvents()
        {
            if (!eventsBound) return;
            if (player != null)
            {
                player.PlatformBounced -= OnPlayerBounced;
                player.PowerupActivated -= OnPowerupActivated;
                player.EnemyStomped -= OnEnemyStomped;
            }
            if (gameManager != null) gameManager.DeathOccurred -= OnPlayerDeath;
            eventsBound = false;
        }

        void OnDestroy() => UnbindGameplayEvents();

        public void ResetRunState()
        {
            agentRandom = new System.Random(agentSeed == 0 ? 1 : agentSeed);
            perception.Reset();
            evaluator.Reset();
            movement.Reset();
            snapshot.Clear();
            predictor.hasSelectedArc = false;
            decisionTimer = 0f;
            forceNextDecision = true;
            springActiveThisJump = false;
            wasFlyingLastTick = false;
            rocketExitRecoveryTimer = 0f;
            missedTargetBranchId = 0;
            simulatedTime = 0f;
            trailHead = trailCount = 0;
            SuccessfulLandings = MissedTargets = EmergencyRecoveries = EnemyStomps = PowerupsCollected = NearMisses = 0;
            LastPredictedBranchId = 0;
            LastPredictedLandX = LastPredictedLandTime = 0f;
            captureNextLaunchPrediction = true;
            LastPerceptionMs = LastTrajectoryMs = LastDecisionMs = 0.0;
            TransitionTo(ClimbAgentState.Observing, "Run reset");
        }

        void OnPlayerBounced(Collider2D col, Vector2 point, float impact, bool isSpring)
        {
            SuccessfulLandings++;
            int landedId = col != null ? col.GetInstanceID() : 0;
            evaluator.NotifyPlatformLanded(landedId, player != null ? player.HighestY : point.y, gameManager != null ? gameManager.Score : 0);
            if (evaluator.HasSelectedCandidate)
            {
                if (landedId != 0 && evaluator.SelectedCandidate.branchId != 0 && landedId != evaluator.SelectedCandidate.branchId)
                {
                    MissedTargets++;
                    missedTargetBranchId = evaluator.SelectedCandidate.branchId;
                    if (evaluator.SelectedCandidate.isEmergencyBelow)
                        EmergencyRecoveries++;
                }
            }
            springActiveThisJump = isSpring;
            forceNextDecision = true;
            captureNextLaunchPrediction = true;
        }

        void OnPowerupActivated(ClimbPowerup kind, Vector2 pos)
        {
            PowerupsCollected++;
            if (kind == ClimbPowerup.Spring) springActiveThisJump = true;
            forceNextDecision = true;
        }

        void OnEnemyStomped(PlatformEnemy enemy, Vector2 pos, int reward)
        {
            EnemyStomps++;
            springActiveThisJump = false;
            forceNextDecision = true;
        }

        void OnPlayerDeath(ClimbDeathOrigin origin, Vector2 hazardPos)
        {
            TransitionTo(ClimbAgentState.Dead, $"Died ({origin})");
        }

        public float DecideHorizontalInput(PlayerController ctrl, float fixedDelta)
        {
            using (ClimbProfilerMarkers.PlaytestDecision.Auto())
            {
                if (ctrl == null || gameManager == null || generator == null || !ctrl.IsAlive)
                {
                    if (gameManager != null && gameManager.IsGameOver)
                        TransitionTo(ClimbAgentState.WaitingForRestart, "Awaiting restart");
                    return 0f;
                }

                simulatedTime += fixedDelta;
                PushTrailPoint(ctrl.Body != null ? ctrl.Body.position : (Vector2)ctrl.transform.position);

                long t0 = Stopwatch.GetTimestamp();
                perception.Capture(gameManager, ctrl, generator, profile, snapshot, simulatedTime);
                long t1 = Stopwatch.GetTimestamp();
                LastPerceptionMs = (t1 - t0) * 1000.0 / Stopwatch.Frequency;

                // Track rocket exit & falling below intended target
                if (wasFlyingLastTick && !snapshot.player.isFlying)
                {
                    rocketExitRecoveryTimer = 0.9f;
                    forceNextDecision = true;
                }
                wasFlyingLastTick = snapshot.player.isFlying;
                if (rocketExitRecoveryTimer > 0f)
                    rocketExitRecoveryTimer = Mathf.Max(0f, rocketExitRecoveryTimer - fixedDelta);

                // Near-miss detector for moving projectiles / enemies
                CheckNearMisses();

                decisionTimer -= fixedDelta;
                bool intervalElapsed = decisionTimer <= 0f;
                bool emergencyReeval = !evaluator.HasSelectedCandidate
                    || (snapshot.player.velocity.y < -2f && evaluator.SelectedCandidate.topY > snapshot.player.feetY + 0.2f);

                if (forceNextDecision || intervalElapsed || emergencyReeval)
                {
                    float dtEval = Mathf.Max(fixedDelta, profile != null ? profile.decisionInterval : 0.05f);
                    long e0 = Stopwatch.GetTimestamp();
                    evaluator.Evaluate(snapshot, profile, dtEval, agentRandom);
                    long e1 = Stopwatch.GetTimestamp();
                    LastTrajectoryMs = (e1 - e0) * 1000.0 / Stopwatch.Frequency;

                    decisionTimer = profile != null ? Mathf.Max(fixedDelta, profile.decisionInterval) : 0.05f;
                    forceNextDecision = false;
                }

                var target = evaluator.SelectedCandidate;
                bool hasTarget = evaluator.HasSelectedCandidate;
                if (snapshot.player.isFlying && !hasTarget && snapshot.platforms.Count > 0)
                    hasTarget = TryBuildRocketExitTarget(snapshot, out target);

                if (captureNextLaunchPrediction && hasTarget && !snapshot.player.isFlying)
                {
                    LastPredictedBranchId = target.branchId;
                    LastPredictedLandX = target.aimX;
                    LastPredictedLandTime = target.landingTime;
                    captureNextLaunchPrediction = false;
                }

                float input = movement.ComputeHorizontalInput(snapshot, target, hasTarget, profile, simulatedTime, fixedDelta, agentRandom);

                UpdateAgentState(hasTarget, target);

                if (visualArcEnabled && hasTarget)
                    predictor.BuildVisualArcPolicy(snapshot.player, movement.LastIssuedInput, movement.SelectedPolicyU1, movement.SelectedPolicySwitchFrac, Mathf.Clamp(target.landingTime, 0.05f, 1.4f));
                else
                    predictor.hasSelectedArc = false;

                long tEnd = Stopwatch.GetTimestamp();
                LastDecisionMs = (tEnd - t0) * 1000.0 / Stopwatch.Frequency;
                return input;
            }
        }

        static bool TryBuildRocketExitTarget(PerceptionSnapshot snap, out CandidateEvaluation exitTarget)
        {
            exitTarget = default;
            var p = snap.player;
            float approxExitY = p.feetY + p.rocketSpeed * p.flightRemaining + (p.rocketSpeed * p.rocketSpeed) / (2f * Mathf.Max(1f, p.gravity));
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < snap.platforms.Count; i++)
            {
                var pl = snap.platforms[i];
                if (pl.isBreaking) continue;
                float dy = pl.topY - approxExitY;
                if (dy > 1.2f || dy < -9f) continue;
                float sc = pl.width * 0.8f - Mathf.Abs(dy + 2.5f) * 0.25f - (pl.hasEnemy ? 2.5f : 0f);
                if (sc > bestScore)
                {
                    bestScore = sc;
                    exitTarget = new CandidateEvaluation
                    {
                        branchId = pl.branchId,
                        aimX = pl.position.x,
                        safeMinX = pl.position.x - pl.width * 0.35f,
                        safeMaxX = pl.position.x + pl.width * 0.35f,
                        landingTime = Mathf.Max(0.25f, p.flightRemaining + 0.3f),
                        topY = pl.topY,
                        isReachable = true
                    };
                }
            }
            return bestScore > float.NegativeInfinity;
        }

        void UpdateAgentState(bool hasTarget, in CandidateEvaluation target)
        {
            var p = snapshot.player;
            if (p.isFlying)
            {
                TransitionTo(ClimbAgentState.RocketFlight, "Rocket thrust active");
                return;
            }
            if (rocketExitRecoveryTimer > 0f)
            {
                TransitionTo(ClimbAgentState.RocketExitRecovery, "Recovering after rocket exit");
                return;
            }
            if (springActiveThisJump && p.velocity.y > 0f)
            {
                TransitionTo(ClimbAgentState.SpringTraversal, "Spring high jump");
                return;
            }
            if (!hasTarget)
            {
                TransitionTo(p.velocity.y < -1f ? ClimbAgentState.Falling : ClimbAgentState.Observing, "Searching for reachable platform");
                return;
            }
            if (target.isEmergencyBelow)
            {
                TransitionTo(ClimbAgentState.EmergencyLanding, $"Recovering onto lower branch #{target.branchId}");
                return;
            }
            if (target.hazardRisk >= 0.35f)
            {
                TransitionTo(ClimbAgentState.AvoidingHazard, "Avoiding enemy/projectile hazard");
                return;
            }
            if (target.stompChosen)
            {
                TransitionTo(ClimbAgentState.PreparingStomp, $"Targeting enemy stomp on #{target.branchId}");
                return;
            }
            if (target.hasPowerup)
            {
                TransitionTo(ClimbAgentState.CollectingPowerup, $"Steering toward {target.powerupKind}");
                return;
            }
            if (missedTargetBranchId != 0 && p.velocity.y < 0f && Mathf.Abs(p.feetY - target.topY) < 1.2f && target.branchId != missedTargetBranchId)
            {
                TransitionTo(ClimbAgentState.RecoveringMissedTarget, "Re-aligned after missed target");
                return;
            }
            if (p.velocity.y > 2.0f)
                TransitionTo(ClimbAgentState.Ascending, $"Climbing toward #{target.branchId}");
            else if (p.velocity.y > -1.2f)
                TransitionTo(ClimbAgentState.ApproachingApex, "Apex window steering");
            else if (Mathf.Abs(p.position.x - target.aimX) > (target.safeMaxX - target.safeMinX) * 0.5f)
                TransitionTo(ClimbAgentState.CorrectingTrajectory, "Aligning horizontal descent");
            else
                TransitionTo(ClimbAgentState.Descending, $"Descending onto #{target.branchId}");
        }

        void TransitionTo(ClimbAgentState next, string reason)
        {
            if (State == next) return;
            State = next;
            StateEntryReason = reason;
            stateStartTime = simulatedTime;
        }

        void CheckNearMisses()
        {
            var p = snapshot.player;
            if (p.protectedFromEnemies || p.freezeRemaining > 0.1f) return;
            float hitR = p.colliderSize.x * 0.5f;
            for (int i = 0; i < snapshot.projectiles.Count; i++)
            {
                var proj = snapshot.projectiles[i];
                float dist = Vector2.Distance(p.position, proj.position) - proj.radius - hitR;
                if (dist > 0.02f && dist < 0.25f)
                    NearMisses++;
            }
        }

        void PushTrailPoint(Vector2 pt)
        {
            int idx = (trailHead + trailCount) % MaxTrailPoints;
            trailRing[idx] = pt;
            if (trailCount < MaxTrailPoints) trailCount++;
            else trailHead = (trailHead + 1) % MaxTrailPoints;
        }

        public string GetSelectedExplanation()
        {
            if (!evaluator.HasSelectedCandidate) return evaluator.LastDecisionReason;
            return ClimbTargetEvaluator.FormatCandidateExplanation(evaluator.SelectedCandidate);
        }
    }
}
