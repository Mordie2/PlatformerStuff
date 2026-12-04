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

        const int DelayQueueCapacity = 64;
        readonly DelayedCommand[] delayRing = new DelayedCommand[DelayQueueCapacity];
        int ringHead;
        int ringCount;
        float noiseTimer;
        float currentNoiseOffset;

        public float LastRawDesiredInput { get; private set; }
        public float LastIssuedInput { get; private set; }

        public void Reset()
        {
            ringHead = 0;
            ringCount = 0;
            noiseTimer = 0f;
            currentNoiseOffset = 0f;
            LastRawDesiredInput = 0f;
            LastIssuedInput = 0f;
        }

        public float ComputeHorizontalInput(
            in PlayerPerception player,
            in CandidateEvaluation target,
            bool hasTarget,
            ClimbAgentProfile profile,
            float simTime,
            float fixedDelta,
            System.Random agentRandom)
        {
            if (profile == null) return 0f;

            float rawDesired;
            if (!hasTarget)
            {
                // Keep near center or brake gently if no target visible
                rawDesired = Mathf.Clamp(-player.position.x * 0.25f - player.velocity.x * 0.08f, -0.5f, 0.5f);
            }
            else if (player.isFlying)
            {
                // During rocket flight steer smoothly toward the selected post-rocket target column
                float dx = WrapDelta(player.position.x, target.aimX, player.horizontalLimit, player.screenWrapping && profile.wrapAwareness > 0.25f);
                rawDesired = ComputePredictiveSteer(player.velocity.x, dx, target.landingTime, -0.25f, 0.25f, player);
            }
            else
            {
                bool allowWrap = player.screenWrapping && profile.wrapAwareness >= 0.2f;
                float dx = WrapDelta(player.position.x, target.aimX, player.horizontalLimit, allowWrap);
                if (!allowWrap && target.usesWrap)
                    dx = target.aimX - player.position.x;

                float halfPocket = Mathf.Max(0.08f, (target.safeMaxX - target.safeMinX) * 0.5f);
                float leftSlack = target.safeMinX - target.aimX;
                float rightSlack = target.safeMaxX - target.aimX;
                rawDesired = ComputePredictiveSteer(player.velocity.x, dx, target.landingTime, leftSlack, rightSlack, player);
                if (halfPocket < 0.25f)
                    rawDesired = Mathf.Clamp(rawDesired * 1.1f, -1f, 1f);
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

        static float ComputePredictiveSteer(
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

            // Predict where coasting at 0 input lands relative to target interval
            float coastDisp = ClimbTrajectoryPredictor.IntegrateDisplacement(vx, 0f, maxSpd, accel, decel, player.windStrength, effT);
            float errAfterCoast = dx - coastDisp;

            // If coasting naturally settles safely inside the pocket and horizontal speed is modest, let deceleration hold center!
            if (errAfterCoast >= minRelSlack * 0.65f && errAfterCoast <= maxRelSlack * 0.65f && Mathf.Abs(vx) < maxSpd * 0.45f)
                return 0f;

            // Compute desired cruise velocity needed to arrive cleanly within remaining flight time
            float targetVx = Mathf.Clamp(dx / effT - player.windStrength, -maxSpd, maxSpd);

            // Check braking limit: if we're moving toward target fast enough that stopping distance reaches dx, brake gently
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
