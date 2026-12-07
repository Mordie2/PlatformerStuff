using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public struct ReplayDivergenceReport
    {
        public bool diverged;
        public int firstDivergentTick;
        public float posError;
        public float velError;
        public Vector2 expectedPos;
        public Vector2 actualPos;
        public Vector2 expectedVel;
        public Vector2 actualVel;
        public int expectedScore;
        public int actualScore;
        public string reason;
    }

    public sealed class ClimbReplayController
    {
        readonly ReplayClimbInputSource inputSource = new ReplayClimbInputSource();
        ClimbRunRecording activeRecording;
        int nextCheckpointIdx;
        int playbackTick;
        bool isPlayingInputReplay;

        public ReplayClimbInputSource InputSource => inputSource;
        public bool IsInputReplayActive => isPlayingInputReplay;
        public bool IsRecordedPlaybackActive { get; private set; }
        public ClimbRunRecording ActiveRecording => activeRecording;
        public ReplayDivergenceReport Divergence { get; private set; }

        public string CompatibilityWarning { get; private set; } = string.Empty;

        public readonly List<string> diagnosticTrace = new List<string>(8);

        public bool StartInputReplay(ClimbRunRecording recording)
        {
            if (recording == null || recording.inputTimeline == null || recording.inputTimeline.Length == 0)
                return false;

            CompatibilityWarning = recording.IsCompatibleWithCurrentRules(out string compatWarn) ? string.Empty : compatWarn;
            activeRecording = recording;
            inputSource.LoadSamples(recording.inputTimeline);
            nextCheckpointIdx = 0;
            playbackTick = 0;
            isPlayingInputReplay = true;
            IsRecordedPlaybackActive = false;
            Divergence = default;
            diagnosticTrace.Clear();
            return true;
        }

        public void StartRecordedStatePlayback(ClimbRunRecording recording)
        {
            activeRecording = recording;
            isPlayingInputReplay = false;
            IsRecordedPlaybackActive = recording != null;
            Divergence = default;
        }

        public void Stop()
        {
            isPlayingInputReplay = false;
            IsRecordedPlaybackActive = false;
            inputSource.LoadSamples(null);
            nextCheckpointIdx = 0;
            playbackTick = 0;
        }

        public void CheckTickDivergence(PlayerController player, GameManager gameManager)
        {
            if (!isPlayingInputReplay || activeRecording == null || player == null || player.Body == null) return;
            playbackTick++;

            var cps = activeRecording.checkpoints;
            if (cps == null || nextCheckpointIdx >= cps.Count) return;

            while (nextCheckpointIdx < cps.Count && cps[nextCheckpointIdx].tick < playbackTick)
                nextCheckpointIdx++;

            if (nextCheckpointIdx < cps.Count && cps[nextCheckpointIdx].tick == playbackTick)
            {
                var expected = cps[nextCheckpointIdx];
                Vector2 actualPos = player.Body.position;
                Vector2 actualVel = player.Body.linearVelocity;
                int actualScore = gameManager != null ? gameManager.Score : 0;

                float pErr = Vector2.Distance(expected.position, actualPos);
                float vErr = Vector2.Distance(expected.velocity, actualVel);
                if (diagnosticTrace.Count < 8)
                    diagnosticTrace.Add($"t={playbackTick} exp=({expected.position.x:F3},{expected.position.y:F3}) v=({expected.velocity.x:F2},{expected.velocity.y:F2}) sc={expected.score} | act=({actualPos.x:F3},{actualPos.y:F3}) v=({actualVel.x:F2},{actualVel.y:F2}) sc={actualScore} in={player.CurrentHorizontalInput:F2}");
                if (!Divergence.diverged && (pErr > 0.08f || vErr > 0.35f || expected.score != actualScore))
                {
                    Divergence = new ReplayDivergenceReport
                    {
                        diverged = true,
                        firstDivergentTick = playbackTick,
                        posError = pErr,
                        velError = vErr,
                        expectedPos = expected.position,
                        actualPos = actualPos,
                        expectedVel = expected.velocity,
                        actualVel = actualVel,
                        expectedScore = expected.score,
                        actualScore = actualScore,
                        reason = $"State diverged at tick {playbackTick} (posErr={pErr:F3}, velErr={vErr:F3}, score {actualScore} vs {expected.score})."
                    };
                }
                nextCheckpointIdx++;
            }
        }

        public bool TrySampleRecordedState(int historyIndex, out FailureContextFrame frame)
        {
            if (activeRecording == null || activeRecording.failureHistory == null ||
                historyIndex < 0 || historyIndex >= activeRecording.failureHistory.Count)
            {
                frame = default;
                return false;
            }
            frame = activeRecording.failureHistory[historyIndex];
            return true;
        }
    }
}
