using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoxelRacer.Editor
{
    /// <summary>Runs the real enemy/wheel/suspension Update order on disposable clones.</summary>
    public static class VoxelJungleRaiderPlayValidation
    {
        private const string Pending="VoxelRacer.JungleRaider.LiveQA";
        private const string TrafficPending=Pending+".Traffic";
        private static VoxelPsychoBugValidation.Fixture fixture;
        private static VoxelGarageUpgradeDockValidation.SavedState saved;
        private static Scene scene,previousScene;
        private static UnityEngine.Random.State random;
        private static FieldInfo[] globals;
        private static object[] globalValues;
        private static float began,savedScale,maxRoll,maxPitch;
        private static float laneWidth;
        private static bool owned,savedBackground;
        private static int lastFrame,frames;
        private static Quaternion firstWheel;
        private static bool trafficMode;
        private static VoxelFuelDrumObstacle sourceBarrel,destinationBarrel;
        private static float minimumTrafficSpeed;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged-=Changed;EditorApplication.playModeStateChanged+=Changed;
            AssemblyReloadEvents.beforeAssemblyReload-=BeforeReload;AssemblyReloadEvents.beforeAssemblyReload+=BeforeReload;
            // Entering Play Mode can reload scripts before Setup; only an interrupted live run is cancelled here.
            if(EditorApplication.isPlaying && SessionState.GetBool(Pending,false))
            {
                SessionState.SetBool(Pending,false);
                EditorApplication.delayCall+=()=>{ Debug.LogWarning("Cancelled interrupted Jungle Raider live validation; no uncaptured snapshots restored.");EditorApplication.isPlaying=false; };
            }
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Live Suspension in Play Mode")]
        public static void Run()=>Start(false);
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Barrel Avoidance in Play Mode")]
        public static void RunTraffic()=>Start(true);
        private static void Start(bool traffic)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Start from Edit Mode.");
            SessionState.SetBool(TrafficPending,traffic);
            SessionState.SetBool(Pending,true);EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange change)
        {
            if(!SessionState.GetBool(Pending,false))return;
            if(change==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Setup;
            if(change==PlayModeStateChange.ExitingPlayMode && owned)Finish("CANCELLED: Play Mode stopped during live validation.",false);
        }
        private static void Setup()
        {
            random=UnityEngine.Random.state;savedScale=Time.timeScale;savedBackground=Application.runInBackground;owned=true;
            try
            {
                trafficMode=SessionState.GetBool(TrafficPending,false);
                saved=new VoxelGarageUpgradeDockValidation.SavedState();
                globals=new[]{typeof(VoxelMissionProgress),typeof(VoxelStartCountdown),typeof(VoxelPauseMenu),typeof(VoxelLoadingScreen)}
                    .Select(t=>t.GetField("<Active>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
                globalValues=globals.Select(g=>g.GetValue(null)).ToArray();foreach(var g in globals)g.SetValue(null,null);
                Time.timeScale=1;Application.runInBackground=true;
                previousScene=SceneManager.GetActiveScene();scene=SceneManager.CreateScene("Temporary live Jungle Raider QA");SceneManager.SetActiveScene(scene);
                VoxelRacerBootstrap.ReloadGeneratedMaterials();fixture=new VoxelPsychoBugValidation.Fixture();
                var tuning=Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning");
                EditorUtility.CopySerialized(tuning,fixture.EnemyTuning);EditorUtility.CopySerialized(tuning.psychoBug,fixture.Behaviour);fixture.EnemyTuning.psychoBug=fixture.Behaviour;
                // Controlled inputs exercise movement composition; separate checks use the untouched authored AI.
                fixture.Behaviour.sideRamEnabled=false;fixture.Behaviour.shootingWindows=false;fixture.Behaviour.damageEvasion=false;
                var roadTuning=Resources.Load<VoxelTrackDefinition>("Tracks/TropicalParadise1").roadTuning;
                fixture.Road.laneCount=roadTuning.laneCount;fixture.Road.roadWidth=roadTuning.roadWidth;laneWidth=roadTuning.roadWidth/roadTuning.laneCount;
                VoxelPsychoBugValidation.Set(fixture.Player,"currentLane",1);VoxelPsychoBugValidation.Set(fixture.Player,"previousLane",1);
                fixture.Player.SetLaneLayout(roadTuning.laneCount,laneWidth);VoxelPsychoBugValidation.Call(fixture.Player,"ApplyTrackPose");
                if(trafficMode)
                {
                    fixture.Player.topSpeed=35;VoxelPsychoBugValidation.Property(fixture.Player,"CurrentSpeed",35f);
                    fixture.Spawn(0,60);VoxelPsychoBugValidation.Set(fixture.Enemy,"currentSpeed",35f);
                    sourceBarrel=CreateBarrel(100,0);destinationBarrel=CreateBarrel(70,-laneWidth);minimumTrafficSpeed=35;
                }
                else fixture.Spawn(-laneWidth,30);
                fixture.Enemy.enabled=true;
                firstWheel=fixture.Enemy.GetComponentsInChildren<Transform>().First(t=>t.name==VoxelVehicleDriveline.WheelName).localRotation;
                began=Time.realtimeSinceStartup;frames=0;lastFrame=-1;maxRoll=maxPitch=0;EditorApplication.update+=Tick;
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static void Tick()
        {
            if(!Application.isPlaying || EditorApplication.isPaused || Time.frameCount==lastFrame)return;
            lastFrame=Time.frameCount;
            try
            {
                float elapsed=Time.realtimeSinceStartup-began;
                if(fixture.Enemy==null)throw new InvalidOperationException("Live enemy unexpectedly despawned.");
                VoxelPsychoBugValidation.Property(fixture.Player,"TrackDistance",fixture.Player.TrackDistance+fixture.Player.CurrentSpeed*Time.deltaTime);
                VoxelPsychoBugValidation.Call(fixture.Player,"ApplyTrackPose");
                if(trafficMode)
                {
                    frames++;minimumTrafficSpeed=Mathf.Min(minimumTrafficSpeed,fixture.Enemy.DriveSpeed);
                    foreach(var barrel in new[]{sourceBarrel,destinationBarrel})
                        if(Mathf.Abs(fixture.Enemy.LaneOffset-barrel.LaneOffset)<fixture.EnemyTuning.collisionHalfWidth+2)
                            if(barrel.TrackDistance-fixture.Enemy.TrackDistance<fixture.EnemyTuning.collisionHalfLength+2+fixture.Behaviour.trafficClearance-.02f)
                                throw new InvalidOperationException("Live avoidance crossed barrel clearance.");
                    if(fixture.Enemy.LaneOffset<-.1f)throw new InvalidOperationException("Live avoidance selected the blocked left lane.");
                    if(fixture.Enemy.LaneOffset>=laneWidth-.05f)
                    {
                        if(minimumTrafficSpeed<35*.55f)throw new InvalidOperationException("Live avoidance slowed to a crawl.");
                        Finish($"PASS: {frames} real Play Mode frames; actual Raider Update/LateUpdate selected the clear right lane, rejected the left-lane barrels, kept minimum speed {minimumTrafficSpeed:F2}m/s, and preserved barrel clearance. Authored speed tuning retained.");
                    }
                    else if(elapsed>6)throw new InvalidOperationException("Live Raider did not complete a safe pass.");
                    return;
                }
                float goal=elapsed<2?laneWidth:elapsed<4?-laneWidth:elapsed<6?laneWidth:0;
                VoxelPsychoBugValidation.Set(fixture.Enemy,"targetLaneOffset",goal);
                // Drive the controlled suspension inputs without resampling the AI every frame.
                VoxelPsychoBugValidation.Set(fixture.Enemy,"psychoCruiseSpeedMultiplier",elapsed<2?1.14f:elapsed<4?.78f:1.1f);
                var rig=fixture.Enemy.GetComponentInChildren<VoxelJungleRaiderSuspension>();
                maxRoll=Mathf.Max(maxRoll,Mathf.Abs(Mathf.DeltaAngle(0,rig.body.localEulerAngles.z)));
                maxPitch=Mathf.Max(maxPitch,Mathf.Abs(Mathf.DeltaAngle(0,rig.body.localEulerAngles.x)));
                foreach(var wheel in fixture.Enemy.GetComponentsInChildren<Transform>().Where(t=>t.name==VoxelVehicleDriveline.WheelName))
                {
                    float y=rig.transform.InverseTransformPoint(wheel.position).y;
                    if(Mathf.Abs(y-.71f)>.001f)throw new InvalidOperationException("Body motion lifted a live wheel centre.");
                }
                frames++;
                if(elapsed>=8)
                {
                    if(maxRoll<2 || maxPitch<1)throw new InvalidOperationException("No live weight transfer.");
                    var wheel=fixture.Enemy.GetComponentsInChildren<Transform>().First(t=>t.name==VoxelVehicleDriveline.WheelName);
                    if(Quaternion.Angle(wheel.localRotation,firstWheel)<.1f)throw new InvalidOperationException("Wheel spin did not advance.");
                    Finish($"PASS: {frames} actual Play Mode frames; enemy Update/LateUpdate, wheel spin, steering, grounded tyres, body roll {maxRoll:F2} degrees and pitch {maxPitch:F2} degrees. Disposable controller/behaviour clones and captured global state restored.");
                }
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static VoxelFuelDrumObstacle CreateBarrel(float gap,float lane)
        {
            var go=new GameObject("Temporary live Raider barrel QA");go.transform.SetParent(fixture.Root.transform,false);
            var barrel=go.AddComponent<VoxelFuelDrumObstacle>();barrel.enabled=false;
            barrel.Configure(fixture.Player,fixture.Road,Resources.Load<VoxelStaticObstacleDefinition>("StaticObstacles/FuelDrums"),fixture.Enemy.TrackDistance+gap,lane);
            return barrel;
        }
        private static void BeforeReload() { if(owned)Finish("CANCELLED: scripts reloaded during live validation."); }
        private static void Finish(string message,bool stop=true)
        {
            EditorApplication.update-=Tick;SessionState.SetBool(Pending,false);SessionState.SetBool(TrafficPending,false);
            if(owned)
            {
                owned=false;fixture?.Dispose();fixture=null;
                if(globals!=null && globalValues!=null)for(int i=0;i<globals.Length;i++)globals[i].SetValue(null,globalValues[i]);
                saved?.Dispose();saved=null;UnityEngine.Random.state=random;Time.timeScale=savedScale;Application.runInBackground=savedBackground;
                if(previousScene.IsValid())SceneManager.SetActiveScene(previousScene);if(scene.IsValid())SceneManager.UnloadSceneAsync(scene);
            }
            Directory.CreateDirectory(VoxelJungleRaiderValidation.Output);File.WriteAllText(VoxelJungleRaiderValidation.Output+(trafficMode?"/TrafficPlayValidation.txt":"/PlayValidation.txt"),message);
            if(message.StartsWith("FAIL"))Debug.LogError(message);else Debug.Log(message);
            if(stop)EditorApplication.isPlaying=false;
        }
    }
}
