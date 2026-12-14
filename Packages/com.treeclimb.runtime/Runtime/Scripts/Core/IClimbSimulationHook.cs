namespace TreeClimb
{
    public interface IClimbSimulationHook
    {
        bool IsSimulationActive { get; }
        bool IsBatchExperiment { get; }
        bool IsReplayActive { get; }
        bool IsInteractiveSpectator { get; }
    }
}
