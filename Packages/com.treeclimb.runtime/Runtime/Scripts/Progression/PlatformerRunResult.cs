using System;
using UnityEngine;

namespace TreeClimb
{
    public readonly struct PlatformerRunResult
    {
        public Guid RunInstanceId { get; }
        public string TreeId { get; }
        public bool IsPractice { get; }
        public ClimbDeathReason DeathReason { get; }
        public bool IsNewDiscovery { get; }
        public string CollectibleDisplayName { get; }
        public Sprite CollectibleIcon { get; }
        public int FinalScore { get; }
        public float MaxHeightReached { get; }
        public int XpReward { get; }
        public string CollectibleReward { get; }
        public PlatformerRunResult(int score, float maxHeight, int xp)
            : this(score, maxHeight, xp, null) { }
        public PlatformerRunResult(int score, float maxHeight, int xp, string collectibleReward)
        {
            this = new PlatformerRunResult(Guid.NewGuid(), score, maxHeight, xp, false,
                ClimbDeathReason.None, null, collectibleReward, !string.IsNullOrEmpty(collectibleReward));
        }

        internal PlatformerRunResult(Guid runId, int score, float maxHeight, int xp, bool practice,
            ClimbDeathReason reason, string treeId, string collectibleReward, bool discovery,
            string displayName = null, Sprite icon = null)
        {
            RunInstanceId = runId;
            TreeId = treeId;
            IsPractice = practice;
            DeathReason = reason;
            IsNewDiscovery = discovery;
            CollectibleDisplayName = string.IsNullOrWhiteSpace(displayName) ? collectibleReward : displayName;
            CollectibleIcon = icon;
            FinalScore = score;
            MaxHeightReached = maxHeight;
            XpReward = xp;
            CollectibleReward = collectibleReward;
        }
    }

    // Optional overrides; unspecified values preserve the existing Inspector configuration.
    public sealed class PlatformerGameplaySettings
    {
        public float? MoveSpeed, WindStrength, BounceStrength;
        public float? MinimumPlatformSpacing, MaximumPlatformSpacing;
        public float? EnemySpawnChance, PowerupSpawnChance;
        public PlatformerControlMode? ControlMode;
        public bool? ScreenWrapping;
    }
}
