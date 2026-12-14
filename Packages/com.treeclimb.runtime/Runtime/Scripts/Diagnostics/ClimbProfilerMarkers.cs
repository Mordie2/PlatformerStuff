using Unity.Profiling;

namespace TreeClimb
{
    public static class ClimbProfilerMarkers
    {
        public static readonly ProfilerMarker GenerateAhead = new ProfilerMarker("TreeClimb.GenerateAhead");
        public static readonly ProfilerMarker OrdinarySlot = new ProfilerMarker("TreeClimb.OrdinarySlot");
        public static readonly ProfilerMarker PatternSelect = new ProfilerMarker("TreeClimb.PatternSelect");
        public static readonly ProfilerMarker PatternPlan = new ProfilerMarker("TreeClimb.PatternPlan");
        public static readonly ProfilerMarker ReachabilityCheck = new ProfilerMarker("TreeClimb.ReachabilityCheck");
        public static readonly ProfilerMarker EnvelopeCheck = new ProfilerMarker("TreeClimb.EnvelopeCheck");
        public static readonly ProfilerMarker InstantiateSlot = new ProfilerMarker("TreeClimb.InstantiateSlot");
        public static readonly ProfilerMarker EnemyPlacement = new ProfilerMarker("TreeClimb.EnemyPlacement");
        public static readonly ProfilerMarker PowerupPlacement = new ProfilerMarker("TreeClimb.PowerupPlacement");
        public static readonly ProfilerMarker PlatformCleanup = new ProfilerMarker("TreeClimb.PlatformCleanup");
        public static readonly ProfilerMarker EnemyUpdate = new ProfilerMarker("TreeClimb.EnemyUpdate");
        public static readonly ProfilerMarker ProjectileUpdate = new ProfilerMarker("TreeClimb.ProjectileUpdate");
        public static readonly ProfilerMarker FreezeUpdate = new ProfilerMarker("TreeClimb.FreezeUpdate");
        public static readonly ProfilerMarker CameraUpdate = new ProfilerMarker("TreeClimb.CameraUpdate");
        public static readonly ProfilerMarker SceneryRefresh = new ProfilerMarker("TreeClimb.SceneryRefresh");
        public static readonly ProfilerMarker FeedbackUpdate = new ProfilerMarker("TreeClimb.FeedbackUpdate");
        public static readonly ProfilerMarker FeedbackEmit = new ProfilerMarker("TreeClimb.FeedbackEmit");
        public static readonly ProfilerMarker UIRefresh = new ProfilerMarker("TreeClimb.UIRefresh");
        public static readonly ProfilerMarker PlaytestPerception = new ProfilerMarker("TreeClimb.PlaytestPerception");
        public static readonly ProfilerMarker PlaytestTrajectory = new ProfilerMarker("TreeClimb.PlaytestTrajectory");
        public static readonly ProfilerMarker PlaytestEvaluation = new ProfilerMarker("TreeClimb.PlaytestEvaluation");
        public static readonly ProfilerMarker PlaytestDecision = new ProfilerMarker("TreeClimb.PlaytestDecision");
        public static readonly ProfilerMarker PlaytestAnalytics = new ProfilerMarker("TreeClimb.PlaytestAnalytics");
        public static readonly ProfilerMarker PlaytestReplay = new ProfilerMarker("TreeClimb.PlaytestReplay");
        public static readonly ProfilerMarker PlaytestOrchestration = new ProfilerMarker("TreeClimb.PlaytestOrchestration");
    }
}
