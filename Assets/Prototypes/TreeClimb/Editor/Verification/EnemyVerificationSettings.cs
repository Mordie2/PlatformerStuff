using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb.Editor
{
    // Editor-only adapter for the earlier physical regressions. Every setter writes
    // stage data; no legacy chance/weight/unlock configuration remains in the game.
    public sealed class EnemyVerificationSettings
    {
        readonly PlatformGenerator generator;
        float chance = 0.12f, stationary = 60, moving = 40, shooting = 20;
        int staticMinimum = 1000, movingMinimum = 2000, shootingMinimum = 3000;
        public EnemyVerificationSettings(PlatformGenerator target)
        {
            generator = target;
            if (target.enemyDifficultyStages == null) return;
            foreach (var stage in target.enemyDifficultyStages)
            {
                if (stage == null) continue;
                if (stage.enemyChance > 0) chance = stage.enemyChance;
                stationary = stage.staticWeight; moving = stage.movingWeight; shooting = stage.shootingWeight;
            }
            staticMinimum = First(0); movingMinimum = First(1); shootingMinimum = First(2);
        }
        int First(int type)
        {
            int min = int.MaxValue;
            foreach (var stage in generator.enemyDifficultyStages)
                if (stage != null && (type == 0 ? stage.staticWeight : type == 1 ? stage.movingWeight : stage.shootingWeight) > 0)
                    min = Mathf.Min(min, stage.minimumScore);
            return min;
        }
        public float SpawnChance { get => chance; set { chance = value; Apply(); } }
        public float StaticWeight { get => stationary; set { stationary = value; Apply(); } }
        public float MovingWeight { get => moving; set { moving = value; Apply(); } }
        public float ShootingWeight { get => shooting; set { shooting = value; Apply(); } }
        public int StaticMinimumScore { get => staticMinimum; set { staticMinimum = value; Apply(); } }
        public int MovingMinimumScore { get => movingMinimum; set { movingMinimum = value; Apply(); } }
        public int ShootingMinimumScore { get => shootingMinimum; set { shootingMinimum = value; Apply(); } }
        void Apply()
        {
            var rows = new List<EnemyDifficultyStage>();
            foreach (int score in new SortedSet<int> { 0, staticMinimum, movingMinimum, shootingMinimum })
            {
                float a = score >= staticMinimum ? stationary : 0, b = score >= movingMinimum ? moving : 0, c = score >= shootingMinimum ? shooting : 0;
                rows.Add(new EnemyDifficultyStage(score, chance, a, b, c));
            }
            generator.enemyDifficultyStages = rows;
        }
    }
}
