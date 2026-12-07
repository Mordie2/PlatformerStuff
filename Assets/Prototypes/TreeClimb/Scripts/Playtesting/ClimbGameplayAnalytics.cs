using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public sealed class ClimbGameplayAnalytics
    {
        GameManager gameManager;
        PlayerController player;
        PlatformGenerator generator;
        ClimbPlaytestAgent agent;
        ClimbFailureClassifier failureClassifier;

        PlaytestSessionData sessionData;
        string currentRunId;
        string currentAgentName;
        string currentProfileName;
        float canopyHeight = 30f;
        float skyHeight = 190f;

        bool attached;
        float lastBounceEventTime = float.NegativeInfinity;
        int lastBounceColliderId;
        float lastStompEventTime = float.NegativeInfinity;
        int lastStompEnemyId;
        float lastPowerupEventTime = float.NegativeInfinity;

        int physicsTick;
        float simTime;
        double realStartTime;
        float requestedSpeed = 1f;

        // Per-run counters & active state
        int runHighestStageScore;
        int lastFromBranchId;
        Vector2 lastJumpStartPos;
        Vector2 lastJumpStartVel;
        float lastJumpStartTime;
        int currentStageMinScore;
        readonly HashSet<int> stagesReachedThisRun = new HashSet<int>();
        readonly Dictionary<int, PatternEncounterRecord> activePatterns = new Dictionary<int, PatternEncounterRecord>(8);
        readonly HashSet<int> recordedBypassedPatterns = new HashSet<int>(16);
        readonly List<int> completedPatternScratch = new List<int>(8);
        readonly HashSet<int> trackedEnemyIds = new HashSet<int>(32);
        readonly Dictionary<int, PowerupEventRecord> openPowerups = new Dictionary<int, PowerupEventRecord>(16);
        int activePowerupIndex = -1;
        float activePowerupStartAltitude;
        float activePowerupStartTime;
        int activePowerupExpiryScore;

        double decisionMsAccum;
        int decisionSampleCount;
        int jumpsIndex;
        int attemptedLandings;
        int successfulLandings;
        int missedIntended;
        int recoveredMistakes;
        int enemyStomps;
        int plannedStomps;
        int incidentalStomps;
        int projectileEncounters;
        double landingXErrorAccum;
        float maxLandingXError;
        double landingTimeErrorAccum;
        int predictionErrorSamples;
        int lastPredictedBranchId;
        float lastPredictedLandX;
        float lastPredictedLandTime;
        int patternsEnteredCount;
        int patternsCompletedCount;
        int patternsBypassedCount;
        float lastRunAvgDecisionMs;
        bool isMixedControl;
        bool isDynamicProfile;
        bool isDiagnosticScenario;
        bool isInitializedDifficulty;
        string currentScenarioId;
        AgentPresetKind currentAgentPreset;
        AgentPerceptionMode currentPerceptionMode;
        float runSpeedSamplesSum;
        int runSpeedSampleCount;
        float lastNoProgressCheckScore;

        bool awaitingPostBreakContinuation;
        float pendingBreakableY;
        int breakablesLandedCount;
        int postBreakSucceededCount;
        int postBreakFailedCount;
        int breakableRecoveriesAttemptedCount;
        int breakableRecoveriesSucceededCount;
        int breakableAssociatedDeathsCount;
        int lowerForestEnemiesCount;
        int upperForestEnemiesCount;
        int canopyEnemiesCount;
        int skyEnemiesCount;

        public bool CompactAnalyticsMode { get; set; }
        public ClimbFailureClassifier FailureClassifier => failureClassifier ?? (failureClassifier = new ClimbFailureClassifier());
        public int CurrentRunAttemptedLandings => attemptedLandings;
        public int CurrentRunSuccessfulLandings => successfulLandings;
        public int CurrentRunPhysicsTicks => physicsTick;
        public float CurrentRunSimTime => simTime;
        public double CurrentRunRealTime => Time.realtimeSinceStartupAsDouble - realStartTime;
        public int LastDeathStageMinScore => currentStageMinScore;
        public string LastDeathPatternId { get; private set; } = string.Empty;

        public void BeginSession(PlaytestSessionData data)
        {
            sessionData = data;
        }

        public void AttachAndStartRun(
            GameManager gm,
            ClimbPlaytestAgent playtestAgent,
            string runId,
            string scenarioId,
            bool diagnostic,
            bool initializedDiff,
            float speedRequested)
        {
            Detach();
            gameManager = gm;
            player = gm != null ? gm.player : null;
            generator = gm != null ? gm.platformGenerator : null;
            agent = playtestAgent;
            currentRunId = runId;
            currentScenarioId = scenarioId ?? "natural_full_run";
            isDiagnosticScenario = diagnostic;
            isInitializedDifficulty = initializedDiff;
            requestedSpeed = Mathf.Max(0.05f, speedRequested);
            currentAgentName = agent != null && agent.Profile != null ? agent.Profile.displayName : "Human";
            currentAgentPreset = agent != null && agent.Profile != null ? agent.Profile.presetKind : AgentPresetKind.Expert;
            currentPerceptionMode = agent != null && agent.Profile != null ? agent.Profile.perceptionMode : AgentPerceptionMode.HumanLike;
            currentProfileName = gm != null && gm.RunProfile != null ? gm.RunProfile.name : "SceneDefault";

            if (generator != null)
            {
                var snap = generator.CurrentBiomeSnapshot;
                canopyHeight = snap.canopyStartY;
                skyHeight = snap.skyEntryY;
            }
            else
            {
                canopyHeight = 500f;
                skyHeight = 600f;
            }

            ResetPerRunCounters();
            BindEvents();
        }

        void ResetPerRunCounters()
        {
            FailureClassifier.Reset();
            lastBounceEventTime = lastStompEventTime = lastPowerupEventTime = float.NegativeInfinity;
            lastBounceColliderId = lastStompEnemyId = 0;
            physicsTick = 0;
            simTime = 0f;
            realStartTime = Time.realtimeSinceStartupAsDouble;
            runHighestStageScore = 0;
            lastFromBranchId = 0;
            lastJumpStartPos = player != null && player.Body != null ? player.Body.position : Vector2.zero;
            lastJumpStartVel = Vector2.zero;
            lastJumpStartTime = 0f;
            currentStageMinScore = ResolveStageMinScore(0);
            stagesReachedThisRun.Clear();
            RecordStageReached(currentStageMinScore);
            activePatterns.Clear();
            recordedBypassedPatterns.Clear();
            completedPatternScratch.Clear();
            trackedEnemyIds.Clear();
            openPowerups.Clear();
            activePowerupIndex = -1;
            decisionMsAccum = 0.0;
            decisionSampleCount = 0;
            jumpsIndex = attemptedLandings = successfulLandings = missedIntended = recoveredMistakes = 0;
            enemyStomps = plannedStomps = incidentalStomps = projectileEncounters = patternsEnteredCount = patternsCompletedCount = patternsBypassedCount = 0;
            landingXErrorAccum = landingTimeErrorAccum = 0.0;
            maxLandingXError = 0f;
            predictionErrorSamples = 0;
            lastPredictedBranchId = 0;
            lastPredictedLandX = lastPredictedLandTime = 0f;
            lastRunAvgDecisionMs = 0f;
            isMixedControl = false;
            isDynamicProfile = agent != null && agent.IsDynamicallyConfigured;
            runSpeedSamplesSum = 0f;
            runSpeedSampleCount = 0;
            lastNoProgressCheckScore = 0f;
            LastDeathPatternId = string.Empty;
            awaitingPostBreakContinuation = false;
            pendingBreakableY = 0f;
            breakablesLandedCount = postBreakSucceededCount = postBreakFailedCount = 0;
            breakableRecoveriesAttemptedCount = breakableRecoveriesSucceededCount = breakableAssociatedDeathsCount = 0;
            lowerForestEnemiesCount = upperForestEnemiesCount = canopyEnemiesCount = skyEnemiesCount = 0;
        }

        void BindEvents()
        {
            if (attached) return;
            if (player != null)
            {
                player.PlatformBounced += OnPlatformBounced;
                player.PowerupActivated += OnPowerupActivated;
                player.EnemyStomped += OnEnemyStomped;
                player.EnemyKnockedBack += OnEnemyKnockedBack;
            }
            if (generator != null)
            {
                generator.EnemySpawned += OnEnemySpawned;
                generator.PowerupSpawned += OnPowerupSpawned;
                generator.FreezeActivated += OnFreezeActivated;
            }
            attached = true;
        }

        public void Detach()
        {
            if (!attached) return;
            if (player != null)
            {
                player.PlatformBounced -= OnPlatformBounced;
                player.PowerupActivated -= OnPowerupActivated;
                player.EnemyStomped -= OnEnemyStomped;
                player.EnemyKnockedBack -= OnEnemyKnockedBack;
            }
            if (generator != null)
            {
                generator.EnemySpawned -= OnEnemySpawned;
                generator.PowerupSpawned -= OnPowerupSpawned;
                generator.FreezeActivated -= OnFreezeActivated;
            }
            attached = false;
        }

        public void StepFixedUpdate(float fixedDelta, bool mixedControl, bool dynamicConfig, float achievedSpeed)
        {
            using (ClimbProfilerMarkers.PlaytestAnalytics.Auto())
            {
                physicsTick++;
                simTime += fixedDelta;
                if (mixedControl) isMixedControl = true;
                if (dynamicConfig) isDynamicProfile = true;

                runSpeedSamplesSum += achievedSpeed;
                runSpeedSampleCount++;

                if (agent != null)
                {
                    decisionMsAccum += agent.LastDecisionMs;
                    decisionSampleCount++;
                    if (lastPredictedBranchId == 0 && agent.HasLaunchPrediction)
                        RecordCurrentJumpPrediction(agent.LastPredictedBranchId, agent.LastPredictedLandX, agent.LastPredictedLandTime);
                }

                FailureClassifier.RecordFrame(physicsTick, simTime, player, agent);

                int score = gameManager != null ? gameManager.Score : 0;
                int stMin = ResolveStageMinScore(score);
                if (stMin > currentStageMinScore)
                {
                    MarkStageSurvived(currentStageMinScore);
                    currentStageMinScore = stMin;
                    RecordStageReached(stMin);
                }
                if (score > runHighestStageScore)
                    runHighestStageScore = score;

                var stageBucket = GetOrCreateStageBucket(currentStageMinScore);
                stageBucket.totalSimSeconds += fixedDelta;
                stageBucket.totalHorizontalInputAbs += player != null ? Mathf.Abs(player.CurrentHorizontalInput) : 0f;
                stageBucket.inputSampleCount++;
                if (score > lastNoProgressCheckScore)
                {
                    stageBucket.totalScoreGain += (score - lastNoProgressCheckScore);
                    lastNoProgressCheckScore = score;
                }

                // Update active pattern completion / Rocket bypass checks
                UpdateActivePatterns(score);

                // Track post-powerup gain
                if (activePowerupIndex >= 0 && sessionData != null && activePowerupIndex < sessionData.powerups.Count && player != null)
                {
                    var pu = sessionData.powerups[activePowerupIndex];
                    float alt = gameManager != null ? gameManager.MaximumHeight : 0f;
                    if (alt - activePowerupStartAltitude > pu.altitudeGainedAfter)
                        pu.altitudeGainedAfter = alt - activePowerupStartAltitude;
                    pu.activeDuration = simTime - activePowerupStartTime;
                    sessionData.powerups[activePowerupIndex] = pu;
                }

                if (generator != null && generator.ProjectilePool.ActiveCount > 0)
                    projectileEncounters = Mathf.Max(projectileEncounters, generator.ProjectilePool.ActiveCount);
            }
        }

        void OnPlatformBounced(Collider2D col, Vector2 contactPoint, float impact, bool springLanding)
        {
            int colId = col != null ? col.GetInstanceID() : 0;
            if (Mathf.Approximately(Time.fixedTime, lastBounceEventTime) && colId == lastBounceColliderId) return;
            lastBounceEventTime = Time.fixedTime;
            lastBounceColliderId = colId;

            successfulLandings++;
            attemptedLandings++;
            var stageBucket = GetOrCreateStageBucket(currentStageMinScore);
            stageBucket.landingsAttempted++;
            stageBucket.landingsSucceeded++;

            PlatformGenerator.LiveBranchInfo branchInfo = default;
            bool hasInfo = generator != null && generator.TryFindLiveBranchByCollider(col, out branchInfo);
            bool landedIsBreakable = (hasInfo && branchInfo.breakable != null) || (col != null && col.GetComponent<PlatformerBreakablePlatform>() != null);
            if (awaitingPostBreakContinuation)
            {
                if (contactPoint.y >= pendingBreakableY - 0.05f)
                {
                    postBreakSucceededCount++;
                    stageBucket.postBreakSuccesses++;
                }
                else
                {
                    breakableRecoveriesAttemptedCount++;
                    breakableRecoveriesSucceededCount++;
                }
                awaitingPostBreakContinuation = false;
            }
            if (landedIsBreakable)
            {
                breakablesLandedCount++;
                stageBucket.breakableLandings++;
                awaitingPostBreakContinuation = true;
                pendingBreakableY = contactPoint.y;
            }
            var intended = agent != null && agent.Evaluator.HasSelectedCandidate ? agent.Evaluator.SelectedCandidate : default;
            bool hasIntended = agent != null && agent.Evaluator.HasSelectedCandidate;
            bool hitIntended = !hasIntended || intended.branchId == colId;
            if (!hitIntended)
            {
                missedIntended++;
                recoveredMistakes++;
            }
            else if (hasIntended && colId == lastPredictedBranchId && lastPredictedLandTime > 0.02f)
            {
                float hl = player != null ? player.horizontalLimit : 4.7f;
                float xErr = player != null && player.screenWrapping
                    ? Mathf.Abs(Mathf.Repeat((contactPoint.x - lastPredictedLandX) + hl, hl * 2f) - hl)
                    : Mathf.Abs(contactPoint.x - lastPredictedLandX);
                float tErr = Mathf.Abs(Mathf.Max(0f, simTime - lastJumpStartTime) - lastPredictedLandTime);
                landingXErrorAccum += xErr;
                landingTimeErrorAccum += tErr;
                if (xErr > maxLandingXError) maxLandingXError = xErr;
                predictionErrorSamples++;
            }

            if (!CompactAnalyticsMode && sessionData != null)
            {
                float halfW = hasInfo ? Mathf.Max(0.1f, branchInfo.worldWidth * 0.5f) : 1.2f;
                float platX = col != null ? col.bounds.center.x : contactPoint.x;
                float normErr = Mathf.Clamp((contactPoint.x - platX) / halfW, -1.5f, 1.5f);
                PlannedPlatformKind pKind = hasInfo && branchInfo.mover != null ? PlannedPlatformKind.Moving :
                    (hasInfo && branchInfo.breakable != null ? PlannedPlatformKind.Breakable : PlannedPlatformKind.Static);

                sessionData.jumps.Add(new JumpAttemptRecord
                {
                    runId = currentRunId,
                    jumpIndex = jumpsIndex++,
                    fromBranchId = lastFromBranchId,
                    intendedBranchId = hasIntended ? intended.branchId : colId,
                    actualBranchId = colId,
                    startPos = lastJumpStartPos,
                    startVel = lastJumpStartVel,
                    intendedLandX = hasIntended ? intended.aimX : contactPoint.x,
                    actualLandX = contactPoint.x,
                    dx = contactPoint.x - lastJumpStartPos.x,
                    dy = contactPoint.y - lastJumpStartPos.y,
                    flightDuration = Mathf.Max(0f, simTime - lastJumpStartTime),
                    targetKind = pKind,
                    movingSpeed = hasInfo && branchInfo.mover != null ? branchInfo.mover.ActualSpeed : 0f,
                    predictedFeasibility = hasIntended ? intended.totalScore : 0f,
                    hazardExposure = hasIntended ? intended.hazardRisk : 0f,
                    landedOnIntended = hitIntended,
                    succeeded = true,
                    isMoving = pKind == PlannedPlatformKind.Moving,
                    usedWrap = hasIntended && intended.usesWrap,
                    normalizedBranchError = normErr,
                    patternId = hasInfo ? branchInfo.patternId : string.Empty,
                    stageMinimumScore = currentStageMinScore
                });

                if (player != null)
                {
                    sessionData.spatialSamples.Add(new SpatialSampleRecord
                    {
                        runId = currentRunId,
                        agentName = currentAgentName,
                        patternId = hasInfo ? branchInfo.patternId : string.Empty,
                        stageScore = currentStageMinScore,
                        isDeathSample = false,
                        screenNormalizedPos = new Vector2(contactPoint.x / Mathf.Max(1f, player.horizontalLimit), contactPoint.y - (gameManager != null && gameManager.viewCamera != null ? gameManager.viewCamera.transform.position.y : contactPoint.y)),
                        platformRelativeOffset = new Vector2(normErr, contactPoint.y - lastJumpStartPos.y),
                        wrapped = hasIntended && intended.usesWrap
                    });
                }
            }

            if (hasInfo)
            {
                float landedAlt = contactPoint.y - (gameManager != null ? gameManager.StartingPosition.y : 0f);
                ClosePassedOpenPatterns(branchInfo.patternInstanceId, landedAlt);
                if (!string.IsNullOrEmpty(branchInfo.patternId) && branchInfo.patternInstanceId != 0)
                    OnLandedOnPatternBranch(branchInfo);
            }

            lastFromBranchId = colId;
            lastJumpStartPos = player != null && player.Body != null ? player.Body.position : contactPoint;
            lastJumpStartVel = player != null && player.Body != null ? player.Body.linearVelocity : Vector2.zero;
            lastJumpStartTime = simTime;
            lastPredictedBranchId = 0;
            lastPredictedLandTime = 0f;
        }

        public void RecordCurrentJumpPrediction(int branchId, float predLandX, float predLandTime)
        {
            if (branchId == 0 || predLandTime <= 0.02f) return;
            lastPredictedBranchId = branchId;
            lastPredictedLandX = predLandX;
            lastPredictedLandTime = predLandTime;
        }

        void ClosePassedOpenPatterns(int currentPatternInstanceId, float landedY)
        {
            if (activePatterns.Count == 0) return;
            completedPatternScratch.Clear();
            foreach (var kv in activePatterns)
            {
                if (kv.Key == currentPatternInstanceId) continue;
                var rec = kv.Value;
                if (landedY > rec.endAltitude - 0.1f && !player.IsFlying)
                    completedPatternScratch.Add(kv.Key);
            }
            for (int i = 0; i < completedPatternScratch.Count; i++)
            {
                int pid = completedPatternScratch[i];
                var rec = activePatterns[pid];
                rec.exitTime = simTime;
                rec.outcome = PatternTraversalOutcome.Completed;
                patternsCompletedCount++;
                GetOrCreateStageBucket(currentStageMinScore).patternsCompleted++;
                if (!CompactAnalyticsMode) sessionData?.patterns.Add(rec);
                activePatterns.Remove(pid);
            }
            completedPatternScratch.Clear();
        }

        void OnLandedOnPatternBranch(in PlatformGenerator.LiveBranchInfo branchInfo)
        {
            int pid = branchInfo.patternInstanceId;
            if (!activePatterns.TryGetValue(pid, out var rec))
            {
                patternsEnteredCount++;
                var bucket = GetOrCreateStageBucket(currentStageMinScore);
                bucket.patternsEntered++;

                rec = new PatternEncounterRecord
                {
                    runId = currentRunId,
                    agentName = currentAgentName,
                    gameplayProfileName = currentProfileName,
                    patternId = branchInfo.patternId,
                    archetype = branchInfo.patternArchetype,
                    patternInstanceId = pid,
                    startScore = gameManager != null ? gameManager.Score : 0,
                    startAltitude = gameManager != null ? gameManager.MaximumHeight : 0f,
                    patternLength = Mathf.Max(1, branchInfo.patternLength),
                    difficultyIntensity = 0f,
                    entryTime = simTime,
                    outcome = PatternTraversalOutcome.Interrupted
                };
            }

            rec.landingsInside++;
            rec.endScore = gameManager != null ? gameManager.Score : rec.startScore;
            rec.endAltitude = Mathf.Max(rec.endAltitude, gameManager != null ? gameManager.MaximumHeight : 0f);
            rec.targetSwitchesInside = agent != null ? agent.Evaluator.TargetSwitchCount : 0;

            if (branchInfo.indexInPattern >= branchInfo.patternLength - 1 && !player.IsFlying)
            {
                rec.outcome = PatternTraversalOutcome.Completed;
                rec.exitTime = simTime;
                patternsCompletedCount++;
                GetOrCreateStageBucket(currentStageMinScore).patternsCompleted++;
                if (!CompactAnalyticsMode) sessionData?.patterns.Add(rec);
                activePatterns.Remove(pid);
                return;
            }

            activePatterns[pid] = rec;
        }

        void UpdateActivePatterns(int score)
        {
            if (generator == null || player == null || player.Body == null) return;

            if (player.IsFlying)
            {
                // Detect patterns passed during Rocket flight (deduplicated per patternInstanceId)
                if (generator.TryGetTraversedPattern(player.Body.position.y, out var slotRec) &&
                    slotRec.patternInstanceId != 0 &&
                    !activePatterns.ContainsKey(slotRec.patternInstanceId) &&
                    recordedBypassedPatterns.Add(slotRec.patternInstanceId))
                {
                    patternsBypassedCount++;
                    sessionData?.patterns.Add(new PatternEncounterRecord
                    {
                        runId = currentRunId,
                        agentName = currentAgentName,
                        gameplayProfileName = currentProfileName,
                        patternId = slotRec.patternId,
                        archetype = PatternArchetype.Recovery,
                        patternInstanceId = slotRec.patternInstanceId,
                        startScore = score,
                        startAltitude = gameManager != null ? gameManager.MaximumHeight : 0f,
                        endScore = score,
                        endAltitude = gameManager != null ? gameManager.MaximumHeight : 0f,
                        patternLength = slotRec.patternLength,
                        difficultyIntensity = slotRec.challengeIntensity,
                        entryTime = simTime,
                        exitTime = simTime,
                        usedRocketBypass = true,
                        outcome = PatternTraversalOutcome.BypassedByRocket
                    });
                }
            }

            // Finalize active pattern if player climbed well above its branches
            if (activePatterns.Count > 0 && generator.TryGetTraversedPattern(player.Body.position.y, out var cur))
                LastDeathPatternId = cur.patternId;
        }

        void OnEnemySpawned(PlatformEnemy enemy)
        {
            if (enemy == null) return;
            trackedEnemyIds.Add(enemy.GetInstanceID());
            var bucket = GetOrCreateStageBucket(currentStageMinScore);
            bucket.enemyEncounters++;
            if (generator != null)
            {
                var biome = generator.GetBiomeAtY(enemy.transform.position.y);
                switch (biome)
                {
                    case ClimbBiome.LowerForest: lowerForestEnemiesCount++; bucket.lowerForestEnemies++; break;
                    case ClimbBiome.UpperForest: upperForestEnemiesCount++; bucket.upperForestEnemies++; break;
                    case ClimbBiome.CanopyTransition: canopyEnemiesCount++; bucket.canopyEnemies++; break;
                    default: skyEnemiesCount++; bucket.skyEnemies++; break;
                }
            }
        }

        void OnEnemyStomped(PlatformEnemy enemy, Vector2 pos, int reward)
        {
            int id = enemy != null ? enemy.GetInstanceID() : 0;
            if (Mathf.Approximately(Time.fixedTime, lastStompEventTime) && id == lastStompEnemyId) return;
            lastStompEventTime = Time.fixedTime;
            lastStompEnemyId = id;
            enemyStomps++;
            bool planned = agent != null && agent.Evaluator.HasSelectedCandidate && agent.Evaluator.SelectedCandidate.stompChosen;
            if (planned) plannedStomps++;
            else incidentalStomps++;

            if (!CompactAnalyticsMode)
                sessionData?.enemies.Add(new EnemyEncounterRecord
                {
                    runId = currentRunId,
                    enemyType = enemy != null ? enemy.Type : PlatformEnemyType.Static,
                    stageMinimumScore = currentStageMinScore,
                    stomped = true,
                    approached = true,
                    patternId = LastDeathPatternId
                });
        }

        void OnEnemyKnockedBack(PlatformEnemy enemy, Vector2 pos)
        {
            if (!CompactAnalyticsMode)
                sessionData?.enemies.Add(new EnemyEncounterRecord
                {
                    runId = currentRunId,
                    enemyType = enemy != null ? enemy.Type : PlatformEnemyType.Static,
                    stageMinimumScore = currentStageMinScore,
                    approached = true,
                    causedDamageOrDeath = true,
                    patternId = LastDeathPatternId
                });
        }

        void OnPowerupSpawned(LeafPowerup pickup)
        {
            if (pickup == null || sessionData == null) return;
            GetOrCreateStageBucket(currentStageMinScore).powerupsAvailable++;
            int id = pickup.GetInstanceID();
            openPowerups[id] = new PowerupEventRecord
            {
                runId = currentRunId,
                kind = pickup.Kind,
                scoreAtEvent = gameManager != null ? gameManager.Score : 0,
                altitudeAtSpawn = pickup.transform.position.y,
                consideredReachable = true
            };
        }

        void OnPowerupActivated(ClimbPowerup kind, Vector2 pos)
        {
            if (Mathf.Approximately(Time.fixedTime, lastPowerupEventTime)) return;
            lastPowerupEventTime = Time.fixedTime;
            if (kind == ClimbPowerup.Spring) FailureClassifier.LastSpringSimTime = simTime;
            GetOrCreateStageBucket(currentStageMinScore).powerupsCollected++;

            if (!CompactAnalyticsMode && sessionData != null)
            {
                sessionData.powerups.Add(new PowerupEventRecord
                {
                    runId = currentRunId,
                    kind = kind,
                    scoreAtEvent = gameManager != null ? gameManager.Score : 0,
                    altitudeAtSpawn = pos.y,
                    consideredReachable = true,
                    collected = true
                });
                activePowerupIndex = sessionData.powerups.Count - 1;
                activePowerupStartAltitude = gameManager != null ? gameManager.MaximumHeight : 0f;
                activePowerupStartTime = simTime;
                activePowerupExpiryScore = gameManager != null ? gameManager.Score : 0;
            }
        }

        void OnFreezeActivated(ClimbPowerup kind, Vector2 pos)
        {
            OnPowerupActivated(kind, pos);
        }

        public ClimbRunSummary FinalizeRun(
            RunTerminationReason termination,
            bool incomplete,
            bool hasRecording)
        {
            Detach();
            if (termination == RunTerminationReason.Death)
            {
                attemptedLandings++;
                GetOrCreateStageBucket(currentStageMinScore).landingsAttempted++;
                GetOrCreateStageBucket(currentStageMinScore).deathsInStage++;
                if (gameManager != null && (gameManager.LastDeathOrigin == ClimbDeathOrigin.StaticEnemy ||
                    gameManager.LastDeathOrigin == ClimbDeathOrigin.MovingEnemy ||
                    gameManager.LastDeathOrigin == ClimbDeathOrigin.ShootingEnemy))
                {
                    GetOrCreateStageBucket(currentStageMinScore).enemyDeaths++;
                }
                else if (gameManager != null && gameManager.LastDeathOrigin == ClimbDeathOrigin.Projectile)
                {
                    GetOrCreateStageBucket(currentStageMinScore).projectileDeaths++;
                }
                if (gameManager != null && gameManager.LastDeathOrigin == ClimbDeathOrigin.Fall && awaitingPostBreakContinuation)
                {
                    postBreakFailedCount++;
                    breakableAssociatedDeathsCount++;
                    GetOrCreateStageBucket(currentStageMinScore).postBreakFailures++;
                    GetOrCreateStageBucket(currentStageMinScore).breakableAssociatedDeaths++;
                }
            }
            else
            {
                MarkStageSurvived(currentStageMinScore);
            }

            // Close any still-open pattern encounters
            if (activePatterns.Count > 0)
            {
                foreach (var kv in activePatterns)
                {
                    var r = kv.Value;
                    r.exitTime = simTime;
                    r.endScore = gameManager != null ? gameManager.Score : r.endScore;
                    r.endAltitude = Mathf.Max(r.endAltitude, gameManager != null ? gameManager.MaximumHeight : 0f);
                    r.outcome = termination == RunTerminationReason.Death
                        ? PatternTraversalOutcome.Failed
                        : PatternTraversalOutcome.Interrupted;
                    if (termination == RunTerminationReason.Death && string.IsNullOrEmpty(LastDeathPatternId))
                        LastDeathPatternId = r.patternId;
                    sessionData?.patterns.Add(r);
                }
                activePatterns.Clear();
            }

            if (termination == RunTerminationReason.Death && activePowerupIndex >= 0 && sessionData != null && activePowerupIndex < sessionData.powerups.Count)
            {
                var pu = sessionData.powerups[activePowerupIndex];
                if (simTime - activePowerupStartTime < 3.5f)
                {
                    pu.diedShortlyAfterExpiry = true;
                    sessionData.powerups[activePowerupIndex] = pu;
                }
            }

            bool timedOut = termination == RunTerminationReason.MaxDurationReached
                || termination == RunTerminationReason.MaxTicksReached
                || termination == RunTerminationReason.NoProgressWatchdog;
            bool cancelled = termination == RunTerminationReason.Cancelled;

            FailureClassifier.ClassifyDeath(
                gameManager != null ? gameManager.LastDeathOrigin : ClimbDeathOrigin.Unknown,
                gameManager != null ? gameManager.LastDeathHazardPosition : Vector2.zero,
                simTime,
                player,
                agent,
                timedOut,
                cancelled,
                out var deathCause,
                out var confidence,
                out string directNote,
                out string contribNote);

            if (termination == RunTerminationReason.MaxScoreReached)
            {
                deathCause = DeathCauseCategory.Unknown;
                confidence = FailureConfidence.ConfirmedGameplayCause;
                directNote = "Target score cap reached cleanly.";
            }

            lastRunAvgDecisionMs = decisionSampleCount > 0 ? (float)(decisionMsAccum / decisionSampleCount) : 0f;
            float avgSpeed = runSpeedSampleCount > 0 ? runSpeedSamplesSum / runSpeedSampleCount : requestedSpeed;
            float maxAlt = gameManager != null ? gameManager.MaximumHeight : 0f;
            int finalScore = gameManager != null ? gameManager.Score : 0;

            if (termination == RunTerminationReason.Death && sessionData != null && player != null)
            {
                Vector2 pPos = player.Body != null ? player.Body.position : Vector2.zero;
                float camY = gameManager != null && gameManager.viewCamera != null ? gameManager.viewCamera.transform.position.y : pPos.y;
                sessionData.spatialSamples.Add(new SpatialSampleRecord
                {
                    runId = currentRunId,
                    agentName = currentAgentName,
                    patternId = LastDeathPatternId,
                    stageScore = currentStageMinScore,
                    isDeathSample = true,
                    screenNormalizedPos = new Vector2(pPos.x / Mathf.Max(1f, player.horizontalLimit), pPos.y - camY),
                    platformRelativeOffset = pPos - lastJumpStartPos
                });
            }

            var summary = new ClimbRunSummary
            {
                runId = currentRunId,
                sessionId = sessionData != null ? sessionData.metadata.sessionId : string.Empty,
                agentName = currentAgentName,
                agentPreset = currentAgentPreset,
                perceptionMode = currentPerceptionMode,
                gameplayProfileName = currentProfileName,
                scenarioId = currentScenarioId,
                isDiagnosticScenario = isDiagnosticScenario,
                isInitializedDifficultyScenario = isInitializedDifficulty,
                isMixedControl = isMixedControl,
                isDynamicallyConfigured = isDynamicProfile,
                incomplete = incomplete,
                proceduralSeed = generator != null ? generator.CurrentLayoutSeed : 0,
                agentSeed = agent != null ? agent.AgentSeed : 0,
                requestedSpeed = requestedSpeed,
                achievedSpeed = avgSpeed,
                terminationReason = termination,
                finalScore = finalScore,
                maximumAltitude = maxAlt,
                reachedCanopy = maxAlt >= canopyHeight,
                reachedSky = maxAlt >= skyHeight,
                simulatedDuration = simTime,
                realDuration = (float)(Time.realtimeSinceStartupAsDouble - realStartTime),
                physicsTickCount = physicsTick,
                successfulLandings = successfulLandings,
                attemptedLandings = Mathf.Max(1, attemptedLandings),
                missedIntendedTargets = missedIntended,
                recoveredMistakes = recoveredMistakes,
                enemyEncounters = trackedEnemyIds.Count,
                enemyStomps = enemyStomps,
                plannedStomps = plannedStomps,
                incidentalStomps = incidentalStomps,
                projectileEncounters = projectileEncounters,
                powerupEncounters = openPowerups.Count,
                powerupsCollected = agent != null ? agent.PowerupsCollected : 0,
                patternsEntered = patternsEnteredCount,
                patternsCompleted = patternsCompletedCount,
                patternsBypassed = patternsBypassedCount,
                highestStageScore = runHighestStageScore,
                meanLandingXError = predictionErrorSamples > 0 ? (float)(landingXErrorAccum / predictionErrorSamples) : 0f,
                maxLandingXError = maxLandingXError,
                meanLandingTimeError = predictionErrorSamples > 0 ? (float)(landingTimeErrorAccum / predictionErrorSamples) : 0f,
                deathOrigin = gameManager != null ? gameManager.LastDeathOrigin : ClimbDeathOrigin.Unknown,
                deathCause = deathCause,
                deathConfidence = confidence,
                directCauseNote = directNote,
                contributingFactors = contribNote,
                deathPosition = player != null && player.Body != null ? player.Body.position : Vector2.zero,
                deathPatternId = LastDeathPatternId,
                avgDecisionMs = lastRunAvgDecisionMs,
                hasRecording = hasRecording,
                breakablesGenerated = generator != null ? generator.BreakablesGenerated : 0,
                breakablesLanded = breakablesLandedCount,
                breakablesBypassed = Mathf.Max(0, (generator != null ? generator.BreakablesGenerated : 0) - breakablesLandedCount),
                postBreakContinuationsSucceeded = postBreakSucceededCount,
                postBreakContinuationsFailed = postBreakFailedCount,
                breakableRecoveriesAttempted = breakableRecoveriesAttemptedCount,
                breakableRecoveriesSucceeded = breakableRecoveriesSucceededCount,
                breakableAssociatedDeaths = breakableAssociatedDeathsCount,
                breakableFairnessCorrections = generator != null ? generator.BreakableFairnessCorrections : 0,
                breakableAlternativeBranchesAdded = generator != null ? generator.BreakableStableAlternativesAdded : 0,
                lowerForestEnemies = lowerForestEnemiesCount,
                upperForestEnemies = upperForestEnemiesCount,
                canopyEnemies = canopyEnemiesCount,
                skyEnemies = skyEnemiesCount,
                firstShooterScore = generator != null ? generator.FirstNaturalShooterScore : -1,
                firstShooterAltitude = generator != null ? generator.FirstNaturalShooterAltitude : -1f,
                firstShooterBiome = generator != null ? generator.FirstNaturalShooterBiome : ClimbBiome.LowerForest,
                earlyShooterViolations = generator != null ? generator.EarlyShooterViolations : 0,
                shootersBlockedByBiome = generator != null ? generator.ShootersBlockedByBiome : 0
            };

            sessionData?.runs.Add(summary);
            return summary;
        }

        int ResolveStageMinScore(int score)
        {
            if (gameManager != null && gameManager.RunProfile != null)
            {
                var st = gameManager.RunProfile.AtScore(score);
                if (st != null) return st.minimumScore;
            }
            return score >= 50000 ? 50000 : score >= 25000 ? 25000 : score >= 10000 ? 10000 :
                score >= 5000 ? 5000 : score >= 2500 ? 2500 : score >= 1000 ? 1000 : 0;
        }

        string ResolveStageName(int minScore)
        {
            if (gameManager != null && gameManager.RunProfile != null)
            {
                var st = gameManager.RunProfile.AtScore(minScore);
                if (st != null && st.minimumScore == minScore) return st.displayName;
            }
            return "Score " + minScore;
        }

        void RecordStageReached(int minScore)
        {
            if (stagesReachedThisRun.Add(minScore))
                GetOrCreateStageBucket(minScore).runsReaching++;
        }

        void MarkStageSurvived(int minScore)
        {
            if (stagesReachedThisRun.Contains(minScore))
                GetOrCreateStageBucket(minScore).runsSurviving++;
        }

        StageSummaryBucket GetOrCreateStageBucket(int minScore)
        {
            if (sessionData == null) return new StageSummaryBucket();
            for (int i = 0; i < sessionData.stageBuckets.Count; i++)
            {
                if (sessionData.stageBuckets[i].stageMinimumScore == minScore)
                    return sessionData.stageBuckets[i];
            }
            var bucket = new StageSummaryBucket
            {
                stageMinimumScore = minScore,
                stageName = ResolveStageName(minScore)
            };
            sessionData.stageBuckets.Add(bucket);
            sessionData.stageBuckets.Sort((a, b) => a.stageMinimumScore.CompareTo(b.stageMinimumScore));
            return bucket;
        }
    }
}
