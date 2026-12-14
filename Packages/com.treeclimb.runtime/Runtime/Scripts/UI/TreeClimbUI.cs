using System;
using UnityEngine;
using UnityEngine.UI;

namespace TreeClimb
{
    internal interface IClimbDebugUIContributor
    {
        void Bind(TreeClimbUI ui);
        void Toggle();
        void Refresh();
    }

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

        bool showingScores, showSkip;
        int displayedScore = -1;
        PlatformerRunState previousState;
        Text deathSummaryLabel;
        internal string DisplayedDeathSummary => deathSummaryLabel != null ? deathSummaryLabel.text : string.Empty;


        internal void Bind(GameManager manager)
        {
            game = manager;

            foreach (var binding in controls)
                binding.button.onClick.AddListener(() => Select(binding.action));

            manager.startPanel.SetActive(false);
            manager.playingPanel.SetActive(false);
            manager.gameOverPanel.SetActive(false);
            manager.pausePanel.SetActive(false);
            manager.touchControls.transform.SetParent(hud.transform, false);
            EnsureResultDeathSummary();
            manager.DebugControls?.Bind(this);
            foreach (var binding in controls)
            {
                if (binding.action == Action.Monitor && manager.DebugControls == null)
                {
                    binding.button.gameObject.SetActive(false);
                }
            }

            if (!string.IsNullOrWhiteSpace(manager.DisplayTitle))
            {
                var heading = new GameObject("Experience Title", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                heading.transform.SetParent(start.transform, false);
                heading.rectTransform.anchorMin = new Vector2(.05f, .8f);
                heading.rectTransform.anchorMax = new Vector2(.95f, .92f);
                heading.rectTransform.offsetMin = heading.rectTransform.offsetMax = Vector2.zero;
                heading.font = finalScore.font;
                heading.fontSize = 48;
                heading.resizeTextForBestFit = true;
                heading.alignment = TextAnchor.MiddleCenter;
                heading.raycastTarget = false;
                heading.supportRichText = false;
                heading.text = manager.DisplayTitle;
            }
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
            collectible.text = result.CollectibleDisplayName;
            rewardImage.sprite = result.CollectibleIcon;
            if (game.ExternalProgression)
            {
                collectible.supportRichText = false;
                rewardCaption.GetComponent<Text>().text = result.IsNewDiscovery ? "New discovery" : "Collected again";
                journalNote.GetComponent<Text>().text = result.IsNewDiscovery ? "New to this tree." : "Already owned.";
            }
            else
            {
                foreach (var art in collectibleArt)
                {
                    if (art.item == result.CollectibleReward)
                    {
                        rewardImage.sprite = art.sprite;
                        break;
                    }
                }
            }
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
                case Action.Monitor: game.DebugControls?.Toggle(); break;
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
            game.DebugControls?.Refresh();
            skipLabel.text = "Show +10k Skip Button   " + (showSkip ? "On" : "Off");
        }

#endif
    }
}
