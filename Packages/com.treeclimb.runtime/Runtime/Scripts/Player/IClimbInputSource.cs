using UnityEngine;

namespace TreeClimb
{
    public interface IClimbInputSource
    {
        string SourceName { get; }
        bool IsAutomated { get; }
        float SampleHorizontalInput(PlayerController player, float fixedDeltaTime);
        void Reset();
    }
}
