using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TreeClimb.Editor
{
    // Upgrades the existing scene in place; never rebuilds gameplay objects or assets.
    public static class PlatformerMobileSetup
    {
        [MenuItem("Tree Climb/Setup & Migration/Upgrade Existing Mobile UI %#u", false, 300)]
        public static void Upgrade()
        {
            if (EditorApplication.isPlaying) return;
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog(
                "Upgrade Existing Mobile UI",
                "Modifies the TreeClimb scene Canvas/UI references and saves the scene.\n\nThis is a one-time setup utility. Continue?",
                "Upgrade & Save", "Cancel"))
                return;
            if (EditorSceneManager.GetActiveScene().path != PrototypeSetup.ScenePath) PrototypeSetup.CreateOrOpen();
            var manager = Object.FindFirstObjectByType<GameManager>();
            var canvas = manager.heightLabel.canvas;
            if (canvas.transform.Find("Safe Area") != null)
            {
                var existingEvents = Object.FindFirstObjectByType<EventSystem>();
                if (existingEvents != null && existingEvents.GetComponent<PlatformerEventSystemScope>() == null)
                    existingEvents.gameObject.AddComponent<PlatformerEventSystemScope>();
                UpgradePauseMenu(manager, canvas);
                EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
                EditorSceneManager.SaveScene(manager.gameObject.scene);
                Debug.Log("Mobile UI is already installed; integration references refreshed.");
                return;
            }
            manager.platformGenerator = Object.FindFirstObjectByType<PlatformGenerator>();
            if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(720, 1280);
            scaler.matchWidthOrHeight = 0.5f;
            var safe = Rect("Safe Area", canvas.transform);
            Stretch(safe);
            safe.gameObject.AddComponent<PlatformerSafeArea>();
            var oldControls = canvas.transform.Find("Controls");
            if (oldControls != null) Object.DestroyImmediate(oldControls.gameObject);

            var playing = Rect("Playing", safe);
            Stretch(playing);
            manager.playingPanel = playing.gameObject;
            manager.heightLabel.transform.SetParent(playing, false);
            Place(manager.heightLabel.rectTransform, new Vector2(0, 1), new Vector2(180, -55), new Vector2(320, 70));
            manager.heightLabel.fontSize = 34;
            manager.heightLabel.alignment = TextAnchor.MiddleLeft;
            manager.heightLabel.text = "Score: 0";
            Button("Quit", playing, new Vector2(1, 1), new Vector2(-85, -55), new Vector2(130, 70), manager.QuitRun);

            var start = Panel("Start", safe);
            manager.startPanel = start.gameObject;
            Label("Title", start, "TREE CLIMB", new Vector2(0.5f, 0.5f), new Vector2(0, 260), new Vector2(640, 90), 52);
            Label("Instructions", start, "Climb higher. Auto-bounce is always on.\nKeyboard: A / D or arrow keys", new Vector2(0.5f, 0.5f), new Vector2(0, 160), new Vector2(640, 100), 26);
            Button("Start", start, new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(360, 90), manager.StartRun);
            Button("Back", start, new Vector2(0.5f, 0.5f), new Vector2(0, -100), new Vector2(360, 90), manager.QuitRun);

            var over = (RectTransform)manager.gameOverPanel.transform;
            over.SetParent(safe, false);
            Stretch(over);
            manager.finalHeightLabel.transform.SetParent(over, false);
            Place(manager.finalHeightLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 200), new Vector2(640, 280));
            manager.finalHeightLabel.fontSize = 40;
            Button("Replay", over, new Vector2(0.5f, 0.5f), new Vector2(0, -15), new Vector2(360, 90), manager.RestartRun);
            Button("Back", over, new Vector2(0.5f, 0.5f), new Vector2(0, -135), new Vector2(360, 90), manager.QuitRun);

            var touch = Rect("Touch Controls", playing);
            Stretch(touch);
            manager.touchControls = touch.gameObject;
            var left = Button("LEFT", touch, new Vector2(0, 0), new Vector2(110, 105), new Vector2(170, 150), null);
            var right = Button("RIGHT", touch, new Vector2(1, 0), new Vector2(-110, 105), new Vector2(170, 150), null);
            var leftHold = left.gameObject.AddComponent<PlatformerTouchButton>();
            leftHold.player = manager.player; leftHold.moveLeft = true;
            var rightHold = right.gameObject.AddComponent<PlatformerTouchButton>();
            rightHold.player = manager.player;

            // Shared mode controls stay usable on start, game-over, and during a run.
            var controls = Rect("Control Mode", safe);
            Place(controls, new Vector2(0.5f, 0), new Vector2(0, 340), new Vector2(680, 155));
            manager.controlModeLabel = Label("Mode", controls, "Controls: Keyboard", new Vector2(0.5f, 0.5f), new Vector2(0, 65), new Vector2(680, 45), 24);
            Button("Keyboard", controls, new Vector2(0.5f, 0.5f), new Vector2(-220, 0), new Vector2(205, 70), manager.UseKeyboard);
            Button("Tilt", controls, new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(205, 70), manager.UseDeviceTilt);
            Button("Touch", controls, new Vector2(0.5f, 0.5f), new Vector2(220, 0), new Vector2(205, 70), manager.UseTouchButtons);
            manager.calibrateButton = Button("Calibrate neutral tilt", controls, new Vector2(0.5f, 0.5f), new Vector2(0, -85), new Vector2(360, 65), manager.CalibrateTilt).gameObject;
            manager.calibrateButton.SetActive(false);
            manager.gameOverPanel.SetActive(false);
            playing.gameObject.SetActive(false);
            touch.gameObject.SetActive(false);
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var eventObject = new GameObject("TreeClimb EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule), typeof(PlatformerEventSystemScope));
                eventObject.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.defaultScreenWidth = 720;
            PlayerSettings.defaultScreenHeight = 1280;
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(PrototypeSetup.ScenePath, true) };
            UpgradePauseMenu(manager, canvas);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            EditorSceneManager.SaveScene(manager.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Existing TreeClimb scene upgraded: portrait UI, persistent OnClick bindings, and Input System UI module.");
        }
        static void UpgradePauseMenu(GameManager manager, Canvas canvas)
        {
            if (manager.pausePanel != null) return;
            var safe = canvas.transform.Find("Safe Area");
            var pause = Panel("Pause Menu", safe);
            manager.pausePanel = pause.gameObject;
            Label("Pause title", pause, "PAUSED", new Vector2(0.5f, 0.5f), new Vector2(0, 300), new Vector2(640, 80), 48);
            Button("Resume", pause, new Vector2(0.5f, 0.5f), new Vector2(0, 140), new Vector2(360, 90), manager.ResumeRun);
            Button("Quit Minigame", pause, new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(360, 90), manager.QuitRun);
            var toggle = Button("[+] Debug Controls", pause, new Vector2(0.5f, 0.5f), new Vector2(0, -110), new Vector2(420, 80), manager.ToggleDebugControls);
            toggle.name = "Debug Controls";
            manager.debugToggleButton = toggle.gameObject;
            manager.debugToggleLabel = toggle.GetComponentInChildren<Text>();
            var controls = manager.controlModeLabel.transform.parent.GetComponent<RectTransform>();
            controls.SetParent(pause, false);
            Place(controls, new Vector2(0.5f, 0.5f), new Vector2(0, -280), new Vector2(680, 155));
            manager.debugControlsPanel = controls.gameObject;
            controls.gameObject.SetActive(false);
            pause.gameObject.SetActive(false);
            foreach (var button in manager.playingPanel.GetComponentsInChildren<Button>(true))
            {
                if (button.name != "Quit" && button.name != "Pause") continue;
                button.name = "Pause";
                button.GetComponentInChildren<Text>().text = "Pause";
                while (button.onClick.GetPersistentEventCount() > 0) UnityEventTools.RemovePersistentListener(button.onClick, 0);
                UnityEventTools.AddPersistentListener(button.onClick, manager.PauseRun);
            }
            var generator = manager.platformGenerator;
            generator.gameManager = manager;
            generator.minimumVerticalSpacing = 1.8f;
            generator.maximumVerticalSpacing = 2.15f;
            generator.minimumJumpHeightFraction = 0.72f;
            generator.jumpHeightSafety = 0.88f;
            generator.horizontalReachSafety = 0.85f;
            generator.minimumHorizontalOffset = 1.45f;
            generator.maximumHorizontalStep = 2.2f;
            generator.horizontalSpawnRange = 3.65f;
            generator.generationDistanceAhead = 6f;
            generator.staticPlatformMinimumScore = 0;
            generator.breakablePlatformMinimumScore = 500;
            generator.movingPlatformMinimumScore = 2000;
            generator.staticPlatformWeight = 55f;
            generator.breakablePlatformWeight = 25f;
            generator.movingPlatformWeight = 20f;
        }
        [MenuItem("Tree Climb/Build/Switch to Android", false, 200)]
        public static void Android()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            { Debug.LogError("Install Android Build Support for this Unity version."); return; }
            EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.Android, BuildTarget.Android);
        }
        static RectTransform Rect(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return obj.GetComponent<RectTransform>();
        }
        static RectTransform Panel(string name, Transform parent)
        {
            var rect = Rect(name, parent);
            Stretch(rect);
            rect.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.09f, 0.08f, 0.94f);
            return rect;
        }
        static void Stretch(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        { rect.anchorMin = rect.anchorMax = anchor; rect.pivot = new Vector2(0.5f, 0.5f); rect.anchoredPosition = position; rect.sizeDelta = size; }
        static Text Label(string name, Transform parent, string value, Vector2 anchor, Vector2 position, Vector2 size, int fontSize)
        {
            var rect = Rect(name, parent);
            Place(rect, anchor, position, size);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white; text.text = value; text.raycastTarget = false;
            return text;
        }
        static Button Button(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, UnityAction action)
        {
            var rect = Rect(name, parent);
            Place(rect, anchor, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.18f, 0.3f, 0.26f, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (action != null) UnityEventTools.AddPersistentListener(button.onClick, action);
            var text = Label("Label", rect, name, new Vector2(0.5f, 0.5f), Vector2.zero, size, 28);
            Stretch(text.rectTransform);
            return button;
        }
    }
}
