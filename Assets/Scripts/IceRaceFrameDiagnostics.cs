using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif

namespace DrawBody.Prototype
{
    // Low-frequency diagnostics for the reported offline 10-1 frame stalls.
    // Counters are sampled without enabling the full Unity Profiler recording.
    [DisallowMultipleComponent]
    internal sealed class IceRaceFrameDiagnostics : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private ProfilerRecorder mainThread;
        private ProfilerRecorder physics;
        private ProfilerRecorder allocations;
        private StageManager stage;
        private int frames;
        private int slowFrames;
        private float totalSeconds;
        private float maxSeconds;
        private double mainTotal;
        private double physicsTotal;
        private long allocationTotal;
        private float nextReportAt;
        private bool valid;

        private void OnEnable()
        {
            stage = Object.FindFirstObjectByType<StageManager>();
            mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics2D.Simulate");
            allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            valid = true;
            nextReportAt = Time.realtimeSinceStartup + 10f;
        }

        private void Update()
        {
            if (stage == null || stage.CurrentStageId != "10-1" || !stage.IsGameplayActive) return;
            float seconds = Time.unscaledDeltaTime;
            frames++;
            totalSeconds += seconds;
            maxSeconds = Mathf.Max(maxSeconds, seconds);
            if (seconds >= .05f) slowFrames++;
            if (mainThread.Valid) mainTotal += mainThread.LastValue / 1000000.0;
            // Physics is the last simulation sample, not a whole-frame total.
            if (physics.Valid) physicsTotal += physics.LastValue / 1000000.0;
            if (allocations.Valid) allocationTotal += allocations.LastValue;
            if (Time.realtimeSinceStartup < nextReportAt) return;
            Report("interval");
            nextReportAt = Time.realtimeSinceStartup + 10f;
        }

        private void Report(string reason)
        {
            if (frames == 0) return;
            int colliders = 0;
            foreach (var player in stage.LocalPlayers)
                if (player != null) colliders += player.GetComponentsInChildren<Collider2D>(true).Length;
            var camera = Camera.main;
            Debug.Log($"[ICE FRAME] reason={reason} players={stage.LocalPlayers.Count} "
                + $"split={stage.ShouldUseLocalSplitScreen} colliders={colliders} frames={frames} "
                + $"frameAvgMs={totalSeconds * 1000f / frames:F2} frameMaxMs={maxSeconds * 1000f:F2} "
                + $"over50ms={slowFrames} mainAvgMs={(mainThread.Valid ? mainTotal / frames : -1):F2} "
                + $"physicsLastSampleAvgMs={(physics.Valid ? physicsTotal / frames : -1):F2} "
                + $"gcBytesAvg={(allocations.Valid ? allocationTotal / frames : -1)} "
                + $"zoom={(camera != null ? camera.orthographicSize : -1):F2}");
            frames = slowFrames = 0;
            totalSeconds = maxSeconds = 0f;
            mainTotal = physicsTotal = 0;
            allocationTotal = 0;
        }

        private void OnDisable()
        {
            if (!valid) return;
            if (stage != null) Report("disabled");
            mainThread.Dispose();
            physics.Dispose();
            allocations.Dispose();
            valid = false;
        }
#endif
    }
}
