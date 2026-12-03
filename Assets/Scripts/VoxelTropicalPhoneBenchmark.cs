#if UNITY_EDITOR || VOXEL_DEVICE_BENCHMARK
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoxelRacer
{
    /// <summary>Opt-in device test player only. Normal builds do not contain this harness.</summary>
    public sealed class VoxelTropicalPhoneBenchmark : MonoBehaviour
    {
        private struct Sample
        {
            public double time,wall,cpu,main,wait,render,gpu;
            public float distance,integrity;
            public int phase,waves,queued,trees,batches;
            public long gc;
        }
        private readonly Sample[] samples=new Sample[30000];
        private readonly FrameTiming[] timings=new FrameTiming[1];
        private static readonly string[] phases={"Jungle","Transition","Coast","Cliff","Waterfall"};
        private int count,phase,targetFps=60;
        private float duration=100,began,nextLane,nextLog,nextPhase;
        private int direction=-1;
        private bool running,stress;
        private string runId="test",folder;
        private VoxelCarController car;
        private VoxelMobileControls controls;
        private VoxelDistantScenery scenery;
        private ProfilerRecorder allocations;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if(Application.platform!=RuntimePlatform.Android)return;
            using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent=activity.Call<AndroidJavaObject>("getIntent");
            if(!intent.Call<bool>("getBooleanExtra","voxel_benchmark",false))return;
            var benchmark=new GameObject("Opt-in Tropical Phone Benchmark").AddComponent<VoxelTropicalPhoneBenchmark>();
            DontDestroyOnLoad(benchmark);
            benchmark.targetFps=intent.Call<int>("getIntExtra","voxel_target_fps",60);
            benchmark.duration=intent.Call<int>("getIntExtra","voxel_duration",100);
            benchmark.stress=intent.Call<bool>("getBooleanExtra","voxel_stress",false);
            benchmark.runId=intent.Call<string>("getStringExtra","voxel_run_id")??"test";
            benchmark.StartCoroutine(benchmark.Run());
        }

        private IEnumerator Run()
        {
            Application.targetFrameRate=targetFps;
            folder=Path.Combine(Application.persistentDataPath,"TropicalPhone",runId);
            Directory.CreateDirectory(folder);
            Debug.Log($"[VoxelPhone] launch {runId}, target {targetFps}, stress {stress}, output {folder}");
            while(VoxelLoadingScreen.IsLoading)yield return null;
            var sequence=VoxelTrackSequence.Load();var track=Resources.Load<VoxelTrackDefinition>("Tracks/TropicalParadise1");
            int index=Array.IndexOf(sequence.tracks,track);
            if(index<0){Finish("Tropical track not found");yield break;}
            var definition=Resources.Load<VoxelCarDefinition>("Cars/SpyCar2PlayerCar");
            VoxelCarSelectionState.Select(definition);VoxelCarRunState.BeginNewRun(definition);
            VoxelTrackProgressState.RestoreTrackIndex(index);
            // Test process only: prolong the normal mission without changing authored assets.
            track.missionTuning.requiredPoints=100000000;
            UnityEngine.Random.InitState(92417);
            VoxelLoadingScreen.LoadScene(SceneUtility.GetBuildIndexByScenePath("Assets/Scenes/"+track.raceSceneName+".unity"));
            float deadline=Time.realtimeSinceStartup+90;
            while(Time.realtimeSinceStartup<deadline)
            {
                if(VoxelMissionBriefing.IsShowing&&!VoxelLoadingScreen.IsLoading)VoxelMissionBriefing.Active.Accept();
                if(VoxelStartCountdown.Active!=null&&VoxelStartCountdown.Active.IsComplete&&!VoxelLoadingScreen.IsLoading)break;
                yield return null;
            }
            car=VoxelStartCountdown.Active!=null?VoxelStartCountdown.Active.target:null;
            if(car==null||!VoxelStartCountdown.Active.IsComplete){Finish("Race startup timed out");yield break;}
            controls=FindFirstObjectByType<VoxelMobileControls>();scenery=car.TrackPath.GetComponent<VoxelDistantScenery>();
            if(stress)VoxelDeveloperActions.GiveAllUpgrades(car);
            allocations=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
            yield return new WaitForSecondsRealtime(2);
            began=Time.realtimeSinceStartup;nextLane=began+4;nextLog=began+15;running=true;
            Debug.Log($"[VoxelPhone] BEGIN {runId}; {Screen.width}x{Screen.height}; GPU {SystemInfo.graphicsDeviceName}; API {SystemInfo.graphicsDeviceType}; quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
        }

        private void Update()
        {
            if(!running)return;
            float now=Time.realtimeSinceStartup;
            if(car==null||car.IsDestroyed){Finish("Player destroyed during test");return;}
            if(VoxelMissionProgress.Active?.IsComplete==true){Finish("Mission unexpectedly completed");return;}
            controls?.SetFireHeld(true);
            if(now>=nextLane)
            {
                if(car.TargetLaneOffset<=-car.TrackPath.roadWidth/car.TrackPath.laneCount)direction=1;
                if(car.TargetLaneOffset>=car.TrackPath.roadWidth/car.TrackPath.laneCount)direction=-1;
                car.RequestLaneChangeDirection(direction);nextLane=now+4;
            }
            if(now>=nextPhase){UpdatePhase();nextPhase=now+.25f;}
            FrameTimingManager.CaptureFrameTimings();
            bool timed=FrameTimingManager.GetLatestTimings(1,timings)>0;
            var t=timings[0];var spawner=VoxelObstacleSpawner.Active;
            if(count<samples.Length)samples[count++]=new Sample{
                time=now-began,wall=Time.unscaledDeltaTime*1000,distance=car.TrackDistance,integrity=car.IntegrityPercent,
                cpu=timed?t.cpuFrameTime:double.NaN,main=timed?t.cpuMainThreadFrameTime:double.NaN,
                wait=timed?t.cpuMainThreadPresentWaitTime:double.NaN,render=timed?t.cpuRenderThreadFrameTime:double.NaN,
                gpu=timed?t.gpuFrameTime:double.NaN,phase=phase,waves=spawner!=null?spawner.WavesSpawned:0,
                queued=spawner!=null?spawner.QueuedObjects:0,trees=scenery!=null?scenery.CachedForestTreeCount:0,
                batches=scenery!=null?scenery.ForestDrawCallCount:0,gc=allocations.Valid?allocations.LastValue:-1};
            if(now>=nextLog){Debug.Log($"[VoxelPhone] {runId} {now-began:0}s d={car.TrackDistance:0} {phases[phase]} waves={spawner?.WavesSpawned} health={car.IntegrityPercent:0}");nextLog=now+15;}
            if(now-began>=duration)Finish("Complete");
        }

        private void UpdatePhase()
        {
            var profile=car.TrackPath.trackDefinition.landscape;float d=car.TrackDistance;
            float coast=profile.CoastAmount(d);phase=coast>.99f?2:coast>.01f?1:0;
            for(int kind=1;kind>=0;kind--)
            {
                float spacing=kind==0?profile.WaterfallCellLength:profile.RightCellLength;
                int cell=Mathf.FloorToInt(d/spacing);
                for(int i=Mathf.Max(0,cell-1);i<=cell+1;i++)
                    if(profile.TryGetFeature(i*2+kind,out var feature)&&Mathf.Abs(feature.distance-d)<feature.halfSize.y+35)
                        phase=kind==0?4:3;
            }
        }

        private void Finish(string status)
        {
            running=false;controls?.SetFireHeld(false);allocations.Dispose();
            if(folder==null)return;
            var csv=new StringBuilder("seconds,phase,distance_m,wall_ms,cpu_frame_ms,main_ms,present_wait_ms,render_ms,gpu_ms,waves,queued,forest_cached,forest_batches,gc_bytes,integrity\n");
            string N(double value)=>value.ToString("0.######",CultureInfo.InvariantCulture);
            for(int i=0;i<count;i++)
            {
                var s=samples[i];csv.Append(N(s.time)).Append(',').Append(phases[s.phase]).Append(',').Append(N(s.distance)).Append(',')
                    .Append(N(s.wall)).Append(',').Append(N(s.cpu)).Append(',').Append(N(s.main)).Append(',').Append(N(s.wait)).Append(',')
                    .Append(N(s.render)).Append(',').Append(N(s.gpu)).Append(',').Append(s.waves).Append(',').Append(s.queued).Append(',')
                    .Append(s.trees).Append(',').Append(s.batches).Append(',').Append(s.gc).Append(',').Append(N(s.integrity)).Append('\n');
            }
            File.WriteAllText(Path.Combine(folder,"Frames.csv"),csv.ToString());
            File.WriteAllText(Path.Combine(folder,"Run.txt"),$"Status: {status}\nRun: {runId}\nTarget FPS: {targetFps}\nAll upgrades: {stress}\nFrames: {count}\nDevice: {SystemInfo.deviceModel}\nOS: {SystemInfo.operatingSystem}\nGraphics: {SystemInfo.graphicsDeviceName} / {SystemInfo.graphicsDeviceType}\nResolution: {Screen.width}x{Screen.height}\nQuality: {QualitySettings.names[QualitySettings.GetQualityLevel()]}\nFrame timing enabled: {FrameTimingManager.IsFeatureEnabled()}\nUnity: {Application.unityVersion}\nMission target extended in memory only; automatic lane changes and fire held.\n");
            Debug.Log($"[VoxelPhone] DONE {runId}: {status}; {count} frames; {folder}");
            VoxelPauseMenu.Active?.SetPaused(true);
        }
    }
}
#endif
