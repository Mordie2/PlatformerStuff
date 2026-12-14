
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using TreeClimb;

public class SceneryViewWindow : EditorWindow
{
    [SerializeField]
    private ClimbEnvironment source;

    [SerializeField]
    private float previewHeight = 0f;

    [SerializeField]
    private float zoom = 1f;

    [SerializeField]
    private bool portraitMode = true;

    [SerializeField]
    private bool liveUpdate = true;

    private PreviewRenderUtility preview;
    private ClimbEnvironment previewEnvironment;

    private Shader currentShader;
    private string lastSettings;

    private const float PortraitAspect = 9f / 16f;

    private Editor designerEditor;
    private Vector2 designerScroll;

    [SerializeField]
    private bool showDesigner = true;

    // --------------------------------------------------
    // Window
    // --------------------------------------------------

    [MenuItem("Tree Climb/Scenery View", false, 30)]
    public static void Open()
    {
        SceneryViewWindow window =
            GetWindow<SceneryViewWindow>();

        window.titleContent = new GUIContent("Scenery View");
        window.minSize = new Vector2(300, 450);

        if (window.source == null)
        {
            window.FindSource();
        }

        window.Show();
    }

    private void OnEnable()
    {
        EditorApplication.playModeStateChanged +=
            OnPlayModeChanged;

        if (source == null)
        {
            FindSource();
        }
    }

    private void OnDisable()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;

        if (designerEditor != null)
        {
            DestroyImmediate(designerEditor);
            designerEditor = null;
        }

        ReleasePreview();
    }

    private void OnInspectorUpdate()
    {
        if (liveUpdate && !EditorApplication.isPlaying)
        {
            Repaint();
        }
    }

    private void OnPlayModeChanged(
        PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            ReleasePreview();
        }

        Repaint();
    }


    private void DrawDesignerPanel()
    {
        Editor.CreateCachedEditor(
            source,
            typeof(ClimbEnvironmentEditor),
            ref designerEditor
        );

        float oldLabelWidth = EditorGUIUtility.labelWidth;

        try
        {
            EditorGUIUtility.labelWidth = 145f;

            designerScroll =
                EditorGUILayout.BeginScrollView(
                    designerScroll
                );

            if (designerEditor is ClimbEnvironmentEditor designer)
            {
                designer.DrawDesignerGUI(true);
            }

            EditorGUILayout.EndScrollView();
        }
        finally
        {
            EditorGUIUtility.labelWidth = oldLabelWidth;
        }
    }


    // --------------------------------------------------
    // Source environment
    // --------------------------------------------------

    private void FindSource()
    {
        if (Selection.activeGameObject != null)
        {
            source = Selection.activeGameObject
                .GetComponent<ClimbEnvironment>();

            if (source != null)
                return;
        }

        Scene scene = SceneManager.GetActiveScene();

        if (!scene.IsValid() || !scene.isLoaded)
            return;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            source = root.GetComponentInChildren
                <ClimbEnvironment>(true);

            if (source != null)
                return;
        }
    }

    // --------------------------------------------------
    // Inspector controls
    // --------------------------------------------------


    private void OnGUI()
    {
        EditorGUILayout.Space(5);

        EditorGUILayout.BeginHorizontal();

        EditorGUILayout.LabelField(
            "Tree Scenery Designer",
            EditorStyles.boldLabel
        );

        if (GUILayout.Button(
            new GUIContent("Artist Tools", "Open the Artist Tools asset navigation hub"),
            EditorStyles.miniButton,
            GUILayout.Width(85)))
        {
            TreeClimb.Editor.TreeClimbArtistToolsWindow.Open();
        }

        showDesigner = GUILayout.Toggle(
            showDesigner,
            "Settings",
            EditorStyles.miniButton,
            GUILayout.Width(75)
        );

        EditorGUILayout.EndHorizontal();

        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox(
                "Scenery View is available in Edit Mode.",
                MessageType.Info
            );

            return;
        }

        DrawSourceControls();

        if (source == null)
        {
            EditorGUILayout.HelpBox(
                "Assign a Climb Environment component.",
                MessageType.Warning
            );

            return;
        }

        if (source.sceneryShader == null)
        {
            EditorGUILayout.HelpBox(
                "No scenery shader assigned.",
                MessageType.Warning
            );

            return;
        }

        bool sideBySide = showDesigner && position.width >= 700f;

        EditorGUILayout.BeginHorizontal();

        // Preview panel
        EditorGUILayout.BeginVertical(
            GUILayout.ExpandWidth(true),
            GUILayout.ExpandHeight(true)
        );

        DrawNavigationControls();

        EditorGUILayout.Space(5);

        Rect available = GUILayoutUtility.GetRect(
            0f, 10000f,
            0f, 10000f,
            GUILayout.ExpandWidth(true),
            GUILayout.ExpandHeight(true)
        );

        Rect viewport = CalculateViewport(available);

        HandleViewportInput(viewport);

        if (Event.current.type == EventType.Repaint)
        {
            DrawPreview(available, viewport);
        }

        EditorGUILayout.LabelField(
            $"Height: {previewHeight:F1} u    " +
            $"Zoom: {zoom:F2}x",
            EditorStyles.miniLabel
        );

        EditorGUILayout.EndVertical();

        // Designer panel
        if (sideBySide)
        {
            GUILayout.Space(6);

            float panelWidth = Mathf.Clamp(
                position.width * 0.43f,
                340f,
                520f
            );

            EditorGUILayout.BeginVertical(
                EditorStyles.helpBox,
                GUILayout.Width(panelWidth),
                GUILayout.ExpandHeight(true)
            );

            DrawDesignerPanel();

            EditorGUILayout.EndVertical();
        }

        EditorGUILayout.EndHorizontal();

        if (showDesigner && !sideBySide)
        {
            EditorGUILayout.HelpBox(
                "Widen the window to at least 700 pixels " +
                "to display the designer settings.",
                MessageType.Info
            );
        }
    }


    private void DrawSourceControls()
    {
        EditorGUI.BeginChangeCheck();

        source = (ClimbEnvironment)
            EditorGUILayout.ObjectField(
                "Environment",
                source,
                typeof(ClimbEnvironment),
                true
            );

        if (EditorGUI.EndChangeCheck())
        {
            ReleasePreview();
        }

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Find Environment"))
        {
            FindSource();
            ReleasePreview();
        }

        using (new EditorGUI.DisabledScope(source == null))
        {
            if (GUILayout.Button("Select Environment"))
            {
                Selection.activeGameObject =
                    source.gameObject;
            }
        }

        EditorGUILayout.EndHorizontal();

        liveUpdate = EditorGUILayout.Toggle(
            "Live Update",
            liveUpdate
        );
    }

    private void DrawNavigationControls()
    {
        float maxHeight = Mathf.Max(
            250f,
            source.EffectiveCanopyHeights.y + 100f,
            source.sceneryProfile != null
                ? source.EffectiveCanopyHeights.x + source.sceneryProfile.atmosphere.gradients.deepTransition.y
                : 0f,
            previewHeight
        );

        previewHeight = EditorGUILayout.Slider(
            "Preview Height",
            previewHeight,
            0f,
            maxHeight
        );

        zoom = EditorGUILayout.Slider(
            "Zoom",
            zoom,
            0.5f,
            3f
        );

        portraitMode = EditorGUILayout.Toggle(
            "Portrait Preview",
            portraitMode
        );

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Lower Forest"))
        {
            previewHeight = 0f;
        }

        if (GUILayout.Button("Transition"))
        {
            previewHeight =
                (source.EffectiveCanopyHeights.x +
                 source.EffectiveCanopyHeights.y) * 0.5f;
        }

        if (GUILayout.Button("Canopy"))
        {
            previewHeight = source.EffectiveCanopyHeights.y;
        }

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        // The production profile awards 100 height points per world unit.
        if (GUILayout.Button("~40k")) previewHeight = 400f;
        if (GUILayout.Button("~50k")) previewHeight = 500f;
        if (GUILayout.Button("~60k")) previewHeight = 600f;
        if (GUILayout.Button("~100k")) previewHeight = 1000f;
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Reset View"))
        {
            previewHeight = 0f;
            zoom = 1f;
        }

        if (GUILayout.Button("Rebuild Preview"))
        {
            ReleasePreview();
        }

        EditorGUILayout.EndHorizontal();
    }

    // --------------------------------------------------
    // Preview scene
    // --------------------------------------------------

    private void InitializePreview()
    {
        preview = new PreviewRenderUtility();

        Camera camera = preview.camera;

        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.15f, 0.15f, 0.15f);
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 100f;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.cullingMask = ~0;

        GameObject root = new GameObject(
            "Scenery Preview Environment"
        );

        root.hideFlags = HideFlags.HideAndDontSave;

        // Move the object into the isolated preview scene.
        preview.AddSingleGO(root);

        previewEnvironment =
            root.AddComponent<ClimbEnvironment>();

        previewEnvironment.viewCamera = camera;

        currentShader = source.sceneryShader;
        lastSettings = null;
    }

    private void SynchronizeEnvironment()
    {
        string settings = EditorJsonUtility.ToJson(source);

        if (source.sceneryProfile != null)
        {
            settings += EditorJsonUtility.ToJson(
                source.sceneryProfile
            );
        }

        if (settings == lastSettings)
            return;

        // Copy serialized designer settings, not runtime
        // meshes, materials or other generated resources.
        EditorUtility.CopySerializedManagedFieldsOnly(
            source,
            previewEnvironment
        );

        // Always use the isolated preview camera.
        previewEnvironment.viewCamera = preview.camera;

        previewEnvironment.previewHeightEnabled = false;
        previewEnvironment.showGenerationGizmos = false;

        previewEnvironment.InvalidateScenery();

        lastSettings = settings;
    }

    // --------------------------------------------------
    // Rendering
    // --------------------------------------------------

    private void DrawPreview(
        Rect available,
        Rect viewport)
    {
        EditorGUI.DrawRect(
            available,
            new Color(0.10f, 0.10f, 0.10f)
        );

        if (viewport.width < 2f || viewport.height < 2f)
            return;

        if (preview == null ||
            previewEnvironment == null ||
            currentShader != source.sceneryShader)
        {
            ReleasePreview();
            InitializePreview();
        }

        SynchronizeEnvironment();

        Camera camera = preview.camera;

        camera.aspect = viewport.width / viewport.height;
        camera.orthographicSize = GetOrthographicSize();

        float cameraX = source.viewCamera != null
            ? source.viewCamera.transform.position.x
            : 0f;

        camera.transform.SetPositionAndRotation(
            new Vector3(cameraX, previewHeight, -10f),
            Quaternion.identity
        );

        // Refresh the actual procedural environment
        // using the preview camera's world position.
        previewEnvironment.Refresh();

        preview.BeginPreview(viewport, GUIStyle.none);

        Texture result = null;

        try
        {
            // Enable Scriptable Render Pipeline support.
            preview.Render(true, false);
        }
        finally
        {
            result = preview.EndPreview();
        }

        if (result != null)
        {
            GUI.DrawTexture(
                viewport,
                result,
                ScaleMode.StretchToFill,
                false
            );
        }
    }

    private float GetOrthographicSize()
    {
        float baseSize = source != null &&
                         source.viewCamera != null
            ? source.viewCamera.orthographicSize
            : 9.78f;

        return baseSize / Mathf.Max(0.1f, zoom);
    }

    private Rect CalculateViewport(Rect available)
    {
        if (!portraitMode)
            return available;

        float width = available.width;
        float height = width / PortraitAspect;

        if (height > available.height)
        {
            height = available.height;
            width = height * PortraitAspect;
        }

        return new Rect(
            available.x + (available.width - width) / 2f,
            available.y + (available.height - height) / 2f,
            width,
            height
        );
    }

    // --------------------------------------------------
    // Mouse navigation
    // --------------------------------------------------

    private void HandleViewportInput(Rect viewport)
    {
        Event e = Event.current;

        int id = GUIUtility.GetControlID(
            FocusType.Passive,
            viewport
        );

        if (viewport.Contains(e.mousePosition))
        {
            if (e.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(
                    zoom * Mathf.Exp(-e.delta.y * 0.08f),
                    0.5f,
                    3f
                );

                e.Use();
                Repaint();
            }

            if (e.type == EventType.MouseDown &&
                e.button == 0)
            {
                GUIUtility.hotControl = id;
                e.Use();
            }
        }

        if (GUIUtility.hotControl != id)
            return;

        if (e.type == EventType.MouseDrag)
        {
            float unitsPerPixel =
                GetOrthographicSize() * 2f /
                Mathf.Max(1f, viewport.height);

            previewHeight = Mathf.Max(
                0f,
                previewHeight + e.delta.y * unitsPerPixel
            );

            e.Use();
            Repaint();
        }

        if (e.type == EventType.MouseUp)
        {
            GUIUtility.hotControl = 0;
            e.Use();
        }
    }

    // --------------------------------------------------
    // Cleanup
    // --------------------------------------------------

    private void ReleasePreview()
    {
        if (previewEnvironment != null)
        {
            // Runs the existing environment cleanup.
            previewEnvironment.enabled = false;
        }

        if (preview != null)
        {
            preview.Cleanup();
        }

        preview = null;
        previewEnvironment = null;
        currentShader = null;
        lastSettings = null;
    }
}
