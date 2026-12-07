using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TreeClimb
{
    [Serializable]
    public struct ReplayCheckpoint
    {
        public int tick;
        public float simTime;
        public Vector2 position;
        public Vector2 velocity;
        public int score;
        public int bounceCount;
    }

    [Serializable]
    public sealed class ClimbRunRecording
    {
        public const int CurrentFormatVersion = 2;
        public const int CurrentGenerationRulesVersion = 2;
        public const int CurrentBiomeContractVersion = 1;
        public const int MaxRecordedInputTicks = 72000;

        public int formatVersion = CurrentFormatVersion;
        public int generationRulesVersion = CurrentGenerationRulesVersion;
        public int biomeContractVersion = CurrentBiomeContractVersion;
        public PlaytestSessionMetadata metadata;
        public ClimbRunSummary summary;
        public RecordingDetailMode detailMode;
        public float fixedDeltaTime = 0.02f;
        public int recordedTickCount;
        public float[] inputTimeline;
        public List<ReplayCheckpoint> checkpoints = new List<ReplayCheckpoint>(512);
        public List<FailureContextFrame> failureHistory = new List<FailureContextFrame>(180);
        public List<CandidateEvaluation> failureCandidates = new List<CandidateEvaluation>(32);

        public static bool TryLoadFromJson(string json, out ClimbRunRecording recording, out string error)
        {
            recording = null;
            error = string.Empty;
            if (string.IsNullOrEmpty(json))
            {
                error = "Recording JSON is empty.";
                return false;
            }
            try
            {
                recording = JsonUtility.FromJson<ClimbRunRecording>(json);
                if (recording == null)
                {
                    error = "Failed to deserialize ClimbRunRecording.";
                    return false;
                }
                if (recording.formatVersion <= 0 || recording.formatVersion > CurrentFormatVersion)
                {
                    error = $"Unsupported recording format version {recording.formatVersion} (supported <= {CurrentFormatVersion}).";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool IsCompatibleWithCurrentRules(out string reason)
        {
            if (generationRulesVersion != CurrentGenerationRulesVersion || biomeContractVersion != CurrentBiomeContractVersion)
            {
                reason = $"Recording uses rules v{generationRulesVersion}/biome v{biomeContractVersion} (current: rules v{CurrentGenerationRulesVersion}/biome v{CurrentBiomeContractVersion}); deterministic replay may diverge.";
                return false;
            }
            reason = string.Empty;
            return true;
        }
    }

    public sealed class ClimbRunRecorder
    {
        readonly List<float> inputBuffer = new List<float>(4096);
        readonly List<ReplayCheckpoint> checkpoints = new List<ReplayCheckpoint>(512);
        RecordingDetailMode detailMode;
        bool active;
        int tickCount;

        public bool IsActive => active;
        public int RecordedTickCount => tickCount;

        public void BeginRecording(RecordingDetailMode mode)
        {
            detailMode = mode;
            inputBuffer.Clear();
            checkpoints.Clear();
            tickCount = 0;
            active = mode != RecordingDetailMode.SummaryOnly;
        }

        public void RecordTick(int tick, float simTime, PlayerController player, GameManager gameManager)
        {
            if (!active || player == null || player.Body == null) return;
            using (ClimbProfilerMarkers.PlaytestReplay.Auto())
            {
                tickCount++;
                if ((detailMode == RecordingDetailMode.FullRunRecording || detailMode == RecordingDetailMode.DiagnosticRecording)
                    && inputBuffer.Count < ClimbRunRecording.MaxRecordedInputTicks)
                {
                    inputBuffer.Add(player.CurrentHorizontalInput);
                }

                if ((tick % 10) == 0 || tick == 1)
                {
                    checkpoints.Add(new ReplayCheckpoint
                    {
                        tick = tick,
                        simTime = simTime,
                        position = player.Body.position,
                        velocity = player.Body.linearVelocity,
                        score = gameManager != null ? gameManager.Score : 0,
                        bounceCount = player.BounceCount
                    });
                }
            }
        }

        public ClimbRunRecording FinalizeRecording(
            in PlaytestSessionMetadata meta,
            in ClimbRunSummary summary,
            ClimbFailureClassifier classifier,
            ClimbPlaytestAgent agent)
        {
            active = false;
            var stampedMeta = meta;
            if (stampedMeta.generationRulesVersion <= 0) stampedMeta.generationRulesVersion = ClimbRunRecording.CurrentGenerationRulesVersion;
            if (stampedMeta.biomeContractVersion <= 0) stampedMeta.biomeContractVersion = ClimbRunRecording.CurrentBiomeContractVersion;
            var rec = new ClimbRunRecording
            {
                formatVersion = ClimbRunRecording.CurrentFormatVersion,
                generationRulesVersion = stampedMeta.generationRulesVersion,
                biomeContractVersion = stampedMeta.biomeContractVersion,
                metadata = stampedMeta,
                summary = summary,
                detailMode = detailMode,
                fixedDeltaTime = Time.fixedDeltaTime,
                recordedTickCount = tickCount,
                inputTimeline = inputBuffer.Count > 0 ? inputBuffer.ToArray() : Array.Empty<float>()
            };
            rec.checkpoints.AddRange(checkpoints);

            if (classifier != null && detailMode >= RecordingDetailMode.FailureRecording)
                classifier.CopyHistory(rec.failureHistory);

            if (agent != null && detailMode >= RecordingDetailMode.FailureRecording)
            {
                var evals = agent.Evaluator.LastEvaluations;
                int limit = Mathf.Min(32, evals.Count);
                for (int i = 0; i < limit; i++)
                    rec.failureCandidates.Add(evals[i]);
            }
            return rec;
        }

        public static string SaveRecordingFile(ClimbRunRecording recording, string directory)
        {
            if (recording == null) return string.Empty;
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, $"recording_{recording.summary.runId}.json");
            File.WriteAllText(path, JsonUtility.ToJson(recording, false));
            return path;
        }
    }
}
