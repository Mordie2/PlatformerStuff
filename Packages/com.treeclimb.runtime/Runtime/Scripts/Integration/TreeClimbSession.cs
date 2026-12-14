using System;
using UnityEngine;
using System.Collections.Generic;

namespace TreeClimb
{
    public sealed class TreeClimbLaunchRequest
    {
        public TreeClimbExperience Experience;
        public PlatformerGameplaySettings GameplayOverrides;
        public bool ExternalProgression;
        public string TreeId;
        public IClimbCollectibleProvider Collectibles;
        public bool LockPortraitOrientation = true;
        public bool ManageFrameRate = true;
        public ClimbQualityLevel? QualityOverride;
        public bool PersistQualityPreference;
        public IReadOnlyList<int> PreviousScores;
    }

    public sealed class TreeClimbSession
    {
        static TreeClimbLaunchRequest pending;
        GameManager manager;
        Guid deliveredRun;

        public static TreeClimbSession Active { get; private set; }
        public static event Action<TreeClimbSession> SessionReady;
        public event Action RunStarted;
        public event Action<PlatformerRunResult> RunFinished;
        public event Action ExitRequested;
        public event Action SessionDisposed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Active = null;
            SessionReady = null;
            pending = null;
        }

        public static void PrepareLaunch(TreeClimbLaunchRequest request)
        {
            pending = request;
        }

        internal static TreeClimbLaunchRequest Consume()
        {
            var request = pending;
            pending = null;
            return request ?? new TreeClimbLaunchRequest
            {
                LockPortraitOrientation = false,
                PersistQualityPreference = true
            };
        }

        internal TreeClimbSession(GameManager owner)
        {
            manager = owner;
            owner.RunStarted += Started;
            owner.RunFinished += Finished;
            owner.ExitRequested += Exit;
            Active = this;
        }

        internal void Ready() => SessionReady?.Invoke(this);
        void Started() => RunStarted?.Invoke();
        void Finished(PlatformerRunResult result)
        {
            if (deliveredRun == result.RunInstanceId)
            {
                return;
            }

            deliveredRun = result.RunInstanceId;
            RunFinished?.Invoke(result);
        }
        void Exit() => ExitRequested?.Invoke();

        public void StartRun() => manager?.StartRun();
        public void RestartRun() => manager?.RestartRun();
        public void PauseRun() => manager?.PauseRun();
        public void ResumeRun() => manager?.ResumeRun();
        public void RequestExit() => manager?.QuitRun();

        internal void Dispose()
        {
            manager.RunStarted -= Started;
            manager.RunFinished -= Finished;
            manager.ExitRequested -= Exit;
            manager = null;
            if (Active == this)
            {
                Active = null;
            }

            SessionDisposed?.Invoke();
            SessionDisposed = null;
            RunStarted = null;
            RunFinished = null;
            ExitRequested = null;
        }
    }
}
