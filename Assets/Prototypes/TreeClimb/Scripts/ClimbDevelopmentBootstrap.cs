#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.UI;

namespace TreeClimb
{
    internal static class ClimbDevelopmentBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            GameManager.ManagerInitialized += Attach;
        }

        static void Attach(GameManager manager)
        {
            ClimbGhostController.EnsureOn(manager);
            var generator = manager.platformGenerator;
            if (!generator.TryGetComponent<PatternDebugOverlay>(out _))
            {
                generator.gameObject.AddComponent<PatternDebugOverlay>();
            }

            var monitor = manager.gameObject.AddComponent<PerformanceMonitor>();
            monitor.performanceToggle = manager.diagnosticToggle;
            monitor.performanceLabel = manager.diagnosticLabel;
            if (monitor.performanceLabel != null && monitor.performanceToggle != null)
            {
                monitor.performanceLabel.enabled = false;
                manager.DebugControls = new DevelopmentControls(monitor);
            }
        }
    }

    internal sealed class DevelopmentControls : IClimbDebugUIContributor
    {
        readonly PerformanceMonitor monitor;
        TreeClimbUI view;
        Text ghostToggleLabel;
        Text ghostSourceLabel;
        Button ghostSeedButton;

        public DevelopmentControls(PerformanceMonitor monitor)
        {
            this.monitor = monitor;
        }

        public void Bind(TreeClimbUI ui)
        {
            view = ui;
            monitor.performanceLabel.transform.SetParent(view.hud.transform, false);
            monitor.performanceToggle.isOn = false;
            CreateGhostDebugControls();
        }

        public void Toggle()
        {
            monitor.performanceToggle.isOn = !monitor.performanceToggle.isOn;
        }

        public void Refresh()
        {
            view.monitorLabel.text = "Performance monitor   " + (monitor.performanceToggle.isOn ? "On" : "Off");
            RefreshGhostControls();
        }

        void CreateGhostDebugControls()
        {
            Button template = null;
            foreach (var binding in view.controls)
            {
                if (binding.button != null && binding.action == TreeClimbUI.Action.ShowSkip)
                {
                    template = binding.button;
                }
            }

            if (template == null)
            {
                return;
            }

            var card = template.transform.parent as RectTransform;
            if (card != null)
            {
                card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, card.rect.height + 50f);
                foreach (var binding in view.controls)
                {
                    if (binding.button != null && binding.action == TreeClimbUI.Action.Debug && binding.button.transform.parent == card)
                    {
                        var r = (RectTransform)binding.button.transform;
                        r.anchoredPosition += new Vector2(0f, -50f);
                    }
                }
            }
            if (view.status != null)
            {
                view.status.rectTransform.anchoredPosition += new Vector2(0f, -50f);
            }

            var toggleBtn = Object.Instantiate(template, template.transform.parent);
            toggleBtn.name = "GhostToggle";
            var tr = (RectTransform)toggleBtn.transform;
            tr.anchoredPosition = new Vector2(-60f, -668f);
            tr.sizeDelta = new Vector2(156f, 44f);
            toggleBtn.onClick = new Button.ButtonClickedEvent();
            toggleBtn.onClick.AddListener(() =>
            {
                ClimbGhostSettings.Enabled = !ClimbGhostSettings.Enabled;
                ClimbGhostController.Instance?.RefreshPlaybackSource();
                RefreshGhostControls();
            });
            ghostToggleLabel = toggleBtn.GetComponentInChildren<Text>(true);

            var srcBtn = Object.Instantiate(template, template.transform.parent);
            srcBtn.name = "GhostSource";
            var sr = (RectTransform)srcBtn.transform;
            sr.anchoredPosition = new Vector2(61f, -668f);
            sr.sizeDelta = new Vector2(78f, 44f);
            srcBtn.onClick = new Button.ButtonClickedEvent();
            srcBtn.onClick.AddListener(() =>
            {
                ClimbGhostSettings.CycleSourceKind();
                ClimbGhostController.Instance?.RefreshPlaybackSource();
                RefreshGhostControls();
            });
            ghostSourceLabel = srcBtn.GetComponentInChildren<Text>(true);

            ghostSeedButton = Object.Instantiate(template, template.transform.parent);
            ghostSeedButton.name = "GhostSeedRetry";
            var xr = (RectTransform)ghostSeedButton.transform;
            xr.anchoredPosition = new Vector2(129f, -668f);
            xr.sizeDelta = new Vector2(52f, 44f);
            ghostSeedButton.onClick = new Button.ButtonClickedEvent();
            ghostSeedButton.onClick.AddListener(() =>
            {
                if (ClimbGhostController.Instance == null || !ClimbGhostController.Instance.RestartWithGhostSeed())
                {
                    if (view.status != null)
                    {
                        view.status.text = "No previous ghost seed available";
                    }
                }
            });
            var seedTxt = ghostSeedButton.GetComponentInChildren<Text>(true);
            if (seedTxt != null)
            {
                seedTxt.text = "Seed";
            }

            RefreshGhostControls();
        }

        void RefreshGhostControls()
        {
            if (ghostToggleLabel != null)
            {
                ghostToggleLabel.text = "Ghost: " + (ClimbGhostSettings.Enabled ? "On" : "Off");
            }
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
    }
}
#endif
