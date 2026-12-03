using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Real Play Mode spawn/landing/damage paths, isolated from the user's race.</summary>
    public static class VoxelTukTukParachuteValidation
    {
        private const string Pending="VoxelRacer.TukTukParachuteQA";
        private const string Output="Temp/TropicalTukTuk/Parachute";
        private static bool owned;
        private static Scene original,scene;
        private static UnityEngine.Random.State random;
        private static VoxelGarageUpgradeDockValidation.SavedState saved;
        private static FieldInfo[] globals;private static object[] values;
        private static VoxelPsychoBugValidation.Fixture fixture;
        private static VoxelParachuteArrivalTuning settings;
        private static VoxelObstacleSpawner spawner;
        private static VoxelParachuteArrival live;
        private static float began,liveMoved,landedAt,pauseAt;
        private static bool background,paused;
        private static float scale;
        private static int frames;
        private static VoxelPauseMenu pause;
        private static readonly List<string> report=new();
        private static void Check(bool yes,string text){if(!yes)throw new InvalidOperationException(text);}
        private static void Set(object o,string name,object value)=>VoxelPsychoBugValidation.Set(o,name,value);
        private static void Property(object o,string name,object value)=>VoxelPsychoBugValidation.Property(o,name,value);
        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged-=Changed;EditorApplication.playModeStateChanged+=Changed;
            AssemblyReloadEvents.beforeAssemblyReload-=Reload;AssemblyReloadEvents.beforeAssemblyReload+=Reload;
        }
        private static void Reload(){if(owned)Finish("FAIL: script reload; captured state restored.");}
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Validate Parachute Arrival in Play Mode")]
        public static void Run()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode,"Start in Edit Mode.");SessionState.SetBool(Pending,true);EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Pending,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Begin;
            if(state==PlayModeStateChange.ExitingPlayMode&&owned)Finish("FAIL: live validation interrupted.");
        }
        private static void Begin()
        {
            original=SceneManager.GetActiveScene();random=UnityEngine.Random.state;scale=Time.timeScale;background=Application.runInBackground;owned=true;
            try
            {
                saved=new VoxelGarageUpgradeDockValidation.SavedState();
                globals=new[]{typeof(VoxelMissionProgress),typeof(VoxelStartCountdown),typeof(VoxelPauseMenu),typeof(VoxelLoadingScreen)}.Select(t=>t.GetField("<Active>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
                values=globals.Select(f=>f.GetValue(null)).ToArray();foreach(var f in globals)f.SetValue(null,null);
                scene=SceneManager.CreateScene("Temporary Tuk Tuk parachute QA");SceneManager.SetActiveScene(scene);
                Time.timeScale=1;Application.runInBackground=true;report.Clear();
                fixture=new VoxelPsychoBugValidation.Fixture();
                EditorUtility.CopySerialized(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/TropicalTukTukTuning"),fixture.EnemyTuning);
                settings=Object.Instantiate(fixture.EnemyTuning.parachuteArrival);fixture.EnemyTuning.parachuteArrival=settings;
                var host=new GameObject("Parachute pool QA");host.transform.SetParent(fixture.Root.transform,false);
                spawner=host.AddComponent<VoxelObstacleSpawner>();spawner.enabled=false;spawner.SetTarget(fixture.Player);spawner.obstacleCarTuning=fixture.Traffic;spawner.laneCount=3;spawner.laneWidth=16f/3;
                fixture.Player.SetLaneLayout(3,spawner.laneWidth);Set(fixture.Player,"currentLane",1);Set(fixture.Player,"previousLane",1);
                fixture.Road.laneCount=3;fixture.Road.roadWidth=16;fixture.Player.topSpeed=35;VoxelPsychoBugValidation.Call(fixture.Player,"ApplyTrackPose");
                Matrix();BlockedAndReservations();
                // Native scaled-clock pass uses the actual authored height/descent settings.
                EditorUtility.CopySerialized(Resources.Load<VoxelParachuteArrivalTuning>("EnemyVehicles/TropicalTukTukParachute"),settings);
                fixture.Traffic.enemyVehicleSpawns=new[]{new VoxelEnemyVehicleSpawnEntry{vehicle=fixture.EnemyTuning,spawnWeight=1}};
                fixture.Traffic.enemyCarSpawnChance=fixture.Traffic.obstacleCarSpawnChance=1;
                VoxelPsychoBugValidation.Call(spawner,"SpawnObject",fixture.Road,fixture.Player.TrackDistance+220);
                live=spawner.GetComponentInChildren<VoxelParachuteArrival>();Check(live!=null,"Actual weighted spawner did not create parachute");
                Check(spawner.GetComponentsInChildren<VoxelEnemyCar>().Length==0,"Airborne enemy enabled combat early");
                began=Time.time;frames=0;paused=false;landedAt=-1;liveMoved=0;
                EditorApplication.update+=Tick;
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static VoxelParachuteArrival Create(int centre)
        {
            var a=new GameObject("QA parachute").AddComponent<VoxelParachuteArrival>();a.transform.SetParent(spawner.transform,false);
            a.Configure(spawner,fixture.Player,fixture.Road,fixture.EnemyTuning,centre);return a;
        }
        private static void Step(VoxelParachuteArrival a,float dt,float speed)
        {
            Property(fixture.Player,"CurrentSpeed",speed);Property(fixture.Player,"TrackDistance",fixture.Player.TrackDistance+speed*dt);
            VoxelPsychoBugValidation.Call(fixture.Player,"ApplyTrackPose");a.Advance(dt);
        }
        private static void Cleanup()
        {
            foreach(var child in spawner.transform.Cast<Transform>().ToArray())Object.DestroyImmediate(child.gameObject);
        }
        private static void Matrix()
        {
            var counts=new HashSet<int>();int cases=0;
            foreach(int centre in new[]{0,1,2})foreach(float dt in new[]{1f/120,1f/30,.25f})foreach(int driving in new[]{0,1,2})
            {
                UnityEngine.Random.InitState(2200+cases);Property(fixture.Player,"TrackDistance",100f);
                settings.startingHeight=23;settings.descentSpeed=4;settings.releaseHeight=20;settings.touchdownDistanceAhead=80;
                var a=Create(centre);var visual=a.transform.GetChild(0);float release=-1;bool cut=false;
                float initialBank=Mathf.Abs(Mathf.DeltaAngle(0,visual.localEulerAngles.z));
                float initialOffset=Mathf.Abs((Quaternion.Inverse(a.transform.rotation)*(a.transform.position-fixture.Road.Evaluate(a.AirTrackDistance).position)).x-a.CentreOffset);
                if(initialOffset>spawner.laneWidth*.5f)Check(initialBank>settings.swayRollDegrees*.3f,"Initial swung pose stayed flat");
                Check(a.GetComponentInChildren<VoxelEnemyCar>()==null&&a.GetComponentInChildren<VoxelMissileTarget>()==null&&a.GetComponentsInChildren<Collider>().Length==0,"Airborne combat target/collider");
                if(cases==0)
                {
                    Check(!VoxelMissileTarget.Trace(a.transform.position+Vector3.up+Vector3.forward*10,Vector3.back,20,out _,out _,out _,out _),"Airborne vehicle intercepted missile trace");
                    VoxelMissileTarget.Blast(a.transform.position+Vector3.up,10,1000,Vector3.forward);
                    Check(a.GetComponentsInChildren<MeshRenderer>(true).All(r=>r.gameObject.activeInHierarchy),"Airborne vehicle damaged by real missile blast");
                }
                float previousYaw=0;bool fallingSeen=false;
                for(float t=0;t<15&&a.Phase!=VoxelParachutePhase.Landed;t+=dt)
                {
                    float speed=driving==0?0:driving==1?35:t<1?20:t<2?70:0;
                    Step(a,dt,speed);
                    if(!cut&&a.Phase==VoxelParachutePhase.Falling){cut=true;release=a.Height;}
                    if(a.Phase==VoxelParachutePhase.Falling)
                    {
                        var pose=fixture.Road.Evaluate(a.AirTrackDistance);
                        var local=Quaternion.Inverse(pose.rotation)*(a.transform.position-pose.position);
                        Check(Mathf.Abs(local.x-a.LandingOffset)<.001f,"Drop drifted sideways after cutting ropes");
                        Check(Mathf.Abs(a.AirTrackDistance-fixture.Player.TrackDistance-80)<.001f,"Drop slid forward/back after cutting ropes");
                        float facing=visual.localEulerAngles.y;
                        if(fallingSeen)Check(Mathf.DeltaAngle(previousYaw,facing)>=-.05f,"Spin reversed abruptly during fall");
                        previousYaw=facing;fallingSeen=true;
                    }
                }
                Check(a.Phase==VoxelParachutePhase.Landed&&cut&&Mathf.Abs(release-20)<.001f,"Release height/landing");
                var enemy=a.LandedEnemy;enemy.enabled=false;
                Check(Mathf.Abs(enemy.TrackDistance-fixture.Player.TrackDistance-80)<.001f,"80m gap at touchdown under braking/boost");
                int landed=Mathf.RoundToInt(enemy.LaneOffset/spawner.laneWidth+1);
                Check(landed>=0&&landed<3&&Mathf.Abs(landed-centre)<=1,"Edge/adjacent lane selection");counts.Add(landed);
                Check(visual!=null&&visual.IsChildOf(enemy.transform),"Touchdown rebuilt the vehicle instead of adopting its model");
                Check(Quaternion.Angle(visual.localRotation,Quaternion.identity)<.01f,"Vehicle did not finish facing forward before model adoption");
                Check(Quaternion.Angle(enemy.transform.rotation,fixture.Road.Evaluate(enemy.TrackDistance).rotation)<.01f,"Road-relative facing at touchdown");
                var hit=enemy.GetComponentsInChildren<MeshRenderer>().First(r=>r.name=="Rear body");float hp=enemy.CurrentHealth;
                enemy.TakeProjectileHit(hit.transform,2,hit.bounds.center,Vector3.forward);
                Check(enemy.CurrentHealth<hp&&!hit.gameObject.activeSelf,"Landed enemy is not shootable");
                var bounce=enemy.GetComponent<VoxelLandingBounce>();Check(bounce!=null&&bounce.IsBouncing,"Landing bounce missing");
                var pivot=visual.parent;float maxHop=0,maxRock=0,driveDistance=enemy.TrackDistance;
                var pieces=visual.GetComponentsInChildren<MeshRenderer>();
                for(float t=0;t<settings.bounceDuration+.3f;t+=dt)
                {
                    bounce.Advance(dt);maxHop=Mathf.Max(maxHop,pivot.localPosition.y);maxRock=Mathf.Max(maxRock,Quaternion.Angle(pivot.localRotation,Quaternion.identity));
                    Check(pieces.All(r=>r.bounds.min.y>=-.02f),"Landing bounce penetrates road");
                }
                Check(maxHop>.1f&&maxRock>.2f&&!bounce.IsBouncing,"Bounce did not hop, rock and settle");
                Check(pivot.localPosition.sqrMagnitude<.000001f&&Quaternion.Angle(pivot.localRotation,Quaternion.identity)<.001f&&enemy.TrackDistance==driveDistance,"Bounce changed driving coordinates or left residual tilt");
                cases++;Cleanup();
            }
            Check(counts.Count==3,"Random landing selection omitted lanes");
            report.Add($"PASS: {cases} controlled Play Mode cases: all centres, 30/120 FPS and 250ms steps; stopped/cruising/boost/brake changes; exact 20m release; directly above selected lane and 80m player gap throughout free fall; spin keeps direction and ends forward; same model adopted; immune airborne / actual projectile damage after landing; bounce hops/rocks without road penetration, settles exactly and leaves driving coordinates unchanged.");
        }
        private static VoxelObstacleCar Block(float offset,bool oncoming=false)
        {
            var go=new GameObject("Landing lane blocker");go.transform.SetParent(spawner.transform,false);
            var traffic=go.AddComponent<VoxelObstacleCar>();traffic.enabled=false;
            Check(traffic.Configure(fixture.Player,fixture.Traffic,!oncoming,fixture.Road,fixture.Player.TrackDistance+80,offset,0),"Blocker configure");return traffic;
        }
        private static void BlockedAndReservations()
        {
            settings.startingHeight=20.1f;var blocks=new List<VoxelObstacleCar>();
            for(int i=0;i<3;i++)blocks.Add(Block((i-1)*spawner.laneWidth,i==2));
            var a=Create(1);for(int i=0;i<30;i++)a.Advance(.1f);
            Check(a.Phase==VoxelParachutePhase.WaitingForLane&&Mathf.Abs(a.Height-20)<.001f&&!a.HasReservation,"Blocked arrival released");
            Object.DestroyImmediate(blocks[0].gameObject);WaitForDrop(a);
            Check(a.Phase==VoxelParachutePhase.Falling&&a.HasReservation&&Mathf.Abs(a.LandingOffset+spawner.laneWidth)<.001f,"Did not choose only safe lane");
            Check(VoxelParachuteArrival.BlocksLane(spawner.transform,fixture.Road,a.LandingOffset,1),"Reservation not published");
            Check(!(bool)VoxelPsychoBugValidation.Call(spawner,"IsEnemyLaneClear",TestEnemy(),a.LandingOffset),"Ordinary enemy can merge into reserved lane");
            var b=Create(0);b.Advance(.3f);Check(!b.HasReservation&&b.Phase==VoxelParachutePhase.WaitingForLane,"Two parachutes reserved same lane");
            Check(!VoxelParachuteArrival.CanSpawn(spawner,fixture.EnemyTuning),"Concurrent arrival cap ignored");
            a.gameObject.SetActive(false);Check(!VoxelParachuteArrival.BlocksLane(spawner.transform,fixture.Road,-spawner.laneWidth,1),"Disabled arrival leaked lane reservation");
            Cleanup();
            var drums=new List<GameObject>();
            for(int i=0;i<3;i++)
            {
                var g=new GameObject("Landing fuel drums");g.transform.SetParent(spawner.transform,false);var drum=g.AddComponent<VoxelFuelDrumObstacle>();drum.enabled=false;
                drum.Configure(fixture.Player,fixture.Road,Resources.Load<VoxelStaticObstacleDefinition>("StaticObstacles/FuelDrums"),fixture.Player.TrackDistance+80,(i-1)*spawner.laneWidth);drums.Add(g);
            }
            var c=Create(1);c.Advance(.3f);Check(c.Phase==VoxelParachutePhase.WaitingForLane,"Drop ignored barrels in all lanes");
            drums[1].SetActive(false);WaitForDrop(c);Check(c.Phase==VoxelParachutePhase.Falling&&Mathf.Abs(c.LandingOffset)<.001f,"Cleared barrel lane did not become eligible");
            // A late intrusion after release must hold above the ground rather than overlap it.
            var intruder=Block(0);for(int i=0;i<20;i++)c.Advance(.2f);
            Check(c.Phase==VoxelParachutePhase.Falling&&c.Height>=4,"Late traffic intrusion produced unsafe touchdown");
            Object.DestroyImmediate(intruder.gameObject);for(int i=0;i<20&&c.Phase!=VoxelParachutePhase.Landed;i++)c.Advance(.2f);
            Check(c.Phase==VoxelParachutePhase.Landed,"Cleared late intrusion did not resume landing");
            var impact=c.LandedEnemy.GetComponent<VoxelLandingBounce>();impact.Advance(.2f);
            c.LandedEnemy.TakeHostileProjectileHit(null,10000,c.LandedEnemy.transform.position,Vector3.forward);
            VoxelPsychoBugValidation.Call(impact,"LateUpdate");Check(!impact.IsBouncing,"Destroyed enemy kept its landing animation");
            Cleanup();report.Add("PASS: fully blocked lanes hold at release height; stopped/oncoming traffic and barrels rejected; clearing one lane releases into that lane; reserved lane rejects ground merges and other parachutes; concurrent cap/disable cleanup; late intrusion prevents touchdown and resumes safely when cleared; destruction stops/restores the bounce.");
        }
        private static void WaitForDrop(VoxelParachuteArrival a)
        {
            for(float t=0;t<12&&a.Phase!=VoxelParachutePhase.Falling;t+=.05f)a.Advance(.05f);
        }
        private static VoxelEnemyCar TestEnemy()
        {
            var go=new GameObject("Merge reservation QA");go.transform.SetParent(spawner.transform,false);var enemy=go.AddComponent<VoxelEnemyCar>();enemy.enabled=false;
            enemy.Configure(fixture.Player,fixture.Traffic,fixture.EnemyTuning,fixture.Road,fixture.Player.TrackDistance+30,0);return enemy;
        }
        private static void Tick()
        {
            try
            {
                if(!EditorApplication.isPlaying)return;frames++;
                float elapsed=Time.time-began;
                if(!paused&&elapsed>1)
                {
                    paused=true;pauseAt=Time.realtimeSinceStartup;pause=new GameObject("Parachute Pause QA").AddComponent<VoxelPauseMenu>();
                    pause.Configure(fixture.Player);fixture.Player.enabled=true;pause.SetPaused(true);fixture.Player.enabled=false;
                    Check(VoxelPauseMenu.IsPaused,"Pause fixture failed to open");
                    Set(live,"nextCheck",0f);liveMoved=live.Height;
                }
                if(pause!=null)
                {
                    Check(Mathf.Abs(live.Height-liveMoved)<.001f,"Parachute moved during pause");
                    if(Time.realtimeSinceStartup-pauseAt<.3f)return;
                    pause.SetPaused(false);Object.Destroy(pause.gameObject);pause=null;
                }
                float speed=elapsed<3?35:elapsed<5?70:elapsed<7?0:35;
                Property(fixture.Player,"CurrentSpeed",speed);Property(fixture.Player,"TrackDistance",fixture.Player.TrackDistance+speed*Time.deltaTime);
                VoxelPsychoBugValidation.Call(fixture.Player,"ApplyTrackPose");
                if(live!=null&&live.Phase==VoxelParachutePhase.Landed&&landedAt<0)
                {
                    var enemy=live.LandedEnemy;enemy.enabled=false;fixture.Enemy=enemy;
                    Check(Mathf.Abs(enemy.TrackDistance-fixture.Player.TrackDistance-settings.touchdownDistanceAhead)<3,"Native touchdown gap");landedAt=Time.time;
                }
                // Arrival destroys itself at touchdown, so recover the adopted enemy next frame too.
                if(live==null&&landedAt<0)
                {
                    var enemy=spawner.GetComponentInChildren<VoxelEnemyCar>();Check(enemy!=null,"Native arrival disappeared without landing");
                    enemy.enabled=false;fixture.Enemy=enemy;landedAt=Time.time;
                }
                if(elapsed>35)throw new InvalidOperationException("Native arrival timed out");
                if(landedAt<0||Time.time-landedAt<settings.canopyLifetime+.3f)return;
                Check(spawner.GetComponentsInChildren<VoxelDetachedParachute>().Length==0,"Detached canopy did not despawn");
                report.Add($"PASS: actual weighted SpawnObject; native descent/sway/spin/rope release/landing, player speed changes and real pause; {frames} editor frames; detached canopy rises and cleans up. State, clocks, scenes and RNG restored.");
                Finish("PASS: Tuk Tuk parachute arrival validation.");
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static void Finish(string message)
        {
            EditorApplication.update-=Tick;
            if(!owned)return;owned=false;
            try{if(pause!=null){pause.SetPaused(false);Object.DestroyImmediate(pause.gameObject);pause=null;}fixture?.Dispose();fixture=null;if(settings!=null)Object.DestroyImmediate(settings);saved?.Dispose();saved=null;}
            finally
            {
                if(globals!=null)for(int i=0;i<globals.Length;i++)globals[i].SetValue(null,values[i]);
                globals=null;Time.timeScale=scale;Application.runInBackground=background;UnityEngine.Random.state=random;
                if(original.IsValid())SceneManager.SetActiveScene(original);if(scene.IsValid())SceneManager.UnloadSceneAsync(scene);
                Directory.CreateDirectory(Output);File.WriteAllLines(Output+"/Validation.txt",new[]{message}.Concat(report));
                SessionState.SetBool(Pending,false);if(message.StartsWith("FAIL"))Debug.LogError(message);else Debug.Log(message);EditorApplication.isPlaying=false;
            }
        }
    }
}
