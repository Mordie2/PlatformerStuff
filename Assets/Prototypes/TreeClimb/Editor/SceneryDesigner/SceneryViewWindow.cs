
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

        window.previewOnly = null;
        window.lastSettings = null;
        window.Show();
    }

    // Same order as the existing Tree Scenery Designer toolbar.
    public enum Section { Bark, Forest, Sky, Canopy, Scene }
    private Section? requestedSection;
    [SerializeField] private SceneryProfile previewOnly;
    private SceneryProfile ViewedProfile => previewOnly ? previewOnly : source.sceneryProfile;
    private Vector2 ViewedCanopy => previewOnly ? previewOnly.canopyHeights : source.EffectiveCanopyHeights;
    private bool markBoundaries, hideDetails;

    public static void OpenBark() => Navigate(null, Section.Bark);

    public static void Navigate(ClimbEnvironment environment, Section section,
        float? height = null, SceneryProfile temporaryProfile = null)
    {
        Open();
        var window = GetWindow<SceneryViewWindow>();
        if (environment) window.source = environment;
        window.previewOnly = temporaryProfile;
        window.lastSettings = null;
        window.showDesigner = true;
        window.requestedSection = section;
        window.designerScroll = Vector2.zero;
        if (height.HasValue) window.previewHeight = Mathf.Max(0, height.Value);
        if (temporaryProfile)
        {
            window.hideDetails = false;
            window.barkQuality = ClimbQualityLevel.High;
        }
        window.Repaint();
    }
    private ClimbQualityLevel barkQuality = ClimbQualityLevel.High;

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
                designer.previewWindow = this;
                if (requestedSection.HasValue) designer.SelectTab(requestedSection.Value);
                requestedSection = null;
                if (previewOnly)
                {
                    EditorGUILayout.LabelField("Preview only", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(previewOnly.name, EditorStyles.wordWrappedLabel);
                    EditorGUILayout.HelpBox("The scene assignment is unchanged. End this preview to edit the scene profile.", MessageType.Info);
                    if (previewOnly.barkVariation != null) DrawBarkPreview(previewOnly.barkVariation);
                }
                else designer.DrawDesignerGUI(true);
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

        if (previewOnly)
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            GUILayout.Label("Preview only   /   " + previewOnly.name, EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("End preview", GUILayout.Width(96)))
            {
                previewOnly = null;
                lastSettings = null;
                designerScroll = Vector2.zero;
            }
            EditorGUILayout.EndHorizontal();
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
            DrawBlendLimits(viewport, GetOrthographicSize());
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
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Height(position.height * .42f));
            DrawDesignerPanel();
            EditorGUILayout.EndVertical();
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
            ViewedCanopy.y + 100f,
            ViewedProfile != null && ViewedProfile.atmosphere?.gradients != null
                ? ViewedCanopy.x + ViewedProfile.atmosphere.gradients.deepTransition.y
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
                (ViewedCanopy.x + ViewedCanopy.y) * 0.5f;
        }

        if (GUILayout.Button("Canopy"))
        {
            previewHeight = ViewedCanopy.y;
        }

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        // The production profile awards 100 height points per world unit.
        if (GUILayout.Button("~40k")) previewHeight = 400f;
        if (GUILayout.Button("~50k")) previewHeight = 500f;
        if (GUILayout.Button("~60k")) previewHeight = 600f;
        if (GUILayout.Button("~100k")) previewHeight = 1000f;
        if (GUILayout.Button("~200k")) previewHeight = 2000f;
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

        var profile = ViewedProfile;
        if (profile) settings += EditorJsonUtility.ToJson(profile);

        if (settings == lastSettings && previewEnvironment.sceneryProfile == profile)
            return;

        // Copy serialized designer settings, not runtime
        // meshes, materials or other generated resources.
        EditorUtility.CopySerializedManagedFieldsOnly(
            source,
            previewEnvironment
        );

        // Overrides belong exclusively to this isolated preview, never the source scene.
        previewEnvironment.sceneryProfile = profile;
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
        if (previewEnvironment.previewQuality != (int)barkQuality || previewEnvironment.hidePreviewDetails != hideDetails)
        {
            previewEnvironment.previewQuality = (int)barkQuality;
            previewEnvironment.hidePreviewDetails = hideDetails;
            previewEnvironment.InvalidateScenery();
        }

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

    internal void DrawBarkPreview(BarkVariation b)
    {
        float jump = EditorGUILayout.DelayedFloatField(new GUIContent("Jump to height", "Enter a world height beyond the slider range and press Return."), previewHeight);
        if (float.IsFinite(jump)) previewHeight = Mathf.Clamp(jump, 0, 1000000);
        barkQuality = (ClimbQualityLevel)EditorGUILayout.EnumPopup("Preview quality", barkQuality);
        hideDetails = EditorGUILayout.Toggle("Hide details", hideDetails);
        markBoundaries = EditorGUILayout.Toggle("Mark blend limits", markBoundaries);
        float step = source.trunk.RowHeight;
        int n = b.Band(previewHeight, step);
        float start = b.StartRow(n, step) * step;
        float mid = start + b.BlendLength(n, step) * .5f;
        using (new EditorGUI.DisabledScope(!b.HasTiles || barkQuality == ClimbQualityLevel.Low))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Previous blend"))
            {
                int prev = mid < previewHeight - .001f ? n : n - 1;
                previewHeight = Mathf.Max(0, b.StartRow(prev, step) * step + b.BlendLength(prev, step) * .5f);
            }
            if (GUILayout.Button("Next blend"))
            {
                int next = mid > previewHeight + .001f ? n : n + 1;
                previewHeight = b.StartRow(next, step) * step + b.BlendLength(next, step) * .5f;
            }
            EditorGUILayout.EndHorizontal();
        }
        if (barkQuality == ClimbQualityLevel.Low)
        {
            EditorGUILayout.LabelField("Base bark only");
            return;
        }
        if (b.HasTiles)
        {
            var a = b.Evaluate(n-1, step).tile;
            var c = b.Evaluate(n, step).tile;
            float t = BarkVariation.SmootherStep((previewHeight - start) / b.BlendLength(n, step));
            string mode = b.variationMode == BarkVariationMode.ContinuousGrain ? "Continuous Grain" : "Full Blend";
            EditorGUILayout.LabelField($"{a?.displayName ?? "Base"} → {c?.displayName ?? "Base"}  {t:P0}  ·  {mode}", EditorStyles.wordWrappedLabel);
        }
        var region = b.Region(previewHeight);
        EditorGUILayout.LabelField($"Region   {region.to?.displayName ?? "Base"}   ·   Visible details   {(previewEnvironment ? previewEnvironment.ActiveBarkDetails : 0)}", EditorStyles.wordWrappedMiniLabel);
    }

    private void DrawBlendLimits(Rect viewport, float half)
    {
        var b = ViewedProfile ? ViewedProfile.barkVariation : null;
        if (!markBoundaries || b == null || !b.HasTiles || barkQuality == ClimbQualityLevel.Low) return;
        float step = source.trunk.RowHeight;
        int last = b.Band(previewHeight + half, step);
        for (int n = b.Band(previewHeight - half, step); n <= last; n++)
        {
            float y = b.StartRow(n, step) * step;
            Mark(y, new Color(.3f, .95f, .85f, .8f));
            Mark(y + b.BlendLength(n, step), new Color(1, .76f, .35f, .8f));
        }

        void Mark(float height, Color color)
        {
            float y = viewport.center.y - (height - previewHeight) * viewport.height / (2 * half);
            if (y >= viewport.yMin && y < viewport.yMax)
                EditorGUI.DrawRect(new Rect(viewport.x, y, viewport.width, 1), color);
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
