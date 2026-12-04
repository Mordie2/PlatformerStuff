using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TreeClimb
{
    public enum ClimbGhostSourceKind
    {
        MostRecentEligible = 0,
        LastHuman = 1,
        LastAutomated = 2,
        BestRecorded = 3,
        SavedRecording = 4
    }

    public enum ClimbGhostRunOrigin
    {
        Human = 0,
        Automated = 1
    }

    [Flags]
    public enum ClimbGhostPowerupFlags : byte
    {
        None = 0,
        Spring = 1 << 0,
        Freeze = 1 << 1,
        Rocket = 1 << 2,
        Protected = 1 << 3
    }

    [Serializable]
    public struct ClimbGhostSample
    {
        public float simTime;
        public float posX;
        public float posY;
        public float velX;
        public float velY;
        public sbyte facingSign;
        public int score;
        public float maxAltitude;
        public byte flags;
        public float squashY;
    }

    [Serializable]
    public sealed class ClimbGhostRecording
    {
        public const int CurrentFormatVersion = 1;
        public const int MaxSamples = 12000;
        public const float BaseSampleInterval = 0.04f; // 25 Hz nominal capture rate

        public int formatVersion = CurrentFormatVersion;
        public ClimbGhostRunOrigin runOrigin;
        public int seed;
        public string agentProfileName = string.Empty;
        public string gameplayProfileName = string.Empty;
        public int finalScore;
        public float maxAltitude;
        public float duration;
        public string terminationReason = string.Empty;
        public string timestampUtc = string.Empty;
        public List<ClimbGhostSample> samples = new List<ClimbGhostSample>(512);

        [NonSerialized] float currentSampleInterval = BaseSampleInterval;
        [NonSerialized] float nextSampleSimTime;

        public float EffectiveSampleInterval => currentSampleInterval;
        public bool IsValid => samples != null && samples.Count > 0;

        public void ResetForCapture(ClimbGhostRunOrigin origin, int runSeed, string agentName, string gpName)
        {
            formatVersion = CurrentFormatVersion;
            runOrigin = origin;
            seed = runSeed;
            agentProfileName = agentName ?? string.Empty;
            gameplayProfileName = gpName ?? string.Empty;
            finalScore = 0;
            maxAltitude = 0f;
            duration = 0f;
            terminationReason = string.Empty;
            timestampUtc = string.Empty;
            currentSampleInterval = BaseSampleInterval;
            nextSampleSimTime = 0f;
            if (samples == null) samples = new List<ClimbGhostSample>(512);
            else samples.Clear();
        }

        public bool ShouldCaptureAt(float simTime)
        {
            return samples.Count == 0 || simTime >= nextSampleSimTime - 0.0001f;
        }

        public void AddSampleBounded(in ClimbGhostSample sample)
        {
            if (samples.Count >= MaxSamples)
                DecimateInPlace();

            samples.Add(sample);
            nextSampleSimTime = sample.simTime + currentSampleInterval;
        }

        public void FinalizeCapture(int score, float maxAlt, float runDuration, string reason, in ClimbGhostSample finalSample)
        {
            if (samples.Count == 0 || finalSample.simTime > samples[samples.Count - 1].simTime + 0.005f)
            {
                if (samples.Count >= MaxSamples)
                    DecimateInPlace();
                samples.Add(finalSample);
            }
            else
            {
                samples[samples.Count - 1] = finalSample;
            }

            finalScore = score;
            maxAltitude = maxAlt;
            duration = Mathf.Max(runDuration, samples.Count > 0 ? samples[samples.Count - 1].simTime : 0f);
            terminationReason = reason ?? string.Empty;
            timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        }

        void DecimateInPlace()
        {
            int count = samples.Count;
            if (count <= 4) return;
            // Uniform 2x decimation while preserving index 0 and exact temporal order.
            int write = 1;
            for (int read = 2; read < count; read += 2)
                samples[write++] = samples[read];
            if (samples[write - 1].simTime < samples[count - 1].simTime - 0.0001f)
                samples[write++] = samples[count - 1];
            samples.RemoveRange(write, count - write);
            currentSampleInterval *= 2f;
        }

        public bool EvaluateAt(float simTime, float horizontalLimit, bool wrap, out ClimbGhostSample result, out bool finished)
        {
            result = default;
            finished = false;
            if (samples == null || samples.Count == 0) return false;

            int n = samples.Count;
            if (simTime <= samples[0].simTime)
            {
                result = samples[0];
                return true;
            }

            if (simTime >= samples[n - 1].simTime)
            {
                result = samples[n - 1];
                finished = true;
                return true;
            }

            int lo = 0;
            int hi = n - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (samples[mid].simTime <= simTime) lo = mid;
                else hi = mid;
            }

            var a = samples[lo];
            var b = samples[hi];
            float dt = Mathf.Max(0.0001f, b.simTime - a.simTime);
            float t = Mathf.Clamp01((simTime - a.simTime) / dt);

            float interpX;
            if (wrap && horizontalLimit > 0.1f && Mathf.Abs(b.posX - a.posX) > horizontalLimit * 1.05f)
            {
                float period = horizontalLimit * 2f;
                float shortest = Mathf.Repeat((b.posX - a.posX) + horizontalLimit, period) - horizontalLimit;
                interpX = Mathf.Repeat((a.posX + shortest * t) + horizontalLimit, period) - horizontalLimit;
            }
            else
            {
                interpX = Mathf.Lerp(a.posX, b.posX, t);
            }

            result = new ClimbGhostSample
            {
                simTime = simTime,
                posX = interpX,
                posY = Mathf.Lerp(a.posY, b.posY, t),
                velX = Mathf.Lerp(a.velX, b.velX, t),
                velY = Mathf.Lerp(a.velY, b.velY, t),
                facingSign = t < 0.5f ? a.facingSign : b.facingSign,
                score = Mathf.RoundToInt(Mathf.Lerp(a.score, b.score, t)),
                maxAltitude = Mathf.Lerp(a.maxAltitude, b.maxAltitude, t),
                flags = t < 0.5f ? a.flags : b.flags,
                squashY = Mathf.Lerp(a.squashY > 0.1f ? a.squashY : 1f, b.squashY > 0.1f ? b.squashY : 1f, t)
            };
            return true;
        }

        public static ClimbGhostRecording FromRunRecording(ClimbRunRecording rec)
        {
            if (rec == null || rec.checkpoints == null || rec.checkpoints.Count == 0)
                return null;

            var ghost = new ClimbGhostRecording
            {
                formatVersion = CurrentFormatVersion,
                runOrigin = rec.summary.agentName == "Human" ? ClimbGhostRunOrigin.Human : ClimbGhostRunOrigin.Automated,
                seed = rec.summary.proceduralSeed,
                agentProfileName = rec.summary.agentName,
                gameplayProfileName = rec.summary.gameplayProfileName,
                finalScore = rec.summary.finalScore,
                maxAltitude = rec.summary.maximumAltitude,
                duration = rec.summary.simulatedDuration,
                terminationReason = rec.summary.terminationReason.ToString(),
                timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                samples = new List<ClimbGhostSample>(rec.checkpoints.Count)
            };

            for (int i = 0; i < rec.checkpoints.Count; i++)
            {
                var cp = rec.checkpoints[i];
                ghost.AddSampleBounded(new ClimbGhostSample
                {
                    simTime = cp.simTime,
                    posX = cp.position.x,
                    posY = cp.position.y,
                    velX = cp.velocity.x,
                    velY = cp.velocity.y,
                    facingSign = (sbyte)(cp.velocity.x < -0.1f ? -1 : 1),
                    score = cp.score,
                    maxAltitude = Mathf.Max(0f, cp.position.y),
                    flags = 0,
                    squashY = 1f
                });
            }
            return ghost;
        }

        public ClimbGhostRecording Clone()
        {
            var copy = new ClimbGhostRecording
            {
                formatVersion = formatVersion,
                runOrigin = runOrigin,
                seed = seed,
                agentProfileName = agentProfileName,
                gameplayProfileName = gameplayProfileName,
                finalScore = finalScore,
                maxAltitude = maxAltitude,
                duration = duration,
                terminationReason = terminationReason,
                timestampUtc = timestampUtc,
                samples = new List<ClimbGhostSample>(samples != null ? samples.Count : 0)
            };
            if (samples != null) copy.samples.AddRange(samples);
            return copy;
        }
    }

    public static class ClimbGhostSettings
    {
        const string KeyEnabled = "TreeClimb.Ghost.Enabled";
        const string KeySource = "TreeClimb.Ghost.Source";
        const string KeyOpacity = "TreeClimb.Ghost.Opacity";
        const string KeyShowTrail = "TreeClimb.Ghost.ShowTrail";
        const string KeyShowCompare = "TreeClimb.Ghost.ShowComparison";
        const string KeyRecordHuman = "TreeClimb.Ghost.RecordHuman";
        const string KeySavedPath = "TreeClimb.Ghost.SavedPath";

        static bool loaded;
        static bool enabled;
        static ClimbGhostSourceKind sourceKind = ClimbGhostSourceKind.MostRecentEligible;
        static float opacity = 0.42f;
        static bool showTrail = true;
        static bool showScoreComparison = true;
        static bool recordHumanRuns = true;
        static string savedRecordingPath = string.Empty;

        static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            enabled = PlayerPrefs.GetInt(KeyEnabled, 0) != 0; // Default OFF as required
            sourceKind = (ClimbGhostSourceKind)Mathf.Clamp(
                PlayerPrefs.GetInt(KeySource, (int)ClimbGhostSourceKind.MostRecentEligible),
                0,
                (int)ClimbGhostSourceKind.SavedRecording);
            opacity = Mathf.Clamp(PlayerPrefs.GetFloat(KeyOpacity, 0.42f), 0.1f, 0.9f);
            showTrail = PlayerPrefs.GetInt(KeyShowTrail, 1) != 0;
            showScoreComparison = PlayerPrefs.GetInt(KeyShowCompare, 1) != 0;
            recordHumanRuns = PlayerPrefs.GetInt(KeyRecordHuman, 1) != 0;
            savedRecordingPath = PlayerPrefs.GetString(KeySavedPath, string.Empty);
        }

        public static bool Enabled
        {
            get { EnsureLoaded(); return enabled; }
            set { EnsureLoaded(); enabled = value; PlayerPrefs.SetInt(KeyEnabled, value ? 1 : 0); }
        }

        public static ClimbGhostSourceKind SourceKind
        {
            get { EnsureLoaded(); return sourceKind; }
            set { EnsureLoaded(); sourceKind = value; PlayerPrefs.SetInt(KeySource, (int)value); }
        }

        public static float Opacity
        {
            get { EnsureLoaded(); return opacity; }
            set { EnsureLoaded(); opacity = Mathf.Clamp(value, 0.1f, 0.9f); PlayerPrefs.SetFloat(KeyOpacity, opacity); }
        }

        public static bool ShowTrail
        {
            get { EnsureLoaded(); return showTrail; }
            set { EnsureLoaded(); showTrail = value; PlayerPrefs.SetInt(KeyShowTrail, value ? 1 : 0); }
        }

        public static bool ShowScoreComparison
        {
            get { EnsureLoaded(); return showScoreComparison; }
            set { EnsureLoaded(); showScoreComparison = value; PlayerPrefs.SetInt(KeyShowCompare, value ? 1 : 0); }
        }

        public static bool RecordHumanRuns
        {
            get { EnsureLoaded(); return recordHumanRuns; }
            set { EnsureLoaded(); recordHumanRuns = value; PlayerPrefs.SetInt(KeyRecordHuman, value ? 1 : 0); }
        }

        public static string SavedRecordingPath
        {
            get { EnsureLoaded(); return savedRecordingPath; }
            set { EnsureLoaded(); savedRecordingPath = value ?? string.Empty; PlayerPrefs.SetString(KeySavedPath, savedRecordingPath); }
        }

        public static void CycleSourceKind()
        {
            int next = ((int)SourceKind + 1) % 4; // Cycle MostRecent -> LastHuman -> LastAutomated -> BestRecorded
            SourceKind = (ClimbGhostSourceKind)next;
        }
    }

    public static class ClimbGhostStorage
    {
        static ClimbGhostRecording lastHuman;
        static ClimbGhostRecording lastAutomated;
        static ClimbGhostRecording bestRecorded;
        static ClimbGhostRecording savedExplicit;
        static bool diskLoaded;

        public static string StorageDirectory =>
            Application.isEditor
                ? Path.Combine(Directory.GetCurrentDirectory(), "Logs", "TreeClimbGhosts")
                : Path.Combine(Application.persistentDataPath, "TreeClimbGhosts");

        public static void EnsureDiskLoaded()
        {
            if (diskLoaded) return;
            diskLoaded = true;
            lastHuman = TryLoadFile(Path.Combine(StorageDirectory, "last_human.ghost.json"));
            lastAutomated = TryLoadFile(Path.Combine(StorageDirectory, "last_automated.ghost.json"));
            bestRecorded = TryLoadFile(Path.Combine(StorageDirectory, "best_recorded.ghost.json"));
        }

        public static void StoreCompletedRun(ClimbGhostRecording ghost, bool persistToDisk = true)
        {
            if (ghost == null || !ghost.IsValid) return;
            EnsureDiskLoaded();

            var stored = ghost.Clone();
            if (stored.runOrigin == ClimbGhostRunOrigin.Human)
            {
                lastHuman = stored;
                if (persistToDisk) TrySaveFile(lastHuman, Path.Combine(StorageDirectory, "last_human.ghost.json"));
            }
            else
            {
                lastAutomated = stored;
                if (persistToDisk) TrySaveFile(lastAutomated, Path.Combine(StorageDirectory, "last_automated.ghost.json"));
            }

            if (bestRecorded == null || stored.finalScore >= bestRecorded.finalScore)
            {
                bestRecorded = stored;
                if (persistToDisk) TrySaveFile(bestRecorded, Path.Combine(StorageDirectory, "best_recorded.ghost.json"));
            }
        }

        public static void SetSavedRecordingOverride(ClimbGhostRecording ghost)
        {
            savedExplicit = ghost != null && ghost.IsValid ? ghost.Clone() : null;
        }

        public static bool LoadSavedRecordingFromPath(string path, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                error = "File not found.";
                return false;
            }
            try
            {
                string json = File.ReadAllText(path);
                if (path.EndsWith(".ghost.json", StringComparison.OrdinalIgnoreCase))
                {
                    var g = JsonUtility.FromJson<ClimbGhostRecording>(json);
                    if (g == null || !g.IsValid) { error = "Invalid ghost file."; return false; }
                    savedExplicit = g;
                    ClimbGhostSettings.SavedRecordingPath = path;
                    return true;
                }
                if (ClimbRunRecording.TryLoadFromJson(json, out var runRec, out error))
                {
                    var converted = ClimbGhostRecording.FromRunRecording(runRec);
                    if (converted == null || !converted.IsValid) { error = "Recording contains no checkpoints."; return false; }
                    savedExplicit = converted;
                    ClimbGhostSettings.SavedRecordingPath = path;
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static ClimbGhostRecording GetGhostForSource(ClimbGhostSourceKind source)
        {
            EnsureDiskLoaded();
            switch (source)
            {
                case ClimbGhostSourceKind.LastHuman:
                    return lastHuman;
                case ClimbGhostSourceKind.LastAutomated:
                    return lastAutomated;
                case ClimbGhostSourceKind.BestRecorded:
                    return bestRecorded;
                case ClimbGhostSourceKind.SavedRecording:
                    if (savedExplicit == null && !string.IsNullOrEmpty(ClimbGhostSettings.SavedRecordingPath))
                        LoadSavedRecordingFromPath(ClimbGhostSettings.SavedRecordingPath, out _);
                    return savedExplicit ?? bestRecorded ?? lastHuman ?? lastAutomated;
                case ClimbGhostSourceKind.MostRecentEligible:
                default:
                    if (lastHuman != null && lastAutomated != null)
                        return string.CompareOrdinal(lastHuman.timestampUtc, lastAutomated.timestampUtc) >= 0 ? lastHuman : lastAutomated;
                    return lastHuman ?? lastAutomated ?? bestRecorded;
            }
        }

        public static void ClearInMemoryOnly()
        {
            lastHuman = null;
            lastAutomated = null;
            bestRecorded = null;
            savedExplicit = null;
            diskLoaded = true;
        }

        public static bool PersistToDiskEnabled { get; set; } = true;

        static void TrySaveFile(ClimbGhostRecording ghost, string path)
        {
            if (!PersistToDiskEnabled || ghost == null) return;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, JsonUtility.ToJson(ghost, false));
            }
            catch { }
        }

        static ClimbGhostRecording TryLoadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var g = JsonUtility.FromJson<ClimbGhostRecording>(File.ReadAllText(path));
                return g != null && g.IsValid && g.formatVersion <= ClimbGhostRecording.CurrentFormatVersion ? g : null;
            }
            catch { return null; }
        }
    }
}
