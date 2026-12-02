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
            int previousBest = PlayerPrefs.GetInt(Prefix + "BestScore", -1);
            bool eligible = false, firstTime = false;
            if (scoreMilestones != null)
                foreach (int milestone in scoreMilestones)
                {
                    if (milestone < 0 || score < milestone) continue;
                    eligible = true;
                    if (previousBest < milestone) firstTime = true;
                }

            string reward = null;
            float chance = firstTime ? firstMilestoneChance : repeatMilestoneChance;
            if (eligible && collectibles != null && chance > 0f && (chance >= 1f || UnityEngine.Random.value < chance))
            {
                var options = new List<string>();
                foreach (string entry in collectibles)
                {
                    if (string.IsNullOrWhiteSpace(entry)) continue;
                    string name = entry.Trim();
                    if (!PlayerPrefs.HasKey(Prefix + "Item." + name) && !options.Contains(name)) options.Add(name);
                }
                if (options.Count > 0)
                {
                    reward = options[UnityEngine.Random.Range(0, options.Count)];
                    PlayerPrefs.SetInt(Prefix + "Item." + reward, 1);
                }
            }
            if (score > previousBest) PlayerPrefs.SetInt(Prefix + "BestScore", score);
            if (reward != null || score > previousBest) PlayerPrefs.Save();
            return reward;
        }
    }
}
