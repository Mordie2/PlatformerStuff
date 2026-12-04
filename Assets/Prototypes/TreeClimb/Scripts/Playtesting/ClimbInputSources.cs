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

    public interface IClimbAgentBrain
    {
        float DecideHorizontalInput(PlayerController player, float fixedDeltaTime);
        void ResetRunState();
    }

    public sealed class HumanClimbInputSource : IClimbInputSource
    {
        public string SourceName => "Human";
        public bool IsAutomated => false;

        public float SampleHorizontalInput(PlayerController player, float fixedDeltaTime)
        {
            return player != null ? player.SampleHumanInput(fixedDeltaTime) : 0f;
        }

        public void Reset() { }
    }

    public sealed class AgentClimbInputSource : IClimbInputSource
    {
        readonly IClimbAgentBrain brain;
        public bool ManualTakeoverActive { get; set; }
        public bool HasMixedControl { get; private set; }

        public string SourceName => ManualTakeoverActive ? "Agent (Manual Takeover)" : "Agent";
        public bool IsAutomated => !ManualTakeoverActive;

        public AgentClimbInputSource(IClimbAgentBrain agentBrain)
        {
            brain = agentBrain;
        }

        public void SetManualTakeover(bool active)
        {
            if (ManualTakeoverActive == active) return;
            ManualTakeoverActive = active;
            if (active) HasMixedControl = true;
        }

        public float SampleHorizontalInput(PlayerController player, float fixedDeltaTime)
        {
            if (player == null) return 0f;
            if (ManualTakeoverActive)
            {
                HasMixedControl = true;
                return player.SampleHumanInput(fixedDeltaTime);
            }
            return brain != null ? Mathf.Clamp(brain.DecideHorizontalInput(player, fixedDeltaTime), -1f, 1f) : 0f;
        }

        public void Reset()
        {
            ManualTakeoverActive = false;
            HasMixedControl = false;
            brain?.ResetRunState();
        }
    }

    public sealed class ReplayClimbInputSource : IClimbInputSource
    {
        float[] samples;
        int tickIndex;
        public int CurrentTick => tickIndex;
        public int SampleCount => samples != null ? samples.Length : 0;
        public bool FinishedSamples => samples == null || tickIndex >= samples.Length;

        public string SourceName => "Replay";
        public bool IsAutomated => true;

        public ReplayClimbInputSource(float[] recordedInputs = null)
        {
            samples = recordedInputs;
            tickIndex = 0;
        }

        public void LoadSamples(float[] recordedInputs)
        {
            samples = recordedInputs;
            tickIndex = 0;
        }

        public float SampleHorizontalInput(PlayerController player, float fixedDeltaTime)
        {
            if (samples == null || tickIndex >= samples.Length) return 0f;
            float value = samples[tickIndex];
            tickIndex++;
            return Mathf.Clamp(value, -1f, 1f);
        }

        public void Reset()
        {
            tickIndex = 0;
        }
    }
}
