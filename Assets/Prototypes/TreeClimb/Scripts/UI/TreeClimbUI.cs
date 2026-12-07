using System;
using UnityEngine;
using UnityEngine.UI;

namespace TreeClimb
{
    public sealed class TreeClimbUI : MonoBehaviour
    {
        public enum Action
        {
            Start, Exit, BestScores, Back, Pause, Resume, Retry, Debug, Skip,
            Spring, Freeze, Rocket, Static, Moving, Shooting, Monitor, ShowSkip,
            PreviousStage, NextStage, AutoStage, Keyboard, Tilt, Touch, Calibrate
        }

        [Serializable] public struct Control { public Button button; public Action action; }
        [Serializable] public struct CollectibleArt { public string item; public Sprite sprite; }

        [Header("Screens")]
        public GameObject start, hud, pause, results, rankings, debug;
        public RectTransform pauseDialog, resultDialog;
        public GameObject debugButton, skipButton, personalBestBadge, rewardCard;
        public Text score, finalScore, bestScore, xp, collectible, rankedScores, rankedBest;
        public Image rewardImage;
        public RectTransform rewardCaption, journalNote;
        public CollectibleArt[] collectibleArt;
        [Header("Debug")]
        public Text status, stageLabel, monitorLabel, skipLabel;
        [Header("Navigation")]
        public Control[] controls;

        GameManager game;
        PerformanceMonitor monitor;
        bool showingScores, showSkip;
        int displayedScore = -1;
        PlatformerRunState previousState;
        Text deathSummaryLabel;
        internal string DisplayedDeathSummary => deathSummaryLabel != null ? deathSummaryLabel.text : string.Empty;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Text ghostToggleLabel;
        Text ghostSourceLabel;
        Button ghostSeedButton;
#endif

        internal void Bind(GameManager manager)
        {
            game = manager;
            monitor = manager.GetComponent<PerformanceMonitor>();
            foreach (var binding in controls)
                binding.button.onClick.AddListener(() => Select(binding.action));

            manager.startPanel.SetActive(false);
            manager.playingPanel.SetActive(false);
            manager.gameOverPanel.SetActive(false);
            manager.pausePanel.SetActive(false);
            manager.touchControls.transform.SetParent(hud.transform, false);
            if (monitor != null)
            {
                monitor.performanceLabel.transform.SetParent(hud.transform, false);
                monitor.performanceToggle.isOn = false;
            }
            EnsureResultDeathSummary();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            CreateGhostDebugControls();
#endif
        }

        void EnsureResultDeathSummary()
        {
            if (deathSummaryLabel != null || resultDialog == null) return;
            for (int i = 0; i < resultDialog.childCount; i++)
            {
                if (resultDialog.GetChild(i) is RectTransform child &&
                    child.anchorMin.y > 0.5f &&
                    child.anchoredPosition.y < -52f)
                {
                    child.anchoredPosition += new Vector2(0f, -24f);
                }
            }
            var obj = new GameObject("Death summary", typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(resultDialog, false);
            var rect = (RectTransform)obj.transform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, -64f);
            rect.sizeDelta = new Vector2(304f, 24f);
            deathSummaryLabel = obj.GetComponent<Text>();
            if (bestScore != null)
            {
                deathSummaryLabel.font = bestScore.font;
                deathSummaryLabel.color = new Color(0.24f, 0.34f, 0.28f, 0.92f);
            }
            else
            {
                deathSummaryLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                deathSummaryLabel.color = Color.white;
            }
            deathSummaryLabel.fontSize = 18;
            deathSummaryLabel.fontStyle = FontStyle.Italic;
            deathSummaryLabel.alignment = TextAnchor.MiddleCenter;
            deathSummaryLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            deathSummaryLabel.verticalOverflow = VerticalWrapMode.Truncate;
            deathSummaryLabel.raycastTarget = false;
        }

        internal void SetScore(int value)
        {
            if (value == displayedScore) return;
            displayedScore = value;
            score.text = value.ToString();
        }

        internal void Refresh(bool debugOpen)
        {
            using (ClimbProfilerMarkers.UIRefresh.Auto())
            {
                if (previousState != game.State)
                {
                    showingScores = false;
                    status.text = string.Empty;
                }
                previousState = game.State;
                bool playing = game.State == PlatformerRunState.Playing;
                bool developer = game.DebugControlsAvailable;
                start.SetActive(game.State == PlatformerRunState.NotStarted && !showingScores);
                hud.SetActive(playing);
                pause.SetActive(playing && game.IsPaused && !debugOpen);
                debug.SetActive(playing && game.IsPaused && debugOpen && developer);
                debugButton.SetActive(developer);
                pauseDialog.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, developer ? 366 : 302);
                skipButton.SetActive(false);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                skipButton.SetActive(developer && game.enableDebugSkip && showSkip && playing && !game.IsPaused);
                if (debug.activeSelf) RefreshDebug();
#endif
                game.touchControls.SetActive(playing && !game.IsPaused && game.player.controlMode == PlatformerControlMode.TouchButtons);
                results.SetActive(game.IsGameOver && !game.IsDeathCinematicActive && !showingScores);
                rankings.SetActive(showingScores);
                SetScore(game.Score);
                if (results.activeSelf && game.LastResult.HasValue) ShowResult(game.LastResult.Value);
                if (showingScores)
                {
                    var history = game.Scores.Ranked;
                    rankedBest.text = history.Count == 0 ? "—" : game.Scores.Best.ToString("N0");
                    var rows = new System.Text.StringBuilder();
                    for (int i = 0; i < history.Count; i++)
                        rows.AppendLine($"{i + 1,2}.      {history[i]:N0}");
                    rankedScores.text = history.Count == 0 ? "Complete a climb to set your first score." : rows.ToString().TrimEnd();
                }
            }
        }

        void ShowResult(PlatformerRunResult result)
        {
            finalScore.text = result.FinalScore.ToString("N0");
            bestScore.text = game.Scores.Ranked.Count == 0 ? "—" : game.Scores.Best.ToString("N0");
            xp.text = result.XpReward == 0 ? "0 XP" : $"+{result.XpReward} XP";
            personalBestBadge.SetActive(game.PersonalBest || game.IsPractice);
            personalBestBadge.GetComponent<Text>().text = game.IsPractice ? "Practice run" : "New personal best";
            bool earned = !string.IsNullOrEmpty(result.CollectibleReward);
            rewardCard.SetActive(earned);
            resultDialog.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, earned ? 520 : 414);
            if (deathSummaryLabel != null)
            {
                string summary = string.IsNullOrEmpty(game.LastDeathContext.headline)
                    ? ClimbDeathContext.FormatHeadline(game.LastDeathContext.reason)
                    : game.LastDeathContext.headline;
                deathSummaryLabel.text = summary;
            }
            if (!earned) return;
            collectible.text = result.CollectibleReward;
            rewardImage.sprite = null;
            foreach (var art in collectibleArt)
                if (art.item == result.CollectibleReward) { rewardImage.sprite = art.sprite; break; }
            rewardImage.preserveAspect = true;
            rewardImage.gameObject.SetActive(rewardImage.sprite != null);
            float inset = rewardImage.sprite != null ? 84f : 14f;
            SetLeftInset(rewardCaption, inset);
            SetLeftInset(collectible.rectTransform, inset);
            SetLeftInset(journalNote, inset);
        }

        static void SetLeftInset(RectTransform rect, float inset)
        {
            rect.offsetMin = new Vector2(inset, rect.offsetMin.y);
        }

        void Select(Action action)
        {
            switch (action)
            {
                case Action.Start: game.StartRun(); break;
                case Action.Exit: game.QuitRun(); break;
                case Action.BestScores: showingScores = true; Refresh(false); break;
                case Action.Back: showingScores = false; Refresh(false); break;
                case Action.Pause: game.PauseRun(); break;
                case Action.Resume: game.ResumeRun(); break;
                case Action.Retry: game.RestartRun(); break;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                case Action.Debug: game.ToggleDebugControls(); break;
                case Action.Skip: if (showSkip && game.DebugControlsAvailable) game.ActivateDebugSkip(); break;
                default: DebugAction(action); break;
#endif
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void DebugAction(Action action)
        {
            if (!game.DebugControlsAvailable || !game.IsPaused || !debug.activeSelf) return;
            var generator = game.platformGenerator;
            switch (action)
            {
                case Action.Monitor: monitor.performanceToggle.isOn = !monitor.performanceToggle.isOn; break;
                case Action.ShowSkip: showSkip = !showSkip; break;
                case Action.Keyboard: game.UseKeyboard(); break;
                case Action.Tilt: game.UseDeviceTilt(); break;
                case Action.Touch: game.UseTouchButtons(); break;
                case Action.Calibrate: game.CalibrateTilt(); break;
                case Action.AutoStage:
                    game.SetDesignerDifficulty(!generator.overrideEnemyDifficultyScore, game.Score);
                    break;
                case Action.PreviousStage:
                case Action.NextStage:
                    if (game.RunProfile == null) break;
                    int current = generator.EnemyProgressionScore;
                    bool forward = action == Action.NextStage;
                    int target = forward ? int.MaxValue : -1;
                    foreach (var stage in game.RunProfile.stages)
                        if (stage != null && (forward ? stage.minimumScore > current && stage.minimumScore < target :
                            stage.minimumScore < (game.RunProfile.AtScore(current)?.minimumScore ?? current) && stage.minimumScore > target))
                            target = stage.minimumScore;
                    if (target >= 0 && target != int.MaxValue) game.SetDesignerDifficulty(true, target);
                    break;
                case Action.Spring:
                case Action.Freeze:
                case Action.Rocket:
                case Action.Static:
                case Action.Moving:
                case Action.Shooting:
                    ClimbPowerup? pickup = action == Action.Spring ? ClimbPowerup.Spring :
                        action == Action.Freeze ? ClimbPowerup.Freeze : action == Action.Rocket ? ClimbPowerup.Rocket : (ClimbPowerup?)null;
                    var enemy = action == Action.Moving ? PlatformEnemyType.Moving :
                        action == Action.Shooting ? PlatformEnemyType.Shooting : PlatformEnemyType.Static;
                    bool placed = generator.DebugSpawn(pickup, enemy);
                    if (placed) game.MarkPractice();
                    status.text = placed ? $"{action} spawned" : "No free branch or spawn disabled";
                    break;
            }
            RefreshDebug();
        }

        void RefreshDebug()
        {
            var g = game.platformGenerator;
            var stage = game.RunProfile?.AtScore(g.EnemyProgressionScore);
            var natural = game.RunProfile?.AtScore(game.Score);
            bool manual = g.overrideEnemyDifficultyScore;
            var stats = g.PatternStats;
            string patLine = g.PatternsActive
                ? $"Patterns: {(string.IsNullOrEmpty(stats.currentGeneratedPatternId) ? "Ordinary" : stats.currentGeneratedPatternName)} | {stats.PatternCoveragePercent:F0}% ({stats.patternsCompleted} ok/{stats.patternsAborted} abort) [F9]"
                : "Patterns: Off";
            stageLabel.text = $"Natural: {natural?.displayName ?? "Legacy progression"}\n" +
                $"Selected: {stage?.displayName ?? "Legacy"} ({stage?.minimumScore ?? 0:N0})\n" +
                $"{patLine}\n" +
                $"Input: {game.player.controlMode}  |  Freeze: {g.FreezeRemaining:F1}s ({g.FrozenEnemyCount})";
            foreach (var binding in controls)
            {
                if (binding.action == Action.AutoStage)
                    binding.button.GetComponentInChildren<Text>().text = manual ? "Automatic: Off" : "Automatic: On";
                if (binding.action != Action.PreviousStage && binding.action != Action.NextStage) continue;
                bool next = binding.action == Action.NextStage;
                binding.button.interactable = game.RunProfile != null && game.RunProfile.stages.Exists(candidate =>
                    candidate != null && (next ? candidate.minimumScore > g.EnemyProgressionScore :
                        candidate.minimumScore < (stage?.minimumScore ?? 0)));
            }
            monitorLabel.text = "Performance monitor   " + (monitor.performanceToggle.isOn ? "On" : "Off");
            skipLabel.text = "Show +10k Skip Button   " + (showSkip ? "On" : "Off");
            RefreshGhostControls();
        }

        void CreateGhostDebugControls()
        {
            Button template = null;
            Button backButton = null;
            foreach (var binding in controls)
            {
                if (binding.button == null) continue;
                if (binding.action == Action.ShowSkip) template = binding.button;
                else if (binding.action == Action.Debug && binding.button.transform.parent == debug.transform ||
                         (template != null && binding.action == Action.Debug && binding.button.transform.parent == template.transform.parent))
                    backButton = binding.button;
            }
            if (template == null) return;

            var card = template.transform.parent as RectTransform;
            if (card != null)
            {
                card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, card.rect.height + 50f);
                foreach (var binding in controls)
                {
                    if (binding.button != null && binding.action == Action.Debug && binding.button.transform.parent == card)
                    {
                        var r = (RectTransform)binding.button.transform;
                        r.anchoredPosition += new Vector2(0f, -50f);
                    }
                }
            }
            if (status != null)
                status.rectTransform.anchoredPosition += new Vector2(0f, -50f);

            var toggleBtn = Instantiate(template, template.transform.parent);
            toggleBtn.name = "GhostToggle";
            var tr = (RectTransform)toggleBtn.transform;
            tr.anchoredPosition = new Vector2(-60f, -668f);
            tr.sizeDelta = new Vector2(156f, 44f);
            toggleBtn.onClick = new Button.ButtonClickedEvent();
            toggleBtn.onClick.AddListener(() =>
            {
                ClimbGhostSettings.Enabled = !ClimbGhostSettings.Enabled;
                ClimbGhostController.Instance?.RefreshPlaybackSource();
                RefreshDebug();
            });
            ghostToggleLabel = toggleBtn.GetComponentInChildren<Text>(true);

            var srcBtn = Instantiate(template, template.transform.parent);
            srcBtn.name = "GhostSource";
            var sr = (RectTransform)srcBtn.transform;
            sr.anchoredPosition = new Vector2(61f, -668f);
            sr.sizeDelta = new Vector2(78f, 44f);
            srcBtn.onClick = new Button.ButtonClickedEvent();
            srcBtn.onClick.AddListener(() =>
            {
                ClimbGhostSettings.CycleSourceKind();
                ClimbGhostController.Instance?.RefreshPlaybackSource();
                RefreshDebug();
            });
            ghostSourceLabel = srcBtn.GetComponentInChildren<Text>(true);

            ghostSeedButton = Instantiate(template, template.transform.parent);
            ghostSeedButton.name = "GhostSeedRetry";
            var xr = (RectTransform)ghostSeedButton.transform;
            xr.anchoredPosition = new Vector2(129f, -668f);
            xr.sizeDelta = new Vector2(52f, 44f);
            ghostSeedButton.onClick = new Button.ButtonClickedEvent();
            ghostSeedButton.onClick.AddListener(() =>
            {
                if (ClimbGhostController.Instance == null || !ClimbGhostController.Instance.RestartWithGhostSeed())
                {
                    if (status != null) status.text = "No previous ghost seed available";
                }
            });
            var seedTxt = ghostSeedButton.GetComponentInChildren<Text>(true);
            if (seedTxt != null) seedTxt.text = "Seed";

            RefreshGhostControls();
        }

        void RefreshGhostControls()
        {
            if (ghostToggleLabel != null)
                ghostToggleLabel.text = "Ghost: " + (ClimbGhostSettings.Enabled ? "On" : "Off");
            if (ghostSourceLabel != null)
            {
                switch (ClimbGhostSettings.SourceKind)
                {
                    case ClimbGhostSourceKind.LastHuman: ghostSourceLabel.text = "Human"; break;
                    case ClimbGhostSourceKind.LastAutomated: ghostSourceLabel.text = "Agent"; break;
                    case ClimbGhostSourceKind.BestRecorded: ghostSourceLabel.text = "Best"; break;
                    case ClimbGhostSourceKind.SavedRecording: ghostSourceLabel.text = "Saved"; break;
                    default: ghostSourceLabel.text = "Recent"; break;
                }
            }
            if (ghostSeedButton != null)
            {
                var g = ClimbGhostStorage.GetGhostForSource(ClimbGhostSettings.SourceKind);
                ghostSeedButton.interactable = g != null && g.IsValid && g.seed != 0;
            }
        }
#endif
    }
}
