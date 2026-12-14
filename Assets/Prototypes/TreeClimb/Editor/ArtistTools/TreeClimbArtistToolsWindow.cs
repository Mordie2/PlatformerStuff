using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class TreeClimbArtistToolsWindow : EditorWindow
    {
        const string Root = "Assets/Prototypes/TreeClimb";
        const string QuickStartDocPath = Root + "/Documentation/ARTIST_QUICK_START.md";
        const string DefaultSceneryPath = Root + "/Configuration/Environment/Test.asset";
        const string DefaultGameplayPath = Root + "/Configuration/Gameplay/DefaultGameplay.asset";

        enum AssetTag { Active, Placeholder, AltUnused, Technical }

        struct ArtItem
        {
            public string label;
            public string assetPath;
            public string consumerPath;
            public string consumerButton;
            public string note;
            public AssetTag tag;
            public bool selectGenerator;
            public bool selectPlayer;
            public bool selectFeedback;
            public bool selectActiveScenery;
        }

        static readonly string[] CategoryNames =
        {
            "All",
            "Player & Shared",
            "Enemies",
            "Platforms",
            "Powerups",
            "Environment",
            "UI & Fonts",
            "VFX"
        };

        static readonly ArtItem[] PlayerItems =
        {
            new ArtItem
            {
                label = "Player Placeholder Sprite",
                assetPath = Root + "/Art/Shared/Square.png",
                consumerButton = "Select Player",
                selectPlayer = true,
                note = "Shared white square placeholder used by Player Visual and EnemyProjectile. Swap SpriteRenderer.sprite on Player's art child without changing BoxCollider2D.",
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
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Bee (Moving Enemy)",
                assetPath = Root + "/Art/Enemies/FlyingEnemy.png",
                consumerPath = Root + "/Prefabs/Enemies/MovingEnemy.prefab",
                consumerButton = "MovingEnemy Prefab",
                note = "Lethal flying enemy. Edit visuals on the prefab SpriteRenderer without altering BoxCollider2D.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Wasp (Shooting Enemy)",
                assetPath = Root + "/Art/Enemies/ShootingEnemy.png",
                consumerPath = Root + "/Prefabs/Enemies/ShootingEnemy.prefab",
                consumerButton = "ShootingEnemy Prefab",
                note = "Sky-biome shooter. Shot-warning tint pulses SpriteRenderer.color at runtime.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Enemy Projectile (Placeholder)",
                assetPath = Root + "/Art/Shared/Square.png",
                consumerPath = Root + "/Prefabs/Enemies/EnemyProjectile.prefab",
                consumerButton = "Projectile Prefab",
                note = "Currently uses Square.png tinted cyan on EnemyProjectile.prefab. Assign a dedicated projectile sprite on the prefab.",
                tag = AssetTag.Placeholder
            }
        };

        static readonly ArtItem[] PlatformItems =
        {
            new ArtItem
            {
                label = "Normal Branch",
                assetPath = Root + "/Art/Platforms/Branch platform normal.png",
                consumerPath = Root + "/Prefabs/Platforms/Branch.prefab",
                consumerButton = "Branch Prefab",
                note = "Base branch sprite. Keep wood socket pivot & sprite bounds ratio aligned with PlatformGenerator.branchRoot.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Breakable Branch (Intact)",
                assetPath = Root + "/Art/Platforms/Branch platform weak.png",
                consumerButton = "PlatformGenerator",
                selectGenerator = true,
                note = "Assigned on PlatformGenerator in TreeClimb.unity (breakable intact visual).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Breakable Branch (Broken)",
                assetPath = Root + "/Art/Platforms/Branch platform broken.png",
                consumerButton = "PlatformGenerator",
                selectGenerator = true,
                note = "Assigned on PlatformGenerator in TreeClimb.unity (shown as branch breaks).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Moving Branch (Sketch)",
                assetPath = Root + "/Art/Platforms/moving platform sketch.png",
                consumerButton = "PlatformGenerator",
                selectGenerator = true,
                note = "Current moving-branch sketch sprite assigned on PlatformGenerator. Preserve pivot aligned with movingRoot.",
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
                selectGenerator = true,
                note = "Assigned to PlatformGenerator.springPowerupSprite in TreeClimb.unity.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Freeze Powerup",
                assetPath = Root + "/Art/Powerups/Freeze powerup.png",
                consumerButton = "PlatformGenerator",
                selectGenerator = true,
                note = "Assigned to PlatformGenerator.freezePowerupSprite in TreeClimb.unity.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Rocket Powerup",
                assetPath = Root + "/Art/Powerups/Rocket powerup.png",
                consumerButton = "PlatformGenerator",
                selectGenerator = true,
                note = "Assigned to PlatformGenerator.rocketPowerupSprite in TreeClimb.unity.",
                tag = AssetTag.Active
            }
        };

        static readonly ArtItem[] EnvironmentItems =
        {
            new ArtItem
            {
                label = "Tree Trunk Bark",
                assetPath = Root + "/Art/Environment/Forest/Bark.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Vertically tiling bark texture assigned in SceneryProfile (Bark tab in Scenery View).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Far Forest (Distant Woods)",
                assetPath = Root + "/Art/Environment/Forest/DistantWoods.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Far parallax forest layer in SceneryProfile (Forest tab).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Middle Forest (Trunks)",
                assetPath = Root + "/Art/Environment/Forest/ForestTrunks.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Middle parallax forest layer in SceneryProfile (Forest tab).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Near Forest (Canopy Fronds)",
                assetPath = Root + "/Art/Environment/Forest/CanopyFronds.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Near parallax foliage layer in SceneryProfile (Forest tab).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Distant Canopy Strip (Active)",
                assetPath = Root + "/Art/Environment/Canopy/testcanopy2.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Active horizon treetop strip referenced by Configuration/Environment/Test.asset.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Sky Clouds",
                assetPath = Root + "/Art/Environment/Sky/cloud day.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Cloud texture used by farClouds & nearClouds in SceneryProfile (Sky tab).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Canopy Alternative A (testcanopy)",
                assetPath = Root + "/Art/Environment/Canopy/testcanopy.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Unused alternative 2172x724 canopy strip. Keep as reference/alternative or remove with developer approval.",
                tag = AssetTag.AltUnused
            },
            new ArtItem
            {
                label = "Canopy Alternative B (Misty Forest)",
                assetPath = Root + "/Art/Environment/Canopy/Layered Misty Forest Canopy.png",
                consumerButton = "Active Scenery",
                selectActiveScenery = true,
                note = "Unused alternative 2172x724 canopy strip. Keep as reference/alternative or remove with developer approval.",
                tag = AssetTag.AltUnused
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
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Outlined Frame Sprite",
                assetPath = Root + "/Art/UI/Outlined.png",
                consumerPath = Root + "/Prefabs/UI/Secondary Button.prefab",
                consumerButton = "Secondary Button",
                note = "9-sliced outline frame used by Secondary Button.prefab and TreeClimb Interface.prefab.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Panel Surface Sprite",
                assetPath = Root + "/Art/UI/Surface.png",
                consumerPath = Root + "/Prefabs/UI/TreeClimb Interface.prefab",
                consumerButton = "Interface Prefab",
                note = "9-sliced panel background used by TreeClimb Interface.prefab.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Nunito Regular & ExtraBold Fonts",
                assetPath = Root + "/Art/UI/Nunito-ExtraBold.ttf",
                consumerPath = Root + "/Prefabs/UI/TreeClimb Interface.prefab",
                consumerButton = "Interface Prefab",
                note = "Active UI fonts (legacy UnityEngine.UI.Text — do not migrate to TextMeshPro without developer coordination).",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Numans Regular Font (Unused)",
                assetPath = Root + "/Art/UI/Numans-Regular.ttf",
                consumerPath = Root + "/Art/UI",
                consumerButton = "UI Folder",
                note = "Currently unused alternative font retained with its license.",
                tag = AssetTag.AltUnused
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
                note = "Shared particle sprite feeding Flecks.mat across all 12 VFX prefabs.",
                tag = AssetTag.Active
            },
            new ArtItem
            {
                label = "Gameplay & Death VFX Prefabs (12)",
                assetPath = Root + "/Prefabs/VFX",
                consumerButton = "ClimbFeedback",
                selectFeedback = true,
                note = "Landing, Splinters, Spring, Rocket, Slipstream, Frost, Stomp, Muzzle, plus 4 unscaled death prefabs (note: death slots on ClimbFeedback are currently unassigned in TreeClimb.unity).",
                tag = AssetTag.Active
            }
        };

        Vector2 scroll;
        int selectedCategory;
        string searchQuery = string.Empty;
        GUIStyle tagBadgeStyle;
        GUIStyle sectionHeaderStyle;

        [MenuItem("Tree Climb/Artist Tools", false, 20)]
        public static void Open()
        {
            var window = GetWindow<TreeClimbArtistToolsWindow>("Artist Tools");
            window.minSize = new Vector2(540, 480);
            window.Show();
        }

        [MenuItem("Tree Climb/Help/Artist Quick Start", false, 500)]
        public static void OpenArtistQuickStart()
        {
            var doc = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(QuickStartDocPath);
            if (doc != null)
            {
                Selection.activeObject = doc;
                EditorGUIUtility.PingObject(doc);
                AssetDatabase.OpenAsset(doc);
                return;
            }
            string fullPath = Path.GetFullPath(QuickStartDocPath);
            if (File.Exists(fullPath))
                EditorUtility.OpenWithDefaultApp(fullPath);
            else
                Debug.LogWarning("Artist Quick Start documentation not found at: " + QuickStartDocPath);
        }

        void EnsureStyles()
        {
            if (tagBadgeStyle == null)
            {
                tagBadgeStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }
            if (sectionHeaderStyle == null)
            {
                sectionHeaderStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 12
                };
            }
        }

        void OnGUI()
        {
            EnsureStyles();

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("TreeClimb — Artist Tools & Asset Hub", EditorStyles.largeLabel);
            EditorGUILayout.LabelField("Quick navigation, design tools, and safe artwork replacement targets.", EditorStyles.miniLabel);
            EditorGUILayout.Space(4);

            scroll = EditorGUILayout.BeginScrollView(scroll);

            DrawQuickAccessSection();
            EditorGUILayout.Space(8);
            DrawFolderShortcutsSection();
            EditorGUILayout.Space(8);
            DrawReplacementGuideSection();
            EditorGUILayout.Space(8);
            DrawSafetyReminder();

            EditorGUILayout.EndScrollView();
        }

        void DrawQuickAccessSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("1. Quick Access", sectionHeaderStyle);
            EditorGUILayout.Space(2);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Open TreeClimb Scene", "Opens Scenes/TreeClimb.unity (Ctrl+Shift+T)"), GUILayout.Height(26)))
                PrototypeSetup.CreateOrOpen();
            if (GUILayout.Button(new GUIContent("Scenery View", "Live preview and editing of Bark, Forest, Canopy, and Sky layers"), GUILayout.Height(26)))
                SceneryViewWindow.Open();
            if (GUILayout.Button(new GUIContent("Gameplay Designer", "Inspect or tune gameplay profiles (coordinate with developer before editing DefaultGameplay)"), GUILayout.Height(26)))
                GameplayDesignerWindow.Open();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(2);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Active Scenery Profile", "Selects the live SceneryProfile asset (Configuration/Environment/Test.asset)"), GUILayout.Height(24)))
                SelectActiveSceneryProfile();
            if (GUILayout.Button(new GUIContent("Active Gameplay Profile", "Selects Configuration/Gameplay/DefaultGameplay.asset"), GUILayout.Height(24)))
                PingAndSelect(DefaultGameplayPath);
            if (GUILayout.Button(new GUIContent("Artist Quick Start Guide", "Opens Documentation/ARTIST_QUICK_START.md"), GUILayout.Height(24)))
                OpenArtistQuickStart();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Bark artwork and profiles", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Bark settings")) SceneryViewWindow.OpenBark();
            if (GUILayout.Button("Base")) PingAndSelect(Root + "/Art/Environment/Forest/Bark.png");
            if (GUILayout.Button("Variations")) PingAndSelect(Root + "/Art/Environment/Bark/Variations");
            if (GUILayout.Button("Details")) PingAndSelect(Root + "/Art/Environment/Bark/Details");
            if (GUILayout.Button("Demos")) PingAndSelect(Root + "/Configuration/Environment");
            if (GUILayout.Button("Guide")) EditorUtility.OpenWithDefaultApp(Path.GetFullPath(Root + "/Documentation/BARK_ARTWORK_GUIDE.md"));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        void DrawFolderShortcutsSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("2. Project Folder Shortcuts", sectionHeaderStyle);
            EditorGUILayout.Space(2);

            EditorGUILayout.LabelField("Source Artwork (Art/)", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            FolderButton("Enemies Art", Root + "/Art/Enemies");
            FolderButton("Platforms Art", Root + "/Art/Platforms");
            FolderButton("Powerups Art", Root + "/Art/Powerups");
            FolderButton("Environment Art", Root + "/Art/Environment");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            FolderButton("UI Art & Fonts", Root + "/Art/UI");
            FolderButton("VFX Art", Root + "/Art/VFX");
            FolderButton("Shared / Placeholders", Root + "/Art/Shared");
            FolderButton("Shaders", Root + "/Shaders");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Prefabs & Configuration", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            FolderButton("Enemy Prefabs", Root + "/Prefabs/Enemies");
            FolderButton("Platform Prefab", Root + "/Prefabs/Platforms");
            FolderButton("UI Prefabs", Root + "/Prefabs/UI");
            FolderButton("VFX Prefabs", Root + "/Prefabs/VFX");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            FolderButton("Environment Profiles", Root + "/Configuration/Environment");
            FolderButton("Gameplay Profiles", Root + "/Configuration/Gameplay");
            FolderButton("Legacy Presets", Root + "/Configuration/LegacyPresets");
            FolderButton("Scenes", Root + "/Scenes");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        void DrawReplacementGuideSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("3. Replaceable Artwork & Targets", sectionHeaderStyle);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Filter:", GUILayout.Width(38));
            searchQuery = EditorGUILayout.TextField(searchQuery);
            if (!string.IsNullOrEmpty(searchQuery) && GUILayout.Button("Clear", GUILayout.Width(48)))
                searchQuery = string.Empty;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(2);
            selectedCategory = GUILayout.SelectionGrid(selectedCategory, CategoryNames, 4);
            EditorGUILayout.Space(4);

            if (selectedCategory == 0 || selectedCategory == 1) DrawCategory("Player & Shared Dependencies", PlayerItems);
            if (selectedCategory == 0 || selectedCategory == 2) DrawCategory("Enemies (Caterpillar / Bee / Wasp / Projectile)", EnemyItems);
            if (selectedCategory == 0 || selectedCategory == 3) DrawCategory("Platforms & Branches", PlatformItems);
            if (selectedCategory == 0 || selectedCategory == 4) DrawCategory("Powerups", PowerupItems);
            if (selectedCategory == 0 || selectedCategory == 5) DrawCategory("Environment (Trunk / Forest / Canopy / Sky)", EnvironmentItems);
            if (selectedCategory == 0 || selectedCategory == 6) DrawCategory("UI & Fonts", UiItems);
            if (selectedCategory == 0 || selectedCategory == 7) DrawCategory("Visual Effects (VFX)", VfxItems);

            EditorGUILayout.EndVertical();
        }

        void DrawCategory(string title, ArtItem[] items)
        {
            bool headerDrawn = false;
            string q = string.IsNullOrEmpty(searchQuery) ? null : searchQuery.Trim();

            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (q != null &&
                    item.label.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.assetPath.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.note.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                if (!headerDrawn)
                {
                    EditorGUILayout.Space(4);
                    EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
                    headerDrawn = true;
                }

                DrawArtRow(item);
            }
        }

        void DrawArtRow(ArtItem item)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(item.assetPath);

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);

            // Thumbnail preview
            Rect thumbRect = GUILayoutUtility.GetRect(44, 44, GUILayout.Width(44), GUILayout.Height(44));
            Texture preview = asset as Texture2D;
            if (preview == null && asset != null)
                preview = AssetPreview.GetAssetPreview(asset) ?? AssetPreview.GetMiniThumbnail(asset);
            if (preview != null)
                GUI.DrawTexture(thumbRect, preview, ScaleMode.ScaleToFit);
            else
                EditorGUI.DrawRect(thumbRect, new Color(0.18f, 0.18f, 0.18f, 0.5f));

            // Details column
            EditorGUILayout.BeginVertical();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(item.label, EditorStyles.boldLabel);
            DrawTagBadge(item.tag);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.LabelField(item.assetPath, EditorStyles.miniLabel);
            EditorGUILayout.LabelField(item.note, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndVertical();

            // Action buttons
            EditorGUILayout.BeginVertical(GUILayout.Width(122));
            using (new EditorGUI.DisabledScope(asset == null))
            {
                if (GUILayout.Button("Select Asset", GUILayout.Height(20)))
                    PingAndSelect(item.assetPath);
            }
            if (!string.IsNullOrEmpty(item.consumerButton) && GUILayout.Button(item.consumerButton, GUILayout.Height(20)))
            {
                if (item.selectGenerator) SelectSceneComponent<PlatformGenerator>("PlatformGenerator");
                else if (item.selectPlayer) SelectPlayerVisual();
                else if (item.selectFeedback) SelectSceneComponent<ClimbFeedback>("ClimbFeedback");
                else if (item.selectActiveScenery) SelectActiveSceneryProfile();
                else if (!string.IsNullOrEmpty(item.consumerPath)) PingAndSelect(item.consumerPath);
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndHorizontal();
        }

        void DrawTagBadge(AssetTag tag)
        {
            Color prev = GUI.color;
            string text;
            switch (tag)
            {
                case AssetTag.Active:
                    GUI.color = new Color(0.55f, 0.92f, 0.62f);
                    text = "[ACTIVE]";
                    break;
                case AssetTag.Placeholder:
                    GUI.color = new Color(1f, 0.82f, 0.42f);
                    text = "[PLACEHOLDER]";
                    break;
                case AssetTag.AltUnused:
                    GUI.color = new Color(0.70f, 0.78f, 0.92f);
                    text = "[ALT / UNUSED]";
                    break;
                default:
                    GUI.color = new Color(0.85f, 0.65f, 0.95f);
                    text = "[TECHNICAL]";
                    break;
            }
            GUILayout.Label(text, tagBadgeStyle, GUILayout.Width(96));
            GUI.color = prev;
        }

        void DrawSafetyReminder()
        {
            EditorGUILayout.HelpBox(
                "Artist Safety Guidelines:\n" +
                "• Preserve sprite bounds.size, Pixels Per Unit, and normalized pivot when replacing platform, enemy, or powerup art so gameplay jump reach and hitboxes stay unchanged.\n" +
                "• Always move or rename assets inside Unity (never break .meta files).\n" +
                "• Coordinate with a developer before editing Configuration/Gameplay/DefaultGameplay.asset, Scripts/, Shaders/, or collider sizes.",
                MessageType.Info);
        }

        static void FolderButton(string label, string path)
        {
            if (GUILayout.Button(new GUIContent(label, path), GUILayout.Height(22)))
                PingAndSelect(path);
        }

        static void PingAndSelect(string assetPath)
        {
            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
            if (obj == null)
            {
                Debug.LogWarning("Asset not found at path: " + assetPath);
                return;
            }
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
            ProjectWindowUtil.ShowCreatedAsset(obj);
        }

        static void SelectActiveSceneryProfile()
        {
            var env = FindFirstObjectByType<ClimbEnvironment>();
            if (env != null && env.sceneryProfile != null)
            {
                Selection.activeObject = env.sceneryProfile;
                EditorGUIUtility.PingObject(env.sceneryProfile);
                return;
            }
            PingAndSelect(DefaultSceneryPath);
        }

        static void SelectPlayerVisual()
        {
            var player = FindFirstObjectByType<PlayerController>();
            if (player != null)
            {
                var sr = player.GetComponentInChildren<SpriteRenderer>();
                var target = sr != null ? sr.gameObject : player.gameObject;
                Selection.activeObject = target;
                EditorGUIUtility.PingObject(target);
                return;
            }
            EditorUtility.DisplayDialog("TreeClimb Scene Not Open", "Open TreeClimb.unity first (click 'Open TreeClimb Scene') to select the Player in the Hierarchy.", "OK");
        }

        static void SelectSceneComponent<T>(string displayName) where T : Component
        {
            var comp = FindFirstObjectByType<T>();
            if (comp != null)
            {
                Selection.activeObject = comp.gameObject;
                EditorGUIUtility.PingObject(comp.gameObject);
                return;
            }
            EditorUtility.DisplayDialog("TreeClimb Scene Not Open", $"Open TreeClimb.unity first (click 'Open TreeClimb Scene') to select {displayName} in the Hierarchy.", "OK");
        }
    }
}
