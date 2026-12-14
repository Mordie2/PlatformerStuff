using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    [Serializable]
    public sealed class PlatformerCollectibleRewards
    {
        [Tooltip("A run reaching any milestone can earn one item. Crossing a milestone for the first time uses the higher chance.")]
        public int[] scoreMilestones = { 500, 1000, 2000, 3000 };
        [Range(0f, 1f)] public float firstMilestoneChance = 1f;
        [Range(0f, 1f)] public float repeatMilestoneChance = 0.15f;
        public string[] collectibles = { "Leaf", "Seed", "Fruit", "Bark Pattern", "Butterfly", "Beetle", "Bird Nest", "Mushroom" };

        const string Prefix = "TreeClimb.PrototypeRewards.";

        internal string FinishRun(int score)
        {
            int best = PlayerPrefs.GetInt(Prefix + "BestScore", -1);
            string reward = null;
            if (collectibles != null && Qualifies(score, best, null))
            {
                var options = new List<string>();
                foreach (string entry in collectibles)
                {
                    if (string.IsNullOrWhiteSpace(entry))
                    {
                        continue;
                    }

                    string name = entry.Trim();
                    if (!PlayerPrefs.HasKey(Prefix + "Item." + name) && !options.Contains(name))
                    {
                        options.Add(name);
                    }
                }

                if (options.Count > 0)
                {
                    reward = options[UnityEngine.Random.Range(0, options.Count)];
                    PlayerPrefs.SetInt(Prefix + "Item." + reward, 1);
                }
            }

            if (score > best)
            {
                PlayerPrefs.SetInt(Prefix + "BestScore", score);
            }

            if (reward != null || score > best)
            {
                PlayerPrefs.Save();
            }
            return reward;
        }

        internal ClimbCollectible EvaluateExternal(int score, ClimbCollectiblePool pool, out bool discovery)
        {
            discovery = false;
            if (pool?.Items == null || !Qualifies(score, pool.PreviousBest, pool))
            {
                return null;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var choices = new List<ClimbCollectible>();
            var repeats = new List<ClimbCollectible>();
            foreach (var item in pool.Items)
            {
                if (item == null || !item.Eligible || string.IsNullOrWhiteSpace(item.Id) || !seen.Add(item.Id))
                {
                    continue;
                }

                if (!item.Owned)
                {
                    choices.Add(item);
                }
                else if (pool.AllowRepeatsWhenComplete)
                {
                    repeats.Add(item);
                }
            }

            discovery = choices.Count > 0;
            var options = discovery ? choices : repeats;
            return options.Count == 0 ? null : options[UnityEngine.Random.Range(0, options.Count)];
        }

        bool Qualifies(int score, int previousBest, ClimbCollectiblePool pool)
        {
            var milestones = pool?.Milestones ?? scoreMilestones;
            if (milestones == null)
            {
                return false;
            }

            bool eligible = false;
            bool first = false;
            foreach (int milestone in milestones)
            {
                if (milestone >= 0 && score >= milestone)
                {
                    eligible = true;
                    first |= previousBest < milestone;
                }
            }

            float chance = first
                ? pool?.FirstChance ?? firstMilestoneChance
                : pool?.RepeatChance ?? repeatMilestoneChance;
            return eligible && chance > 0f && (chance >= 1f || UnityEngine.Random.value < chance);
        }
    }

    // Read a fresh snapshot at settlement. The host owns the best score and all inventory changes.
    public interface IClimbCollectibleProvider
    {
        ClimbCollectiblePool GetPool(string treeId);
    }

    public sealed class ClimbCollectiblePool
    {
        public IReadOnlyList<ClimbCollectible> Items;
        public int PreviousBest = -1;
        public bool AllowRepeatsWhenComplete;
        public int[] Milestones;
        public float? FirstChance;
        public float? RepeatChance;
    }

    public sealed class ClimbCollectible
    {
        public string Id;
        public bool Owned;
        public bool Eligible = true;
        public string DisplayName;
        public Sprite Icon;
    }
}
