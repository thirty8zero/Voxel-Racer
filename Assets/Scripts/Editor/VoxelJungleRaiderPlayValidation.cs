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
        private const string ShotgunPending=Pending+".Shotgun";
        private const string EvasionPending=Pending+".Evasion";
        private const string BehindPending=Pending+".Behind";
        private const string SettlementPending=Pending+".Settlement";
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
        private static bool evasionMode;
        private static bool behindMode,behindSeen;
        private static bool settlementMode,settlementCentred;
        private static float settlementPrevious;
        private static float behindPeakSpeed,behindLowestLead;
        private static int behindIntegrity;
        private static VoxelFuelDrumObstacle sourceBarrel,destinationBarrel;
        private static float minimumTrafficSpeed;
        private static bool shotgunMode,shotgunPaused,shotgunWasWarning;
        private static int shotgunHealth,shotgunShots;
        private static float shotgunStarted,shotgunLastShot,shotgunPausedAt,shotgunExtension;
        private static int shotgunEscapes;
        private static bool shotgunEscapeOverlap;
        private static float shotgunSlowestEscape;
        private static VoxelPauseMenu shotgunPause;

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
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Damage Evasion Around Barrels in Play Mode")]
        public static void RunDamageEvasion()=>Start(true,false,true);
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Behind Player Escape in Play Mode")]
        public static void RunBehindEscape()=>Start(false,false,false,true);
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Lane Settlement in Play Mode")]
        public static void RunLaneSettlement()=>Start(false,false,false,true,true);
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Window Shotgun in Play Mode")]
        public static void RunShotgun()=>Start(false,true);
        private static void Start(bool traffic,bool shotgun=false,bool evasion=false,bool behind=false,bool settlement=false)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Start from Edit Mode.");
            SessionState.SetBool(TrafficPending,traffic);
            SessionState.SetBool(ShotgunPending,shotgun);
            SessionState.SetBool(EvasionPending,evasion);
            SessionState.SetBool(BehindPending,behind);
            SessionState.SetBool(SettlementPending,settlement);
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
                shotgunMode=SessionState.GetBool(ShotgunPending,false);
                evasionMode=SessionState.GetBool(EvasionPending,false);
                behindMode=SessionState.GetBool(BehindPending,false);
                settlementMode=SessionState.GetBool(SettlementPending,false);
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
                if(behindMode)
                {
                    fixture.Player.topSpeed=35;VoxelPsychoBugValidation.Property(fixture.Player,"CurrentSpeed",35f);
                    fixture.Behaviour.sideRamEnabled=true;fixture.Behaviour.weaveThroughTraffic=false;
                    fixture.Spawn(0,-12);VoxelPsychoBugValidation.Set(fixture.Enemy,"currentSpeed",6f);
                    destinationBarrel=CreateBarrel(220,-laneWidth);
                    if(settlementMode)
                    {
                        VoxelPsychoBugValidation.Set(fixture.Enemy,"trackDistance",fixture.Player.TrackDistance-20);
                        VoxelPsychoBugValidation.Set(fixture.Enemy,"currentSpeed",35f);
                        VoxelPsychoBugValidation.Set(fixture.Enemy,"laneOffset",laneWidth*.5f);
                        VoxelPsychoBugValidation.Set(fixture.Enemy,"targetLaneOffset",laneWidth);
                        VoxelPsychoBugValidation.Call(fixture.Enemy,"ApplyTrackPose");
                        sourceBarrel=CreateBarrel(220,laneWidth);
                        settlementCentred=false;settlementPrevious=laneWidth*.5f;
                    }
                    behindSeen=false;behindPeakSpeed=6;behindLowestLead=-12;behindIntegrity=fixture.Player.RemainingIntegrityVoxels;
                }
                else if(shotgunMode)
                {
                    fixture.Player.topSpeed=35;VoxelPsychoBugValidation.Property(fixture.Player,"CurrentSpeed",35f);
                    fixture.Behaviour.sideRamEnabled=true;fixture.Behaviour.sideRamChance=1;
                    fixture.Behaviour.weaveThroughTraffic=false;
                    fixture.Spawn(-laneWidth,fixture.Behaviour.recoveryDistanceAhead);VoxelPsychoBugValidation.Set(fixture.Enemy,"currentSpeed",35f);
                    shotgunHealth=fixture.Player.RemainingIntegrityVoxels;shotgunShots=0;
                    shotgunStarted=Time.time;shotgunLastShot=-1;shotgunPaused=false;shotgunWasWarning=false;shotgunPause=null;
                    shotgunEscapes=0;shotgunEscapeOverlap=false;shotgunSlowestEscape=0;
                }
                else if(trafficMode)
                {
                    fixture.Player.topSpeed=35;VoxelPsychoBugValidation.Property(fixture.Player,"CurrentSpeed",35f);
                    fixture.Spawn(0,60);VoxelPsychoBugValidation.Set(fixture.Enemy,"currentSpeed",35f);
                    sourceBarrel=CreateBarrel(evasionMode?1000:100,0);destinationBarrel=CreateBarrel(evasionMode?220:70,-laneWidth);minimumTrafficSpeed=35;
                    if(evasionMode)
                    {
                        fixture.Behaviour.weaveThroughTraffic=false;fixture.Behaviour.damageEvasion=true;
                        fixture.Behaviour.damageEvasionChance=1;fixture.Behaviour.damageEscapeHoldLaneChance=0;
                        fixture.Enemy.TakeHostileProjectileHit(null,.1f,fixture.Enemy.transform.position,fixture.Enemy.transform.forward);
                    }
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
                if(behindMode)
                {
                    frames++;float lead=fixture.Enemy.TrackDistance-fixture.Player.CollisionTrackPosition.y;
                    if(settlementMode && !settlementCentred)
                    {
                        if(fixture.Enemy.LaneOffset>settlementPrevious+.02f)
                            throw new InvalidOperationException("Live centring retreat reversed before reaching its lane centre.");
                        settlementPrevious=fixture.Enemy.LaneOffset;
                        if(Mathf.Abs(fixture.Enemy.LaneOffset)<.04f)
                        {
                            settlementCentred=true;sourceBarrel.gameObject.SetActive(false);
                        }
                        else if(elapsed>2)throw new InvalidOperationException("Live Raider stayed between lanes despite a clear return corridor.");
                    }
                    behindLowestLead=Mathf.Min(behindLowestLead,lead);behindPeakSpeed=Mathf.Max(behindPeakSpeed,fixture.Enemy.DriveSpeed);
                    behindSeen|=fixture.Enemy.IsBehindPlayerEscaping;
                    if(fixture.Enemy.PsychoPhase==PsychoBugPhase.Warning || fixture.Enemy.PsychoPhase==PsychoBugPhase.Slamming ||
                        fixture.Player.RemainingIntegrityVoxels!=behindIntegrity || fixture.Enemy.LaneOffset<-.02f)
                        throw new InvalidOperationException("Live fail-safe attacked, hit the player or entered the barrel lane.");
                    if(behindSeen && !fixture.Enemy.IsBehindPlayerEscaping)
                    {
                        float tolerance=fixture.Player.CurrentSpeed*Time.deltaTime+.12f;
                        if(lead<fixture.Behaviour.recoveryDistanceAhead-tolerance || behindPeakSpeed<=fixture.Player.EffectiveTopSpeed*fixture.Behaviour.maximumSpeedMultiplier)
                            throw new InvalidOperationException("Live fail-safe ended before completing its powered escape.");
                        if(settlementMode && !settlementCentred)throw new InvalidOperationException("Live escape completed without first settling into a lane.");
                        Finish($"PASS: {frames} real Play Mode frames; "+(settlementMode?"Raider starting halfway through a blocked merge returned to its original lane centre, waited for the passing route to clear, then resumed its escape. ":"Raider starting 12m behind in the player's lane at 6m/s abandoned the attempt and merged into the clear passing lane. ")+$"Rejected barrels and reached the configured {fixture.Behaviour.recoveryDistanceAhead}m lead in {elapsed:F2}s. Peak speed {behindPeakSpeed:F2}m/s; lowest lead {behindLowestLead:F2}m; no shot, ram or player damage. Authored low cruise, threshold, escape settings and saved state preserved.");
                    }
                    else if(elapsed>10)throw new InvalidOperationException("Live behind-player escape did not complete promptly.");
                    return;
                }
                if(shotgunMode)
                {
                    TickShotgun(elapsed);return;
                }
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
                        float cruiseFloor=Mathf.Min(35,Mathf.Max(fixture.Behaviour.minimumDrivingSpeed,35*fixture.Behaviour.minimumCruiseSpeedMultiplier));
                        if(minimumTrafficSpeed<cruiseFloor*.8f)throw new InvalidOperationException("Live avoidance fell far below authored cruising speed.");
                        Finish($"PASS: {frames} real Play Mode frames; actual Raider Update/LateUpdate selected the clear right lane, rejected the left-lane barrels, kept minimum speed {minimumTrafficSpeed:F2}m/s, and preserved barrel clearance. "+(evasionMode?"Real projectile-damage handler triggered the dodge; ordinary weaving/traffic passes disabled. Barrels 220m ahead still excluded as a destination. ":"")+"Authored speed tuning retained.");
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
        private static void TickShotgun(float elapsed)
        {
            frames++;
            var gun=fixture.Enemy.GetComponentInChildren<VoxelWindowShotgun>();
            if(fixture.Enemy.PsychoPhase==PsychoBugPhase.Slamming || Mathf.Abs(fixture.Enemy.LaneOffset+laneWidth)>.02f)
                throw new InvalidOperationException("Live shotgun attack performed a lateral ram.");
            bool enteringWarning=fixture.Enemy.PsychoPhase==PsychoBugPhase.Warning && !shotgunWasWarning;
            shotgunWasWarning=fixture.Enemy.PsychoPhase==PsychoBugPhase.Warning;
            // Editor Tick advances the disabled player before a possible pause,
            // while the enemy's LateUpdate can still be pending. Check the entry
            // pose once, with that frame's allowance, rather than rechecking the
            // same frozen pose against zero Time.deltaTime during the pause.
            if(enteringWarning && !VoxelPauseMenu.IsPaused)
            {
                float tolerance=fixture.Player.CurrentSpeed*Time.deltaTime+.02f;
                if(Mathf.Abs(fixture.Enemy.TrackDistance-fixture.Player.CollisionTrackPosition.y)>fixture.Behaviour.alignmentTolerance+tolerance ||
                    Mathf.Abs(fixture.Enemy.DriveSpeed-fixture.Player.CurrentSpeed)>.02f)
                    throw new InvalidOperationException($"Live shotgun warning began without matching alongside position and speed: lead={fixture.Enemy.TrackDistance-fixture.Player.CollisionTrackPosition.y:F3}, speed={fixture.Enemy.DriveSpeed:F3}, dt={Time.deltaTime:F4}.");
            }
            if(shotgunPause==null && !shotgunPaused && fixture.Enemy.PsychoPhase==PsychoBugPhase.Warning)
            {
                var go=new GameObject("Temporary shotgun pause QA");go.transform.SetParent(fixture.Root.transform,false);
                shotgunPause=go.AddComponent<VoxelPauseMenu>();shotgunPause.Configure(fixture.Player);
                fixture.Player.enabled=true;shotgunPause.SetPaused(true);fixture.Player.enabled=false;
                if(!VoxelPauseMenu.IsPaused)throw new InvalidOperationException("Live shotgun pause did not open.");
                shotgunPausedAt=Time.realtimeSinceStartup;shotgunExtension=gun.Extension(1);return;
            }
            if(VoxelPauseMenu.IsPaused)
            {
                if(Mathf.Abs(gun.Extension(1)-shotgunExtension)>.001f || fixture.Player.RemainingIntegrityVoxels!=shotgunHealth)
                    throw new InvalidOperationException("Paused shotgun animation or damage advanced.");
                if(Time.realtimeSinceStartup-shotgunPausedAt>.5f) { shotgunPaused=true;shotgunPause.SetPaused(false); }
                return;
            }
            int health=fixture.Player.RemainingIntegrityVoxels;
            if(health<shotgunHealth)
            {
                var burst=gun.GetComponentInChildren<VoxelShotgunBurst>();
                if(burst==null)throw new InvalidOperationException("Live shotgun did not create its fire/smoke burst.");
                var particles=burst.GetComponentsInChildren<ParticleSystem>();
                if(particles.Length!=2 || particles.Any(p=>p.particleCount==0 || p.main.useUnscaledTime))
                    throw new InvalidOperationException("Live shotgun fire/smoke did not emit both scaled-time bursts.");
                int damage=shotgunHealth-health;
                if(damage<fixture.Behaviour.shotgunDamageMin || damage>fixture.Behaviour.shotgunDamageMax)
                    throw new InvalidOperationException("Live shotgun blast damage outside configured range: "+damage);
                if(shotgunShots==0 && Time.time-shotgunStarted<fixture.Behaviour.initialRamDelay-.01f)throw new InvalidOperationException("Live initial delay was shortened.");
                if(shotgunShots>0 && Time.time-shotgunLastShot<fixture.Behaviour.minimumAttackCooldown-.01f)throw new InvalidOperationException("Live attack cooldown was shortened.");
                shotgunShots++;shotgunLastShot=Time.time;shotgunHealth=health;
                shotgunEscapeOverlap=false;
            }
            if(shotgunShots>shotgunEscapes)
            {
                if(fixture.Enemy.IsShotgunEscaping)
                {
                    if(gun.Extension(1)>.001f && fixture.Enemy.DriveSpeed>fixture.Player.CurrentSpeed+.1f)
                        shotgunEscapeOverlap=true;
                    float closing=Mathf.Max(.1f,fixture.Behaviour.shotgunEscapeClosingSpeed);
                    float budget=fixture.Behaviour.recoveryDistanceAhead/closing+closing/Mathf.Max(.1f,fixture.Behaviour.shotgunEscapeAcceleration)+closing/Mathf.Max(.1f,fixture.Behaviour.braking)+1;
                    if(Time.time-shotgunLastShot>budget)throw new InvalidOperationException("Live escape did not reach its lead promptly.");
                }
                else
                {
                    // Tick manually advances the disabled player once per rendered
                    // frame, independently of the real enemy Update order.
                    float tolerance=fixture.Player.CurrentSpeed*Time.deltaTime+.12f;
                    if(fixture.Enemy.TrackDistance-fixture.Player.CollisionTrackPosition.y<fixture.Behaviour.recoveryDistanceAhead-tolerance)
                        throw new InvalidOperationException("Live escape ended before its designated lead.");
                    if(!shotgunEscapeOverlap || gun.Extension(1)>.001f)
                        throw new InvalidOperationException("Live gun retraction did not overlap accelerated escape.");
                    shotgunSlowestEscape=Mathf.Max(shotgunSlowestEscape,Time.time-shotgunLastShot);
                    shotgunEscapes++;
                }
            }
            if(shotgunEscapes>=2)
                Finish($"PASS: {frames} real Play Mode frames; two native alongside approaches, speed-matched window-shotgun attacks and complete escapes to the configured {fixture.Behaviour.recoveryDistanceAhead}m lead (slowest {shotgunSlowestEscape:F2}s). Acceleration overlaps gun retraction with authored cruise/return settings. Configured {fixture.Behaviour.shotgunDamageMin}-{fixture.Behaviour.shotgunDamageMax} damage, {fixture.Behaviour.initialRamDelay}s opening guard, {fixture.Behaviour.minimumAttackCooldown}-{fixture.Behaviour.maximumAttackCooldown}s cooldown and no lateral lunge. Actual pause menu froze extension/damage for half a real second and resumed cleanly. Disposable controlled clones; authored assets and saved state preserved.");
            else if(elapsed>30)throw new InvalidOperationException("Live shotgun did not fire twice; phase="+fixture.Enemy.PsychoPhase+", shots="+shotgunShots);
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
            EditorApplication.update-=Tick;SessionState.SetBool(Pending,false);SessionState.SetBool(TrafficPending,false);SessionState.SetBool(ShotgunPending,false);
            SessionState.SetBool(EvasionPending,false);
            SessionState.SetBool(BehindPending,false);
            SessionState.SetBool(SettlementPending,false);
            if(owned)
            {
                owned=false;fixture?.Dispose();fixture=null;
                if(globals!=null && globalValues!=null)for(int i=0;i<globals.Length;i++)globals[i].SetValue(null,globalValues[i]);
                saved?.Dispose();saved=null;UnityEngine.Random.state=random;Time.timeScale=savedScale;Application.runInBackground=savedBackground;
                if(previousScene.IsValid())SceneManager.SetActiveScene(previousScene);if(scene.IsValid())SceneManager.UnloadSceneAsync(scene);
            }
            Directory.CreateDirectory(VoxelJungleRaiderValidation.Output);File.WriteAllText(VoxelJungleRaiderValidation.Output+(settlementMode?"/LaneSettlementPlayValidation.txt":behindMode?"/BehindEscapePlayValidation.txt":evasionMode?"/DamageEvasionPlayValidation.txt":shotgunMode?"/ShotgunPlayValidation.txt":trafficMode?"/TrafficPlayValidation.txt":"/PlayValidation.txt"),message);
            if(message.StartsWith("FAIL"))Debug.LogError(message);else Debug.Log(message);
            if(stop)EditorApplication.isPlaying=false;
        }
    }
}
