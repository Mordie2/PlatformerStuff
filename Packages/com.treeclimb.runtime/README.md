# TreeClimb Runtime

Use Unity 6000.3 with URP, uGUI and the new Input System. Install the versioned tarball with Package Manager, then add `Packages/com.treeclimb.runtime/Runtime/Scenes/TreeClimb.unity` to the active build profile. Open it directly for standalone play. The included audio profile routes to the mixer and has no assigned clips.

Import **Editable Profiles** once from Package Manager. Move the folder together with its metadata to your own Assets directory. Duplicate the experience and any profiles you want to vary per tree. A missing profile uses the scene default. Gameplay overrides take priority over experience settings. Never edit cached package files.

Subscribe to `TreeClimbSession.SessionReady` before calling `TreeClimbSession.PrepareLaunch(request)` and loading the scene by name, single or additive. Use a persistent subscriber. Only one session may be active. Pass null to cancel a pending launch if loading fails. On ready, subscribe to RunStarted, RunFinished, ExitRequested and SessionDisposed. Use StartRun, PauseRun, ResumeRun, RestartRun or RequestExit. On exit unload the scene or switch back to your own. Unsubscribe when done.

With ExternalProgression enabled, supply TreeId and an IClimbCollectibleProvider. GetPool reads the current tree inventory and PreviousBest before each completed non-practice run. Use unique, stable, case-sensitive item IDs. Empty pools give XP only. First and repeat chances use the gameplay milestones unless overridden. Unowned eligible items come first. AllowRepeatsWhenComplete allows repeats only when all eligible items are owned. Repeats add no XP. Apply each non-practice RunInstanceId once, update the tree best even without a reward, and unlock CollectibleReward only for IsNewDiscovery. The host owns storage.

To update, replace the tarball reference with the new version and retain your own profiles. Keep the prior archive and dependency lock for rollback. Avoid reimporting samples over edited assets.
