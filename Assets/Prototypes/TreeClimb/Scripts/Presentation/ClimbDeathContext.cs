using UnityEngine;
#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]
#endif

namespace TreeClimb
{
    public enum ClimbDeathReason
    {
        None = 0,
        BeeSting = 1,
        WaspContact = 2,
        WaspProjectile = 3,
        LethalCaterpillar = 4,
        BreakableBranchFall = 5,
        KnockbackFall = 6,
        OrdinaryFall = 7,
        Unknown = 8
    }

    public struct ClimbDeathContext
    {
        public ClimbDeathOrigin origin;
        public ClimbDeathReason reason;
        public string headline;
        public string detail;
        public Vector2 impactPosition;
        public Vector2 focusPosition;
        public PlatformEnemyType enemyType;
        public bool hasEnemySubject;
        public bool shooterAvailable;
        public bool usedProjectileFallback;
        public int scoreAtDeath;
        public float altitudeAtDeath;
        public bool hasConsumedBreakable;
        public Vector2 consumedBreakablePosition;
        public bool hasRecentKnockback;
        public Vector2 knockbackPosition;

        public bool IsEnemyDeath =>
            origin == ClimbDeathOrigin.StaticEnemy ||
            origin == ClimbDeathOrigin.MovingEnemy ||
            origin == ClimbDeathOrigin.ShootingEnemy ||
            origin == ClimbDeathOrigin.Projectile;

        public Color AccentColor
        {
            get
            {
                switch (reason)
                {
                    case ClimbDeathReason.BeeSting:
                        return new Color(1f, 0.80f, 0.24f, 1f);
                    case ClimbDeathReason.WaspContact:
                    case ClimbDeathReason.WaspProjectile:
                        return new Color(1f, 0.52f, 0.18f, 1f);
                    case ClimbDeathReason.LethalCaterpillar:
                        return new Color(0.56f, 0.84f, 0.36f, 1f);
                    case ClimbDeathReason.BreakableBranchFall:
                        return new Color(0.88f, 0.64f, 0.38f, 1f);
                    case ClimbDeathReason.KnockbackFall:
                        return new Color(0.76f, 0.86f, 0.42f, 1f);
                    default:
                        return new Color(0.72f, 0.86f, 0.80f, 1f);
                }
            }
        }

        public static string FormatHeadline(ClimbDeathReason reason)
        {
            switch (reason)
            {
                case ClimbDeathReason.BeeSting: return "Stung by a bee!";
                case ClimbDeathReason.WaspProjectile: return "Hit by a wasp's shot!";
                case ClimbDeathReason.WaspContact: return "Attacked by a wasp!";
                case ClimbDeathReason.LethalCaterpillar: return "Caught by a caterpillar!";
                case ClimbDeathReason.BreakableBranchFall: return "The branch gave way!";
                case ClimbDeathReason.KnockbackFall: return "Knocked off a branch!";
                case ClimbDeathReason.OrdinaryFall: return "Lost your footing!";
                default: return "Better luck next climb!";
            }
        }

        public static ClimbDeathContext Capture(
            ClimbDeathOrigin origin,
            Vector2 hazardPosition,
            Vector2 playerPosition,
            int scoreAtDeath,
            float altitudeAtDeath,
            PlatformEnemy enemy,
            EnemyProjectile shot,
            bool shooterVisibleInView,
            bool hasUnrecoveredKnockback,
            Vector2 knockbackPosition,
            bool recentBreakable,
            Vector2 breakablePosition)
        {
            var ctx = new ClimbDeathContext
            {
                origin = origin,
                impactPosition = hazardPosition,
                focusPosition = hazardPosition,
                scoreAtDeath = scoreAtDeath,
                altitudeAtDeath = altitudeAtDeath,
                hasConsumedBreakable = recentBreakable,
                consumedBreakablePosition = breakablePosition,
                hasRecentKnockback = hasUnrecoveredKnockback,
                knockbackPosition = knockbackPosition
            };

            switch (origin)
            {
                case ClimbDeathOrigin.MovingEnemy:
                    ctx.reason = ClimbDeathReason.BeeSting;
                    ctx.enemyType = PlatformEnemyType.Moving;
                    ctx.hasEnemySubject = enemy != null && enemy.IsAlive;
                    if (ctx.hasEnemySubject) ctx.focusPosition = SubjectCenter(enemy, hazardPosition);
                    ctx.detail = "Mid-air bee collision";
                    break;

                case ClimbDeathOrigin.ShootingEnemy:
                    ctx.reason = ClimbDeathReason.WaspContact;
                    ctx.enemyType = PlatformEnemyType.Shooting;
                    ctx.hasEnemySubject = enemy != null && enemy.IsAlive;
                    ctx.shooterAvailable = ctx.hasEnemySubject;
                    if (ctx.hasEnemySubject) ctx.focusPosition = SubjectCenter(enemy, hazardPosition);
                    ctx.detail = "Direct wasp collision";
                    break;

                case ClimbDeathOrigin.Projectile:
                    ctx.reason = ClimbDeathReason.WaspProjectile;
                    ctx.enemyType = PlatformEnemyType.Shooting;
                    bool ownerValid = enemy != null && enemy.IsAlive && (shot == null || shot.HasValidOwner);
                    ctx.shooterAvailable = ownerValid;
                    ctx.hasEnemySubject = ownerValid;
                    if (ownerValid && shooterVisibleInView)
                    {
                        ctx.focusPosition = SubjectCenter(enemy, hazardPosition);
                        ctx.usedProjectileFallback = false;
                        ctx.detail = "Wasp ranged shot";
                    }
                    else
                    {
                        ctx.focusPosition = hazardPosition;
                        ctx.usedProjectileFallback = true;
                        ctx.detail = ownerValid ? "Long-range wasp shot" : "Stray wasp shot";
                    }
                    break;

                case ClimbDeathOrigin.StaticEnemy:
                    ctx.reason = ClimbDeathReason.LethalCaterpillar;
                    ctx.enemyType = PlatformEnemyType.Static;
                    ctx.hasEnemySubject = enemy != null && enemy.IsAlive;
                    if (ctx.hasEnemySubject) ctx.focusPosition = SubjectCenter(enemy, hazardPosition);
                    ctx.detail = "Branch hazard contact";
                    break;

                case ClimbDeathOrigin.Fall:
                    if (hasUnrecoveredKnockback)
                    {
                        ctx.reason = ClimbDeathReason.KnockbackFall;
                        ctx.detail = "Caterpillar knockback";
                    }
                    else if (recentBreakable)
                    {
                        ctx.reason = ClimbDeathReason.BreakableBranchFall;
                        ctx.detail = "Fell after a snapping branch";
                    }
                    else
                    {
                        ctx.reason = ClimbDeathReason.OrdinaryFall;
                        ctx.detail = "Missed the next branch";
                    }
                    ctx.focusPosition = playerPosition;
                    break;

                default:
                    ctx.reason = ClimbDeathReason.Unknown;
                    ctx.detail = string.Empty;
                    ctx.focusPosition = playerPosition;
                    break;
            }

            ctx.headline = FormatHeadline(ctx.reason);
            return ctx;
        }

        static Vector2 SubjectCenter(PlatformEnemy enemy, Vector2 fallback)
        {
            if (enemy == null) return fallback;
            var art = enemy.Artwork;
            if (art != null) return art.bounds.center;
            return enemy.transform.position;
        }
    }
}
