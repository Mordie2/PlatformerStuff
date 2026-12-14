using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Section = SceneryViewWindow.Section;

namespace TreeClimb.Editor
{
    public sealed partial class TreeClimbArtistToolsWindow
    {
        enum Group { All, Player, Enemies, Platforms, Powerups, Collectibles, Bark, Forest, Canopy, Sky, UI, VFX }
        static readonly string[] Groups = { "All artwork", "Player", "Enemies", "Platforms", "Powerups", "Collectibles",
            "Tree bark", "Forest", "Canopy", "Sky & clouds", "UI & fonts", "VFX" };
        static readonly Group[] EnvironmentGroups = { Group.Bark, Group.Forest, Group.Canopy, Group.Sky };
        static Section TabFor(Group group) => group switch
        {
            Group.Forest => Section.Forest,
            Group.Canopy => Section.Canopy,
            Group.Sky => Section.Sky,
            _ => Section.Bark
        };

        const string VariationFolder = Root + "/Art/Environment/Bark/Variations";
        const string DetailFolder = Root + "/Art/Environment/Bark/Details";
        static readonly string[] BarkGroups = { "Base bark", "Bark variations", "Bark details" };
        static readonly string[] BarkTips =
        {
            "Set the fallback tile and palette under Base Appearance.",
            "Use vertical grain with seamless edges on both axes. Match the 512 × 1024 scale. Use linear masks for Grayscale or sRGB for Full Color.",
            "Use soft alpha edges on 128–256 px PNGs. Start around 0.6–1.2 units wide and check how the tint interacts with the palette."
        };

        sealed class Card
        {
            public Group group;
            public int barkGroup;
            public Object asset, target;
            public string path, label, action, note, status, type, info, search;
            public bool assigned, missing, placeholder;
        }

        readonly List<Card> cards = new List<Card>();
        readonly List<string> environmentFiles = new List<string>(), emitters = new List<string>();
        readonly HashSet<string> expanded = new HashSet<string>();
        [SerializeField] Group category;
        [SerializeField] string searchQuery = "";

        static void Discover(string folder, string type, List<string> results)
        {
            results.Clear();
            if (!AssetDatabase.IsValidFolder(folder)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:" + type, new[] { folder }))
                results.Add(AssetDatabase.GUIDToAssetPath(guid));
            results.Sort(StringComparer.OrdinalIgnoreCase);
        }

        void DiscoverArtwork()
        {
            Discover(Root + "/Art/Environment", "Texture2D", environmentFiles);
            Discover(Root + "/Prefabs/VFX", "Prefab", emitters);
        }

        void BuildCatalogue()
        {
            cards.Clear();
            using var fields = generator ? new SerializedObject(generator) : null;
            Curated(PlayerItems, Group.Player);
            Curated(EnemyItems, Group.Enemies);
            Curated(PlatformItems, Group.Platforms);
            Curated(PowerupItems, Group.Powerups);
            Curated(UiItems, Group.UI);
            Curated(VfxItems, Group.VFX);
            BuildEnvironment();
            var effects = new HashSet<string>();
            if (feedback)
            {
                using var settings = new SerializedObject(feedback);
                var property = settings.GetIterator();
                while (property.NextVisible(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference &&
                        property.objectReferenceValue is ParticleSystem emitter)
                        effects.Add(AssetDatabase.GetAssetPath(emitter));
            }
            foreach (var path in emitters)
            {
                bool assigned = effects.Contains(path);
                Add(Group.VFX, path, Path.GetFileNameWithoutExtension(path), "Edit the emitter prefab. Check particle colour and size before changing its shared material.",
                    feedback ? feedback.gameObject : null, "ClimbFeedback", assigned ? "Assigned to ClimbFeedback" : feedback ? "Not in feedback slots" : "Emitter prefab", assigned);
            }

            void Curated(ArtItem[] items, Group group)
            {
                foreach (var item in items)
                {
                    Object target = Asset(item.consumerPath);
                    string path = item.assetPath;
                    string action = item.consumerButton;
                    string status = "";
                    bool assigned = false;
                    if (item.spriteField != null || item.selectPlayer)
                    {
                        var owner = item.selectPlayer ? (Component)playerArt : generator;
                        if (owner)
                        {
                            var sprite = item.selectPlayer ? playerArt.sprite :
                                fields.FindProperty(item.spriteField)?.objectReferenceValue as Sprite;
                            path = sprite ? AssetDatabase.GetAssetPath(sprite) : null;
                            assigned = sprite;
                            status = item.selectPlayer ? "Player sprite" : ObjectNames.NicifyVariableName(item.spriteField);
                            target = owner.gameObject;
                            action = item.selectPlayer ? "Select Player" : "Generator";
                        }
                        else status = "Source artwork";
                    }
                    else if (group == Group.Enemies)
                    {
                        if (generator)
                        {
                            Component active = item.consumerPath switch
                            {
                                Root + "/Prefabs/Enemies/StaticEnemy.prefab" => generator.staticEnemyPrefab,
                                Root + "/Prefabs/Enemies/MovingEnemy.prefab" => generator.movingEnemyPrefab,
                                Root + "/Prefabs/Enemies/ShootingEnemy.prefab" => generator.shootingEnemyPrefab,
                                _ => generator.enemyProjectilePrefab
                            };
                            target = active ? active.gameObject : null;
                        }
                        action = "Prefab";
                        if (target is GameObject prefab)
                        {
                            var visual = prefab.GetComponentInChildren<SpriteRenderer>(true);
                            path = visual && visual.sprite ? AssetDatabase.GetAssetPath(visual.sprite) : null;
                            assigned = !string.IsNullOrEmpty(path);
                            status = prefab.name + " prefab";
                        }
                        else status = "Missing prefab";
                    }
                    else if (target && !AssetDatabase.IsValidFolder(item.consumerPath))
                    {
                        assigned = AssetDatabase.GetDependencies(item.consumerPath).Contains(path);
                        status = assigned ? "Used by " + target.name : "Source artwork";
                    }
                    if (assigned && !status.StartsWith("Used by")) status = "Assigned · " + status;
                    if (group == Group.UI && target is GameObject) action = "Prefab";
                    if (!assigned && item.tag == AssetTag.Alternative) status = "Alternative";
                    if (item.tag == AssetTag.Technical) status = "Technical  " + status;
                    Add(group, path, item.label, item.note, target, action, status, assigned,
                        item.tag == AssetTag.Placeholder && path == item.assetPath);
                }
            }
        }

        void BuildEnvironment()
        {
            var profile = Scenery;
            var b = profile ? profile.barkVariation : null;
            var atmosphere = profile ? profile.atmosphere : null;
            Object target = profile ? (Object)profile : environment;
            string action = profile ? "Profile" : "Environment";
            var seen = new HashSet<(string, int)>();

            void Artwork(Texture2D texture, Group group, string label, string note, int sub = 0, string state = null)
            {
                if (!texture && !environment) return;
                string path = texture ? AssetDatabase.GetAssetPath(texture) : null;
                seen.Add((path, sub));
                Add(group, path, label, note, target, action, state ?? "Assigned", texture, Study(path), sub);
            }

            Artwork(BaseBark, Group.Bark, "Base bark", BarkTips[0]);
            void Entries(BarkArtwork[] entries, int sub, bool enabled)
            {
                if (entries == null) return;
                foreach (var item in entries)
                {
                    if (item == null) continue;
                    string state = !item.enabled ? "Entry disabled" : !item.Valid ? "Invalid entry" : "Entry enabled";
                    string label = item.displayName;
                    if (string.IsNullOrWhiteSpace(label) || label == "New artwork")
                        label = item.texture ? ArtworkName(item.texture.name) : "Empty slot";
                    Artwork(item.texture, Group.Bark, label, "",
                        sub, $"Assigned · {state} · Weight {item.weight:0.##}" + (enabled ? "" : " · Feature off"));
                }
            }
            Entries(b?.tiles, 1, b?.enabled == true);
            Entries(b?.overlays, 2, b?.details == true);

            if (environment)
            {
                Artwork(profile ? profile.farForest : environment.farForest, Group.Forest, "Far forest", "Set the distant woods in Forest > Far.");
                Artwork(profile ? profile.middleForest : environment.middleForest, Group.Forest, "Middle forest", "Set the trunks in Forest > Middle.");
                Artwork(profile ? profile.nearForest : environment.nearForest, Group.Forest, "Near forest", "Set the foliage in Forest > Near.");
                if (atmosphere != null)
                {
                    void Layer(Texture2D tex, Group group, string label, bool on)
                    {
                        if (tex || on) Artwork(tex, group, label, "Assign the layer in Sky > " + label + ".",
                            0, on ? "Assigned" : "Assigned · Layer disabled");
                    }
                    Layer(atmosphere.distantCanopy?.texture, Group.Canopy, "Distant Canopy", atmosphere.distantCanopy?.enabled == true);
                    Layer(atmosphere.farClouds?.texture, Group.Sky, "Far Clouds", atmosphere.farClouds?.enabled == true);
                    Layer(atmosphere.nearClouds?.texture, Group.Sky, "Near Clouds", atmosphere.nearClouds?.enabled == true);
                }
            }

            foreach (var path in environmentFiles)
            {
                int sub = path.StartsWith(VariationFolder + "/") ? 1 : path.StartsWith(DetailFolder + "/") ? 2 : 0;
                if (seen.Contains((path, sub))) continue;
                var group = sub > 0 || path.EndsWith("/Forest/Bark.png") || path.Contains("/Bark/") ? Group.Bark :
                    path.Contains("/Canopy/") ? Group.Canopy : path.Contains("/Sky/") ? Group.Sky : Group.Forest;
                Add(group, path, ArtworkName(Path.GetFileNameWithoutExtension(path)), "", target, action,
                    !environment ? "Library" : group == Group.Bark ? "Not assigned in this group" : "Alternative",
                    false, Study(path), sub);
            }
        }

        static string ArtworkName(string name) =>
            ObjectNames.NicifyVariableName(name.Replace("BarkDetail_", "").Replace("Bark_", "").Replace('_', ' '));

        // Only identify documented studies, never every file dropped into these folders.
        static bool Study(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (!path.StartsWith(VariationFolder + "/") && !path.StartsWith(DetailFolder + "/")) return false;
            return Path.GetFileNameWithoutExtension(path) is "Bark_Standard" or "Bark_FineGrain" or "Bark_Rough" or
                "Bark_Knotty" or "Bark_Aged" or "BarkDetail_Knot_Small" or "BarkDetail_Knot_Large" or
                "BarkDetail_Knot_Elongated" or "BarkDetail_Crack" or "BarkDetail_Scar" or "BarkDetail_Cavity" or
                "BarkDetail_Moss" or "BarkDetail_Lichen";
        }

        void Add(Group group, string path, string label, string note, Object target, string action, string state,
            bool assigned, bool placeholder = false, int sub = 0)
        {
            var asset = Asset(path);
            string type = asset ? asset.GetType().Name : "Missing";
            string info = "";
            if (asset is Texture2D texture && AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                bool sprite = importer.textureType == TextureImporterType.Sprite;
                type = (sprite ? "Sprite" : "Texture") + $"   {texture.width} × {texture.height}";
                var android = importer.GetPlatformTextureSettings("Android");
                string compression = android.overridden ? android.format.ToString() : importer.textureCompression.ToString();
                info = $"{(importer.DoesSourceTextureHaveAlpha() ? "Source alpha" : "No source alpha")}   ·   {texture.wrapMode}   ·   {texture.filterMode}   ·   Android {compression}";
                if (sprite) info += $"   ·   {importer.spritePixelsPerUnit:0.##} PPU";
            }
            if (!asset && state != "Missing prefab") state = "Missing reference";
            if (placeholder && asset) state = "Placeholder · " + state;
            cards.Add(new Card
            {
                group = group, barkGroup = sub, asset = asset, target = target, path = path, label = label,
                action = action, note = note, status = state, type = type, info = info, assigned = assigned && asset,
                missing = !asset || state == "Missing prefab", placeholder = placeholder && asset,
                search = $"{Groups[(int)group]} {label} {path} {type} {state} {note} {(group == Group.Bark ? BarkGroups[sub] : "")}"
            });
        }

        void Browse(Group group)
        {
            category = group;
            searchQuery = "";
            Go(Page.Artwork);
        }

        void ArtworkBrowser()
        {
            Title("Artwork browser");
            using (new EditorGUILayout.HorizontalScope())
            {
                searchQuery = EditorGUILayout.TextField(searchQuery, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("Clear", EditorStyles.miniButton, GUILayout.Width(52))) searchQuery = "";
            }
            GUILayout.Label("Search by name, category, type or status", caption);
            category = (Group)GUILayout.SelectionGrid((int)category, Groups,
                Available >= 680 ? 6 : Available >= 430 ? 4 : Available >= 320 ? 3 : 2);
            string query = searchQuery.Trim();
            bool found = false;
            for (int i = 1; i < Groups.Length; i++)
                if (category == Group.All || category == (Group)i)
                    found |= DrawGroup((Group)i, query);
            if (!found)
                EditorGUILayout.HelpBox("No matches here. Clear the search or choose All artwork.", MessageType.Info);
        }

        bool DrawGroup(Group group, string query)
        {
            if (group == Group.Collectibles)
            {
                var names = Gameplay ? Gameplay.rewards?.collectibles?.collectibles : null;
                string list = names == null ? "" : string.Join(", ", names);
                if (("Collectibles rewards " + list).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) return false;
                Title("Collectibles");
                GUILayout.Label("Rewards are stored as names in the gameplay profile. They have no dedicated sprite slots.", EditorStyles.wordWrappedLabel);
                if (list.Length > 0) GUILayout.Label(list, caption);
                Link("Gameplay profile", Gameplay);
                return true;
            }

            var matches = cards.Where(c => c.group == group && c.search.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (matches.Length == 0) return false;
            if (page == Page.Artwork)
            {
                Title(Groups[(int)group]);
                if (EnvironmentGroups.Contains(group))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Designer(TabFor(group));
                        if (group == Group.Bark && GUILayout.Button("Bark demos", GUILayout.Height(25))) Go(Page.Bark);
                        if (group == Group.Canopy) Designer(Section.Sky, "Edit artwork in Sky");
                    }
                }
                if (group == Group.Platforms || group == Group.Powerups || group == Group.Enemies || group == Group.Player)
                    GUILayout.Label("Preserve pivot, pixels per unit, sprite bounds and visual offsets. Keep colliders unchanged. Replace the image in place with its .meta intact or assign a new sprite.", caption);
                if (group == Group.Platforms)
                    Link("Branch prefab", generator ? generator.platformPrefab : Asset(PlatformItems[0].consumerPath));
                if (group == Group.VFX)
                    Link("ClimbFeedback", feedback ? feedback.gameObject : null);
            }

            if (group != Group.Bark) Grid(matches.Length, 323, 3, i => DrawCard(matches[i]));
            else for (int sub = 0; sub < BarkGroups.Length; sub++)
            {
                var items = matches.Where(c => c.barkGroup == sub).ToArray();
                if (items.Length == 0) continue;
                GUILayout.Space(6);
                GUILayout.Label(BarkGroups[sub], strong);
                GUILayout.Label(new GUIContent(BarkTips[sub], "Relative weight compares an entry with its neighbours. Blend distance is the world height used to crossfade between textures."), caption);
                Grid(items.Length, 290, 4, i => DrawCard(items[i]));
            }
            return true;
        }

        void DrawCard(Card card)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Thumbnail(card.asset, card.group == Group.Bark ? 84 : 62);
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Label(new GUIContent(card.label, card.path), strong);
                        string name = Path.GetFileName(card.path);
                        if (!string.IsNullOrEmpty(name)) GUILayout.Label(name, caption);
                        GUILayout.Label(card.type, caption);
                        if (!string.IsNullOrEmpty(card.status)) GUILayout.Label(card.status, caption);
                    }
                }
                if (!string.IsNullOrEmpty(card.note)) GUILayout.Label(card.note, EditorStyles.wordWrappedLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    Link("Select", card.asset);
                    using (new EditorGUI.DisabledScope(!card.asset))
                        if (GUILayout.Button("Ping", GUILayout.Height(22), GUILayout.Width(42))) EditorGUIUtility.PingObject(card.asset);
                    Link("Folder", string.IsNullOrEmpty(card.path) ? null : Asset(Path.GetDirectoryName(card.path)?.Replace('\\','/')));
                    if (!string.IsNullOrEmpty(card.action))
                        Link(card.action == "ClimbFeedback" ? "Feedback" : card.action == "Select Player" ? "Player" :
                            card.action.EndsWith(" Prefab") ? "Prefab" : card.action == "Flecks Material" ? "Material" : card.action,
                            card.target, card.action);
                }
                string id = $"{card.group}/{card.barkGroup}/{card.path}/{card.label}";
                bool open = expanded.Contains(id);
                bool next = EditorGUILayout.Foldout(open, "Location and import", true);
                if (next != open)
                {
                    if (next) expanded.Add(id);
                    else expanded.Remove(id);
                }
                if (next)
                {
                    GUILayout.Label(card.path ?? "No file assigned", caption);
                    if (card.info.Length > 0) GUILayout.Label(card.info, caption);
                }
            }
        }

        static void Thumbnail(Object asset, float size)
        {
            var rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            if (Event.current.type != EventType.Repaint || !asset) return;
            if (asset is Texture2D texture)
            {
                float scale = Mathf.Min(size / texture.width, size / texture.height);
                var fit = new Rect(Vector2.zero, new Vector2(texture.width, texture.height) * scale) { center = rect.center };
                EditorGUI.DrawTextureTransparent(fit, texture, ScaleMode.StretchToFill);
            }
            else
            {
                var preview = AssetPreview.GetMiniThumbnail(asset);
                if (preview) GUI.DrawTexture(rect, preview, ScaleMode.ScaleToFit);
            }
        }
    }
}
