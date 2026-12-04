using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public enum ScenarioCategory
    {
        NaturalRun = 0,
        FundamentalMovement = 1,
        PlatformMechanics = 2,
        Enemies = 3,
        Powerups = 4,
        ProceduralPattern = 5,
        DifficultyStage = 6
    }

    public sealed class ClimbScenarioDefinition
    {
        public string id;
        public string displayName;
        public ScenarioCategory category;
        public string description;
        public bool isDiagnosticScenario;
        public bool isInitializedDifficultyScenario;
        public int overrideDifficultyScore = -1;
        public string forcedPatternId = string.Empty;
        public Action<PlatformGenerator, PlayerController> diagnosticBuilder;
    }

    public static class ClimbScenarioCatalog
    {
        static List<ClimbScenarioDefinition> cachedCatalog;

        public static IReadOnlyList<ClimbScenarioDefinition> GetAll()
        {
            if (cachedCatalog != null) return cachedCatalog;
            cachedCatalog = new List<ClimbScenarioDefinition>(40);

            cachedCatalog.Add(new ClimbScenarioDefinition
            {
                id = "natural_full_run",
                displayName = "Natural Full Run",
                category = ScenarioCategory.NaturalRun,
                description = "Standard unassisted procedural climb starting at score 0.",
                isDiagnosticScenario = false,
                isInitializedDifficultyScenario = false
            });

            // Fundamental movement calibration scenarios (diagnostic)
            AddDiag("move_wide_static", "Move: Wide Static Platforms", ScenarioCategory.FundamentalMovement,
                "Controlled climb across wide aligned stationary platforms.",
                (gen, pl) => BuildStaticLadder(gen, pl, 3.2f, 0f, 1.7f, 16));
            AddDiag("move_alternating", "Move: Alternating Static", ScenarioCategory.FundamentalMovement,
                "Controlled climb across alternating left/right static branches.",
                (gen, pl) => BuildStaticLadder(gen, pl, 2.7f, 1.85f, 1.75f, 16));
            AddDiag("move_narrow", "Move: Narrow Platforms", ScenarioCategory.FundamentalMovement,
                "Precision landings on narrow static branches.",
                (gen, pl) => BuildStaticLadder(gen, pl, 1.45f, 1.25f, 1.65f, 16));
            AddDiag("move_large_horizontal", "Move: Large Horizontal Step", ScenarioCategory.FundamentalMovement,
                "Wide horizontal displacements near reach limits.",
                (gen, pl) => BuildStaticLadder(gen, pl, 2.5f, 2.65f, 1.55f, 14));
            AddDiag("move_vertical_ladder", "Move: Vertical Ladder", ScenarioCategory.FundamentalMovement,
                "Tightly aligned central vertical climb.",
                (gen, pl) => BuildStaticLadder(gen, pl, 2.2f, 0.25f, 1.85f, 16));
            AddDiag("move_screen_wrap", "Move: Screen-Wrap Traversal", ScenarioCategory.FundamentalMovement,
                "Alternating near-border platforms testing horizontal wrap-around.",
                BuildScreenWrapScenario);

            // Platform mechanics scenarios (diagnostic)
            AddDiag("plat_breakable", "Platform: Breakable Sequence", ScenarioCategory.PlatformMechanics,
                "Consecutive single-bounce breakable branches.",
                BuildBreakableScenario);
            AddDiag("plat_h_moving", "Platform: Horizontal Moving", ScenarioCategory.PlatformMechanics,
                "Horizontal moving platforms cycling across play width.",
                (gen, pl) => BuildMovingScenario(gen, pl, PlatformerMovementAxis.Horizontal, 1.6f, 1.8f));
            AddDiag("plat_v_moving", "Platform: Vertical Moving", ScenarioCategory.PlatformMechanics,
                "Vertical oscillating platforms.",
                (gen, pl) => BuildMovingScenario(gen, pl, PlatformerMovementAxis.Vertical, 1.3f, 0.9f));
            AddDiag("plat_mixed_moving", "Platform: Mixed Moving", ScenarioCategory.PlatformMechanics,
                "Alternating horizontal and vertical moving platforms.",
                BuildMixedMovingScenario);

            // Enemy scenarios (diagnostic)
            AddDiag("enemy_static", "Enemy: Static Avoidance", ScenarioCategory.Enemies,
                "Branches occupied by static obstacles leaving safe side pockets.",
                (gen, pl) => BuildEnemyScenario(gen, pl, PlatformEnemyType.Static));
            AddDiag("enemy_moving", "Enemy: Moving Avoidance", ScenarioCategory.Enemies,
                "Branches guarded by horizontally moving bees.",
                (gen, pl) => BuildEnemyScenario(gen, pl, PlatformEnemyType.Moving));
            AddDiag("enemy_shooting", "Enemy: Shooter & Projectiles", ScenarioCategory.Enemies,
                "Shooter turret branches actively firing projectiles.",
                (gen, pl) => BuildEnemyScenario(gen, pl, PlatformEnemyType.Shooting));

            // Powerup scenarios (diagnostic)
            AddDiag("pu_spring", "Powerup: Spring Recovery", ScenarioCategory.Powerups,
                "Spring launch and high-altitude target re-acquisition.",
                (gen, pl) => BuildPowerupScenario(gen, pl, ClimbPowerup.Spring));
            AddDiag("pu_freeze", "Powerup: Freeze Utility", ScenarioCategory.Powerups,
                "Freeze aura collected ahead of moving/shooting enemies.",
                (gen, pl) => BuildPowerupScenario(gen, pl, ClimbPowerup.Freeze));
            AddDiag("pu_rocket", "Powerup: Rocket Exit Recovery", ScenarioCategory.Powerups,
                "Actual Rocket pickup flight followed by post-rocket landing recovery.",
                (gen, pl) => BuildPowerupScenario(gen, pl, ClimbPowerup.Rocket));

            // Advanced intelligence verification scenarios
            AddDiag("narrow_ledge_precision", "Adv: Narrow Ledge Precision", ScenarioCategory.FundamentalMovement,
                "Alternating narrow ledges testing precise discrete MPC braking.",
                (gen, pl) => BuildStaticLadder(gen, pl, 1.15f, 1.85f, 2.3f, 8));
            AddDiag("late_direction_reversal", "Adv: Late Direction Reversal", ScenarioCategory.FundamentalMovement,
                "Large alternating horizontal swings requiring full acceleration and reversal braking.",
                (gen, pl) => BuildStaticLadder(gen, pl, 1.65f, 2.85f, 2.55f, 8));
            AddDiag("multistep_branch_route", "Adv: Multi-Step Dead-End Escape", ScenarioCategory.FundamentalMovement,
                "High tempting dead-end branch paired with an ascending continuous route.",
                BuildMultistepDeadEndScenario);
            AddDiag("moving_phase_reversal", "Adv: Moving Phase Reversal", ScenarioCategory.PlatformMechanics,
                "Fast moving platforms near reversal endpoints requiring multi-interception prediction.",
                (gen, pl) => BuildMovingScenario(gen, pl, PlatformerMovementAxis.Horizontal, 2.15f, 2.2f));
            AddDiag("projectile_descent_evasion", "Adv: Projectile Descent Evasion", ScenarioCategory.Enemies,
                "Shooting enemies along the climb corridor requiring swept MPC evasion.",
                (gen, pl) => BuildEnemyScenario(gen, pl, PlatformEnemyType.Shooting));
            AddDiag("planned_enemy_stomp", "Adv: Planned Enemy Stomp", ScenarioCategory.Enemies,
                "Centered enemies inviting safe high-arc stomps.",
                BuildPlannedStompScenario);
            AddDiag("emergency_lower_recovery", "Adv: Emergency Lower Recovery", ScenarioCategory.FundamentalMovement,
                "Breakable miss/gap forcing safe descent onto a lower recovery safety platform.",
                BuildEmergencyLowerRecoveryScenario);
            AddDiag("rocket_exit_hazards", "Adv: Rocket Exit Near Hazards", ScenarioCategory.Powerups,
                "Rocket flight terminating near inhabited upper platforms.",
                BuildRocketExitHazardsScenario);
            cachedCatalog.Add(new ClimbScenarioDefinition
            {
                id = "seed_1003_stall_regression",
                displayName = "Regression: Seed 1003 Loop Escape",
                category = ScenarioCategory.DifficultyStage,
                description = "Natural climb on Seed 1003 verifying anti-oscillation loop escape past 5,159.",
                isDiagnosticScenario = false,
                isInitializedDifficultyScenario = false,
                overrideDifficultyScore = -1
            });

            // All 12 production patterns (forced diagnostic pattern runs)
            AddPattern("pat_recovery", "Pattern: Recovery", "recovery", 0);
            AddPattern("pat_staircase", "Pattern: Staircase", "staircase", 1000);
            AddPattern("pat_vertical_ladder", "Pattern: Vertical Ladder", "vertical_ladder", 1000);
            AddPattern("pat_zigzag", "Pattern: Zigzag", "zigzag", 2500);
            AddPattern("pat_breakable_rush", "Pattern: Breakable Rush", "breakable_rush", 5000);
            AddPattern("pat_precision_climb", "Pattern: Precision Climb", "precision_climb", 10000);
            AddPattern("pat_h_moving", "Pattern: Horizontal Moving", "horizontal_moving", 10000);
            AddPattern("pat_v_moving", "Pattern: Vertical Moving", "vertical_moving", 15000);
            AddPattern("pat_enemy_gauntlet", "Pattern: Enemy Gauntlet", "enemy_gauntlet", 15000);
            AddPattern("pat_shooting_corridor", "Pattern: Shooting Corridor", "shooting_corridor", 25000);
            AddPattern("pat_powerup_assisted", "Pattern: Powerup Assisted", "powerup_assisted", 5000);
            AddPattern("pat_mixed_challenge", "Pattern: Mixed Challenge", "mixed_challenge", 35000);

            // Score-initialized difficulty stage slices
            int[] stageScores = { 1000, 2500, 5000, 10000, 20000, 25000, 35000, 50000, 100000, 200000 };
            for (int i = 0; i < stageScores.Length; i++)
            {
                int s = stageScores[i];
                cachedCatalog.Add(new ClimbScenarioDefinition
                {
                    id = "diff_" + s,
                    displayName = $"Difficulty Band {s:N0}",
                    category = ScenarioCategory.DifficultyStage,
                    description = $"Procedural generation initialized at difficulty score {s:N0}.",
                    isDiagnosticScenario = true,
                    isInitializedDifficultyScenario = true,
                    overrideDifficultyScore = s
                });
            }

            return cachedCatalog;
        }

        public static ClimbScenarioDefinition FindById(string id)
        {
            var all = GetAll();
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].id, id, StringComparison.Ordinal))
                    return all[i];
            }
            return all[0];
        }

        static void AddDiag(string id, string name, ScenarioCategory cat, string desc, Action<PlatformGenerator, PlayerController> builder)
        {
            cachedCatalog.Add(new ClimbScenarioDefinition
            {
                id = id,
                displayName = name,
                category = cat,
                description = desc,
                isDiagnosticScenario = true,
                isInitializedDifficultyScenario = false,
                diagnosticBuilder = builder
            });
        }

        static void AddPattern(string id, string name, string patternId, int eligibleScore)
        {
            cachedCatalog.Add(new ClimbScenarioDefinition
            {
                id = id,
                displayName = name,
                category = ScenarioCategory.ProceduralPattern,
                description = $"Forces '{patternId}' pattern cleanly at eligible score {eligibleScore}.",
                isDiagnosticScenario = true,
                isInitializedDifficultyScenario = eligibleScore > 0,
                overrideDifficultyScore = eligibleScore,
                forcedPatternId = patternId
            });
        }

        static void BuildStaticLadder(PlatformGenerator gen, PlayerController pl, float width, float altX, float gap, int count)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            for (int i = 1; i <= count; i++)
            {
                float x = (i % 2 == 1 ? 1f : -1f) * altX;
                x = Mathf.Clamp(x, -pl.horizontalLimit + width * 0.55f, pl.horizontalLimit - width * 0.55f);
                gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * gap), width, PlannedPlatformKind.Static);
            }
        }

        static void BuildScreenWrapScenario(PlatformGenerator gen, PlayerController pl)
        {
            float edge = Mathf.Max(2.2f, pl.horizontalLimit - 1.35f);
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(-edge, baseY), 2.5f, PlannedPlatformKind.Static);
            pl.transform.position = new Vector3(-edge, baseY + 1.0f, 0f);
            if (pl.Body != null) pl.Body.position = new Vector2(-edge, baseY + 1.0f);
            for (int i = 1; i <= 10; i++)
            {
                float x = (i % 2 == 1) ? edge : -edge;
                gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * 1.75f), 2.5f, PlannedPlatformKind.Static);
            }
        }

        static void BuildBreakableScenario(PlatformGenerator gen, PlayerController pl)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.2f, PlannedPlatformKind.Static);
            for (int i = 1; i <= 10; i++)
            {
                float x = ((i % 2 == 1) ? 1f : -1f) * 1.35f;
                gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * 1.65f), 2.7f, PlannedPlatformKind.Breakable);
            }
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY + 11 * 1.65f), 3.4f, PlannedPlatformKind.Static);
        }

        static void BuildMovingScenario(PlatformGenerator gen, PlayerController pl, PlatformerMovementAxis axis, float speed, float halfTravel)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            for (int i = 1; i <= 10; i++)
            {
                float y = baseY + i * (axis == PlatformerMovementAxis.Vertical ? 1.95f : 1.75f);
                float x = axis == PlatformerMovementAxis.Horizontal ? 0f : ((i % 2 == 1 ? 1f : -1f) * 1.4f);
                gen.SpawnDiagnosticBranch(new Vector2(x, y), 2.8f, PlannedPlatformKind.Moving, axis, speed, halfTravel, MovingReachability.TimingBased);
            }
        }

        static void BuildMixedMovingScenario(PlatformGenerator gen, PlayerController pl)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            for (int i = 1; i <= 10; i++)
            {
                bool h = i % 2 == 1;
                gen.SpawnDiagnosticBranch(new Vector2(h ? 0f : 1.2f, baseY + i * 1.85f), 2.8f, PlannedPlatformKind.Moving,
                    h ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical, 1.45f, h ? 1.7f : 0.7f, MovingReachability.TimingBased);
            }
        }

        static void BuildEnemyScenario(PlatformGenerator gen, PlayerController pl, PlatformEnemyType type)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            for (int i = 1; i <= 10; i++)
            {
                float x = ((i % 2 == 1) ? 1.2f : -1.2f);
                var br = gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * 1.75f), 3.1f, PlannedPlatformKind.Static);
                if (i % 2 == 0)
                {
                    // Place enemy on the far side of the arrival branch (matching PlatformGenerator.TryPlaceEnemy)
                    float farSideNorm = x < 0f ? 0.15f : 0.85f;
                    gen.SpawnDiagnosticEnemy(br, type, farSideNorm, PlatformerMovementAxis.Horizontal, 0.45f, 0.55f, 1.8f);
                }
            }
        }

        static void BuildPowerupScenario(PlatformGenerator gen, PlayerController pl, ClimbPowerup kind)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            var puBranch = gen.SpawnDiagnosticBranch(new Vector2(0f, baseY + 2.55f), 3.2f, PlannedPlatformKind.Static);
            gen.SpawnDiagnosticPowerup(puBranch, kind);
            int topIdx = kind == ClimbPowerup.Rocket ? 24 : 14;
            for (int i = 2; i <= topIdx; i++)
            {
                float x = ((i % 2 == 1) ? 1.1f : -1.1f);
                var b = gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * 2.55f), 3.0f, PlannedPlatformKind.Static);
                if (kind == ClimbPowerup.Freeze && i == 3)
                    gen.SpawnDiagnosticEnemy(b, PlatformEnemyType.Moving, 0.25f, PlatformerMovementAxis.Horizontal, 0.45f, 0.55f, 2f);
            }
        }

        static void BuildMultistepDeadEndScenario(PlatformGenerator gen, PlayerController pl)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            // High tempting dead-end branch on the left (nothing reachable above it for 6m)
            gen.SpawnDiagnosticBranch(new Vector2(-2.2f, baseY + 2.8f), 2.8f, PlannedPlatformKind.Static);
            // Slightly lower stepping stone on the right that connects continuously upward
            gen.SpawnDiagnosticBranch(new Vector2(1.4f, baseY + 1.9f), 2.7f, PlannedPlatformKind.Static);
            for (int i = 2; i <= 10; i++)
            {
                float x = (i % 2 == 0) ? 2.1f : 0.7f;
                gen.SpawnDiagnosticBranch(new Vector2(x, baseY + 1.9f + (i - 1) * 2.1f), 2.7f, PlannedPlatformKind.Static);
            }
        }

        static void BuildPlannedStompScenario(PlatformGenerator gen, PlayerController pl)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            for (int i = 1; i <= 8; i++)
            {
                float x = (i % 2 == 1) ? 0.85f : -0.85f;
                bool enemyStep = i % 2 == 0;
                var br = gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * 2.35f), enemyStep ? 1.50f : 2.7f, PlannedPlatformKind.Static);
                if (enemyStep)
                    gen.SpawnDiagnosticEnemy(br, PlatformEnemyType.Static, 0.5f, PlatformerMovementAxis.Horizontal, 0f, 0f, 0f);
            }
        }

        static void BuildEmergencyLowerRecoveryScenario(PlatformGenerator gen, PlayerController pl)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(-2.5f, baseY - 1.2f), 3.2f, PlannedPlatformKind.Static); // Lower safety net
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 2.6f, PlannedPlatformKind.Breakable);
            gen.SpawnDiagnosticBranch(new Vector2(-1.4f, baseY + 1.4f), 2.7f, PlannedPlatformKind.Static);
            for (int i = 2; i <= 8; i++)
            {
                float x = (i % 2 == 0) ? 0.8f : -1.2f;
                gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * 1.85f), 2.8f, PlannedPlatformKind.Static);
            }
        }

        static void BuildRocketExitHazardsScenario(PlatformGenerator gen, PlayerController pl)
        {
            float baseY = pl.transform.position.y - 0.7f;
            gen.SpawnDiagnosticBranch(new Vector2(0f, baseY), 3.4f, PlannedPlatformKind.Static);
            var pu = gen.SpawnDiagnosticBranch(new Vector2(0f, baseY + 2.3f), 3.0f, PlannedPlatformKind.Static);
            gen.SpawnDiagnosticPowerup(pu, ClimbPowerup.Rocket);
            for (int i = 2; i <= 26; i++)
            {
                float x = (i % 2 == 0) ? 1.2f : -1.2f;
                var br = gen.SpawnDiagnosticBranch(new Vector2(x, baseY + i * 2.45f), 3.1f, PlannedPlatformKind.Static);
                if (i >= 10 && i % 3 == 0)
                    gen.SpawnDiagnosticEnemy(br, PlatformEnemyType.Moving, x < 0f ? 0.2f : 0.8f, PlatformerMovementAxis.Horizontal, 0.4f, 0.45f, 1.5f);
            }
        }
    }
}
