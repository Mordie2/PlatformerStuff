using System;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Zero-allocation gameplay event hooks intended for future audio/FMOD integration.
    /// Subscribers receive one callback per actual gameplay event without duplicating detection logic.
    /// </summary>
    public static class ClimbAudioEvents
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            OnLand = null;
            OnSpring = null;
            OnRocketStart = null;
            OnRocketEnd = null;
            OnFreezeStart = null;
            OnFreezeEnd = null;
            OnBranchBreak = null;
            OnEnemyStomp = null;
            OnEnemyAnticipation = null;
            OnProjectileFired = null;
            OnPlayerKnockback = null;
            OnPlayerDeath = null;
            OnDeathImpact = null;
            OnDeathCauseRevealed = null;
            OnDeathResultsPresented = null;
            OnPatternEntered = null;
            OnPatternCompleted = null;
            OnPauseStateChanged = null;
            OnRunLifecycleReset = null;
        }

        public static event Action<Vector2, float, bool> OnLand;               // position, impactVelocity, isBreakable
        public static event Action<Vector2> OnSpring;                          // position
        public static event Action<Vector2> OnRocketStart;                     // position
        public static event Action<Vector2> OnRocketEnd;                       // position
        public static event Action<Vector2, float> OnFreezeStart;              // position, radius
        public static event Action OnFreezeEnd;
        public static event Action<Vector2> OnBranchBreak;                     // position
        public static event Action<Vector2, PlatformEnemyType, int> OnEnemyStomp; // position, type, reward
        public static event Action<Vector2> OnEnemyAnticipation;               // shooterPosition
        public static event Action<Vector2> OnProjectileFired;                 // muzzlePosition
        public static event Action<Vector2> OnPlayerKnockback;                 // position
        public static event Action<int, float> OnPlayerDeath;                  // score, maxHeight
        public static event Action<ClimbDeathContext> OnDeathImpact;           // death presentation impact cue
        public static event Action<ClimbDeathContext> OnDeathCauseRevealed;    // cause-of-death close-up reveal
        public static event Action<ClimbDeathContext> OnDeathResultsPresented; // results screen opened
        public static event Action<string, PatternArchetype, float> OnPatternEntered; // patternId, archetype, intensity
        public static event Action<string> OnPatternCompleted;                 // patternId

        // Lifecycle hooks for persistent loops and voice state (pause/resume/restart/quit)
        public static event Action<bool> OnPauseStateChanged;                  // isPaused
        public static event Action OnRunLifecycleReset;                        // restart or return to start screen

        internal static void RaiseLand(Vector2 pos, float impact, bool breakable) => OnLand?.Invoke(pos, impact, breakable);
        internal static void RaiseSpring(Vector2 pos) => OnSpring?.Invoke(pos);
        internal static void RaiseRocketStart(Vector2 pos) => OnRocketStart?.Invoke(pos);
        internal static void RaiseRocketEnd(Vector2 pos) => OnRocketEnd?.Invoke(pos);
        internal static void RaiseFreezeStart(Vector2 pos, float radius) => OnFreezeStart?.Invoke(pos, radius);
        internal static void RaiseFreezeEnd() => OnFreezeEnd?.Invoke();
        internal static void RaiseBranchBreak(Vector2 pos) => OnBranchBreak?.Invoke(pos);
        internal static void RaiseEnemyStomp(Vector2 pos, PlatformEnemyType type, int reward) => OnEnemyStomp?.Invoke(pos, type, reward);
        internal static void RaiseEnemyAnticipation(Vector2 pos) => OnEnemyAnticipation?.Invoke(pos);
        internal static void RaiseProjectileFired(Vector2 pos) => OnProjectileFired?.Invoke(pos);
        internal static void RaisePlayerKnockback(Vector2 pos) => OnPlayerKnockback?.Invoke(pos);
        internal static void RaisePlayerDeath(int score, float maxHeight) => OnPlayerDeath?.Invoke(score, maxHeight);
        internal static void RaiseDeathImpact(in ClimbDeathContext ctx) => OnDeathImpact?.Invoke(ctx);
        internal static void RaiseDeathCauseRevealed(in ClimbDeathContext ctx) => OnDeathCauseRevealed?.Invoke(ctx);
        internal static void RaiseDeathResultsPresented(in ClimbDeathContext ctx) => OnDeathResultsPresented?.Invoke(ctx);
        internal static void RaisePatternEntered(string id, PatternArchetype archetype, float intensity) => OnPatternEntered?.Invoke(id, archetype, intensity);
        internal static void RaisePatternCompleted(string id) => OnPatternCompleted?.Invoke(id);
        internal static void RaisePauseStateChanged(bool isPaused) => OnPauseStateChanged?.Invoke(isPaused);
        internal static void RaiseRunLifecycleReset() => OnRunLifecycleReset?.Invoke();
    }
}
