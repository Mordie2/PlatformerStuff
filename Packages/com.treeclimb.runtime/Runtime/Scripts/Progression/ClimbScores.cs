using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TreeClimb
{
    internal sealed class ClimbScores
    {
        private const string Key = "TreeClimb.TopTen.v1";

        private readonly List<int> scores = new List<int>(11);

        private readonly bool persistLocal;


        public IReadOnlyList<int> Ranked => scores;

        public int Best => scores.Count > 0 ? scores[0] : 0;


        public ClimbScores(
            bool loadLocal = true,
            IReadOnlyList<int> externalScores = null)
        {
            persistLocal = loadLocal;


            if (!loadLocal)
            {
                if (externalScores != null)
                {
                    scores.AddRange(externalScores);
                }

                Rank();

                return;
            }


            foreach (string value in PlayerPrefs.GetString(Key, "").Split(','))
            {
                if (int.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int score))
                {
                    scores.Add(score);
                }
            }


            int legacy = PlayerPrefs.GetInt(
                "TreeClimb.PrototypeRewards.BestScore", -1);

            if (legacy >= 0 && !scores.Contains(legacy))
            {
                scores.Add(legacy);
            }


            Rank();
        }


        public bool Record(int score)
        {
            bool record = scores.Count == 0 || score > Best;

            scores.Add(score);

            Rank();


            if (persistLocal)
            {
                PlayerPrefs.SetString(Key, string.Join(",", scores));

                PlayerPrefs.Save();
            }


            return record;
        }


        private void Rank()
        {
            scores.Sort((a, b) => b.CompareTo(a));

            if (scores.Count > 10)
            {
                scores.RemoveRange(10, scores.Count - 10);
            }
        }
    }
}