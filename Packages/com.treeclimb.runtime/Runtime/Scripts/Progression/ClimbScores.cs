using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TreeClimb
{
    internal sealed class ClimbScores
    {
        const string Key = "TreeClimb.TopTen.v1";
        readonly List<int> scores = new List<int>(11);
        public IReadOnlyList<int> Ranked => scores;
        public int Best => scores.Count > 0 ? scores[0] : 0;

        public ClimbScores(bool loadLocal = true)
        {
            if (!loadLocal)
            {
                return;
            }

            foreach (string value in PlayerPrefs.GetString(Key, "").Split(','))
                if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int score))
                    scores.Add(score);
            // Earlier versions stored only the legitimate high-water score with collectible milestones.
            int legacy = PlayerPrefs.GetInt("TreeClimb.PrototypeRewards.BestScore", -1);
            if (legacy >= 0 && !scores.Contains(legacy)) scores.Add(legacy);
            Rank();
        }

        public bool Record(int score)
        {
            bool record = scores.Count == 0 || score > Best;
            scores.Add(score);
            Rank();
            PlayerPrefs.SetString(Key, string.Join(",", scores));
            PlayerPrefs.Save();
            return record;
        }

        void Rank()
        {
            scores.Sort((a, b) => b.CompareTo(a));
            if (scores.Count > 10) scores.RemoveRange(10, scores.Count - 10);
        }
    }
}
