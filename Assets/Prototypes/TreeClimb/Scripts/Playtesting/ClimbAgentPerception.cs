using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public struct PlayerPerception
    {
        public Vector2 position;
        public Vector2 velocity;
        public float currentInput;
        public float highestY;
        public float feetY;
        public Vector2 colliderSize;
        public float horizontalLimit;
        public bool screenWrapping;
        public float moveSpeed;
        public float acceleration;
        public float deceleration;
        public float bounceSpeed;
        public float boostedBounceSpeed;
        public float springSpeedMultiplier;
        public bool hasBoost;
        public float gravity;
        public float windStrength;
        public bool isFlying;
        public bool debugFlying;
        public float flightRemaining;
        public float rocketSpeed;
        public float rocketSteeringMultiplier;
        public bool protectedFromEnemies;
        public float protectionRemaining;
        public float knockbackRemaining;
        public float freezeRemaining;
        public int score;
        public float cameraY;
        public float cameraHalfHeight;
        public float cameraHalfWidth;
    }

    public struct PerceivedPlatform
    {
        public int branchId;
        public int spawnIndex;
        public Vector2 position;
        public Vector2 velocity;
        public float topY;
        public float width;
        public float halfHeight;
        public PlannedPlatformKind kind;
        public PlatformerMovingPlatform mover;
        public PlatformerMovementAxis moveAxis;
        public bool isBreaking;
        public bool hasEnemy;
        public int enemyIndex;
        public bool hasPickup;
        public int pickupIndex;
        public string patternId;
        public PatternArchetype patternArchetype;
        public int patternInstanceId;
        public int indexInPattern;
        public int patternLength;
        public bool isOptionalBranch;
        public float inferredSpeed;
        public Vector2 inferredMinPos;
        public Vector2 inferredMaxPos;
    }

    public struct PerceivedEnemy
    {
        public int enemyId;
        public PlatformEnemy enemy;
        public PlatformEnemyShooter shooter;
        public PlatformEnemyType type;
        public Vector2 position;
        public Vector2 velocity;
        public Vector2 extents;
        public bool isFrozen;
        public bool isLethal;
        public bool showingShotWarning;
        public float timeUntilShot;
        public bool isMoving;
        public PlatformerMovementAxis moveAxis;
        public int platformIndex;
    }

    public struct PerceivedProjectile
    {
        public int projectileId;
        public Vector2 position;
        public Vector2 velocity;
        public float radius;
        public float remainingLifetime;
    }

    public struct PerceivedPickup
    {
        public int pickupId;
        public ClimbPowerup kind;
        public Vector2 position;
        public Vector2 extents;
        public int platformIndex;
    }

    public sealed class PerceptionSnapshot
    {
        public AgentPerceptionMode mode;
        public float perceptionMinY;
        public float perceptionMaxY;
        public PlayerPerception player;
        public readonly List<PerceivedPlatform> platforms = new List<PerceivedPlatform>(48);
        public readonly List<PerceivedEnemy> enemies = new List<PerceivedEnemy>(24);
        public readonly List<PerceivedProjectile> projectiles = new List<PerceivedProjectile>(24);
        public readonly List<PerceivedPickup> pickups = new List<PerceivedPickup>(16);
        public readonly List<PlannedPlatformSlot> oraclePlannedSlots = new List<PlannedPlatformSlot>(12);

        public void Clear()
        {
            platforms.Clear();
            enemies.Clear();
            projectiles.Clear();
            pickups.Clear();
            oraclePlannedSlots.Clear();
        }
    }

    public sealed class ClimbAgentPerception
    {
        struct ObservedMotion
        {
            public Vector2 lastPos;
            public float lastTime;
            public Vector2 smoothedVel;
            public Vector2 minPos;
            public Vector2 maxPos;
        }

        readonly Dictionary<int, ObservedMotion> motionMemory = new Dictionary<int, ObservedMotion>(64);
        readonly List<int> pruneScratch = new List<int>(32);

        public void Reset()
        {
            motionMemory.Clear();
            pruneScratch.Clear();
        }

        public void Capture(
            GameManager gameManager,
            PlayerController player,
            PlatformGenerator generator,
            ClimbAgentProfile profile,
            PerceptionSnapshot snapshot,
            float simTime = -1f)
        {
            using (ClimbProfilerMarkers.PlaytestPerception.Auto())
            {
                snapshot.Clear();
                if (gameManager == null || player == null || generator == null || player.Body == null) return;

                AgentPerceptionMode mode = profile != null ? profile.perceptionMode : AgentPerceptionMode.HumanLike;
                float range = profile != null ? Mathf.Max(4f, profile.perceptionDistance) : 14f;
                snapshot.mode = mode;

                Camera cam = gameManager.viewCamera;
                float camY = cam != null ? cam.transform.position.y : player.Body.position.y;
                float camHalfH = cam != null ? cam.orthographicSize : 7f;
                float camHalfW = cam != null ? cam.orthographicSize * cam.aspect : 5.5f;

                var shape = player.PlayerShape;
                Vector3 scale = player.transform.lossyScale;
                Vector2 colSize = shape != null
                    ? new Vector2(shape.size.x * Mathf.Abs(scale.x), shape.size.y * Mathf.Abs(scale.y))
                    : new Vector2(0.7f, 0.7f);
                Vector2 colOffset = shape != null
                    ? new Vector2(shape.offset.x * scale.x, shape.offset.y * scale.y)
                    : Vector2.zero;

                bool debugFlying = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                debugFlying = player.DebugFlying;
#endif

                snapshot.player = new PlayerPerception
                {
                    position = player.Body.position,
                    velocity = player.Body.linearVelocity,
                    currentInput = player.CurrentHorizontalInput,
                    highestY = player.HighestY,
                    feetY = player.Body.position.y + colOffset.y - colSize.y * 0.5f,
                    colliderSize = colSize,
                    horizontalLimit = player.horizontalLimit,
                    screenWrapping = player.screenWrapping,
                    moveSpeed = player.moveSpeed,
                    acceleration = player.acceleration,
                    deceleration = player.deceleration,
                    bounceSpeed = player.bounceSpeed,
                    boostedBounceSpeed = player.boostedBounceSpeed,
                    springSpeedMultiplier = player.springSpeedMultiplier,
                    hasBoost = player.HasBoost,
                    gravity = player.Gravity,
                    windStrength = player.windStrength,
                    isFlying = player.IsFlying,
                    debugFlying = debugFlying,
                    flightRemaining = player.FlightRemaining,
                    rocketSpeed = player.rocketSpeed,
                    rocketSteeringMultiplier = player.rocketSteeringMultiplier,
                    protectedFromEnemies = player.ProtectedFromEnemies,
                    protectionRemaining = player.ProtectionRemaining,
                    knockbackRemaining = player.KnockbackRemaining,
                    freezeRemaining = generator.FreezeRemaining,
                    score = gameManager.Score,
                    cameraY = camY,
                    cameraHalfHeight = camHalfH,
                    cameraHalfWidth = camHalfW
                };

                float playerY = player.Body.position.y;
                float minY = mode == AgentPerceptionMode.HumanLike
                    ? Mathf.Max(playerY - range * 0.75f, camY - camHalfH - 1.25f)
                    : playerY - Mathf.Max(8f, range * 0.65f);
                float maxY = mode == AgentPerceptionMode.HumanLike
                    ? Mathf.Min(playerY + range, camY + camHalfH + 1.5f)
                    : playerY + range;

                snapshot.perceptionMinY = minY;
                snapshot.perceptionMaxY = maxY;

                float now = simTime >= 0f ? simTime : Time.time;
                int count = generator.LiveBranchCount;
                for (int i = 0; i < count; i++)
                {
                    if (!generator.TryGetLiveBranch(i, out var branch)) continue;
                    if (branch.shape == null || !branch.shape.isActiveAndEnabled) continue;

                    Bounds bounds = branch.shape.bounds;
                    Vector2 physicsOffset = Vector2.zero;
                    if (branch.mover != null && branch.mover.Body != null)
                    {
                        Vector3 ls = branch.transform.lossyScale;
                        Vector2 bodyPos = branch.mover.Body.position;
                        physicsOffset = bodyPos - (Vector2)branch.transform.position;
                        Vector2 center = bodyPos + new Vector2(branch.shape.offset.x * ls.x, branch.shape.offset.y * ls.y);
                        Vector2 size = new Vector2(Mathf.Abs(branch.shape.size.x * ls.x), Mathf.Abs(branch.shape.size.y * ls.y));
                        bounds = new Bounds(center, new Vector3(size.x, size.y, bounds.size.z));
                    }
                    Vector2 pos = bounds.center;
                    if (pos.y + bounds.extents.y < minY || pos.y - bounds.extents.y > maxY) continue;

                    bool isBreakable = branch.breakable != null;
                    if (isBreakable && branch.breakable.IsBreaking) continue;

                    int platId = branch.shape.GetInstanceID();
                    Vector2 observedVel = UpdateMotionObservation(platId, pos, now);
                    Vector2 vel = mode == AgentPerceptionMode.HumanLike
                        ? observedVel
                        : (branch.mover != null ? branch.mover.StepVelocity : Vector2.zero);

                    motionMemory.TryGetValue(platId, out var mem);

                    PlannedPlatformKind kind = branch.mover != null ? PlannedPlatformKind.Moving :
                        isBreakable ? PlannedPlatformKind.Breakable : PlannedPlatformKind.Static;

                    int platIndex = snapshot.platforms.Count;
                    int enemyIndex = -1;
                    int pickupIndex = -1;

                    if (branch.enemy != null && branch.enemy.IsAlive)
                    {
                        var e = branch.enemy;
                        Bounds eb = e.CurrentPhysicsBounds;
                        int eid = e.GetInstanceID();
                        Vector2 eObsVel = UpdateMotionObservation(eid, eb.center, now);
                        Vector2 eVel = mode == AgentPerceptionMode.HumanLike ? eObsVel : e.StepVelocity;
                        PlatformEnemyShooter shooter = e.Type == PlatformEnemyType.Shooting ? e.GetComponent<PlatformEnemyShooter>() : null;

                        enemyIndex = snapshot.enemies.Count;
                        snapshot.enemies.Add(new PerceivedEnemy
                        {
                            enemyId = eid,
                            enemy = e,
                            shooter = shooter,
                            type = e.Type,
                            position = eb.center,
                            velocity = eVel,
                            extents = eb.extents,
                            isFrozen = e.IsFrozen,
                            isLethal = e.IsLethal,
                            showingShotWarning = e.IsShowingShotWarning,
                            timeUntilShot = mode == AgentPerceptionMode.Oracle && shooter != null ? shooter.TimeUntilNextShot : -1f,
                            isMoving = e.Type == PlatformEnemyType.Moving,
                            moveAxis = e.movementAxis,
                            platformIndex = platIndex
                        });
                    }

                    if (branch.pickup != null && branch.pickup.isActiveAndEnabled)
                    {
                        var pu = branch.pickup;
                        Bounds pb = pu.GetComponent<BoxCollider2D>() != null
                            ? pu.GetComponent<BoxCollider2D>().bounds
                            : new Bounds(pu.transform.position, new Vector3(0.6f, 0.6f, 0f));
                        if (physicsOffset != Vector2.zero)
                            pb.center += (Vector3)physicsOffset;
                        pickupIndex = snapshot.pickups.Count;
                        snapshot.pickups.Add(new PerceivedPickup
                        {
                            pickupId = pu.GetInstanceID(),
                            kind = pu.Kind,
                            position = pb.center,
                            extents = pb.extents,
                            platformIndex = platIndex
                        });
                    }

                    snapshot.platforms.Add(new PerceivedPlatform
                    {
                        branchId = platId,
                        spawnIndex = branch.spawnIndex,
                        position = pos,
                        velocity = vel,
                        topY = bounds.max.y,
                        width = branch.worldWidth > 0f ? branch.worldWidth : bounds.size.x,
                        halfHeight = bounds.extents.y,
                        kind = kind,
                        mover = branch.mover,
                        moveAxis = branch.mover != null ? branch.mover.axis : PlatformerMovementAxis.Horizontal,
                        isBreaking = isBreakable && branch.breakable.IsBreaking,
                        hasEnemy = enemyIndex >= 0,
                        enemyIndex = enemyIndex,
                        hasPickup = pickupIndex >= 0,
                        pickupIndex = pickupIndex,
                        patternId = mode == AgentPerceptionMode.HumanLike ? string.Empty : branch.patternId,
                        patternArchetype = branch.patternArchetype,
                        patternInstanceId = mode == AgentPerceptionMode.HumanLike ? 0 : branch.patternInstanceId,
                        indexInPattern = branch.indexInPattern,
                        patternLength = branch.patternLength,
                        isOptionalBranch = branch.isOptionalBranch,
                        inferredSpeed = vel.magnitude,
                        inferredMinPos = mem.lastTime > 0f ? mem.minPos : pos,
                        inferredMaxPos = mem.lastTime > 0f ? mem.maxPos : pos
                    });
                }

                var activeProj = generator.ProjectilePool.ActiveProjectiles;
                for (int i = 0; i < activeProj.Count; i++)
                {
                    var proj = activeProj[i];
                    if (proj == null || !proj.isActiveAndEnabled) continue;
                    Vector2 pPos = proj.Body != null ? proj.Body.position : (Vector2)proj.transform.position;
                    if (pPos.y < minY - 2f || pPos.y > maxY + 2f) continue;

                    snapshot.projectiles.Add(new PerceivedProjectile
                    {
                        projectileId = proj.GetInstanceID(),
                        position = pPos,
                        velocity = proj.Velocity,
                        radius = Mathf.Abs(proj.transform.lossyScale.x) * 0.5f,
                        remainingLifetime = proj.RemainingLifetime
                    });
                }

                if (mode == AgentPerceptionMode.Oracle)
                    generator.CopyPlannedQueueForOracle(snapshot.oraclePlannedSlots);

                if (motionMemory.Count > 128)
                    PruneOldMotion(now - 6f);
            }
        }

        Vector2 UpdateMotionObservation(int id, Vector2 pos, float now)
        {
            if (motionMemory.TryGetValue(id, out var mem))
            {
                float dt = now - mem.lastTime;
                if (dt > 0.0001f && dt < 0.5f)
                {
                    Vector2 instVel = (pos - mem.lastPos) / dt;
                    mem.smoothedVel = Vector2.Lerp(mem.smoothedVel, instVel, 0.45f);
                }
                else if (dt >= 0.5f)
                {
                    mem.smoothedVel = Vector2.zero;
                }
                mem.lastPos = pos;
                mem.lastTime = now;
                mem.minPos = Vector2.Min(mem.minPos, pos);
                mem.maxPos = Vector2.Max(mem.maxPos, pos);
                motionMemory[id] = mem;
                return mem.smoothedVel;
            }

            motionMemory[id] = new ObservedMotion
            {
                lastPos = pos,
                lastTime = now,
                smoothedVel = Vector2.zero,
                minPos = pos,
                maxPos = pos
            };
            return Vector2.zero;
        }

        void PruneOldMotion(float cutoff)
        {
            pruneScratch.Clear();
            foreach (var kv in motionMemory)
            {
                if (kv.Value.lastTime < cutoff) pruneScratch.Add(kv.Key);
            }
            for (int i = 0; i < pruneScratch.Count; i++)
                motionMemory.Remove(pruneScratch[i]);
            pruneScratch.Clear();
        }
    }
}
