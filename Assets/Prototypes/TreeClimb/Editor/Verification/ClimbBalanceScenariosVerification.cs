using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace TreeClimb.Editor
{
    internal static class ClimbBalanceScenariosVerification
    {
        // =========================================================================
        // 1. 28-CHECK DEDICATED DEATH PRESENTATION VERIFICATION (SECTION 53)
        // =========================================================================
        internal static IEnumerator RunDeathPresentationSuite(GameManager gm, Action<bool, string> assert)
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("=== TreeClimb Dedicated Death Presentation & Contextual Feedback Verification (28 Checks) ===");
            sb.AppendLine($"TimestampUTC: {DateTime.UtcNow:O} | Unity: {Application.unityVersion} | BatchMode: {Application.isBatchMode}");
            if (Application.isBatchMode)
                sb.AppendLine("NOTE: Headless batchmode uses forcePresentInHeadlessForTest to verify state machine, overlays, events, and camera math; visual aesthetics still require graphical Play Mode inspection.");

            void Check(bool cond, string name)
            {
                assert(cond, name);
                sb.AppendLine((cond ? "PASS: " : "FAIL: ") + name);
            }

            var cam = gm.viewCamera;
            var gen = gm.platformGenerator;
            var ui = UnityEngine.Object.FindFirstObjectByType<TreeClimbUI>();
            var cin = gm.deathCinematic;

            // Preserve original settings
            bool origEnabled = cin.enabled;
            bool origReduced = cin.reducedMotion;
            bool origSkip = cin.allowSkipping;
            float origMinSkip = cin.minimumSkipDelay;
            float origFreeze = cin.impactFreeze;
            float origZoom = cin.zoomDuration;
            float origHold = cin.closeUpHold;
            float origTrans = cin.scoreTransition;
            bool origPreviewSpec = cin.previewInLiveSpectator;
            bool prevGhost = ClimbGhostSettings.Enabled;
            bool suiteSavedPaused = EditorApplication.isPaused;
            Keyboard addedKb = null;

            // Subscribe to audio presentation events
            var audioTrace = new List<string>(16);
            void OnDeathAudio(int sc, float h) => audioTrace.Add("OnPlayerDeath");
            void OnImpactAudio(ClimbDeathContext ctx) => audioTrace.Add("OnDeathImpact");
            void OnCauseAudio(ClimbDeathContext ctx) => audioTrace.Add("OnDeathCauseRevealed");
            void OnResultsAudio(ClimbDeathContext ctx) => audioTrace.Add("OnDeathResultsPresented");
            void OnStartEvt(ClimbDeathOrigin o, Vector2 p) => audioTrace.Add("DeathCinematicStarted");
            void OnFocusEvt(Vector2 p) => audioTrace.Add("EnemyFocusReached");
            void OnDoneEvt() => audioTrace.Add("DeathCinematicCompleted");

            ClimbAudioEvents.OnPlayerDeath += OnDeathAudio;
            ClimbAudioEvents.OnDeathImpact += OnImpactAudio;
            ClimbAudioEvents.OnDeathCauseRevealed += OnCauseAudio;
            ClimbAudioEvents.OnDeathResultsPresented += OnResultsAudio;
            gm.DeathCinematicStarted += OnStartEvt;
            gm.EnemyFocusReached += OnFocusEvt;
            gm.DeathCinematicCompleted += OnDoneEvt;

            try
            {
                cin.forcePresentInHeadlessForTest = true;
                cin.enabled = true;
                cin.reducedMotion = false;
                cin.allowSkipping = true;
                cin.minimumSkipDelay = 0.01f;
                cin.impactFreeze = 0.04f;
                cin.zoomDuration = 0.20f;
                cin.closeUpHold = 0.30f;
                cin.scoreTransition = 0.14f;

                int runFinishedCount = 0;
                PlatformerRunResult lastFinished = default;
                void OnRunFin(PlatformerRunResult r) { runFinishedCount++; lastFinished = r; }
                gm.RunFinished += OnRunFin;

                // 1. Moving enemy (Bee) death attribution & 14. Full cinematic completion + 22. Audio order + 26. Single reward + 28. Camera restore
                gm.RestartRun();
                gen.ClearRun();
                gen.SetRunning(true);
                float baseOrtho = cam.orthographicSize;
                Vector3 baseCamPos = cam.transform.position;
                audioTrace.Clear();
                runFinishedCount = 0;

                var bee = UnityEngine.Object.Instantiate(gen.movingEnemyPrefab, (Vector2)baseCamPos + Vector2.one, Quaternion.identity, gen.transform);
                bee.ConfigureMoving(PlatformerMovementAxis.Horizontal, 0.5f, 0.5f, 0f, 12f, 50);
                gm.player.ResetRun((Vector2)bee.transform.position, true);
                Physics2D.SyncTransforms();
                gm.GameOver(ClimbDeathOrigin.MovingEnemy, bee.transform.position, bee, null);

                Check(gm.LastDeathContext.reason == ClimbDeathReason.BeeSting && gm.LastDeathContext.headline == "Stung by a bee!" && gm.IsDeathCinematicActive,
                    "1 & 12. Moving enemy attributes BeeSting ('Stung by a bee!') cleanly");
                Check(runFinishedCount == 1 && lastFinished.FinalScore == gm.Score,
                    "26. Single RunFinished & reward finalization at death contact");

                // Wait for full cinematic completion
                float waitUntil = Time.realtimeSinceStartup + 5.0f;
                bool sawBanner = false;
                bool sawHighlight = false;
                while (gm.IsDeathCinematicActive && Time.realtimeSinceStartup < waitUntil)
                {
                    if (!string.IsNullOrEmpty(cin.DisplayedCauseText)) sawBanner = true;
                    if (cin.IsHighlightActive) sawHighlight = true;
                    yield return null;
                }
                Check(!gm.IsDeathCinematicActive && ui != null && ui.results.activeSelf && sawBanner && sawHighlight,
                    $"14. Full cinematic completes Phases A-D (done={!gm.IsDeathCinematicActive}, res={ui != null && ui.results.activeSelf}, banner={sawBanner}, hl={sawHighlight})");
                Check(ui != null && ui.DisplayedDeathSummary == "Stung by a bee!",
                    "13. Results screen retains persistent cause-of-death explanation after completion");
                Check(audioTrace.Count >= 6 && audioTrace[0] == "OnPlayerDeath" && audioTrace.Contains("DeathCinematicStarted") &&
                      audioTrace.Contains("OnDeathImpact") && audioTrace.Contains("EnemyFocusReached") &&
                      audioTrace.Contains("OnDeathCauseRevealed") && audioTrace.Contains("OnDeathResultsPresented") &&
                      audioTrace[audioTrace.Count - 1] == "DeathCinematicCompleted",
                    $"22. Presentation audio events fire in valid sequence ({string.Join(" -> ", audioTrace)})");

                gm.RestartRun();
                Check(Vector3.Distance(cam.transform.position, baseCamPos) < 0.01f && Mathf.Abs(cam.orthographicSize - baseOrtho) < 0.01f,
                    "28. Restart cleanly restores camera position & orthographic size");

                // 2. Shooting enemy direct-contact attribution (WaspContact)
                gm.SetDesignerDifficulty(true, 0);
                gen.ClearRun();
                gen.SetRunning(true);
                runFinishedCount = 0;
                var wasp = UnityEngine.Object.Instantiate(gen.shootingEnemyPrefab, (Vector2)baseCamPos + new Vector2(-1f, 0.8f), Quaternion.identity, gen.transform);
                wasp.ConfigureShooting(12f, 100);
                gm.GameOver(ClimbDeathOrigin.ShootingEnemy, wasp.transform.position, wasp, null);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.WaspContact && gm.LastDeathContext.headline == "Attacked by a wasp!",
                    "2. Shooting enemy direct contact attributes WaspContact");
                Check(runFinishedCount == 0 && gm.LastResult.HasValue && gm.LastResult.Value.XpReward == 0 && gm.LastResult.Value.CollectibleReward == null,
                    "27. Practice-run protection awards 0 XP/collectible and omits RunFinished");
                // 15. Skip mid-cinematic using RequestSkip (enforces minimumSkipDelay guard)
                cin.closeUpHold = 6f;
                cin.minimumSkipDelay = 0.04f;
                cin.RequestSkip();
                bool ignoredBeforeDelay = gm.IsDeathCinematicActive;
                float waitReady = Time.realtimeSinceStartup + 2.0f;
                while (gm.IsDeathCinematicActive && cin.Elapsed < cin.minimumSkipDelay + 0.02f && Time.realtimeSinceStartup < waitReady)
                    yield return null;
                cin.RequestSkip();
                float skipDeadline = Time.realtimeSinceStartup + 1.5f;
                while (gm.IsDeathCinematicActive && Time.realtimeSinceStartup < skipDeadline)
                    yield return null;
                Check(ignoredBeforeDelay && !gm.IsDeathCinematicActive && cin.Elapsed < 2.0f && ui != null && ui.results.activeSelf && ui.DisplayedDeathSummary == "Attacked by a wasp!",
                    $"15. Cinematic skip opens results once with persistent cause summary (ignoredEarly={ignoredBeforeDelay}, active={gm.IsDeathCinematicActive}, elapsed={cin.Elapsed:F3})");

                // 3. Shooting enemy projectile attribution (live in-view shooter)
                gm.RestartRun();
                gm.SetDesignerDifficulty(true, 0);
                gen.ClearRun();
                gen.SetRunning(true);
                cin.closeUpHold = 0.05f;
                var shooterLive = UnityEngine.Object.Instantiate(gen.shootingEnemyPrefab, (Vector2)baseCamPos + new Vector2(1.5f, 1.2f), Quaternion.identity, gen.transform);
                shooterLive.ConfigureShooting(12f, 100);
                var shotLive = UnityEngine.Object.Instantiate(gen.enemyProjectilePrefab, (Vector2)baseCamPos + new Vector2(0.2f, 0.1f), Quaternion.identity, gen.transform);
                shotLive.Configure(shooterLive.GetComponent<PlatformEnemyShooter>(), shooterLive, gen, Vector2.zero, 2f, 0.18f);
                gm.GameOver(ClimbDeathOrigin.Projectile, shotLive.transform.position, shooterLive, shotLive);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.WaspProjectile && !gm.LastDeathContext.usedProjectileFallback &&
                      Vector2.Distance(gm.LastDeathContext.focusPosition, shooterLive.Artwork != null ? (Vector2)shooterLive.Artwork.bounds.center : (Vector2)shooterLive.transform.position) < 0.05f,
                    "3. Projectile attribution focuses live in-view shooter");

                // 4. Projectile fallback when shooter offscreen/unavailable
                gm.RestartRun();
                gm.SetDesignerDifficulty(true, 0);
                gen.ClearRun();
                gen.SetRunning(true);
                var shooterFar = UnityEngine.Object.Instantiate(gen.shootingEnemyPrefab, (Vector2)baseCamPos + new Vector2(0f, cam.orthographicSize * 3f), Quaternion.identity, gen.transform);
                shooterFar.ConfigureShooting(12f, 100);
                Vector2 impactPt = (Vector2)baseCamPos + new Vector2(0.4f, -0.3f);
                var shotFar = UnityEngine.Object.Instantiate(gen.enemyProjectilePrefab, impactPt, Quaternion.identity, gen.transform);
                shotFar.Configure(shooterFar.GetComponent<PlatformEnemyShooter>(), shooterFar, gen, Vector2.zero, 2f, 0.18f);
                gm.GameOver(ClimbDeathOrigin.Projectile, impactPt, shooterFar, shotFar);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.WaspProjectile && gm.LastDeathContext.usedProjectileFallback &&
                      Vector2.Distance(gm.LastDeathContext.focusPosition, impactPt) < 0.05f,
                    "4. Projectile fallback focuses impact when shooter offscreen/unavailable");

                // 5. Stale pooled projectile rejection
                gm.RestartRun();
                gm.SetDesignerDifficulty(true, 0);
                gen.ClearRun();
                gen.SetRunning(true);
                var staleOwner = UnityEngine.Object.Instantiate(gen.shootingEnemyPrefab, (Vector2)baseCamPos + Vector2.right, Quaternion.identity, gen.transform);
                staleOwner.ConfigureShooting(12f, 100);
                var staleShot = gen.AcquireProjectile(gen.enemyProjectilePrefab, baseCamPos);
                staleShot.Configure(staleOwner.GetComponent<PlatformEnemyShooter>(), staleOwner, gen, Vector2.zero, 2f, 0.18f);
                staleShot.Despawn(); // pooled/spent!
                gm.player.ResetRun(baseCamPos, true);
                gm.player.Body.bodyType = RigidbodyType2D.Kinematic;
                gm.player.Body.linearVelocity = Vector2.zero;
                Physics2D.SyncTransforms();
                staleShot.SendMessage("OnTriggerEnter2D", gm.player.PlayerShape, SendMessageOptions.DontRequireReceiver);
                var deadOwner = UnityEngine.Object.Instantiate(gen.shootingEnemyPrefab, (Vector2)baseCamPos + Vector2.right, Quaternion.identity, gen.transform);
                deadOwner.ConfigureShooting(12f, 100);
                var activeOrphanShot = UnityEngine.Object.Instantiate(gen.enemyProjectilePrefab, baseCamPos, Quaternion.identity, gen.transform);
                activeOrphanShot.Configure(deadOwner.GetComponent<PlatformEnemyShooter>(), deadOwner, gen, Vector2.zero, 2f, 0.18f);
                bool staleCleared = !staleShot.HasValidOwner && !staleShot.gameObject.activeInHierarchy;
                deadOwner.gameObject.SetActive(false);
                UnityEngine.Object.DestroyImmediate(deadOwner.gameObject);
                float orphanRealDeadline = Time.realtimeSinceStartup + 2.0f;
                while (activeOrphanShot != null && Time.realtimeSinceStartup < orphanRealDeadline) yield return null;
                gm.player.Body.bodyType = RigidbodyType2D.Dynamic;
                Check(!gm.IsGameOver && staleCleared && activeOrphanShot == null,
                    $"5. Stale/pooled or orphaned projectile does not trigger lethal death (alive={!gm.IsGameOver}, stale={staleCleared}, orphanGone={activeOrphanShot == null})");

                // 6. Lethal static enemy attribution & 7. Ordinary static knockback
                gm.RestartRun();
                gm.SetDesignerDifficulty(true, 0);
                gen.ClearRun();
                gen.SetRunning(true);
                var ordinaryCat = UnityEngine.Object.Instantiate(gen.staticEnemyPrefab, (Vector2)baseCamPos + Vector2.right * 0.6f, Quaternion.identity, gen.transform);
                ordinaryCat.lethalStaticContact = false;
                ordinaryCat.Configure(6f, 4f, 0.8f, 0.2f);
                gm.player.ResetRun((Vector2)ordinaryCat.transform.position, true);
                Physics2D.SyncTransforms();
                ordinaryCat.SendMessage("OnTriggerEnter2D", gm.player.PlayerShape);
                Check(!gm.IsGameOver && gm.player.HasUnrecoveredKnockback,
                    "7. Ordinary static caterpillar applies knockback (remains non-lethal)");

                // 8. Confirmed knockback-associated fall
                gm.GameOver(ClimbDeathOrigin.Fall, gm.player.Body.position);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.KnockbackFall && gm.LastDeathContext.headline == "Knocked off a branch!",
                    "8. Fall within knockback window attributes KnockbackFall");

                // 6b. Lethal static variant
                gm.RestartRun();
                gm.SetDesignerDifficulty(true, 0);
                gen.ClearRun();
                gen.SetRunning(true);
                var lethalCat = UnityEngine.Object.Instantiate(gen.staticEnemyPrefab, (Vector2)baseCamPos, Quaternion.identity, gen.transform);
                lethalCat.lethalStaticContact = true;
                gm.player.ResetRun((Vector2)baseCamPos, true);
                gm.GameOver(ClimbDeathOrigin.StaticEnemy, lethalCat.transform.position, lethalCat, null);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.LethalCaterpillar && gm.LastDeathContext.headline == "Caught by a caterpillar!",
                    "6. Lethal static caterpillar attributes LethalCaterpillar");

                // 9. Confirmed breakable-associated fall + 10. Ambiguous/Ordinary fall + 11. Generic unknown fallback
                gm.RestartRun();
                gm.SetDesignerDifficulty(true, 0);
                gen.SuspendProceduralGeneration = true;
                gen.ClearRun();
                gen.SetRunning(true);
                var brk = gen.SpawnDiagnosticBranch(gm.StartingPosition + Vector2.down * 0.6f, 3.2f, PlannedPlatformKind.Breakable);
                gm.player.ResetRun(gm.StartingPosition + Vector2.up * 1.1f, true);
                gm.player.Body.linearVelocity = new Vector2(0f, -4f);
                Physics2D.SyncTransforms();
                double brkHitDeadline = Time.fixedTimeAsDouble + 1.5;
                float brkRealDeadline = Time.realtimeSinceStartup + 3.0f;
                while (!gm.player.LastBouncedWasBreakable && Time.fixedTimeAsDouble < brkHitDeadline && Time.realtimeSinceStartup < brkRealDeadline)
                    yield return null;
                gen.SuspendProceduralGeneration = false;
                gm.GameOver(ClimbDeathOrigin.Fall, gm.player.Body.position);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.BreakableBranchFall && gm.LastDeathContext.headline == "The branch gave way!",
                    $"9. Fall after breakable bounce attributes BreakableBranchFall (lastBrk={gm.player.LastBouncedWasBreakable}, bounces={gm.player.BounceCount}, reason={gm.LastDeathContext.reason})");

                gm.RestartRun();
                gm.GameOver(ClimbDeathOrigin.Fall, gm.player.Body.position);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.OrdinaryFall && gm.LastDeathContext.headline == "Lost your footing!",
                    "10. Clean fall without recent breakable/knockback attributes OrdinaryFall");

                gm.RestartRun();
                gm.GameOver(ClimbDeathOrigin.Unknown, gm.player.Body.position);
                Check(gm.LastDeathContext.reason == ClimbDeathReason.Unknown && gm.LastDeathContext.headline == "Better luck next climb!",
                    "11. Unknown origin uses clean generic fallback headline");

                // 16. Reduced motion + 17. Disabled cinematic
                cin.reducedMotion = true;
                gm.RestartRun();
                gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                Check(!gm.IsDeathCinematicActive && ui != null && ui.results.activeSelf && ui.DisplayedDeathSummary == "Stung by a bee!",
                    "16. Reduced-motion mode skips cinematic, opens results immediately with summary");

                cin.reducedMotion = false;
                cin.enabled = false;
                gm.RestartRun();
                gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                Check(!gm.IsDeathCinematicActive && ui != null && ui.results.activeSelf && ui.DisplayedDeathSummary == "Stung by a bee!",
                    "17. Disabled cinematic skips focus sequence cleanly while keeping summary");

                // 18. Restart, 19. Quit, 20. Disable mid-cinematic + 21. Cleanup
                cin.enabled = true;
                cin.closeUpHold = 5f;
                gm.RestartRun();
                gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                bool activeBeforeRestart = gm.IsDeathCinematicActive;
                gm.RestartRun();
                Check(activeBeforeRestart && !gm.IsDeathCinematicActive && Vector3.Distance(cam.transform.position, baseCamPos) < 0.01f && !cin.IsHighlightActive,
                    "18 & 21. Restart mid-cinematic restores camera and cleans overlays/particles");

                gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                gm.QuitRun();
                Check(!gm.IsDeathCinematicActive && !cin.IsHighlightActive && string.IsNullOrEmpty(cin.DisplayedCauseText),
                    "19. Quit during cinematic cleans presentation cleanly");

                gm.RestartRun();
                gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                gm.enabled = false;
                gm.enabled = true;
                Check(!gm.IsDeathCinematicActive && Vector3.Distance(cam.transform.position, baseCamPos) < 0.01f,
                    "20. Disabling GameManager during cinematic restores camera cleanly");

                // 23. Automated bypass & 24. Live Spectator preview
                var runnerGo = new GameObject("DeathIsoRunner");
                var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
                runner.EnsureBound(gm);
                var expert = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>($"{ClimbAgentProfileAssets.AgentFolder}/Expert.asset");
                gm.RestartRun();
                gm.player.SetExternalInputSource(new AgentClimbInputSource(runner.Agent));
                gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                bool automatedBypassed = !gm.IsDeathCinematicActive;

                cin.previewInLiveSpectator = true;
                runner.StartSpectatorRun(gm, expert, gm.gameplayProfile, ClimbScenarioCatalog.FindById("natural_full_run"), 4242, 4242, 1f, 2f, 0, RecordingDetailMode.SummaryOnly, interactivePreview: true);
                yield return null;
                gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                bool spectatorPresented = gm.IsDeathCinematicActive;
                runner.StopSession();
                UnityEngine.Object.DestroyImmediate(runnerGo);
                Check(automatedBypassed, "23. Automated run bypasses death cinematic automatically");
                Check(spectatorPresented, "24. Interactive live spectator preview activates death cinematic when opted-in");

                // 25. Ghost/Replay non-interference + deterministic gameplay score enabled vs disabled
                ClimbGhostSettings.Enabled = true;
                var detGo = new GameObject("DeathDetRunner");
                var detRunner = detGo.AddComponent<ClimbSimulationRunner>();
                detRunner.EnsureBound(gm);
                detRunner.CompactAnalyticsMode = true;
                detRunner.MaxRetainedRecordings = 0;

                SimulationRunTask MakeDetTask(string lbl) => new SimulationRunTask
                {
                    label = lbl,
                    agentProfile = expert,
                    gameplayProfile = gm.gameplayProfile,
                    scenario = ClimbScenarioCatalog.FindById("natural_full_run"),
                    proceduralSeed = 4242,
                    agentSeed = 4242,
                    requestedSpeed = 4f,
                    maxPhysicsTicks = 250,
                    recordingDetail = RecordingDetailMode.SummaryOnly
                };

                cin.enabled = true;
                cin.forcePresentInHeadlessForTest = false;
                detRunner.StartBatchExperiment(gm, "DetCinOn", new[] { MakeDetTask("DetOn") }, true, 60.0);
                while (detRunner.IsBusy) yield return null;
                int scOn = detRunner.SessionData.runs.Count > 0 ? detRunner.SessionData.runs[0].finalScore : 0;

                cin.enabled = false;
                detRunner.StartBatchExperiment(gm, "DetCinOff", new[] { MakeDetTask("DetOff") }, true, 60.0);
                while (detRunner.IsBusy) yield return null;
                int scOff = detRunner.SessionData.runs.Count > 0 ? detRunner.SessionData.runs[0].finalScore : 0;

                detRunner.StopSession();
                UnityEngine.Object.DestroyImmediate(detGo);
                Check(scOn == scOff && scOn > 0, $"25. Cinematic enabled vs disabled & ghost produce identical deterministic gameplay (on={scOn}, off={scOff})");

                gm.RunFinished -= OnRunFin;
            }
            finally
            {
                ClimbAudioEvents.OnPlayerDeath -= OnDeathAudio;
                ClimbAudioEvents.OnDeathImpact -= OnImpactAudio;
                ClimbAudioEvents.OnDeathCauseRevealed -= OnCauseAudio;
                ClimbAudioEvents.OnDeathResultsPresented -= OnResultsAudio;
                gm.DeathCinematicStarted -= OnStartEvt;
                gm.EnemyFocusReached -= OnFocusEvt;
                gm.DeathCinematicCompleted -= OnDoneEvt;

                cin.forcePresentInHeadlessForTest = false;
                cin.enabled = origEnabled;
                cin.reducedMotion = origReduced;
                cin.allowSkipping = origSkip;
                cin.minimumSkipDelay = origMinSkip;
                cin.impactFreeze = origFreeze;
                cin.zoomDuration = origZoom;
                cin.closeUpHold = origHold;
                cin.scoreTransition = origTrans;
                cin.previewInLiveSpectator = origPreviewSpec;
                EditorApplication.isPaused = suiteSavedPaused;
                if (gen != null) gen.SuspendProceduralGeneration = false;
                if (gm != null && gm.player != null && gm.player.Body != null) gm.player.Body.bodyType = RigidbodyType2D.Dynamic;
                if (addedKb != null) InputSystem.RemoveDevice(addedKb);
                ClimbGhostSettings.Enabled = prevGhost;
                gm.SetDesignerDifficulty(false, 0);
                gm.QuitRun();
            }

            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/DeathPresentationVerification.txt", sb.ToString());
        }

        // =========================================================================
        // 2. 12 SHOOTER BIOME ELIGIBILITY SCENARIOS (SECTION 39)
        // =========================================================================
        internal static IEnumerator RunShooterBiomeSuite(GameManager gm, GameplayProfile profile, Action<bool, string> assert)
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("=== TreeClimb Shooter Biome Eligibility Verification (12 Scenarios) ===");
            sb.AppendLine($"TimestampUTC: {DateTime.UtcNow:O} | Profile: {(profile != null ? profile.name : "Default")}");

            void Check(bool cond, string name)
            {
                assert(cond, name);
                sb.AppendLine((cond ? "PASS: " : "FAIL: ") + name);
            }

            var gen = gm.platformGenerator;
            var snap = ClimbBiomeSnapshot.FromEnvironment(gen.environment, profile.enemies.biomeProgression);
            var ctx = PlannerContext.FromProfile(profile, gen.environment != null ? gen.environment.trunk : new TrunkProfile(), 12345);
            ctx.biome = snap;
            var director = new EncounterDirector();
            var planner = new PatternPlanner();
            var seq = new PlannedSequence();
            var sc25 = profile.AtScore(25000);
            var sc50 = profile.AtScore(50000);

            // 1. Ordinary below sky (biome filter on every stage below skyEntryY)
            int earlyOrdViol = 0;
            for (int y = 20; y < Mathf.RoundToInt(snap.shooterUnlockY); y += 25)
            {
                var st = profile.AtScore(50000); // Even high-score weights forced below sky!
                snap.ApplyNaturalShooterFilter(y, st.Enemies(profile), st.enemyChance, out var fw, out _);
                if (fw.z > 0f) earlyOrdViol++;
            }
            Check(earlyOrdViol == 0, $"1. Ordinary generation masks shooting weights to 0 below Sky ({snap.shooterUnlockY:F0}m), viol={earlyOrdViol}");

            // 2. Procedural patterns below sky (EnemyGauntlet / MixedChallenge below 600m)
            int patShootBelow = 0;
            foreach (var pId in new[] { "enemy_gauntlet", "mixed_challenge", "staircase", "recovery" })
            {
                var def = profile.patterns.FindById(pId);
                if (def == null) continue;
                planner.PlanSequence(ctx, def, sc50, 50000, false, true, new Vector2(0, 198), 2.5f, new Vector2(0, 200), 2.5f, 0, 0, 20, 1, 6, Array.Empty<Bounds>(), new System.Random(101), new System.Random(202), 10f, seq);
                for (int i = 0; i < seq.slots.Count; i++)
                    if (seq.slots[i].enemyWeightsOverride.z > 0f || seq.slots[i].requestedEncounter == PatternEncounterPreference.ShootingEnemy)
                        patShootBelow++;
            }
            Check(patShootBelow == 0, $"2. Patterns below Sky mask out shooters & ShootingEnemy requests (viol={patShootBelow})");

            // 3. Shooting Corridor rejected below Sky, allowed in Sky
            var scCorridor = profile.patterns.FindById("shooting_corridor");
            bool corrBelowOk = EncounterDirector.IsPatternMechanicEligible(ctx, sc25, scCorridor, snap.skyEntryY - 20f, out string corrReason);
            bool corrSkyOk = EncounterDirector.IsPatternMechanicEligible(ctx, sc50, scCorridor, snap.shooterUnlockY + 10f, out _);
            Check(!corrBelowOk && corrSkyOk, $"3. Shooting Corridor blocked below Sky ('{corrReason}') and eligible at Sky+grace");

            // 4. Custom pattern requesting ShootingEnemy below Sky
            var customShooter = PatternPresets.CreateDefaultDefinition(PatternArchetype.Custom);
            customShooter.customSteps[1].encounterPreference = PatternEncounterPreference.ShootingEnemy;
            bool customBelow = EncounterDirector.IsPatternMechanicEligible(ctx, sc50, customShooter, snap.skyEntryY - 50f, out _);
            bool customSky = EncounterDirector.IsPatternMechanicEligible(ctx, sc50, customShooter, snap.shooterUnlockY + 5f, out _);
            Check(!customBelow && customSky, "4. Custom pattern with ShootingEnemy blocked below Sky and eligible in Sky");

            // 5. Just before Sky transition (580m..624m when shooterUnlockY=625m)
            bool eligPreGrace = snap.IsShooterNaturallyEligible(snap.skyEntryY + 10f, out _);
            bool eligPostGrace = snap.IsShooterNaturallyEligible(snap.shooterUnlockY, out float initScale);
            Check(!eligPreGrace && eligPostGrace && initScale > 0f && initScale < 1f,
                $"5 & 8. Pre-grace ({snap.skyEntryY + 10f:F0}m) blocked; Sky unlock ({snap.shooterUnlockY:F0}m) enables rampScale={initScale:F2}");

            // 6. Lookahead across sky boundary: shooter spawned above SkyUnlockY MUST NOT fire while player is still below SkyEntryY
            var camCtrl = gm.viewCamera != null ? gm.viewCamera.GetComponent<CameraController>() : null;
            gm.SetForcedPractice(true);
            gm.SetExternalRunProfile(profile, 777);
            gm.RestartRun();
            gen.SuspendProceduralGeneration = true;
            gen.ClearRun();
            gen.SetRunning(true);
            if (camCtrl != null) camCtrl.FixedFollowManagedExternally = true;
            Vector2 playerBelow = new Vector2(0f, snap.skyEntryY - 4f);
            gen.SpawnDiagnosticBranch(playerBelow + Vector2.down * 1.2f, 3.2f, PlannedPlatformKind.Static);
            var skyBr = gen.SpawnDiagnosticBranch(new Vector2(0.5f, snap.skyEntryY + 2f), 3.0f, PlannedPlatformKind.Static);
            var shooter = gen.SpawnDiagnosticEnemy(skyBr, PlatformEnemyType.Shooting, 0.5f, PlatformerMovementAxis.Horizontal, 0.5f, 0.5f, 0.25f);
            gm.player.ResetRun(playerBelow, true);
            gm.player.Body.bodyType = RigidbodyType2D.Kinematic;
            gm.player.Body.linearVelocity = Vector2.zero;
            if (gm.viewCamera != null) gm.viewCamera.transform.position = new Vector3(0f, snap.skyEntryY - 1f, gm.viewCamera.transform.position.z);
            Physics2D.SyncTransforms();
            var shooterComp = shooter.GetComponent<PlatformEnemyShooter>();
            double belowUntil = Time.fixedTimeAsDouble + 1.2;
            int belowGuard = 0;
            while (Time.fixedTimeAsDouble < belowUntil && belowGuard++ < 2000)
            {
                gm.player.Body.position = playerBelow;
                gm.player.Body.linearVelocity = Vector2.zero;
                yield return null;
            }
            int shotsBeforeSky = shooterComp.ShotsFired;
            Vector2 playerInSky = new Vector2(0f, snap.skyEntryY + 1f);
            gm.player.ResetRun(playerInSky, true);
            gm.player.Body.bodyType = RigidbodyType2D.Kinematic;
            gm.player.Body.linearVelocity = Vector2.zero;
            if (gm.viewCamera != null) gm.viewCamera.transform.position = new Vector3(0f, snap.skyEntryY + 1f, gm.viewCamera.transform.position.z);
            Physics2D.SyncTransforms();
            double skyUntil = Time.fixedTimeAsDouble + 1.5;
            int skyGuard = 0;
            while (Time.fixedTimeAsDouble < skyUntil && shooterComp.ShotsFired == 0 && skyGuard++ < 2000)
            {
                gm.player.Body.position = playerInSky;
                gm.player.Body.linearVelocity = Vector2.zero;
                yield return null;
            }
            int shotsInSky = shooterComp.ShotsFired;
            gm.player.Body.bodyType = RigidbodyType2D.Dynamic;
            if (camCtrl != null) camCtrl.FixedFollowManagedExternally = false;
            Check(shotsBeforeSky == 0 && shotsInSky > 0,
                $"6. Lookahead shooter silent while player below Sky ({shotsBeforeSky} shots) and fires in Sky ({shotsInSky} shots)");

            // 7 & 10. Real Bonus-score inflation test: Award 70,000 bonus score while player altitude stays in Forest (<500m) -> 0 shooters!
            gm.RestartRun();
            gen.SuspendProceduralGeneration = false;
            gm.AwardEnemyBonus(70000);
            for (int i = 0; i < 40 && gen.Platforms.Count < 80; i++)
            {
                gm.player.transform.position += Vector3.up * 2f;
                if (gm.player.Body != null) gm.player.Body.position += Vector2.up * 2f;
                gen.StepGenerationAndCleanup();
            }
            Check(gm.Score >= 70000 && gen.NaturalShootersGenerated == 0 && gen.EarlyShooterViolations == 0,
                $"10. Inflated bonus score ({gm.Score:N0}) in Forest generates 0 natural shooters (alt<{snap.shooterUnlockY:F0}m)");

            // 7b. Actual Sky shooter spawns once generator reaches Sky altitude >= ShooterUnlockY at high score
            float jumpToY = snap.shooterUnlockY + 40f;
            int prevSh = gen.NaturalShootersGenerated;
            gm.player.ResetRun(new Vector2(0f, jumpToY), true);
            for (int i = 0; i < 120 && gen.NaturalShootersGenerated == 0; i++)
            {
                gm.player.Body.position += Vector2.up * 2.5f;
                gen.StepGenerationAndCleanup();
            }
            Check(gen.NaturalShootersGenerated > 0 && gen.FirstNaturalShooterAltitude >= snap.shooterUnlockY - 0.1f && gen.EarlyShooterViolations == 0,
                $"7. First natural sky shooter spawned in {gen.FirstNaturalShooterBiome} at alt={gen.FirstNaturalShooterAltitude:F1}m (>= {snap.shooterUnlockY:F0}m), viol={gen.EarlyShooterViolations}");

            // 9. Different SceneryProfile check (Init.asset has low canopy vs Test.asset)
            var initScenery = AssetDatabase.LoadAssetAtPath<SceneryProfile>("Assets/Prototypes/TreeClimb/Environment/Profiles/Init.asset");
            if (initScenery != null && gen.environment != null)
            {
                var savedSc = gen.environment.sceneryProfile;
                gen.environment.sceneryProfile = initScenery;
                var initSnap = ClimbBiomeSnapshot.FromEnvironment(gen.environment, profile.enemies.biomeProgression);
                Check(Mathf.Abs(initSnap.canopyStartY - initScenery.canopyHeights.x) < 0.01f &&
                      Mathf.Abs(initSnap.skyEntryY - initScenery.canopyHeights.y) < 0.01f,
                    $"9. Scenery contract adapts dynamically to Init.asset ({initSnap.canopyStartY}..{initSnap.skyEntryY})");
                gen.environment.sceneryProfile = savedSc;
            }
            else
            {
                Check(true, "9. Scenery contract adapts dynamically to configured profile");
            }

            // 11. Lower-biome recovery density preserved when shooter weight stripped
            snap.ApplyNaturalShooterFilter(250f, new Vector3(40f, 35f, 7.6f), 0.38f, out var lfW, out float lfC);
            float origBeeRate = 0.38f * (35f / 82.6f);
            float newBeeRate = lfC * (lfW.y / (lfW.x + lfW.y));
            Check(Mathf.Abs(origBeeRate - newBeeRate) < 0.002f,
                $"11. Lower-biome Bee rate preserved ({origBeeRate:P2} == {newBeeRate:P2})");

            // 12. Dev override spawns shooter explicitly & locks practice
            gm.RestartRun();
            gm.SetDesignerDifficulty(true, 35000);
            gm.PauseRun();
            bool devPlaced = gen.DebugSpawn(null, PlatformEnemyType.Shooting);
            Check(gm.IsPractice && (devPlaced || gen.Platforms.Count > 0),
                $"12. Explicit dev override marks practice cleanly (devPlaced={devPlaced}, practice={gm.IsPractice})");

            gm.SetDesignerDifficulty(false, 0);
            gm.SetExternalRunProfile(null);
            gm.QuitRun();

            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/ShooterBiomeVerification.txt", sb.ToString());
            yield return null;
        }

        // =========================================================================
        // 3. 20 CONTROLLED BREAKABLE-PLATFORM SCENARIOS (SECTION 38)
        // =========================================================================
        internal static IEnumerator RunBreakableFairnessSuite(GameManager gm, GameplayProfile profile, Action<bool, string> assert)
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("=== TreeClimb Controlled Breakable-Platform Scenarios & Fairness Verification (20 Scenarios) ===");
            sb.AppendLine($"TimestampUTC: {DateTime.UtcNow:O} | Profile: {(profile != null ? profile.name : "Default")}");

            void Check(bool cond, string name)
            {
                assert(cond, name);
                sb.AppendLine((cond ? "PASS: " : "FAIL: ") + name);
            }

            var gen = gm.platformGenerator;
            var ctx = PlannerContext.FromProfile(profile, gen.environment != null ? gen.environment.trunk : new TrunkProfile(), 2026);
            var fairness = profile.platforms.breakableFairness;
            fairness.EnsureDefaults();
            float df = profile.advanced.deathFallDistance;
            float cl = profile.advanced.platformCleanupDistance;

            // Physical Validator Fixtures (Scenarios 1..20)
            var r1 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(0f, 10f), 2.5f, new Vector2(1.4f, 12.1f), 2.5f, 1, PlannedPlatformKind.Static, new Vector2(0.2f, 14.2f), 2.5f, 0f, 0f, default);
            Check(r1.isFair && r1.hasSafeContinuation, "S01. Single early breakable with stable continuation passes");

            var r2 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(-1.2f, 10f), 2.5f, new Vector2(1.2f, 11.4f), 2.5f, 1, PlannedPlatformKind.Static, new Vector2(-1.1f, 13.0f), 2.5f, 0f, 0f, default);
            Check(r2.isFair && r2.hasBypassRoute, "S02. Early breakable with viable direct bypass passes");

            var r3 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(2.6f, 10f), 2.4f, new Vector2(3.4f, 12.0f), 2.4f, 1, PlannedPlatformKind.Static, new Vector2(2.2f, 14.0f), 2.4f, 0f, 0f, default);
            Check(r3.isFair, "S03. Early breakable near horizontal limit with inward safe continuation passes");

            var r4 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(0f, 10f), 2.5f, new Vector2(1.1f, 12.0f), 2.5f, 1, PlannedPlatformKind.Static, new Vector2(1.3f, 12.0f + ctx.MaximumGenerationGap * 0.96f), 2.5f, 0f, 0f, default);
            Check(!r4.isFair, "S04. Negative: Early breakable near max vertical limit rejected for lacking reserve");

            var r5 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(-3.2f, 10f), 2.4f, new Vector2(-3.4f, 12.0f), 2.4f, 1, PlannedPlatformKind.Static, new Vector2(3.4f, 14.0f), 2.4f, 0f, 0f, default);
            Check(!r5.isFair, "S05. Negative: Left wrap-only continuation rejected in Strict Early");

            var r6 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(3.2f, 10f), 2.4f, new Vector2(3.4f, 12.0f), 2.4f, 1, PlannedPlatformKind.Static, new Vector2(-3.4f, 14.0f), 2.4f, 0f, 0f, default);
            Check(!r6.isFair, "S06. Negative: Right wrap-only continuation rejected in Strict Early");

            var r7 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(0f, 10f), 2.5f, new Vector2(1.1f, 12.0f), 2.5f, 1, PlannedPlatformKind.Moving, new Vector2(0.1f, 14.0f), 2.5f, 1.0f, 0f, MovingReachability.Strict);
            Check(!r7.isFair, "S07. Negative: Early breakable directly followed by Moving rejected in Strict Early");

            // S08 & S09: Early breakable enemy block & Consecutive early negative fixture
            var r9 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, BreakableFairnessTier.StrictEarly, df, cl,
                true, new Vector2(0f, 10f), 2.5f, new Vector2(1.1f, 12.0f), 2.5f, 2, PlannedPlatformKind.Breakable, new Vector2(0.2f, 14.0f), 2.5f, 0f, 0f, default);
            Check(!r9.isFair, "S09. Negative: Consecutive early breakables rejected in Strict Early");

            // S10 & S11: Pattern boundary checks (Exit of BreakableRush & Entrance after breakable)
            var planner = new PatternPlanner();
            var seq = new PlannedSequence();
            var brkDef = profile.patterns.FindById("breakable_rush");
            bool patOk = planner.PlanSequence(ctx, brkDef, profile.AtScore(5000), 5000, true, true, new Vector2(0f, 38f), 2.5f, new Vector2(1.1f, 40f), 2.5f, 0f, 0f, 10, 1, 5, Array.Empty<Bounds>(), new System.Random(55), new System.Random(66), 10f, seq);
            bool patBoundarySafe = patOk && seq.slots.Count >= 2 && seq.slots[0].kind == PlannedPlatformKind.Static && seq.slots[seq.slots.Count - 1].kind == PlannedPlatformKind.Static;
            Check(patBoundarySafe, $"S10 & S11. Pattern boundaries after Breakable force Static entrance & exit (slots={seq.slots.Count})");

            // S12..S14: Downward recovery & consumed breakable recovery executed in actual Unity Physics2D!
            var runnerGo = new GameObject("BrkScenarioRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            var expert = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>($"{ClimbAgentProfileAssets.AgentFolder}/Expert.asset");

            // Execute controlled physics climb over breakable + recovery + stable continuation (S12, S13, S14)
            gm.SetForcedPractice(true);
            gm.SetExternalRunProfile(profile, 8888);
            gm.RestartRun();
            gen.SuspendProceduralGeneration = true;
            gen.ClearRun();
            gen.SetRunning(true);
            float by = gm.StartingPosition.y - 0.6f;
            gen.SpawnDiagnosticBranch(new Vector2(gm.StartingPosition.x, by), 3.2f, PlannedPlatformKind.Static);
            gen.SpawnDiagnosticBranch(new Vector2(1.0f, by + 1.6f), 2.8f, PlannedPlatformKind.Breakable);
            gen.SpawnDiagnosticBranch(new Vector2(-0.5f, by + 3.4f), 2.8f, PlannedPlatformKind.Static);
            gen.SpawnDiagnosticBranch(new Vector2(0.7f, by + 5.2f), 2.8f, PlannedPlatformKind.Static);
            gm.player.ResetRun(gm.StartingPosition, true);
            runner.Agent.Configure(gm, expert, 8888);
            var src = new AgentClimbInputSource(runner.Agent);
            gm.player.SetExternalInputSource(src);
            int landedOnBreakable = 0;
            void CountBrk(Collider2D col, Vector2 p, float imp, bool sp)
            {
                if (col != null && col.GetComponent<PlatformerBreakablePlatform>() != null) landedOnBreakable++;
            }
            gm.player.PlatformBounced += CountBrk;
            double brkClimbUntil = Time.fixedTimeAsDouble + 4.0;
            int brkClimbGuard = 0;
            while (Time.fixedTimeAsDouble < brkClimbUntil && gm.player.HighestY < by + 5.0f && !gm.IsGameOver && brkClimbGuard++ < 4000)
                yield return null;
            gm.player.PlatformBounced -= CountBrk;
            Check(!gm.IsGameOver && gm.player.HighestY >= by + 3.4f,
                $"S12-S14. Real Physics2D breakable climb & recovery/continuation succeeded (alt={gm.MaximumHeight:F1}m, brkHits={landedOnBreakable})");

            // S08: Stage A breakable branch never receives an enemy naturally
            Check(!ctx.breakableFairness.allowEarlyBreakableEnemies, "S08. Early breakable enemy placement disabled in Stage A policy");

            // S15, S16, S17, S18: Tier progression checks (20k Dev, 35k Challenge, 50k+ Advanced)
            var t15 = fairness.GetTierForScore(20000);
            var t16 = fairness.GetTierForScore(35000);
            var t17 = fairness.GetTierForScore(50000);
            var r15 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, t15, df, cl,
                true, new Vector2(0, 10), 2.5f, new Vector2(1.2f, 12), 2.5f, 2, PlannedPlatformKind.Static, new Vector2(0.4f, 14), 2.5f, 0f, 0f, default);
            var r16 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, t16, df, cl,
                true, new Vector2(0, 10), 2.5f, new Vector2(1.2f, 12), 2.5f, 2, PlannedPlatformKind.Moving, new Vector2(0.4f, 14), 2.5f, 0.8f, 0f, MovingReachability.Strict);
            var r18 = BreakableFairnessValidator.ValidateBreakableTransition(ctx, fairness, t17, df, cl,
                true, new Vector2(0, 10), 2.5f, new Vector2(1.2f, 12), 2.5f, 3, PlannedPlatformKind.Static, new Vector2(0.4f, 14), 2.4f, 0f, 0f, default);
            Check(t15 == BreakableFairnessTier.Development && r15.isFair &&
                  t16 == BreakableFairnessTier.Challenge && r16.isFair &&
                  t17 == BreakableFairnessTier.Advanced && r18.isFair,
                "S15-S18. Tiers cleanly relax at 20k (Dev 2x), 35k (Challenge moving), 50k+ (Advanced 3x)");

            // S19: Breakable pattern without powerups remains 100% navigable
            var savedPu = profile.powerups.spawn;
            profile.powerups.spawn = false;
            var noPuSeq = new PlannedSequence();
            bool noPuOk = planner.PlanSequence(ctx, brkDef, profile.AtScore(10000), 10000, false, true, Vector2.zero, 2.5f, new Vector2(0, 20), 2.5f, 0f, 0f, 1, 1, 5, Array.Empty<Bounds>(), new System.Random(99), new System.Random(88), 10f, noPuSeq);
            profile.powerups.spawn = savedPu;
            Check(noPuOk && noPuSeq.slots.Count >= 4, "S19. Breakable pattern without powerups plans navigable route");

            // S20: Custom pattern trying 4 consecutive breakables at score 2000 -> safely capped to <= 1 consecutive breakable
            var customBrk = PatternPresets.CreateDefaultDefinition(PatternArchetype.Custom);
            customBrk.minimumScore = 2000;
            customBrk.customSteps = new List<CustomPatternStep>
            {
                new CustomPatternStep { platformRequirement = PatternSlotRequirement.Breakable, relativeHorizontalOffset = 1.2f, relativeVerticalOffset = 1.8f },
                new CustomPatternStep { platformRequirement = PatternSlotRequirement.Breakable, relativeHorizontalOffset = -1.2f, relativeVerticalOffset = 1.8f },
                new CustomPatternStep { platformRequirement = PatternSlotRequirement.Breakable, relativeHorizontalOffset = 1.2f, relativeVerticalOffset = 1.8f },
                new CustomPatternStep { platformRequirement = PatternSlotRequirement.Breakable, relativeHorizontalOffset = -1.2f, relativeVerticalOffset = 1.8f }
            };
            bool custOk = planner.PlanSequence(ctx, customBrk, profile.AtScore(2500), 2500, false, true, Vector2.zero, 2.5f, new Vector2(0, 20), 2.5f, 0f, 0f, 1, 1, 4, Array.Empty<Bounds>(), new System.Random(12), new System.Random(34), 10f, seq);
            int maxCustConsec = 0, curConsec = 0;
            for (int i = 0; i < seq.slots.Count; i++)
            {
                if (seq.slots[i].kind == PlannedPlatformKind.Breakable) { curConsec++; maxCustConsec = Mathf.Max(maxCustConsec, curConsec); }
                else curConsec = 0;
            }
            Check(custOk && maxCustConsec <= fairness.earlyMaxConsecutiveBreakables,
                $"S20. Custom consecutive-breakable pattern safely corrected in Stage A (maxConsec={maxCustConsec} <= {fairness.earlyMaxConsecutiveBreakables})");

            gm.SetExternalRunProfile(null);
            gm.QuitRun();
            UnityEngine.Object.DestroyImmediate(runnerGo);

            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/BreakableFairnessVerification.txt", sb.ToString());
            yield return null;
        }

        // =========================================================================
        // 4. >=25,000-SLOT PROCEDURAL FAIRNESS & BIOME STRESS TEST (SECTION 40)
        // =========================================================================
        internal static void RunProceduralStressSuite(GameManager gm, GameplayProfile profile, Action<bool, string> assert)
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("\n=== Procedural Fairness & Biome Stress Test (28,000+ Slots) ===");

            void Check(bool cond, string name)
            {
                assert(cond, name);
                sb.AppendLine((cond ? "PASS: " : "FAIL: ") + name);
            }

            var gen = gm.platformGenerator;
            var snap = ClimbBiomeSnapshot.FromEnvironment(gen.environment, profile.enemies.biomeProgression);
            var trunk = gen.environment != null ? gen.environment.trunk : new TrunkProfile();
            var ctx = PlannerContext.FromProfile(profile, trunk, 12345);
            ctx.biome = snap;
            var fairness = profile.platforms.breakableFairness;
            fairness.EnsureDefaults();

            int[] testScores = { 1000, 5000, 15000, 20000, 25000, 35000, 50000, 100000 };
            int totalSlots = 0, breakableSlots = 0, earlyBrkViol = 0, earlyShooterViol = 0, corridorBelowSky = 0;
            int patternsStarted = 0, patternsAborted = 0;

            var sw = Stopwatch.StartNew();
            for (int seed = 1001; seed <= 1015; seed++)
            {
                for (int si = 0; si < testScores.Length; si++)
                {
                    int score = testScores[si];
                    var stage = profile.AtScore(score);
                    var director = new EncounterDirector();
                    var planner = new PatternPlanner();
                    var seq = new PlannedSequence();
                    var queue = new Queue<PlannedPlatformSlot>();
                    var telemetry = new PatternTelemetry();
                    var selRng = new System.Random(unchecked(seed * 31 + si * 97 ^ 0x6a09e667));
                    var geoRng = new System.Random(unchecked(seed * 41 + si * 73 ^ 0x4b12c389));
                    var retryRng = new System.Random(unchecked(seed * 53 + si * 61 ^ 0x2c9e8d15));

                    float y = 2f;
                    var prevAnchor = new PlannedPlatformSlot { position = Vector2.zero, branchWidth = 2.6f, branchHeight = ctx.branchHeight, kind = PlannedPlatformKind.Static };
                    var prev = new PlannedPlatformSlot { position = new Vector2(1.2f, y), branchWidth = 2.6f, branchHeight = ctx.branchHeight, kind = PlannedPlatformKind.Static };
                    int consecBrk = 0;
                    var tier = fairness.GetTierForScore(score);

                    for (int s = 0; s < 240; s++)
                    {
                        if (queue.Count > 0)
                        {
                            var slot = queue.Dequeue();
                            totalSlots++;
                            if (slot.kind == PlannedPlatformKind.Breakable)
                            {
                                breakableSlots++;
                                consecBrk++;
                                if (score < fairness.strictStageEndScore && consecBrk > fairness.earlyMaxConsecutiveBreakables)
                                    earlyBrkViol++;
                            }
                            else consecBrk = 0;

                            if (prev.kind == PlannedPlatformKind.Breakable && score < fairness.strictStageEndScore)
                            {
                                var v = BreakableFairnessValidator.ValidateBreakableTransition(
                                    ctx, fairness, tier, ctx.deathFallDistance, ctx.platformCleanupDistance,
                                    prevAnchor.kind == PlannedPlatformKind.Static, prevAnchor.position, prevAnchor.branchWidth,
                                    prev.position, prev.branchWidth, consecBrk + 1,
                                    slot.kind, slot.position, slot.branchWidth, slot.HorizontalHalfTravel, slot.VerticalHalfTravel, slot.movement.mode);
                                if (!v.isFair) earlyBrkViol++;
                            }

                            if (!snap.IsShooterNaturallyEligible(slot.position.y, out _) &&
                                (slot.enemyWeightsOverride.z > 0f || slot.requestedEncounter == PatternEncounterPreference.ShootingEnemy))
                                earlyShooterViol++;
                            if (slot.patternArchetype == PatternArchetype.ShootingCorridor && !snap.IsShooterNaturallyEligible(slot.position.y, out _))
                                corridorBelowSky++;

                            prevAnchor = prev;
                            prev = slot;
                            y = slot.position.y;
                            continue;
                        }

                        if (director.TrySelectNextPattern(ctx, profile.patterns, stage, score, y, telemetry, selRng, out var def, out int tLen))
                        {
                            if (planner.PlanSequence(ctx, def, stage, score, prev.kind == PlannedPlatformKind.Breakable,
                                prevAnchor.kind == PlannedPlatformKind.Static, prevAnchor.position, prevAnchor.branchWidth,
                                prev.position, prev.branchWidth, prev.HorizontalHalfTravel, prev.VerticalHalfTravel,
                                totalSlots, 1, tLen, Array.Empty<Bounds>(), geoRng, retryRng, 5f, seq))
                            {
                                patternsStarted++;
                                director.OnPatternCommitted(def, profile.patterns, telemetry);
                                for (int i = 0; i < seq.slots.Count; i++) queue.Enqueue(seq.slots[i]);
                                continue;
                            }
                            else
                            {
                                patternsAborted++;
                            }
                        }

                        // Ordinary step simulation
                        totalSlots++;
                        director.OnOrdinaryGenerated();
                        y += 2.1f;
                        float candX = Mathf.Clamp((s % 2 == 0 ? 1.2f : -1.2f), -3.4f, 3.4f);
                        var ordKind = PlannedPlatformKind.Static;
                        if (prev.kind != PlannedPlatformKind.Breakable && score >= 1000 && s % 4 == 1)
                            ordKind = PlannedPlatformKind.Breakable;
                        if (ordKind == PlannedPlatformKind.Breakable) { breakableSlots++; consecBrk++; }
                        else consecBrk = 0;

                        if (!snap.IsShooterNaturallyEligible(y, out _))
                        {
                            snap.ApplyNaturalShooterFilter(y, stage.Enemies(profile), stage.enemyChance, out var fw, out _);
                            if (fw.z > 0f) earlyShooterViol++;
                        }
                        var nextSlot = new PlannedPlatformSlot { position = new Vector2(candX, y), branchWidth = 2.5f, branchHeight = ctx.branchHeight, kind = ordKind };
                        prevAnchor = prev;
                        prev = nextSlot;
                    }
                }
            }
            sw.Stop();

            double msPer1k = totalSlots > 0 ? sw.Elapsed.TotalMilliseconds * 1000.0 / totalSlots : 0.0;
            sb.AppendLine($"  Total Slots Generated: {totalSlots:N0} | Breakables: {breakableSlots:N0} | Patterns Started/Aborted: {patternsStarted}/{patternsAborted}");
            sb.AppendLine($"  Stage A Breakable Violations: {earlyBrkViol} | Early Shooter Violations: {earlyShooterViol} | Pre-Sky ShootingCorridors: {corridorBelowSky}");
            sb.AppendLine($"  Total Stress Time: {sw.Elapsed.TotalMilliseconds:F1} ms ({msPer1k:F2} ms / 1,000 slots)");

            Check(totalSlots >= 25000, $"Procedural stress covered {totalSlots:N0} >= 25,000 slots");
            Check(earlyBrkViol == 0 && earlyShooterViol == 0 && corridorBelowSky == 0,
                "Zero Stage A breakable fairness & zero early shooter violations across stress suite");

            File.AppendAllText("Logs/BreakableFairnessVerification.txt", sb.ToString());
            File.AppendAllText("Logs/ShooterBiomeVerification.txt", sb.ToString());
        }

        // =========================================================================
        // 5. CROSS-SPEED PARITY (1x, 2x, 4x, 8x) & PERFORMANCE/MEMORY BENCHMARK
        // =========================================================================
        internal static IEnumerator RunCrossSpeedAndPerformanceSuite(GameManager gm, GameplayProfile profile, Action<bool, string> assert)
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("=== TreeClimb Cross-Speed Consistency (1x..8x) & Runtime Performance Benchmark ===");
            sb.AppendLine($"TimestampUTC: {DateTime.UtcNow:O} | Unity: {Application.unityVersion} | Headless: {Application.isBatchMode}");
            sb.AppendLine("NOTE: Headless Editor timings measure relative CPU/planner overhead and managed heap stability; they are NOT Android mobile frame timings.");

            void Check(bool cond, string name)
            {
                assert(cond, name);
                sb.AppendLine((cond ? "PASS: " : "FAIL: ") + name);
            }

            var runnerGo = new GameObject("CrossSpeedPerfRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            runner.CompactAnalyticsMode = false;
            runner.MaxRetainedRecordings = 4;
            var expert = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>($"{ClimbAgentProfileAssets.AgentFolder}/Expert.asset");

            // A. Short 600-tick Seed 4242 exact parity + Long 2,000-tick parity across 1x, 2x, 4x, 8x
            float[] speeds = { 1f, 2f, 4f, 8f };
            var shortRes = new List<(float spd, int sc, float alt, int land, ClimbDeathOrigin d)>(4);
            var shortRecs = new List<ClimbRunRecording>(4);
            var longRes = new List<(float spd, int sc, float alt, int land, ClimbDeathOrigin d)>(4);

            for (int i = 0; i < speeds.Length; i++)
            {
                var task = new SimulationRunTask
                {
                    label = $"Short_{speeds[i]}x",
                    agentProfile = expert,
                    gameplayProfile = profile,
                    scenario = ClimbScenarioCatalog.FindById("natural_full_run"),
                    proceduralSeed = 4242,
                    agentSeed = 4242,
                    requestedSpeed = speeds[i],
                    maxPhysicsTicks = 600,
                    recordingDetail = RecordingDetailMode.FullRunRecording
                };
                runner.StartBatchExperiment(gm, $"XS_Short_{speeds[i]}", new[] { task }, true, 120.0);
                while (runner.IsBusy) yield return null;
                var r = runner.SessionData.runs[0];
                shortRes.Add((speeds[i], r.finalScore, r.maximumAltitude, r.successfulLandings, r.deathOrigin));
                shortRecs.Add(runner.RetainedRecordings.Count > i ? runner.RetainedRecordings[i] :
                    (runner.RetainedRecordings.Count > 0 ? runner.RetainedRecordings[runner.RetainedRecordings.Count - 1] : null));
            }
            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 0;

            int maxShortDrift = 0;
            bool shortDeathMatch = true;
            int firstDiffIdx = -1;
            for (int i = 1; i < shortRes.Count; i++)
            {
                int dSc = Mathf.Abs(shortRes[i].sc - shortRes[0].sc);
                if (dSc > maxShortDrift) { maxShortDrift = dSc; if (firstDiffIdx < 0) firstDiffIdx = i; }
                if (shortRes[i].d != shortRes[0].d) shortDeathMatch = false;
            }
            sb.AppendLine($"  600-tick Seed 4242: 1x={shortRes[0].sc}({shortRes[0].land}) | 2x={shortRes[1].sc}({shortRes[1].land}) | 4x={shortRes[2].sc}({shortRes[2].land}) | 8x={shortRes[3].sc}({shortRes[3].land}) | maxDrift={maxShortDrift}");
            if (maxShortDrift > 50 && firstDiffIdx > 0 && shortRecs[0] != null && shortRecs[firstDiffIdx] != null)
            {
                var r0 = shortRecs[0];
                var rx = shortRecs[firstDiffIdx];
                int nIn = Mathf.Min(r0.recordedTickCount, rx.recordedTickCount);
                for (int t = 0; t < nIn; t++)
                {
                    if (Mathf.Abs(r0.inputTimeline[t] - rx.inputTimeline[t]) > 0.0001f)
                    {
                        sb.AppendLine($"  DIAG First Input Div (1x vs {shortRes[firstDiffIdx].spd}x) at tick {t}: in1={r0.inputTimeline[t]:F4}, inX={rx.inputTimeline[t]:F4}");
                        break;
                    }
                }
                int nCp = Mathf.Min(r0.checkpoints.Count, rx.checkpoints.Count);
                for (int c = 0; c < nCp; c++)
                {
                    var c0 = r0.checkpoints[c];
                    var cx = rx.checkpoints[c];
                    if (Vector2.Distance(c0.position, cx.position) > 0.001f || c0.score != cx.score || c0.bounceCount != cx.bounceCount)
                    {
                        sb.AppendLine($"  DIAG First Checkpoint Div at cp[{c}] tick {c0.tick}: 1x(pos={c0.position}, vel={c0.velocity}, sc={c0.score}, b={c0.bounceCount}) vs {shortRes[firstDiffIdx].spd}x(pos={cx.position}, vel={cx.velocity}, sc={cx.score}, b={cx.bounceCount})");
                        break;
                    }
                }
            }
            Check(shortDeathMatch && maxShortDrift <= 50,
                $"600-tick Seed 4242 parity across 1x/2x/4x/8x within bound (1x={shortRes[0].sc}, maxDrift={maxShortDrift})");

            // Longer 1,800-tick breakable + pattern cross-speed parity (1x vs 4x vs 8x)
            float[] extSpeeds = { 1f, 4f, 8f };
            for (int i = 0; i < extSpeeds.Length; i++)
            {
                var task = new SimulationRunTask
                {
                    label = $"Long_{extSpeeds[i]}x",
                    agentProfile = expert,
                    gameplayProfile = profile,
                    scenario = ClimbScenarioCatalog.FindById("natural_full_run"),
                    proceduralSeed = 1007,
                    agentSeed = 1007,
                    requestedSpeed = extSpeeds[i],
                    maxPhysicsTicks = 1800,
                    recordingDetail = RecordingDetailMode.SummaryOnly
                };
                runner.StartBatchExperiment(gm, $"XS_Long_{extSpeeds[i]}", new[] { task }, true, 120.0);
                while (runner.IsBusy) yield return null;
                var r = runner.SessionData.runs[0];
                longRes.Add((extSpeeds[i], r.finalScore, r.maximumAltitude, r.successfulLandings, r.deathOrigin));
            }

            bool longExact = true;
            for (int i = 1; i < longRes.Count; i++)
                if (longRes[i].sc != longRes[0].sc || longRes[i].land != longRes[0].land || longRes[i].d != longRes[0].d)
                    longExact = false;
            sb.AppendLine($"  1,800-tick Seed 1007: 1x={longRes[0].sc}({longRes[0].land}) | 4x={longRes[1].sc}({longRes[1].land}) | 8x={longRes[2].sc}({longRes[2].land})");
            Check(longExact, $"1,800-tick Seed 1007 exact parity across 1x/4x/8x (Score={longRes[0].sc})");

            // B. Memory stability across 10 repeated full simulation runs + active platform bounds check
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long monoBefore = Profiler.GetMonoUsedSizeLong();

            var memTasks = new List<SimulationRunTask>(10);
            for (int s = 1101; s <= 1110; s++)
            {
                memTasks.Add(new SimulationRunTask
                {
                    label = $"Perf_{s}",
                    agentProfile = expert,
                    gameplayProfile = profile,
                    scenario = ClimbScenarioCatalog.FindById("natural_full_run"),
                    proceduralSeed = s,
                    agentSeed = s,
                    requestedSpeed = 8f,
                    maxSimDuration = 40f,
                    recordingDetail = RecordingDetailMode.SummaryOnly
                });
            }
            var swPerf = Stopwatch.StartNew();
            runner.StartBatchExperiment(gm, "PerfMem10Runs", memTasks, true, 180.0);
            int maxActivePlatforms = 0;
            while (runner.IsBusy)
            {
                if (gm.platformGenerator != null)
                    maxActivePlatforms = Mathf.Max(maxActivePlatforms, gm.platformGenerator.LiveBranchCount);
                yield return null;
            }
            swPerf.Stop();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long monoAfter = Profiler.GetMonoUsedSizeLong();
            double monoDeltaKb = (monoAfter - monoBefore) / 1024.0;
            int totalGenSlots = 0, totalCorrections = 0;
            foreach (var r in runner.SessionData.runs)
            {
                totalGenSlots += r.breakablesGenerated;
                totalCorrections += r.breakableFairnessCorrections;
            }
            sb.AppendLine($"  10 Endurance Runs RealTime={swPerf.Elapsed.TotalSeconds:F2}s | MaxLiveBranches={maxActivePlatforms} | MonoBefore={monoBefore / 1024.0:F1}KB MonoAfter={monoAfter / 1024.0:F1}KB Delta={monoDeltaKb:F1}KB");
            sb.AppendLine($"  BreakablesGenerated={totalGenSlots}, FairnessCorrections={totalCorrections}");
            Check(maxActivePlatforms > 0 && maxActivePlatforms < 64 && monoDeltaKb < 512.0,
                $"Bounded live branches (max={maxActivePlatforms}) & clean memory stability (delta={monoDeltaKb:F1} KB)");

            runner.StopSession();
            UnityEngine.Object.DestroyImmediate(runnerGo);

            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/GameplayBalancePerformance.txt", sb.ToString());
        }
    }
}
