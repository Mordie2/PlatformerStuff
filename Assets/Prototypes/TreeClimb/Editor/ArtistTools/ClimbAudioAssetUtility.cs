using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace TreeClimb.Editor
{
    /// <summary>
    /// Editor utilities for creating and locating TreeClimb audio assets, generating the native
    /// Unity AudioMixer with exposed parameters, managing ClimbAudioProfile assets, importing
    /// external audio files safely, and wiring the scene AudioController and AudioListener.
    /// </summary>
    public static class ClimbAudioAssetUtility
    {
        public const string TreeClimbRoot = "Assets/Prototypes/TreeClimb";
        public const string AudioRootFolder = TreeClimbRoot + "/Audio";
        public const string MixerFolder = "Packages/com.treeclimb.runtime/Runtime/Audio/Mixers";
        public const string DefaultMixerPath = MixerFolder + "/TreeClimbAudioMixer.mixer";
        public const string ProfileFolder = TreeClimbRoot + "/Configuration/Audio";
        public const string DefaultProfilePath = "Packages/com.treeclimb.runtime/Runtime/Configuration/Audio/DefaultAudioProfile.asset";
        public const string AudioGuidePath = TreeClimbRoot + "/Documentation/AUDIO_GUIDE.md";

        static readonly HashSet<string> SupportedAudioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".wav",
            ".ogg",
            ".mp3",
            ".aif",
            ".aiff",
            ".flac"
        };


        // --- Directory Helpers ---

        public static void EnsureAssetFolderExists(string assetFolderPath)
        {
            if (string.IsNullOrEmpty(assetFolderPath) || AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string normalized = assetFolderPath.Replace('\\', '/').TrimEnd('/');
            string[] parts = normalized.Split('/');

            if (parts.Length == 0)
            {
                return;
            }

            string current = parts[0];

            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];

                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        public static string GetCategoryAudioFolder(ClimbAudioCategory category)
        {
            return AudioRootFolder + "/" + ClimbAudioMath.GetAudioImportSubfolder(category);
        }

        public static void EnsureAndLocateAudioFolder(ClimbAudioCategory? category = null)
        {
            string targetFolder = category.HasValue
                ? GetCategoryAudioFolder(category.Value)
                : AudioRootFolder;

            EnsureAssetFolderExists(targetFolder);
            AssetDatabase.Refresh();

            UnityEngine.Object folderAsset = AssetDatabase.LoadMainAssetAtPath(targetFolder);

            if (folderAsset != null)
            {
                Selection.activeObject = folderAsset;
                EditorGUIUtility.PingObject(folderAsset);
            }
        }


        // --- Native Unity AudioMixer Generation ---

        public static AudioMixer EnsureDefaultAudioMixer()
        {
            AudioMixer existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(DefaultMixerPath);

            if (existing != null)
            {
                return existing;
            }

            EnsureAssetFolderExists(MixerFolder);

            Type controllerType = typeof(EditorWindow).Assembly.GetType("UnityEditor.Audio.AudioMixerController");

            if (controllerType == null)
            {
                Debug.LogError("ClimbAudioAssetUtility: Could not resolve UnityEditor.Audio.AudioMixerController.");
                return null;
            }

            MethodInfo createAtPath = controllerType.GetMethod(
                "CreateMixerControllerAtPath",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
            );

            if (createAtPath == null)
            {
                Debug.LogError("ClimbAudioAssetUtility: CreateMixerControllerAtPath not found on AudioMixerController.");
                return null;
            }

            object mixerController = createAtPath.Invoke(null, new object[] { DefaultMixerPath });

            if (mixerController == null)
            {
                Debug.LogError("ClimbAudioAssetUtility: Failed to create AudioMixerController at " + DefaultMixerPath);
                return null;
            }

            BuildMixerHierarchyAndExposedParameters(controllerType, mixerController);

            EditorUtility.SetDirty((UnityEngine.Object)mixerController);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return AssetDatabase.LoadAssetAtPath<AudioMixer>(DefaultMixerPath);
        }

        static void BuildMixerHierarchyAndExposedParameters(Type controllerType, object mixerController)
        {
            PropertyInfo masterGroupProp = controllerType.GetProperty(
                "masterGroup",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );
            MethodInfo createNewGroup = controllerType.GetMethod(
                "CreateNewGroup",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );
            MethodInfo addChildToParent = controllerType.GetMethod(
                "AddChildToParent",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );
            PropertyInfo startSnapshotProp = controllerType.GetProperty(
                "startSnapshot",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );

            object masterGroup = masterGroupProp != null ? masterGroupProp.GetValue(mixerController) : null;
            object startSnapshot = startSnapshotProp != null ? startSnapshotProp.GetValue(mixerController) : null;

            if (masterGroup == null || createNewGroup == null || addChildToParent == null)
            {
                Debug.LogError("ClimbAudioAssetUtility: Missing reflection members to build AudioMixer hierarchy.");
                return;
            }

            object sfxGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, masterGroup, "SFX");
            object playerGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, sfxGroup, "Player");
            object platformsGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, sfxGroup, "Platforms");
            object enemiesGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, sfxGroup, "Enemies");
            object powerupsGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, sfxGroup, "Powerups");
            object deathGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, sfxGroup, "Death & Cinematics");
            object uiGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, masterGroup, "UI");
            object ambienceGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, masterGroup, "Ambience");
            object musicGroup = CreateChildGroup(mixerController, createNewGroup, addChildToParent, masterGroup, "Music");

            var groupsByCategory = new Dictionary<ClimbAudioCategory, object>
            {
                { ClimbAudioCategory.Master, masterGroup },
                { ClimbAudioCategory.SFX, sfxGroup },
                { ClimbAudioCategory.Player, playerGroup },
                { ClimbAudioCategory.Platforms, platformsGroup },
                { ClimbAudioCategory.Enemies, enemiesGroup },
                { ClimbAudioCategory.Powerups, powerupsGroup },
                { ClimbAudioCategory.DeathAndCinematics, deathGroup },
                { ClimbAudioCategory.UI, uiGroup },
                { ClimbAudioCategory.Ambience, ambienceGroup },
                { ClimbAudioCategory.Music, musicGroup }
            };

            ExposeAndInitializeGroupVolumes(controllerType, mixerController, startSnapshot, groupsByCategory);
        }

        static object CreateChildGroup(
            object mixerController,
            MethodInfo createNewGroup,
            MethodInfo addChildToParent,
            object parentGroup,
            string name)
        {
            object group = createNewGroup.Invoke(mixerController, new object[] { name, false });

            if (group != null && parentGroup != null)
            {
                addChildToParent.Invoke(mixerController, new object[] { group, parentGroup });
            }

            return group;
        }

        static void ExposeAndInitializeGroupVolumes(
            Type controllerType,
            object mixerController,
            object startSnapshot,
            Dictionary<ClimbAudioCategory, object> groupsByCategory)
        {
            Type exposedParamType = typeof(EditorWindow).Assembly.GetType("UnityEditor.Audio.ExposedAudioParameter");
            PropertyInfo exposedParamsProp = controllerType.GetProperty(
                "exposedParameters",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );
            MethodInfo onSubAssetChanged = controllerType.GetMethod(
                "OnSubAssetChanged",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );

            if (exposedParamType == null || exposedParamsProp == null)
            {
                Debug.LogWarning("ClimbAudioAssetUtility: Could not resolve ExposedAudioParameter reflection API.");
                return;
            }

            Array exposedArray = Array.CreateInstance(exposedParamType, groupsByCategory.Count);
            FieldInfo guidField = exposedParamType.GetField("guid", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo nameField = exposedParamType.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            int writeIndex = 0;

            foreach (KeyValuePair<ClimbAudioCategory, object> kvp in groupsByCategory)
            {
                ClimbAudioCategory category = kvp.Key;
                object group = kvp.Value;

                if (group == null)
                {
                    continue;
                }

                Type groupType = group.GetType();
                MethodInfo getVolumeGuid = groupType.GetMethod(
                    "GetGUIDForVolume",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                );
                MethodInfo setValueForVolume = groupType.GetMethod(
                    "SetValueForVolume",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                );

                if (getVolumeGuid == null)
                {
                    continue;
                }

                object volumeGuid = getVolumeGuid.Invoke(group, null);
                string exposedName = ClimbAudioMath.GetExposedVolumeParameter(category);

                object exposedEntry = Activator.CreateInstance(exposedParamType);

                if (guidField != null)
                {
                    guidField.SetValue(exposedEntry, volumeGuid);
                }

                if (nameField != null)
                {
                    nameField.SetValue(exposedEntry, exposedName);
                }

                exposedArray.SetValue(exposedEntry, writeIndex);
                writeIndex++;

                if (setValueForVolume != null && startSnapshot != null)
                {
                    float defaultUserGain = category == ClimbAudioCategory.Master ? -2f : 0f;
                    float initialMixerDb = defaultUserGain + ClimbAudioMath.GetMixerMakeupDb(category);
                    setValueForVolume.Invoke(group, new object[] { mixerController, startSnapshot, initialMixerDb });
                }
            }

            if (writeIndex == exposedArray.Length)
            {
                exposedParamsProp.SetValue(mixerController, exposedArray);
            }

            if (onSubAssetChanged != null)
            {
                onSubAssetChanged.Invoke(mixerController, null);
            }
        }


        // --- Audio Profile Management ---

        public static ClimbAudioProfile EnsureDefaultAudioProfile()
        {
            ClimbAudioProfile existing = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(DefaultProfilePath);

            if (existing != null)
            {
                bool changed = false;

                if (existing.audioMixer == null)
                {
                    existing.audioMixer = EnsureDefaultAudioMixer();
                    changed = existing.audioMixer != null;
                }

                existing.EnsureDefaults();

                if (changed)
                {
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssets();
                }

                return existing;
            }

            EnsureAssetFolderExists(ProfileFolder);
            AudioMixer defaultMixer = EnsureDefaultAudioMixer();

            ClimbAudioProfile profile = ScriptableObject.CreateInstance<ClimbAudioProfile>();
            profile.audioMixer = defaultMixer;
            profile.EnsureDefaults();

            AssetDatabase.CreateAsset(profile, DefaultProfilePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return profile;
        }

        public static ClimbAudioProfile CreateNewProfile(string suggestedName = "NewAudioProfile")
        {
            EnsureAssetFolderExists(ProfileFolder);

            string chosenPath = EditorUtility.SaveFilePanelInProject(
                "Create TreeClimb Audio Profile",
                suggestedName,
                "asset",
                "Choose a location for the new ClimbAudioProfile asset.",
                ProfileFolder
            );

            if (string.IsNullOrEmpty(chosenPath))
            {
                return null;
            }

            ClimbAudioProfile created = ScriptableObject.CreateInstance<ClimbAudioProfile>();
            created.audioMixer = EnsureDefaultAudioMixer();
            created.EnsureDefaults();

            AssetDatabase.CreateAsset(created, chosenPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = created;
            EditorGUIUtility.PingObject(created);
            return created;
        }

        public static ClimbAudioProfile DuplicateProfile(ClimbAudioProfile source)
        {
            if (source == null)
            {
                return CreateNewProfile();
            }

            EnsureAssetFolderExists(ProfileFolder);

            string sourcePath = AssetDatabase.GetAssetPath(source);
            string suggestedName = source.name + " Copy";
            string startDir = !string.IsNullOrEmpty(sourcePath) && sourcePath.StartsWith("Assets/")
                ? Path.GetDirectoryName(sourcePath)
                : ProfileFolder;

            string targetPath = EditorUtility.SaveFilePanelInProject(
                "Duplicate TreeClimb Audio Profile",
                suggestedName,
                "asset",
                "Choose a location for the duplicated ClimbAudioProfile asset.",
                startDir
            );

            if (string.IsNullOrEmpty(targetPath))
            {
                return null;
            }

            ClimbAudioProfile clone = UnityEngine.Object.Instantiate(source);
            clone.name = Path.GetFileNameWithoutExtension(targetPath);
            clone.EnsureDefaults();

            AssetDatabase.CreateAsset(clone, targetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = clone;
            EditorGUIUtility.PingObject(clone);
            return clone;
        }

        public static void SaveProfile(ClimbAudioProfile profile)
        {
            if (profile == null)
            {
                return;
            }

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
        }

        public static void OpenAudioMixerWindow(AudioMixer mixer)
        {
            if (mixer != null)
            {
                Selection.activeObject = mixer;
                EditorGUIUtility.PingObject(mixer);
                AssetDatabase.OpenAsset(mixer);
                return;
            }

            EditorApplication.ExecuteMenuItem("Window/Audio/Audio Mixer");
        }


        // --- External Audio File Import (Optional Explorer Drag-and-Drop) ---

        public static bool IsSupportedAudioFilePath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string extension = Path.GetExtension(path);
            return !string.IsNullOrEmpty(extension) && SupportedAudioExtensions.Contains(extension);
        }

        public static List<AudioClip> ImportExternalAudioFiles(string[] externalFilePaths, ClimbAudioCategory category)
        {
            var importedClips = new List<AudioClip>();

            if (externalFilePaths == null || externalFilePaths.Length == 0)
            {
                return importedClips;
            }

            string destinationFolder = GetCategoryAudioFolder(category);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            bool copiedAny = false;
            var importedAssetPaths = new List<string>();

            for (int i = 0; i < externalFilePaths.Length; i++)
            {
                string sourcePath = externalFilePaths[i];

                if (!IsSupportedAudioFilePath(sourcePath) || !File.Exists(sourcePath))
                {
                    continue;
                }

                string fullSource = Path.GetFullPath(sourcePath);

                // If the file is already inside the project Assets folder, load it directly without duplicating.
                if (fullSource.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
                {
                    string relativePath = fullSource
                        .Substring(projectRoot.Length)
                        .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        .Replace('\\', '/');

                    if (relativePath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                    {
                        AudioClip existingClip = AssetDatabase.LoadAssetAtPath<AudioClip>(relativePath);

                        if (existingClip != null)
                        {
                            importedClips.Add(existingClip);
                        }

                        continue;
                    }
                }

                EnsureAssetFolderExists(destinationFolder);

                string fileName = Path.GetFileName(sourcePath);
                string candidateAssetPath = destinationFolder + "/" + fileName;
                string uniqueAssetPath = AssetDatabase.GenerateUniqueAssetPath(candidateAssetPath);
                string fullTargetPath = Path.GetFullPath(Path.Combine(projectRoot, uniqueAssetPath));

                try
                {
                    File.Copy(fullSource, fullTargetPath, false);
                    importedAssetPaths.Add(uniqueAssetPath);
                    copiedAny = true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning(
                        "ClimbAudioAssetUtility: Could not import audio file '" + sourcePath + "': " + ex.Message
                    );
                }
            }

            if (copiedAny)
            {
                AssetDatabase.Refresh();

                for (int i = 0; i < importedAssetPaths.Count; i++)
                {
                    AudioClip loaded = AssetDatabase.LoadAssetAtPath<AudioClip>(importedAssetPaths[i]);

                    if (loaded != null)
                    {
                        importedClips.Add(loaded);
                    }
                }
            }

            return importedClips;
        }


        // --- Scene Wiring (AudioListener & ClimbAudioController) ---

        public static ClimbAudioController EnsureSceneAudioSetup(bool saveSceneIfModified)
        {
            Scene activeScene = SceneManager.GetActiveScene();

            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                return null;
            }

            bool sceneModified = false;
            GameObject[] roots = activeScene.GetRootGameObjects();

            // Ensure exactly one AudioListener exists (attach to Main Camera if absent).
            AudioListener existingListener = FindComponentInRoots<AudioListener>(roots);

            if (existingListener == null)
            {
                Camera mainCamera = FindMainCameraInRoots(roots);

                if (mainCamera != null)
                {
                    Undo.AddComponent<AudioListener>(mainCamera.gameObject);
                    sceneModified = true;
                }
            }

            // Ensure ClimbAudioController exists in the scene.
            ClimbAudioController controller = FindComponentInRoots<ClimbAudioController>(roots);
            GameManager gameManager = FindComponentInRoots<GameManager>(roots);
            ClimbAudioProfile defaultProfile = EnsureDefaultAudioProfile();

            if (controller == null)
            {
                var controllerObject = new GameObject("Audio Controller");
                Undo.RegisterCreatedObjectUndo(controllerObject, "Create TreeClimb Audio Controller");
                controller = controllerObject.AddComponent<ClimbAudioController>();
                controller.audioProfile = defaultProfile;
                controller.gameManager = gameManager;
                sceneModified = true;
            }
            else
            {
                if (controller.audioProfile == null && defaultProfile != null)
                {
                    Undo.RecordObject(controller, "Assign Default Audio Profile");
                    controller.audioProfile = defaultProfile;
                    sceneModified = true;
                }

                if (controller.gameManager == null && gameManager != null)
                {
                    Undo.RecordObject(controller, "Link GameManager to Audio Controller");
                    controller.gameManager = gameManager;
                    sceneModified = true;
                }
            }

            if (sceneModified)
            {
                EditorSceneManager.MarkSceneDirty(activeScene);

                if (saveSceneIfModified)
                {
                    EditorSceneManager.SaveScene(activeScene);
                }
            }

            return controller;
        }

        /// <summary>
        /// Batchmode/menu setup entry point that creates TreeClimbAudioMixer.mixer,
        /// DefaultAudioProfile.asset, and wires AudioListener + ClimbAudioController into TreeClimb.unity.
        /// </summary>
        [MenuItem("Tree Climb/Audio/Initialize Audio Assets & Scene", false, 260)]
        public static void InitializeAudioAssetsAndScene()
        {
            AudioMixer mixer = EnsureDefaultAudioMixer();
            ClimbAudioProfile profile = EnsureDefaultAudioProfile();

            if (SceneManager.GetActiveScene().path != PrototypeSetup.ScenePath &&
                File.Exists(PrototypeSetup.ScenePath))
            {
                EditorSceneManager.OpenScene(PrototypeSetup.ScenePath, OpenSceneMode.Single);
            }

            ClimbAudioController controller = EnsureSceneAudioSetup(true);

            Debug.Log(
                "TreeClimb Audio Setup Complete — Mixer: " +
                (mixer != null ? AssetDatabase.GetAssetPath(mixer) : "MISSING") +
                ", Profile: " +
                (profile != null ? AssetDatabase.GetAssetPath(profile) : "MISSING") +
                ", Controller: " +
                (controller != null ? controller.gameObject.name : "MISSING")
            );
        }

        static T FindComponentInRoots<T>(GameObject[] roots) where T : Component
        {
            for (int i = 0; i < roots.Length; i++)
            {
                T found = roots[i].GetComponentInChildren<T>(true);

                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        static Camera FindMainCameraInRoots(GameObject[] roots)
        {
            for (int i = 0; i < roots.Length; i++)
            {
                Camera[] cameras = roots[i].GetComponentsInChildren<Camera>(true);

                for (int c = 0; c < cameras.Length; c++)
                {
                    if (cameras[c].CompareTag("MainCamera"))
                    {
                        return cameras[c];
                    }
                }
            }

            return FindComponentInRoots<Camera>(roots);
        }
    }
}
