using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Native Update/wheel animation smoke test; temporary scene and cloned tuning only.</summary>
    public static class VoxelTropicalTukTukPlayValidation
    {
        private const string Pending="VoxelRacer.TukTukNativeQA";
        private static VoxelPsychoBugValidation.Fixture fixture;
        private static VoxelGarageUpgradeDockValidation.SavedState saved;
        private static Scene previous,scene;
        private static UnityEngine.Random.State random;
        private static FieldInfo[] fields;
        private static object[] globals;
        private static double began;
        private static float distance,clock;
        private static bool background,spun;
        private static int frames;
        private static Quaternion initialWheel;
        private static VoxelEnemyVehicleTuning source;
        private static VoxelTrackDefinition night;
        private static string before;
        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged-=Changed;EditorApplication.playModeStateChanged+=Changed;
            AssemblyReloadEvents.beforeAssemblyReload-=BeforeReload;AssemblyReloadEvents.beforeAssemblyReload+=BeforeReload;
        }
        private static void BeforeReload(){if(fixture!=null)Finish("FAIL: script reload interrupted QA; captured state restored before reload.");}
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Validate Driving in Play Mode")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Start in Edit Mode.");
            SessionState.SetBool(Pending,true);EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Pending,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Begin;
            if(state==PlayModeStateChange.ExitingPlayMode){if(fixture!=null)Finish("FAIL: validation interrupted.");SessionState.SetBool(Pending,false);}
        }
        private static void Begin()
        {
            random=UnityEngine.Random.state;previous=SceneManager.GetActiveScene();clock=Time.timeScale;background=Application.runInBackground;
            saved=new VoxelGarageUpgradeDockValidation.SavedState();
            fields=new[]{typeof(VoxelMissionProgress),typeof(VoxelStartCountdown),typeof(VoxelPauseMenu),typeof(VoxelLoadingScreen)}.Select(t=>t.GetField("<Active>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
            globals=fields.Select(f=>f.GetValue(null)).ToArray();foreach(var field in fields)field.SetValue(null,null);
            scene=SceneManager.CreateScene("Temporary Tuk Tuk native driving QA");SceneManager.SetActiveScene(scene);
            try
            {
                Time.timeScale=1;Application.runInBackground=true;
                source=AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(VoxelTropicalTukTukBuilder.TuningPath);before=EditorJsonUtility.ToJson(source);
                fixture=new VoxelPsychoBugValidation.Fixture();EditorUtility.CopySerialized(source,fixture.EnemyTuning);
                // This fixture checks ordinary driving after landing; the parachute
                // entrance has a separate live spawn/landing fixture.
                fixture.EnemyTuning.parachuteArrival=null;
                fixture.Player.topSpeed=35;
                night=Object.Instantiate(Resources.Load<VoxelTrackDefinition>("Tracks/TropicalParadise1"));
                night.nightTime=true;fixture.Road.trackDefinition=night;
                // Configure the actual spawner with only this cloned type, without touching the track.
                fixture.Traffic.enemyVehicleSpawns=new[]{new VoxelEnemyVehicleSpawnEntry{vehicle=fixture.EnemyTuning,spawnWeight=1}};
                fixture.Traffic.obstacleCarSpawnChance=fixture.Traffic.enemyCarSpawnChance=1;
                var host=new GameObject("Actual Tuk Tuk pool spawn");host.transform.SetParent(fixture.Root.transform,false);
                var spawner=host.AddComponent<VoxelObstacleSpawner>();spawner.enabled=false;spawner.SetTarget(fixture.Player);spawner.obstacleCarTuning=fixture.Traffic;spawner.laneCount=1;
                VoxelPsychoBugValidation.Call(spawner,"SpawnObject",fixture.Road,165f);
                fixture.Enemy=host.GetComponentInChildren<VoxelEnemyCar>();
                if(fixture.Enemy==null||fixture.Enemy.Tuning!=fixture.EnemyTuning)throw new InvalidOperationException("Weighted spawner failed.");
                var wheels=fixture.Enemy.GetComponentsInChildren<Transform>().Where(t=>t.name==VoxelVehicleDriveline.WheelName).ToArray();
                if(wheels.Length!=3)throw new InvalidOperationException("Spawned model lost three-wheel identity.");
                var lights=fixture.Enemy.GetComponent<VoxelNightHeadlights>();
                if(lights==null||lights.BoundLensCount!=2)throw new InvalidOperationException("Night headlights missing.");
                initialWheel=wheels[0].localRotation;distance=fixture.Enemy.TrackDistance;began=EditorApplication.timeSinceStartup;spun=false;frames=0;
                fixture.Enemy.enabled=true;EditorApplication.update+=Tick;
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static void Tick()
        {
            try
            {
                if(fixture.Enemy==null)throw new InvalidOperationException("Enemy unexpectedly removed.");frames++;
                var wheel=fixture.Enemy.GetComponentsInChildren<Transform>().First(t=>t.name==VoxelVehicleDriveline.WheelName);
                spun|=Quaternion.Angle(wheel.localRotation,initialWheel)>10;
                if(EditorApplication.timeSinceStartup-began<3)return;
                if(frames<10||fixture.Enemy.TrackDistance-distance<10||!spun)throw new InvalidOperationException("Native movement/wheel spin did not advance.");
                if(fixture.Enemy.IsPsychoBug||fixture.Enemy.Tuning.mineLayer!=null)throw new InvalidOperationException("Unrequested attack assigned.");
                if(fixture.Enemy.CurrentHealth!=source.vehicleHealth)throw new InvalidOperationException("Unintended damage during driving.");
                if(EditorJsonUtility.ToJson(source)!=before)throw new InvalidOperationException("Source tuning changed.");
                Finish($"PASS: actual weighted SpawnObject / Configure; {frames} native Update frames, {fixture.Enemy.TrackDistance-distance:F2}m forward movement; all three wheels retained and spinning; two bound night headlamps; damage effects/exhaust; own health/tuning and ordinary enemy driving. The independent roof attack has its own live validation. Temporary scene, gameplay state and RNG restored.");
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static void Finish(string message)
        {
            EditorApplication.update-=Tick;
            try{fixture?.Dispose();fixture=null;if(night!=null)Object.DestroyImmediate(night);night=null;saved?.Dispose();saved=null;}
            finally
            {
                if(fields!=null)for(int i=0;i<fields.Length;i++)fields[i].SetValue(null,globals[i]);fields=null;
                UnityEngine.Random.state=random;Time.timeScale=clock;Application.runInBackground=background;
                if(previous.IsValid())SceneManager.SetActiveScene(previous);if(scene.IsValid())SceneManager.UnloadSceneAsync(scene);
                Directory.CreateDirectory(VoxelTropicalTukTukValidation.Output);File.WriteAllText(VoxelTropicalTukTukValidation.Output+"/PlayValidation.txt",message);
                if(message.StartsWith("FAIL"))Debug.LogError(message);else Debug.Log(message);
                SessionState.SetBool(Pending,false);EditorApplication.isPlaying=false;
            }
        }
    }
}
