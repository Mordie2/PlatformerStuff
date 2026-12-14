using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public static class ClimbAgentProfileAssets
    {
        public const string AgentFolder = "Assets/Prototypes/TreeClimb/Playtesting/Agents";
        public const string DefaultGameplayPath = "Packages/com.treeclimb.runtime/Runtime/Configuration/Gameplay/DefaultGameplay.asset";

        [MenuItem("Tree Climb/Setup & Migration/Create Default Agent Profiles", false, 260)]
        public static void EnsureDefaultAssetsMenu()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog(
                "Create Default Agent Profiles",
                $"Creates any missing default playtest agent profile assets under:\n{AgentFolder}\n\nExisting profiles will not be overwritten. Continue?",
                "Create Missing", "Cancel"))
                return;
            var created = EnsureDefaultAssets(false);
            Debug.Log($"TreeClimb Agent Profiles verified under {AgentFolder} (created/updated: {created.Count}).");
        }

        public static List<ClimbAgentProfile> EnsureDefaultAssets(bool overwriteExisting = false)
        {
            EnsureFolder(AgentFolder);
            var list = new List<ClimbAgentProfile>();
            var kinds = (AgentPresetKind[])Enum.GetValues(typeof(AgentPresetKind));
            for (int i = 0; i < kinds.Length; i++)
            {
                var k = kinds[i];
                string path = $"{AgentFolder}/{k}.asset";
                var existing = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>(path);
                if (existing == null)
                {
                    var asset = ScriptableObject.CreateInstance<ClimbAgentProfile>();
                    asset.ApplyPreset(k);
                    AssetDatabase.CreateAsset(asset, path);
                    list.Add(asset);
                }
                else
                {
                    if (overwriteExisting)
                    {
                        existing.ApplyPreset(k);
                        EditorUtility.SetDirty(existing);
                    }
                    list.Add(existing);
                }
            }
            AssetDatabase.SaveAssets();
            return list;
        }

        public static List<ClimbAgentProfile> LoadAllProjectProfiles()
        {
            var guids = AssetDatabase.FindAssets("t:ClimbAgentProfile", new[] { "Assets/Prototypes/TreeClimb" });
            var list = new List<ClimbAgentProfile>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>(p);
                if (asset != null) list.Add(asset);
            }
            return list;
        }

        public static List<GameplayProfile> LoadAllGameplayProfiles()
        {
            var guids = AssetDatabase.FindAssets("t:GameplayProfile", new[] { "Packages/com.treeclimb.runtime/Runtime", "Assets/Prototypes/TreeClimb" });
            var list = new List<GameplayProfile>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<GameplayProfile>(p);
                if (asset != null) list.Add(asset);
            }
            return list;
        }

        static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
