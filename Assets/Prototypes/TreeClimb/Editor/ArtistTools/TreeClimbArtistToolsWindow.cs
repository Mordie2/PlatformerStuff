using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Section = SceneryViewWindow.Section;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed partial class TreeClimbArtistToolsWindow : EditorWindow
    {
        const string Root = "Packages/com.treeclimb.runtime/Runtime";
        const string Local = "Assets/Prototypes/TreeClimb";
        const string QuickStartDocPath = Local + "/Documentation/ARTIST_QUICK_START.md";
        enum AssetTag { Standard, Placeholder, Alternative, Technical }

        struct ArtItem
        {
            public string label;
            public string assetPath;
            public string consumerPath;
            public string consumerButton;
            public string note;
            public AssetTag tag;
            public string spriteField;
            public bool selectPlayer;
        }

        static readonly ArtItem[] PlayerItems =
        {
            new ArtItem
            {
                label = "Player visual",
                assetPath = Root + "/Art/Shared/Square.png",
                consumerButton = "Select Player",
                selectPlayer = true,
                note = "Swap the sprite on the player visual child. Keep the parent collider and visual offset intact.",
                tag = AssetTag.Placeholder
            },
            new ArtItem
            {
                label = "Shared Unlit Sprite Material",
                assetPath = Root + "/Art/Shared/FlatSprite.mat",
                consumerPath = Root + "/Prefabs/Platforms/Branch.prefab",
                consumerButton = "Branch Prefab",
                note = "Technical material shared by branches, enemies, player, and projectiles. Avoid modifying unless changing all flat sprites.",
                tag = AssetTag.Technical
            }
        };

        static readonly ArtItem[] EnemyItems =
        {
            new ArtItem
            {
                label = "Caterpillar (Static Enemy)",
                assetPath = Root + "/Art/Enemies/PlatformEnemy.png",
                consumerPath = Root + "/Prefabs/Enemies/StaticEnemy.prefab",
                consumerButton = "StaticEnemy Prefab",
                note = "Preserve sprite bounds.size & pivot so stomp/knockback hitboxes stay aligned.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Bee (Moving Enemy)",
                assetPath = Root + "/Art/Enemies/FlyingEnemy.png",
                consumerPath = Root + "/Prefabs/Enemies/MovingEnemy.prefab",
                consumerButton = "MovingEnemy Prefab",
                note = "Lethal flying enemy. Edit visuals on the prefab SpriteRenderer without altering BoxCollider2D.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Wasp (Shooting Enemy)",
                assetPath = Root + "/Art/Enemies/ShootingEnemy.png",
                consumerPath = Root + "/Prefabs/Enemies/ShootingEnemy.prefab",
                consumerButton = "ShootingEnemy Prefab",
                note = "Sky-biome shooter. Shot-warning tint pulses SpriteRenderer.color at runtime.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Enemy projectile",
                assetPath = Root + "/Art/Shared/Square.png",
                consumerPath = Root + "/Prefabs/Enemies/EnemyProjectile.prefab",
                consumerButton = "Projectile Prefab",
                note = "Assign a dedicated sprite on the projectile prefab. Check its tint and visual offset.",
                tag = AssetTag.Placeholder
            }
        };

        static readonly ArtItem[] PlatformItems =
        {
            new ArtItem
            {
                label = "Normal Branch",
                spriteField = "normalPlatformSprite",
                assetPath = Root + "/Art/Platforms/Branch platform normal.png",
                consumerPath = Root + "/Prefabs/Platforms/Branch.prefab",
                consumerButton = "Branch Prefab",
                note = "Base branch sprite. Keep wood socket pivot & sprite bounds ratio aligned with PlatformGenerator.branchRoot.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Breakable Branch (Intact)",
                assetPath = Root + "/Art/Platforms/Branch platform weak.png",
                consumerButton = "PlatformGenerator",
                spriteField = "weakPlatformSprite",
                note = "Set the intact sprite under Branch Sprites. Match the broken version's pivot.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Breakable Branch (Broken)",
                assetPath = Root + "/Art/Platforms/Branch platform broken.png",
                consumerButton = "PlatformGenerator",
                spriteField = "brokenPlatformSprite",
                note = "Set the broken sprite under Branch Sprites. Keep the intact version's pivot.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Moving Branch",
                assetPath = Root + "/Art/Platforms/moving platform sketch.png",
                consumerButton = "PlatformGenerator",
                spriteField = "movingPlatformSprite",
                note = "Keep the pivot aligned with movingRoot when replacing the moving branch.",
                tag = AssetTag.Placeholder
            }
        };

        static readonly ArtItem[] PowerupItems =
        {
            new ArtItem
            {
                label = "Spring Powerup",
                assetPath = Root + "/Art/Powerups/Spring powerup.png",
                consumerButton = "PlatformGenerator",
                spriteField = "springPowerupSprite",
                note = "Assigned to PlatformGenerator.springPowerupSprite in TreeClimb.unity.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Freeze Powerup",
                assetPath = Root + "/Art/Powerups/Freeze powerup.png",
                consumerButton = "PlatformGenerator",
                spriteField = "freezePowerupSprite",
                note = "Assigned to PlatformGenerator.freezePowerupSprite in TreeClimb.unity.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Rocket Powerup",
                assetPath = Root + "/Art/Powerups/Rocket powerup.png",
                consumerButton = "PlatformGenerator",
                spriteField = "rocketPowerupSprite",
                note = "Assigned to PlatformGenerator.rocketPowerupSprite in TreeClimb.unity.",
                tag = AssetTag.Standard
            }
        };

        static readonly ArtItem[] UiItems =
        {
            new ArtItem
            {
                label = "Primary Leaf Button Sprite",
                assetPath = Root + "/Art/UI/LeafButton.png",
                consumerPath = Root + "/Prefabs/UI/Primary Button.prefab",
                consumerButton = "Primary Button",
                note = "9-sliced primary button graphic used by Primary Button.prefab.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Outlined Frame Sprite",
                assetPath = Root + "/Art/UI/Outlined.png",
                consumerPath = Root + "/Prefabs/UI/Secondary Button.prefab",
                consumerButton = "Secondary Button",
                note = "9-sliced outline frame used by Secondary Button.prefab and TreeClimb Interface.prefab.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Panel Surface Sprite",
                assetPath = Root + "/Art/UI/Surface.png",
                consumerPath = Root + "/Prefabs/UI/TreeClimb Interface.prefab",
                consumerButton = "Interface Prefab",
                note = "9-sliced panel background used by TreeClimb Interface.prefab.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Nunito ExtraBold",
                assetPath = Root + "/Art/UI/Nunito-ExtraBold.ttf",
                consumerPath = Root + "/Prefabs/UI/TreeClimb Interface.prefab",
                consumerButton = "Interface Prefab",
                note = "Active UI fonts (legacy UnityEngine.UI.Text — do not migrate to TextMeshPro without developer coordination).",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Nunito Regular",
                assetPath = Root + "/Art/UI/Nunito-Regular.ttf",
                consumerPath = Root + "/Prefabs/UI/TreeClimb Interface.prefab",
                consumerButton = "Interface Prefab",
                note = "Check wrapping and line breaks in portrait orientation."
            },
            new ArtItem
            {
                label = "Numans Regular",
                assetPath = Local + "/Art/UI/Numans-Regular.ttf",
                consumerPath = Root + "/Art/UI",
                consumerButton = "UI Folder",
                note = "Alternative typeface. Keep the licence with the source file.",
                tag = AssetTag.Alternative
            }
        };

        static readonly ArtItem[] VfxItems =
        {
            new ArtItem
            {
                label = "Particle Fleck Texture",
                assetPath = Root + "/Art/VFX/Fleck.png",
                consumerPath = Root + "/Art/VFX/Flecks.mat",
                consumerButton = "Flecks Material",
                note = "Assign the alpha texture on Flecks.mat. Inspect both gameplay and death particles.",
                tag = AssetTag.Standard
            },
            new ArtItem
            {
                label = "Flecks material",
                assetPath = Root + "/Art/VFX/Flecks.mat",
                consumerPath = Root + "/Prefabs/VFX",
                consumerButton = "VFX prefabs",
                note = "Shared particle material. Preview tint and alpha on several emitters before saving.",
                tag = AssetTag.Technical
            }
        };

        enum Page { Overview, Artwork, Bark, Environment, Audio, Guides }
        static readonly string[] Pages = Enum.GetNames(typeof(Page));
        static readonly string[] DemoNames = { "Bark Variation Demo", "Organic Bark Demo", "Height-Based Bark Demo" };
        static readonly string[] DemoNotes =
        {
            "Compare grain, colour and transitions on a clean trunk.",
            "Inspect knots, cracks, scars and patches of moss.",
            "Compare grain and colour from forest to crown."
        };

        [SerializeField] Page page;
        [SerializeField] ClimbEnvironment restoreTarget;
        [SerializeField] SceneryProfile restoreProfile;
        [SerializeField] bool canRestore;
        Vector2 scroll;
        bool showFolders, projectChanged = true, sceneChanged = true;
        Scene scene;
        ClimbEnvironment environment;
        GameManager manager;
        PlatformGenerator generator;
        ClimbFeedback feedback;
        SpriteRenderer playerArt;
        SceneryProfile Scenery => environment ? environment.sceneryProfile : null;
        GameplayProfile Gameplay => manager ? manager.gameplayProfile : null;
        Texture2D BaseBark => Scenery ? Scenery.barkTexture : environment ? environment.barkTexture : null;
        bool CanDesign => environment && !EditorApplication.isPlayingOrWillChangePlaymode;
        readonly List<SceneryProfile> profiles = new List<SceneryProfile>();
        readonly Dictionary<string, Object> assets = new Dictionary<string, Object>();
        int lastRevision;
        GUIStyle heading, strong, caption, inset, categoryLabel;
        bool Compact => position.width < 480;
        float Available => Mathf.Max(250, position.width - 44);

        [MenuItem("Tree Climb/Artist Tools", false, 20)]
        public static void Open()
        {
            var window = GetWindow<TreeClimbArtistToolsWindow>("Artist Tools");
            window.minSize = new Vector2(310, 340);
            window.Show();
            window.Focus();
        }

        [MenuItem("Tree Climb/Help/Artist Quick Start", false, 500)]
        public static void OpenArtistQuickStart() => OpenGuide(QuickStartDocPath);

        [MenuItem("Tree Climb/Help/Audio Guide", false, 501)]
        public static void OpenAudioGuide() => OpenGuide(ClimbAudioAssetUtility.AudioGuidePath);

        public static void OpenAudioWorkspace()
        {
            var window = GetWindow<TreeClimbArtistToolsWindow>("Artist Tools");
            window.minSize = new Vector2(310, 340);
            window.Go(Page.Audio);
            window.Show();
            window.Focus();
        }

        static void OpenGuide(string path)
        {
            if (File.Exists(path)) EditorUtility.OpenWithDefaultApp(Path.GetFullPath(path));
            else Debug.LogWarning("Guide not found at " + path);
        }

        void OnEnable()
        {
            minSize = new Vector2(310, 340);
            Undo.undoRedoPerformed += RefreshScene;
            EditorSceneManager.activeSceneChangedInEditMode += SceneSwitched;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            OnProjectChange();
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= RefreshScene;
            EditorSceneManager.activeSceneChangedInEditMode -= SceneSwitched;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            ClimbAudioEditorPreview.CleanupAll();
        }

        void SceneSwitched(Scene before, Scene after)
        {
            ClimbAudioEditorPreview.CleanupAll();
            RefreshScene();
        }

        void PlayModeChanged(PlayModeStateChange state)
        {
            HandleAudioPlayModeStateChanged(state);
            RefreshScene();
        }
        void OnHierarchyChange()
        {
            // Pooled gameplay objects change constantly. The assigned art sources stay the same.
            if (!Application.isPlaying || !environment || !manager) RefreshScene();
        }
        void OnProjectChange() { projectChanged = true; RefreshScene(); }
        void RefreshScene() { sceneChanged = true; Repaint(); }

        // Only inspect the active scene. PreviewRenderUtility also owns a ClimbEnvironment.
        void OnInspectorUpdate()
        {
            if (SceneManager.GetActiveScene() != scene || Revision() != lastRevision) RefreshScene();
            else if (Application.isPlaying) Repaint();
        }

        int Revision()
        {
            int hash = 17;
            void Track(Object obj)
            {
                if (obj) hash = unchecked((hash * 31 + obj.GetInstanceID()) * 31 + EditorUtility.GetDirtyCount(obj));
            }
            Track(environment); Track(Scenery); Track(manager); Track(Gameplay);
            Track(generator); Track(feedback); Track(playerArt);
            Track(audioController); Track(ActiveAudioProfile);
            foreach (var profile in profiles) Track(profile);
            foreach (var audioProfile in audioProfiles) Track(audioProfile);
            return hash;
        }

        void RefreshCache()
        {
            if (projectChanged)
            {
                assets.Clear();
                profiles.Clear();
                foreach (string guid in AssetDatabase.FindAssets("t:SceneryProfile", new[] { Root, Local }))
                {
                    var profile = AssetDatabase.LoadAssetAtPath<SceneryProfile>(AssetDatabase.GUIDToAssetPath(guid));
                    if (profile) profiles.Add(profile);
                }
                profiles.Sort((a,b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
                RefreshAudioProjectCache();
                DiscoverArtwork();
                projectChanged = false;
            }
            scene = SceneManager.GetActiveScene();
            var roots = scene.IsValid() && scene.isLoaded ? scene.GetRootGameObjects() : Array.Empty<GameObject>();
            T Find<T>() where T : Component
            {
                foreach (var root in roots)
                {
                    var component = root.GetComponentInChildren<T>(true);
                    if (component) return component;
                }
                return null;
            }
            manager = Find<GameManager>();
            generator = manager && manager.platformGenerator ? manager.platformGenerator : Find<PlatformGenerator>();
            environment = generator && generator.environment ? generator.environment : Find<ClimbEnvironment>();
            feedback = Find<ClimbFeedback>();
            var player = generator && generator.player ? generator.player : Find<PlayerController>();
            playerArt = player ? player.GetComponentInChildren<SpriteRenderer>(true) : null;
            RefreshAudioSceneCache(roots);
            BuildCatalogue();
            lastRevision = Revision();
            sceneChanged = false;
        }

        Object Asset(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (!assets.TryGetValue(path, out var item))
                assets[path] = item = AssetDatabase.LoadMainAssetAtPath(path);
            return item;
        }

        static void Select(Object obj)
        {
            if (!obj) return;
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }

        static void Link(string label, Object target, string tooltip = null)
        {
            using (new EditorGUI.DisabledScope(!target))
                if (GUILayout.Button(new GUIContent(label, tooltip ?? (target ? target.name : "Unavailable in this scene")),
                    GUILayout.Height(22), GUILayout.MinWidth(0))) Select(target);
        }

        void Go(Page next)
        {
            page = next;
            scroll = Vector2.zero;
            GUI.FocusControl(null);
            Repaint();
        }

        void OnGUI()
        {
            if (sceneChanged && Event.current.type == EventType.Layout) RefreshCache();
            heading ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, wordWrap = true };
            strong ??= new GUIStyle(EditorStyles.boldLabel) { wordWrap = true };
            caption ??= new GUIStyle(EditorStyles.wordWrappedMiniLabel) { richText = false };

            inset ??= new GUIStyle { padding = new RectOffset(9,9,6,12) };
            categoryLabel ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("TREECLIMB", EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (Compact)
                {
                    int next = EditorGUILayout.Popup((int)page, Pages, EditorStyles.toolbarPopup, GUILayout.Width(126));
                    if (next != (int)page) Go((Page)next);
                }
                if (GUILayout.Button(new GUIContent("Refresh", "Reload the project artwork and scene references"), EditorStyles.toolbarButton))
                    OnProjectChange();
            }
            if (!Compact)
            {
                int next = GUILayout.Toolbar((int)page, Pages, GUILayout.Height(25));
                if (next != (int)page) Go((Page)next);
            }
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                using (new EditorGUILayout.VerticalScope(inset))
                {
                    if (!environment && page != Page.Guides && page != Page.Audio)
                    {
                        EditorGUILayout.HelpBox("No Climb Environment in the active scene. You can still browse project assets.", MessageType.Info);
                        OpenSceneButton();
                    }
                    switch (page)
                    {
                        case Page.Overview: Overview(); break;
                        case Page.Artwork: ArtworkBrowser(); break;
                        case Page.Bark: BarkPage(); break;
                        case Page.Environment: EnvironmentPage(); break;
                        case Page.Audio: AudioPage(); break;
                        case Page.Guides: Guides(); break;
                    }
                }
            }
        }

        void Title(string text)
        {
            GUILayout.Space(6);
            GUILayout.Label(text, heading);
            GUILayout.Space(2);
        }

        void Grid(int count, float minWidth, int maxColumns, Action<int> draw)
        {
            int columns = Mathf.Clamp(Mathf.FloorToInt(Available / minWidth), 1, maxColumns);
            float width = (Available - (columns - 1) * 5) / columns;
            for (int first = 0; first < count; first += columns)
            {
                using (new EditorGUILayout.HorizontalScope())
                    for (int i = first; i < Mathf.Min(first + columns, count); i++)
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(width))) draw(i);
            }
        }

        void OpenSceneButton()
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("Open TreeClimb scene", GUILayout.Height(25))) PrototypeSetup.CreateOrOpen();
        }

        void Designer(Section section, string label = null, float? height = null)
        {
            using (new EditorGUI.DisabledScope(!CanDesign))
                if (GUILayout.Button(label ?? section + " Designer", GUILayout.Height(25)))
                    SceneryViewWindow.Navigate(environment, section, height);
        }

        void ProfileLink(string label, Object profile, string help)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(label, help), EditorStyles.miniBoldLabel, GUILayout.Width(82));
                string name = profile ? profile.name : "Unassigned";
                if (profile && EditorUtility.IsPersistent(profile) && EditorUtility.IsDirty(profile)) name += " (unsaved)";
                Link(name, profile, help);
            }
        }

        void Overview()
        {
            Title("Active project");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label((string.IsNullOrEmpty(scene.name) ? "Untitled scene" : scene.name) +
                    (Application.isPlaying ? "   /   Play Mode" : "   /   Edit Mode"), strong);
                ProfileLink("Scenery", Scenery, "The profile controlling the tree, backgrounds and sky in this scene.");
                ProfileLink("Gameplay", Gameplay, "The gameplay asset assigned to the scene’s Game Manager.");
                ProfileLink("Audio", ActiveAudioProfile, "The audio profile controlling gameplay sounds, loops and category mixing.");
                if (Application.isPlaying && manager && manager.RunProfile)
                    ProfileLink("Run copy", manager.RunProfile, "Live settings for this run.");
                if (environment)
                {
                    GUILayout.Label("Scenery quality   /   " + (Application.isPlaying ? ClimbQualitySettings.CurrentLevel.ToString()
                        : (ClimbQualityLevel)environment.previewQuality + " in Edit Mode") +
                        (Application.isPlaying ? "" : "   ·   " + ClimbQualitySettings.CurrentLevel + " in play"), caption);
                    GUILayout.Label(Features(Scenery), EditorStyles.wordWrappedLabel);
                    if (Application.isPlaying && ClimbQualitySettings.CurrentLevel == ClimbQualityLevel.Low)
                        GUILayout.Label("Low quality uses base bark only.", caption);
                }
                GUILayout.Label($"{cards.Count(c => c.placeholder && c.assigned)} assigned placeholder references   ·   " +
                    $"{cards.Count(c => c.missing)} missing references or files", caption);
            }

            Title("Workspace");
            Grid(7, 166, 3, i =>
            {
                switch (i)
                {
                    case 0: OpenSceneButton(); break;
                    case 1: Designer(Section.Bark, "Scenery View"); break;
                    case 2:
                        if (GUILayout.Button("Gameplay Designer", GUILayout.Height(25)))
                        {
                            if (Gameplay) GameplayDesignerWindow.OpenProfile(Gameplay);
                            else GameplayDesignerWindow.Open();
                        }
                        break;
                    case 3: Designer(Section.Bark); break;
                    case 4: if (GUILayout.Button("Artwork browser", GUILayout.Height(25))) Browse(Group.All); break;
                    case 5: if (GUILayout.Button("Audio workspace", GUILayout.Height(25))) Go(Page.Audio); break;
                    case 6: if (GUILayout.Button("Artist Quick Start", GUILayout.Height(25))) OpenArtistQuickStart(); break;
                }
            });
            Title("Artwork");
            Grid(Groups.Length - 1, 132, 4, i =>
            {
                var group = (Group)(i + 1);
                var card = cards.FirstOrDefault(c => c.group == group && c.asset is Texture2D);
                var thumb = card?.asset as Texture2D;
                Rect rect = GUILayoutUtility.GetRect(0, 38, GUILayout.ExpandWidth(true));
                if (GUI.Button(rect, new GUIContent("", "Browse " + Groups[i+1]))) Browse(group);
                if (thumb) GUI.DrawTexture(new Rect(rect.x+7, rect.y+5, 28, 28), thumb, ScaleMode.ScaleToFit);
                else GUI.Label(new Rect(rect.x+12, rect.y+9, 22, 20), EditorGUIUtility.ObjectContent(null, typeof(GameplayProfile)).image);
                GUI.Label(new Rect(rect.x+40, rect.y, rect.width-42, rect.height), Groups[i+1], categoryLabel);
            });
            Title("Procedural bark");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Compare the three demo profiles, inspect tile weights or browse transparent details.", EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("Browse bark and demos", GUILayout.Height(24))) Go(Page.Bark);
            }
            showFolders = EditorGUILayout.Foldout(showFolders, "Project folders", true);
            if (showFolders) DrawFolders();
        }

        static readonly string[] Folders = { "Art/Enemies", "Art/Platforms", "Art/Powerups", "Art/Environment",
            "Art/UI", "Art/VFX", "Art/Shared", "Audio/Mixers", "Shaders", "Prefabs/Enemies", "Prefabs/Platforms", "Prefabs/UI",
            "Prefabs/VFX", "Configuration/Audio", "Configuration/Environment", "Configuration/Gameplay", "Configuration/LegacyPresets", "Scenes" };

        void DrawFolders()
        {
            Grid(Folders.Length, 200, 3, i => Link(Folders[i], Asset((Folders[i] == "Configuration/LegacyPresets" ? Local : Root) + "/" + Folders[i])));
        }

        static string State(bool on) => on ? "On" : "Off";

        static string Features(SceneryProfile profile)
        {
            var b = profile ? profile.barkVariation : null;
            return b == null ? "Scene-local bark" :
                $"Variation {State(b.enabled)}   ·   Details {State(b.details)}   ·   Height {State(b.heightVariation)}";
        }

        void BarkPage()
        {
            Title("Active bark");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                ProfileLink("Scenery", Scenery, "Shared settings for the tree and its environment.");
                if (environment)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Thumbnail(BaseBark, 74);
                        using (new EditorGUILayout.VerticalScope())
                        {
                            GUILayout.Label(BaseBark ? BaseBark.name : "Missing base texture", strong);
                            var mode = Scenery ? Scenery.barkMode : environment.barkMode;
                            GUILayout.Label(mode == SceneryTextureMode.Grayscale ? "Grayscale" : "Full colour", caption);
                            var b = Scenery ? Scenery.barkVariation : null;
                            if (b != null)
                            {
                                GUILayout.Label(new GUIContent($"Texture variation   {State(b.enabled)}   /   {b.tiles?.Count(t => t != null && t.Valid) ?? 0} valid",
                                    "Choose between weighted textures as the tree rises. Valid entries need artwork, positive weight and an enabled tick."), caption);
                                GUILayout.Label(new GUIContent($"Detail overlays   {State(b.details)}   /   {b.overlays?.Count(t => t != null && t.Valid) ?? 0} valid",
                                    "Small transparent marks placed on the trunk."), caption);
                                GUILayout.Label(new GUIContent($"Height variation   {State(b.heightVariation)}   /   {b.regions?.Length ?? 0} regions",
                                    "A height region adjusts colour, grain and selection weights above a chosen height."), caption);
                            }
                        }
                    }
                    if (Scenery && Scenery.barkVariation?.enabled == true && !Scenery.barkVariation.HasTiles)
                        EditorGUILayout.HelpBox("No valid variations. The base texture will render.", MessageType.Info);
                }
                Designer(Section.Bark, "Open Bark Designer");
                Grid(4, 125, 4, i =>
                {
                    if (i == 0) Link("Base artwork", BaseBark);
                    if (i == 1) Link("Variations", Asset(VariationFolder));
                    if (i == 2) Link("Details", Asset(DetailFolder));
                    if (i == 3 && GUILayout.Button("Bark guide", GUILayout.Height(22))) OpenGuide(BarkDoc);
                });
            }

            Title("Demo profiles");
            GUILayout.Label("Preview is read-only. Activate changes the scene assignment and supports Undo. Save the scene to keep it.", EditorStyles.wordWrappedLabel);
            if (canRestore && restoreTarget && restoreTarget == environment && Scenery != restoreProfile)
            {
                using (new EditorGUI.DisabledScope(!CanDesign))
                    if (GUILayout.Button("Restore " + (restoreProfile ? restoreProfile.name : "scene settings"), GUILayout.Height(25)))
                        Activate(restoreProfile);
            }
            Grid(DemoNames.Length, 310, 3, i =>
            {
                var demo = profiles.FirstOrDefault(p => p && p.name == DemoNames[i]);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label(DemoNames[i] + (!demo ? "   /   Missing" : demo == Scenery ? "   /   Active" : ""), strong);
                    GUILayout.Label(DemoNotes[i], EditorStyles.wordWrappedLabel, GUILayout.MinHeight(34));
                    if (demo) GUILayout.Label(Features(demo), caption);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Link("Select", demo);
                        using (new EditorGUI.DisabledScope(!CanDesign || !demo))
                        {
                            if (GUILayout.Button(new GUIContent("Preview", "View in Scenery View without editing the scene."), GUILayout.Height(22)))
                                SceneryViewWindow.Navigate(environment, Section.Bark, 0, demo);
                            using (new EditorGUI.DisabledScope(demo == Scenery))
                                if (GUILayout.Button(new GUIContent("Activate", "Assign this profile to Climb Environment. Undo is available."), GUILayout.Height(22)))
                                    Activate(demo);
                        }
                    }
                }
            });
            Title("Bark library");
            GUILayout.Label("Inspect the active profile’s assignments below. Select the artwork to inspect its import settings.", caption);
            DrawGroup(Group.Bark, "");
        }

        void Activate(SceneryProfile profile)
        {
            if (!CanDesign || Scenery == profile) return;
            if (!canRestore || restoreTarget != environment || !DemoNames.Contains(Scenery ? Scenery.name : ""))
            {
                restoreTarget = environment;
                restoreProfile = Scenery;
                canRestore = true;
            }
            Undo.RecordObject(environment, "Assign TreeClimb scenery profile");
            environment.sceneryProfile = profile;
            if (PrefabUtility.IsPartOfPrefabInstance(environment))
                PrefabUtility.RecordPrefabInstancePropertyModifications(environment);
            EditorSceneManager.MarkSceneDirty(environment.gameObject.scene);
            environment.InvalidateScenery();
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            RefreshScene();
        }

        void EnvironmentPage()
        {
            Title("Scenery workspace");
            ProfileLink("Scenery", Scenery, "Select the active profile for this scene.");
            using (new EditorGUILayout.HorizontalScope())
            {
                Link("Environment", environment ? environment.gameObject : null);
                Link("Scenery shader", environment ? environment.sceneryShader : null);
                Link("Profiles", Asset(Root + "/Configuration/Environment"));
            }
            if (environment)
            {
                var range = environment.EffectiveCanopyHeights;
                var sky = Scenery ? Scenery.atmosphere?.gradients : null;
                Title("Preview by altitude");
                Grid(4, 135, 4, i =>
                {
                    if (i == 0) Designer(Section.Forest, "Lower forest", 0);
                    if (i == 1) Designer(Section.Forest, "Transition", range.x);
                    if (i == 2) Designer(Section.Canopy, "Canopy", Mathf.Lerp(range.x, range.y, .5f));
                    if (i == 3) Designer(Section.Sky, "Open sky", Mathf.Max(range.y, range.x + (sky?.deepTransition.y ?? 0)));
                });
                GUILayout.Label($"Canopy transition   {range.x:0.#}–{range.y:0.#} world units. Changing these limits can affect gameplay.", caption);
            }
            foreach (var group in EnvironmentGroups)
            {
                Title(Groups[(int)group]);
                using (new EditorGUILayout.HorizontalScope())
                {
                    Designer(TabFor(group));
                    if (GUILayout.Button(group == Group.Bark ? "Library and demos" : "Browse artwork", GUILayout.Height(25)))
                    {
                        if (group == Group.Bark) Go(Page.Bark);
                        else Browse(group);
                    }
                }
                if (group == Group.Canopy)
                    GUILayout.Label("Set the transition in Canopy. Change the distant canopy texture under Sky.", caption);
                var assigned = cards.Where(c => c.group == group && c.assigned && c.barkGroup <= 0).ToArray();
                if (assigned.Length == 0) GUILayout.Label("No assigned artwork found.", caption);
                Grid(assigned.Length, 164, 3, i =>
                {
                    var c = assigned[i];
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                    {
                        Thumbnail(c.asset, 42);
                        using (new EditorGUILayout.VerticalScope())
                        {
                            GUILayout.Label(c.label, caption);
                            Link(c.asset ? c.asset.name : "Missing", c.asset);
                        }
                    }
                });
            }
        }

        const string BarkDoc = Local + "/Documentation/BARK_ARTWORK_GUIDE.md";
        static readonly (string file, string label, string description)[] Documents =
        {
            ("ARTIST_QUICK_START.md", "Artist Quick Start", "First steps, sprite replacement, portrait testing and Git safety."),
            ("AUDIO_GUIDE.md", "Audio implementation & mixing", "Audio profiles, drag-and-drop variations, layers, loops, mixing, auditioning and FMOD readiness."),
            ("BARK_ARTWORK_GUIDE.md", "Bark artwork", "Tiling, texture formats, soft masks, region weights and troubleshooting."),
            ("ForestArt.md", "Forest and scenery", "Layer colours, texture direction, parallax and trunk shape."),
            ("PROJECT_MAP.md", "Project map", "Locate artwork, prefabs, configuration and source folders."),
            ("Platforms.md", "Branches and platforms", "Understand landing surfaces before changing branch art."),
            ("PERFORMANCE.md", "Performance", "Android texture settings and profiling guidance.")
        };

        void Guides()
        {
            Title("Artist guides");
            foreach (var doc in Documents)
            {
                string path = Local + "/Documentation/" + doc.file;
                var asset = Asset(path);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(doc.label, strong);
                        GUILayout.FlexibleSpace();
                        using (new EditorGUI.DisabledScope(!asset))
                        {
                            if (GUILayout.Button("Ping", GUILayout.Width(48))) EditorGUIUtility.PingObject(asset);
                            if (GUILayout.Button(asset ? "Open" : "Missing", GUILayout.Width(62))) OpenGuide(path);
                        }
                    }
                    GUILayout.Label(doc.description, EditorStyles.wordWrappedLabel);
                }
            }
            Title("Make a new bark palette");
            GUILayout.Label("1. Create or duplicate a scenery profile.\n2. Import vertically tileable grain with Repeat wrapping.\n3. Add textures in Bark > Texture Variation.\n4. Set relative weights and blend distance.\n5. Add optional transparent detail overlays.\n6. Check the transitions at several heights.\n7. Save the profile when satisfied.", EditorStyles.wordWrappedLabel);
            Designer(Section.Bark);
            Title("Project folders");
            DrawFolders();
        }
    }
}
