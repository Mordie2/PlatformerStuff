using UnityEngine;

namespace TreeClimb
{
    public sealed class ClimbMovementController
    {
        struct DelayedCommand
        {
            public float timestamp;
            public float input;
        }

        struct MpcPolicy
        {
            public float u0;
            public float u1;
            public float switchFrac;
        }

        const int DelayQueueCapacity = 64;
        readonly DelayedCommand[] delayRing = new DelayedCommand[DelayQueueCapacity];
        readonly MpcPolicy[] candidatePolicies = new MpcPolicy[20];
        int ringHead;
        int ringCount;
        float noiseTimer;
        float currentNoiseOffset;

        public float LastRawDesiredInput { get; private set; }
        public float LastIssuedInput { get; private set; }
        public float SelectedPolicyU1 { get; private set; }
        public float SelectedPolicySwitchFrac { get; private set; } = 1f;
        public int LastMpcPoliciesEvaluated { get; private set; }

        public void Reset()
        {
            ringHead = 0;
            ringCount = 0;
            noiseTimer = 0f;
            currentNoiseOffset = 0f;
            LastRawDesiredInput = 0f;
            LastIssuedInput = 0f;
            SelectedPolicyU1 = 0f;
            SelectedPolicySwitchFrac = 1f;
            LastMpcPoliciesEvaluated = 0;
        }

        public float ComputeHorizontalInput(
            PerceptionSnapshot snapshot,
            in CandidateEvaluation target,
            bool hasTarget,
            ClimbAgentProfile profile,
            float simTime,
            float fixedDelta,
            System.Random agentRandom)
        {
            if (profile == null || snapshot == null) return 0f;
            var player = snapshot.player;

            float rawDesired;
            SelectedPolicyU1 = 0f;
            SelectedPolicySwitchFrac = 1f;
            LastMpcPoliciesEvaluated = 0;

            if (!hasTarget)
            {
                rawDesired = Mathf.Clamp(-player.position.x * 0.25f - player.velocity.x * 0.08f, -0.5f, 0.5f);
            }
            else if (player.isFlying)
            {
                float dx = WrapDelta(player.position.x, target.aimX, player.horizontalLimit, player.screenWrapping && profile.wrapAwareness > 0.25f);
                rawDesired = ComputePredictiveSteerLegacy(player.velocity.x, dx, Mathf.Max(0.25f, target.landingTime), -0.3f, 0.3f, player);
            }
            else if (profile.useLegacyPlanner || !profile.enableMpcSteering)
            {
                bool allowWrap = player.screenWrapping && profile.wrapAwareness >= 0.2f;
                float dx = WrapDelta(player.position.x, target.aimX, player.horizontalLimit, allowWrap);
                if (!allowWrap && target.usesWrap)
                    dx = target.aimX - player.position.x;

                float halfPocket = Mathf.Max(0.08f, (target.safeMaxX - target.safeMinX) * 0.5f);
                float leftSlack = target.safeMinX - target.aimX;
                float rightSlack = target.safeMaxX - target.aimX;
                rawDesired = ComputePredictiveSteerLegacy(player.velocity.x, dx, target.landingTime, leftSlack, rightSlack, player);
                if (halfPocket < 0.25f)
                    rawDesired = Mathf.Clamp(rawDesired * 1.1f, -1f, 1f);
            }
            else
            {
                rawDesired = EvaluateMpcSteer(snapshot, target, profile);
            }

            rawDesired *= Mathf.Lerp(0.65f, 1f, profile.steeringAccuracy);

            if (profile.steeringNoise > 0.001f && agentRandom != null)
            {
                noiseTimer -= fixedDelta;
                if (noiseTimer <= 0f)
                {
                    noiseTimer = 0.08f + (float)agentRandom.NextDouble() * 0.14f;
                    currentNoiseOffset = ((float)agentRandom.NextDouble() * 2f - 1f) * profile.steeringNoise;
                }
                rawDesired = Mathf.Clamp(rawDesired + currentNoiseOffset, -1f, 1f);
            }

            LastRawDesiredInput = rawDesired;

            float delay = Mathf.Max(0f, profile.reactionDelay);
            if (delay <= fixedDelta * 0.5f)
            {
                LastIssuedInput = rawDesired;
                return rawDesired;
            }

            float jitter = profile.reactionDelayVariance > 0f && agentRandom != null
                ? ((float)agentRandom.NextDouble() * 2f - 1f) * profile.reactionDelayVariance
                : 0f;
            float effectiveDelay = Mathf.Max(0f, delay + jitter);

            PushDelaySample(simTime, rawDesired);
            float delayed = SampleDelayed(simTime - effectiveDelay, rawDesired);
            LastIssuedInput = delayed;
            return delayed;
        }

        float EvaluateMpcSteer(PerceptionSnapshot snapshot, in CandidateEvaluation target, ClimbAgentProfile profile)
        {
            var player = snapshot.player;
            float tLand = Mathf.Clamp(target.landingTime, 0.04f, 1.6f);
            bool allowWrap = player.screenWrapping && profile.wrapAwareness >= 0.2f;
            float halfLimit = player.horizontalLimit;
            float period = halfLimit * 2f;

            float directDx = WrapDelta(player.position.x, target.aimX, halfLimit, allowWrap);
            float dirSign = Mathf.Abs(directDx) > 0.05f ? Mathf.Sign(directDx) : (Mathf.Abs(player.velocity.x) > 0.2f ? Mathf.Sign(player.velocity.x) : 1f);
            float exitSign = Mathf.Abs(target.desiredExitVx) > 0.4f ? Mathf.Sign(target.desiredExitVx) : 0f;

            int pCount = 0;
            void AddPolicy(float u0, float u1, float sf)
            {
                if (pCount < candidatePolicies.Length)
                    candidatePolicies[pCount++] = new MpcPolicy { u0 = Mathf.Clamp(u0, -1f, 1f), u1 = Mathf.Clamp(u1, -1f, 1f), switchFrac = sf };
            }

            // Constant inputs
            AddPolicy(0f, 0f, 1f);
            AddPolicy(dirSign, dirSign, 1f);
            AddPolicy(dirSign * 0.6f, dirSign * 0.6f, 1f);
            AddPolicy(dirSign * 0.28f, dirSign * 0.28f, 1f);
            AddPolicy(-dirSign, -dirSign, 1f);
            AddPolicy(-dirSign * 0.55f, -dirSign * 0.55f, 1f);

            // Two-stage steer -> coast / brake / align exit velocity
            AddPolicy(dirSign, 0f, 0.30f);
            AddPolicy(dirSign, 0f, 0.55f);
            AddPolicy(dirSign, 0f, 0.78f);
            AddPolicy(dirSign, -dirSign, 0.50f);
            AddPolicy(dirSign, -dirSign, 0.72f);
            AddPolicy(dirSign, -dirSign * 0.6f, 0.62f);

            if (Mathf.Abs(exitSign) > 0.1f)
            {
                AddPolicy(dirSign, exitSign, 0.58f);
                AddPolicy(0f, exitSign, 0.52f);
            }

            // Delay-then-dodge / dodge-then-recenter profiles for projectile & enemy sidestepping
            if (snapshot.projectiles.Count > 0 || snapshot.enemies.Count > 0)
            {
                AddPolicy(0f, dirSign, 0.32f);
                AddPolicy(-dirSign, dirSign, 0.30f);
                AddPolicy(LastRawDesiredInput, dirSign, 0.25f);
            }

            LastMpcPoliciesEvaluated = pCount;
            float maxSpd = Mathf.Max(0.1f, player.moveSpeed * (player.isFlying ? player.rocketSteeringMultiplier : 1f));
            float dt = tLand > 0.45f ? 0.04f : 0.02f;
            float pocketWidth = Mathf.Max(0.12f, target.safeMaxX - target.safeMinX);
            float pocketCenter = 0.5f * (target.safeMinX + target.safeMaxX);
            float halfPocket = pocketWidth * 0.5f;
            float safetyMargin = profile.projectileSafetyMargin;
            bool checkSwept = snapshot.enemies.Count > 0 || snapshot.projectiles.Count > 0;
            int allowStompId = target.stompChosen ? target.stompEnemyId : 0;

            float bestUtility = float.NegativeInfinity;
            MpcPolicy bestPolicy = candidatePolicies[0];

            for (int i = 0; i < pCount; i++)
            {
                var pol = candidatePolicies[i];
                float x = player.position.x;
                float vx = player.velocity.x;
                float tSwitch = tLand * pol.switchFrac;

                int steps = Mathf.Max(1, Mathf.CeilToInt(tLand / dt));
                float subDt = tLand / steps;
                for (int s = 1; s <= steps; s++)
                {
                    float u = (s * subDt) <= tSwitch ? pol.u0 : pol.u1;
                    ClimbTrajectoryPredictor.StepHorizontalDiscrete(
                        ref x, ref vx, u, maxSpd, player.acceleration, player.deceleration, player.windStrength,
                        subDt, halfLimit, allowWrap);
                }

                // Evaluate landing offset against safe landing pocket (wrap-aware).
                float errAim = Mathf.Abs(WrapDelta(x, target.aimX, halfLimit, allowWrap));
                float errCenter = Mathf.Abs(WrapDelta(x, pocketCenter, halfLimit, allowWrap));
                bool insidePocket = errCenter <= halfPocket;

                float utility = 0f;
                if (insidePocket)
                {
                    float edgeMargin = Mathf.Max(0f, halfPocket - errCenter);
                    utility += 6.0f - errAim * 2.2f + Mathf.Min(0.6f, edgeMargin) * 1.4f;
                }
                else
                {
                    float outDist = errCenter - halfPocket;
                    utility -= 14.0f + outDist * 9.0f;
                }

                // Exit momentum shaping toward Step 2 target (only strong when safely inside pocket!)
                if (insidePocket && !target.hasPowerup && Mathf.Abs(target.desiredExitVx) > 0.25f)
                {
                    float vxErr = Mathf.Abs(vx - target.desiredExitVx) / maxSpd;
                    utility -= vxErr * profile.exitVelocityWeight * 1.45f;
                }

                // Full swept collision & projectile risk check along policy arc
                if (checkSwept)
                {
                    var swept = ClimbHazardEvaluator.EvaluateTrajectorySwept(
                        snapshot,
                        player.position.x,
                        player.position.y,
                        player.velocity.x,
                        player.velocity.y,
                        tLand,
                        pol.u0,
                        pol.u1,
                        pol.switchFrac,
                        safetyMargin,
                        profile.movingPredictionAccuracy,
                        allowStompId);

                    if (swept.hasLethalContact) utility -= 45.0f;
                    if (swept.hasProjectileHit) utility -= 55.0f;
                    utility -= swept.totalRisk * (2.6f * profile.hazardAvoidanceWeight);
                }

                // Smoothness bias prevents chattering reversals between near-identical policies
                utility -= Mathf.Abs(pol.u0 - LastRawDesiredInput) * 0.08f;

                if (utility > bestUtility)
                {
                    bestUtility = utility;
                    bestPolicy = pol;
                }
            }

            SelectedPolicyU1 = bestPolicy.u1;
            SelectedPolicySwitchFrac = bestPolicy.switchFrac;
            return bestPolicy.u0;
        }

        static float ComputePredictiveSteerLegacy(
            float vx,
            float dx,
            float tLand,
            float minRelSlack,
            float maxRelSlack,
            in PlayerPerception player)
        {
            float maxSpd = Mathf.Max(0.1f, player.moveSpeed * (player.isFlying ? player.rocketSteeringMultiplier : 1f));
            float accel = Mathf.Max(0.1f, player.acceleration);
            float decel = Mathf.Max(0.1f, player.deceleration);
            float effT = Mathf.Max(0.06f, tLand);

            float coastDisp = ClimbTrajectoryPredictor.IntegrateDisplacement(vx, 0f, maxSpd, accel, decel, player.windStrength, effT);
            float errAfterCoast = dx - coastDisp;

            if (errAfterCoast >= minRelSlack * 0.65f && errAfterCoast <= maxRelSlack * 0.65f && Mathf.Abs(vx) < maxSpd * 0.45f)
                return 0f;

            float targetVx = Mathf.Clamp(dx / effT - player.windStrength, -maxSpd, maxSpd);
            float stopDist = (vx * vx) / (2f * decel) * Mathf.Sign(vx);
            if (Mathf.Sign(vx) == Mathf.Sign(dx) && Mathf.Abs(stopDist) >= Mathf.Abs(dx) * 0.92f && Mathf.Abs(dx) < 1.1f)
            {
                if (Mathf.Abs(vx) < 0.35f) return 0f;
                return Mathf.Clamp(-Mathf.Sign(vx) * 0.7f, -1f, 1f);
            }

            float dv = targetVx - vx;
            float gain = 1f / Mathf.Max(0.8f, maxSpd * 0.24f);
            return Mathf.Clamp(dv * gain, -1f, 1f);
        }

        static float WrapDelta(float from, float to, float halfLimit, bool wrap)
        {
            float delta = to - from;
            if (!wrap || halfLimit <= 0.1f) return delta;
            return Mathf.Repeat(delta + halfLimit, halfLimit * 2f) - halfLimit;
        }

        void PushDelaySample(float time, float value)
        {
            int writeIdx = (ringHead + ringCount) % DelayQueueCapacity;
            delayRing[writeIdx] = new DelayedCommand { timestamp = time, input = value };
            if (ringCount < DelayQueueCapacity)
                ringCount++;
            else
                ringHead = (ringHead + 1) % DelayQueueCapacity;
        }

        float SampleDelayed(float targetTime, float fallback)
        {
            if (ringCount == 0) return fallback;
            float best = delayRing[ringHead].input;
            for (int i = 0; i < ringCount; i++)
            {
                int idx = (ringHead + i) % DelayQueueCapacity;
                if (delayRing[idx].timestamp <= targetTime)
                    best = delayRing[idx].input;
                else
                    break;
            }
            return best;
        }
    }
}
