# TreeClimb 1.0.0 integration guide

This is a plan for a separately approved Boomluisteraar change. The two projects still run independently.

## Install without duplicate GUIDs

1. Confirm the receiving branch, preserve existing work and record the current commit, manifest, lock file, build scene list and any existing local package. Close Unity before changing the old files. Check for new references to JUMPUP.
2. In the same change remove the obsolete Assets/Minigames/JUMPUP folder, Assets/Scenes/JUMPUP.unity and their .meta files. Remove the old scene entry. The old snapshot shares GUIDs with the package, including the scene. Never import both copies together.
3. Put com.treeclimb.runtime-1.0.0.tgz in the project-root LocalPackages directory. Add `"com.treeclimb.runtime": "file:../LocalPackages/com.treeclimb.runtime-1.0.0.tgz"` to the dependencies in Packages/manifest.json. Keep existing versions and project settings. Open Unity 6000.3.25f1 and verify the resolved lock file. The runtime uses URP, uGUI, 2D Sprite and Input System.
4. Add **Packages/com.treeclimb.runtime/Runtime/Scenes/TreeClimb.unity** to the active build profile in the former scene slot. Update the host Scene.JumpUpMiniGame mapping to TreeClimb. Have TreeGameplayUI.ShowMiniGameMenu call a persistent host adapter before switching scenes. Existing button wiring can stay.

## Own the profiles

Import Editable Profiles once from Package Manager. Move the entire imported folder in Unity to a stable location under Assets. Duplicate TreeExperience and any profiles that should differ by tree. Assign the copies in the Inspector, then map each real tree ID to its experience in a host catalog. Do not edit the package cache. Missing profile fields retain scene defaults. An optional title, wind and controls can vary by tree. Launch overrides take priority. Default audio has mixer routing and no clips.

## Prepare the host inventory

- CollectibleDataBase currently populates its lookup list in editor validation. Build that list from serialized entries at runtime before ProgressionManager initializes ownership. Preserve authored IDs, de-duplicate them and guard unknown IDs. Initialize ownership before any result can arrive. Never reset loaded ownership in Start.
- Copper Beech needs approved collectible entries. Empty trees legitimately award XP only. Keep the collectible database, inventory, XP, tree unlocking, high scores and save/load in the host. Existing progression is in memory. Persist per-tree best scores, inventory, XP and the set of applied run IDs together for durable, idempotent rewards.
- Implement IClimbCollectibleProvider.GetPool(treeId) as a fresh read on each completion. Supply PreviousBest before updating it, using -1 for no prior run. For each ID in StaticVariables.GetCollectibleIdsByTree(treeId), supply ClimbCollectible.Id, Owned from CollectibleIsUnlocked, optional Eligible, DisplayName from GetCollectibleName and optional Icon. The host returns Texture2D. Convert and cache a Sprite if needed or omit it. The ID is the fallback label.
- Keep Milestones, FirstChance and RepeatChance null to inherit the active gameplay profile. A newly crossed milestone uses the first chance. Later qualifying runs use the repeat chance. One eligible unowned item may be selected. AllowRepeatsWhenComplete defaults to false. When enabled it permits an owned item only after eligible discoveries run out, with no additional XP or unlock.

## Launch, settle and return

Keep the adapter alive across single scene loads. Snapshot the host input mode and camera, enable UI mode and suspend map tap handling. Use the existing host scene switch after preparing the launch. The following snippets belong in the future host adapter.

```csharp
TreeClimbSession.SessionReady += OnReady;
TreeClimbSession.PrepareLaunch(new TreeClimbLaunchRequest
{
    TreeId = StaticVariables.SelectedTreeId,
    Experience = selectedExperience,
    ExternalProgression = true,
    Collectibles = inventoryProvider,
    LockPortraitOrientation = true,
    ManageFrameRate = true,
    PersistQualityPreference = false
});
GameManager.Instance.SwitchScene(Scene.JumpUpMiniGame);
```

OnReady receives a TreeClimbSession. Unsubscribe the one-shot SessionReady handler there and subscribe to RunFinished, ExitRequested and SessionDisposed. The built-in UI starts and retries runs. Optional programmatic controls are StartRun, PauseRun, ResumeRun, RestartRun and RequestExit. For additive loading keep only one TreeClimb active, suspend host camera and map controls, and unload TreeClimb on exit. On a failed launch clear the pending request with PrepareLaunch(null) and remove the ready handler.

```csharp
void OnFinished(PlatformerRunResult result)
{
    if (result.IsPractice || !appliedRuns.Add(result.RunInstanceId))
    {
        return;
    }

    progression.AddPoints(result.XpReward);
    if (result.IsNewDiscovery && !string.IsNullOrEmpty(result.CollectibleReward))
    {
        progression.UnlockCollectible(result.CollectibleReward);
    }

    // Update the best for result.TreeId using result.FinalScore, even without a drop.
    // Save all changes and the run ID together before another run starts.
}
```

Use a host-owned HashSet<Guid> for appliedRuns and keep it across retries. The example assumes an initialized database and valid pool. In production validate IDs before settlement and commit changes atomically. Abort or restart of a live run sends no reward. Hosted practice sends a zero-XP result. Never award again on exit. On ExitRequested detach handlers, restore host input and switch to Scene.TreeView. Rebind the returning camera after loading. Handle SessionDisposed for unexpected unloads. TreeClimb restores global settings when disabled or unloaded.

## Verify and update

Test three cycles of launch, completion, retry, abort and exit. Check one XP change per eligible run, journal updates, persistence after relaunch, orientation, frame rate, render scale, input, cameras, audio listeners and event systems. Check a tree with no available items.

For an update retain the previous tarball and version-controlled host profiles. Change the manifest path to the new tarball, resolve the lock and repeat the checks. Do not reimport samples over owned profiles. Roll back by restoring the previous archive, manifest, lock and compatible profile revisions. To undo the first installation, remove the package before restoring the old snapshot, scene, mapping, launch code and build list together with Unity closed.
