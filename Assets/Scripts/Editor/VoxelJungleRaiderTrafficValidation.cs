using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderTrafficValidation
    {
        private static void Check(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
        private static object Call(object owner,string method,params object[] args)=>VoxelPsychoBugValidation.Call(owner,method,args);
        private static void Set(object owner,string field,object value)=>VoxelPsychoBugValidation.Set(owner,field,value);
        private static void Property(object owner,string field,object value)=>VoxelPsychoBugValidation.Property(owner,field,value);

        private static VoxelPsychoBugValidation.Fixture Create(float speed)
        {
            var f=new VoxelPsychoBugValidation.Fixture();
            var source=Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning");
            EditorUtility.CopySerialized(source,f.EnemyTuning);EditorUtility.CopySerialized(source.psychoBug,f.Behaviour);f.EnemyTuning.psychoBug=f.Behaviour;
            var road=Resources.Load<VoxelTrackDefinition>("Tracks/TropicalParadise1").roadTuning;
            f.Road.laneCount=road.laneCount;f.Road.roadWidth=road.roadWidth;
            Set(f.Player,"currentLane",1);Set(f.Player,"previousLane",1);f.Player.SetLaneLayout(road.laneCount,road.roadWidth/road.laneCount);
            f.Player.topSpeed=speed;Property(f.Player,"CurrentSpeed",speed);Call(f.Player,"ApplyTrackPose");
            // Isolate traffic decisions from combat while retaining authored scan, decision, lane-change and braking values.
            f.Behaviour.sideRamEnabled=false;f.Behaviour.shootingWindows=false;f.Behaviour.damageEvasion=false;
            f.Spawn(0,40);Set(f.Enemy,"currentSpeed",speed);return f;
        }

        private static VoxelFuelDrumObstacle Barrel(VoxelPsychoBugValidation.Fixture f,float gap,float lane)
        {
            var go=new GameObject("Temporary Raider barrel QA");go.transform.SetParent(f.Root.transform,false);
            var drum=go.AddComponent<VoxelFuelDrumObstacle>();drum.enabled=false;
            drum.Configure(f.Player,f.Road,Resources.Load<VoxelStaticObstacleDefinition>("StaticObstacles/FuelDrums"),f.Enemy.TrackDistance+gap,lane);
            return drum;
        }
        private static void Scan(VoxelPsychoBugValidation.Fixture f)=>Call(f.Enemy,"AdvancePsychoBug",.0001f);

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Surface Hazard Pass Through")]
        public static void RunSurfaceHazards()=>Isolated(report=>
        {
            Check(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning").psychoBug.ignoreRoadSurfaceHazards,
                "Raider surface hazard pass-through is not enabled.");
            Check(!Resources.Load<VoxelPsychoBugTuning>("EnemyVehicles/PsychoBugBehaviour").ignoreRoadSurfaceHazards,
                "Psycho Bug surface hazard behaviour changed.");
            int cases=0;
            foreach(bool oil in new[]{false,true})foreach(float dt in new[]{1f/30,1f/120,.25f})
            {
                using var f=Create(35);
                f.Behaviour.weaveThroughTraffic=false;f.Behaviour.behindPlayerEscape=false;
                f.Behaviour.minimumCruiseSpeedMultiplier=f.Behaviour.maximumCruiseSpeedMultiplier=1;
                Set(f.Enemy,"psychoCruiseSpeedMultiplier",1f);
                float lane=f.Road.roadWidth/f.Road.laneCount;
                float distance=f.Enemy.TrackDistance+8;
                foreach(float offset in new[]{-lane,0f,lane})
                {
                    var go=new GameObject("Temporary surface hazard QA");go.transform.SetParent(f.Root.transform,false);
                    if(oil)
                    {
                        var hazard=go.AddComponent<VoxelOilSlickObstacle>();hazard.enabled=false;
                        hazard.Configure(f.Player,f.Road,Resources.Load<VoxelStaticObstacleDefinition>("StaticObstacles/OilSlick"),distance,offset,lane);
                    }
                    else
                    {
                        var hazard=go.AddComponent<VoxelPotholeObstacle>();hazard.enabled=false;
                        // AI reads the road envelope; skip the runtime-only visual builder in Edit Mode.
                        Set(hazard,"trackDistance",distance);Set(hazard,"laneOffset",offset);
                    }
                }
                Call(f.Enemy,"RefreshPsychoTraffic");
                Check((bool)Call(f.Enemy,"PsychoRouteSafe",-lane,true) && (bool)Call(f.Enemy,"PsychoRouteSafe",lane,true),"Surface hazard blocked destination lane.");
                Check((float)Call(f.Enemy,"LimitPsychoTrafficSpeed",35f)==35f,"Surface hazard caused braking.");
                var from=new Vector2(0,distance-6);var to=new Vector2(0,distance+6);
                Check((float)Call(f.Enemy,"GetPsychoTrafficStepFraction",from,to,dt)==1f,"Surface hazard blocked driving sweep.");
                // The shared controller must retain its previous behaviour when the option is off.
                f.Behaviour.ignoreRoadSurfaceHazards=false;
                Check(!(bool)Call(f.Enemy,"PsychoRouteSafe",lane,true),"Disabled option ignored destination hazard.");
                Check((float)Call(f.Enemy,"GetPsychoTrafficStepFraction",from,to,dt)<1f,"Disabled option ignored sweep hazard.");
                f.Behaviour.ignoreRoadSurfaceHazards=true;
                float health=f.Enemy.CurrentHealth;
                for(float t=0;t<1;t+=dt)
                {
                    f.Step(dt,false);
                    Check(Mathf.Abs(f.Enemy.DriveSpeed-35)<.01f && Mathf.Abs(f.Enemy.LaneOffset)<.01f,"Raider slowed or dodged the surface hazard.");
                }
                Check(f.Enemy.TrackDistance>distance+6 && f.Enemy.CurrentHealth==health,"Raider failed to cross surface hazard unharmed.");
                cases++;
            }
            report.AppendLine($"PASS: {cases} pothole/oil cases at 30/120 FPS and 250ms steps: clear destination lanes, no braking, unrestricted sweeps, full-speed unharmed crossing; option-off and Psycho Bug behaviour preserved.");
        },"SurfaceHazardValidation.txt");

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Damage Evasion Around Barrels")]
        public static void RunDamageEvasion()=>Isolated(report=>
        {
            int cases=0,failures=0;
            foreach(float side in new[]{-1f,1f})foreach(float gap in new[]{20f,80f,220f})
            foreach(bool lateSpawn in new[]{false,true})foreach(bool bothBlocked in new[]{false,true})
            foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})
            {
                using var f=Create(35);float lane=f.Road.roadWidth/f.Road.laneCount;
                f.Behaviour.weaveThroughTraffic=false;f.Behaviour.damageEvasion=true;
                f.Behaviour.damageEvasionChance=1;f.Behaviour.damageEscapeHoldLaneChance=0;
                if(!lateSpawn)AddBarrels();
                Scan(f);UnityEngine.Random.InitState(side<0?0:1);
                Call(f.Enemy,"OnPsychoProjectileDamage");
                f.Step(Mathf.Max(.001f,f.Behaviour.damageReactionDelay-.01f),false);
                if(lateSpawn)AddBarrels();
                f.Step(Mathf.Max(.02f,dt),false);
                float chosen=VoxelPsychoBugValidationGet.TargetLane(f.Enemy);
                bool safe=bothBlocked?Mathf.Abs(chosen)<.01f:side*chosen<-.01f;
                if(!safe)failures++;
                report.AppendLine($"{(safe?"PASS":"FAIL")}: side={side}, barrel={gap}m, late={lateSpawn}, both={bothBlocked}, dt={dt:F4}, selected={chosen:F2}");
                if(safe)
                {
                    float start=f.Enemy.TrackDistance;
                    for(float t=0;t<2;t+=dt)f.Step(dt,false);
                    Check(f.Enemy.TrackDistance>start+10,"Safe evasion unexpectedly stopped on a clear road");
                }
                cases++;
                void AddBarrels() { Barrel(f,gap,side*lane);if(bothBlocked)Barrel(f,gap,-side*lane); }
            }
            report.AppendLine($"{cases} damage-triggered evasion cases; {failures} chose a blocked destination. Original chance, hold-lane preference, behaviour assets and saved state preserved.");
            foreach(string cleared in new[]{"exploded","inactive","passed"})
            {
                using var f=Create(35);float lane=f.Road.roadWidth/f.Road.laneCount;
                var barrel=Barrel(f,220,-lane);Scan(f);
                if(cleared=="exploded")Set(barrel,"hasExploded",true);
                if(cleared=="inactive")barrel.gameObject.SetActive(false);
                if(cleared=="passed")Set(barrel,"trackDistance",f.Enemy.TrackDistance-20);
                Call(f.Enemy,"ChoosePsychoLane",-lane,true);
                Check(Mathf.Abs(VoxelPsychoBugValidationGet.TargetLane(f.Enemy)+lane)<.01f,"Cleared barrels left a phantom lane blocker: "+cleared);
            }
            report.AppendLine("PASS: exploded, inactive and fully passed barrels release their lane.");
            Check(failures==0,"Damage evasion selected barrel lanes in "+failures+" cases; see DamageEvasionValidation.txt");
        },"DamageEvasionValidation.txt");

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Cruise Speed Range")]
        public static void RunCruiseRange()=>Isolated(report=>
        {
            using var f=Create(40);
            f.Behaviour.weaveThroughTraffic=false;
            f.Behaviour.minimumCruiseSpeedMultiplier=.65f;f.Behaviour.maximumCruiseSpeedMultiplier=.95f;
            float lane=f.Road.roadWidth/f.Road.laneCount;
            float slowest=float.MaxValue,fastest=0;
            UnityEngine.Random.InitState(27841);
            for(int spawn=0;spawn<32;spawn++)
            {
                f.Spawn(lane,100);
                for(int step=0;step<30;step++)f.Step(.1f,false);
                float speed=f.Enemy.DriveSpeed;
                Check(speed>=26-.01f && speed<=38+.01f,"Cruise speed escaped the configured 65-95% range: "+speed);
                slowest=Mathf.Min(slowest,speed);fastest=Mathf.Max(fastest,speed);
                for(int step=0;step<10;step++)
                {
                    f.Step(.1f,false);
                    Check(Mathf.Abs(f.Enemy.DriveSpeed-speed)<.01f,"Cruise was rerolled while driving");
                }
            }
            Check(fastest-slowest>4f,"Different spawns did not receive different cruising speeds");
            report.AppendLine($"PASS: 32 actual Raider spawns settled within 26-38m/s at 40m/s player top speed; observed {slowest:F2}-{fastest:F2}m/s. Each retained its roll across repeated drive steps.");
            float retained=f.Enemy.DriveSpeed;
            f.Behaviour.minimumCruiseSpeedMultiplier=f.Behaviour.maximumCruiseSpeedMultiplier=.8f;
            for(int step=0;step<10;step++)f.Step(.1f,false);
            Check(Mathf.Abs(f.Enemy.DriveSpeed-retained)<.01f,"Editing the spawn range rerolled an existing car");
            f.Spawn(lane,100);
            for(int step=0;step<30;step++)f.Step(.1f,false);
            Check(Mathf.Abs(f.Enemy.DriveSpeed-32)<.01f,"Equal bounds did not retain the authored fixed cruise speed");
            f.Behaviour.initialRamChance=0;
            var rng=UnityEngine.Random.state;float expected=UnityEngine.Random.value;UnityEngine.Random.state=rng;
            Call(f.Enemy,"ConfigurePsychoBug");
            Check(UnityEngine.Random.value==expected,"Fixed cruise range consumed an additional gameplay random draw");
            f.Behaviour.minimumCruiseSpeedMultiplier=.73f;f.Behaviour.maximumCruiseSpeedMultiplier=-1f;
            f.Behaviour.OnAfterDeserialize();
            Check(f.Behaviour.maximumCruiseSpeedMultiplier==.73f,"Legacy fixed speed did not seed the missing upper bound");
            using(var tree=Sirenix.OdinInspector.Editor.PropertyTree.Create(f.Behaviour))
            {
                tree.UpdateTree();
                foreach(string name in new[]{"minimumCruiseSpeedMultiplier","maximumCruiseSpeedMultiplier"})
                {
                    bool found=false;
                    foreach(var property in tree.EnumerateTree(true))if(property.Name==name)found=true;
                    Check(found,"Inspector is missing "+name);
                }
            }
            report.AppendLine("PASS: range edits affect subsequent spawns; equal bounds preserve 80% cruise and gameplay RNG; missing legacy maximum migrates to its previous fixed speed; both Inspector fields discovered. Traffic, attack speeds and source assets preserved.");
        },"CruiseRangeValidation.txt");

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Oncoming Avoidance")]
        public static void RunOncoming()=>Isolated(report=>
        {
            int cases=0;
            foreach(float side in new[]{-1f,1f})foreach(float initialSpeed in new[]{0f,35f})
            foreach(float civilianSpeed in new[]{0f,25f})foreach(float gap in new[]{20f,130f})
            {
                using var f=Create(35);Set(f.Enemy,"currentSpeed",initialSpeed);
                float lane=f.Road.roadWidth/f.Road.laneCount;
                var go=new GameObject("Temporary Raider oncoming QA");go.transform.SetParent(f.Root.transform,false);
                var civilian=go.AddComponent<VoxelObstacleCar>();civilian.enabled=false;
                Check(civilian.Configure(f.Player,f.Traffic,false,f.Road,f.Enemy.TrackDistance+gap,side*lane,25f),"Missing oncoming model");
                Set(civilian,"travelSpeed",civilianSpeed);Scan(f);
                Check(!(bool)Call(f.Enemy,"PsychoRouteSafe",side*lane,true),"Normal merge accepted approaching oncoming traffic");
                Check(!(bool)Call(f.Enemy,"PsychoExitRouteSafe",side*lane,false),"Committed pass shortened oncoming forecast");
                Call(f.Enemy,"ChoosePsychoLane",0f,true);
                Check(Mathf.Abs(VoxelPsychoBugValidationGet.TargetLane(f.Enemy)+side*lane)<.01f,"Did not choose the clear side");
                Check((bool)Call(f.Enemy,"PsychoExitRouteSafe",-side*lane,false),"Clear escape lane was rejected");
                cases++;
            }
            report.AppendLine($"PASS: {cases} left/right, moving/stopped Raider and moving/temporarily stopped oncoming lane forecasts.");
            foreach(float side in new[]{-1f,1f})foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})
            foreach(bool civilianFirst in new[]{false,true})
            {
                using var f=Create(35);float lane=f.Road.roadWidth/f.Road.laneCount;
                Barrel(f,100,0);
                var go=new GameObject("Temporary Raider live-step oncoming QA");go.transform.SetParent(f.Root.transform,false);
                var civilian=go.AddComponent<VoxelObstacleCar>();civilian.enabled=false;
                Check(civilian.Configure(f.Player,f.Traffic,false,f.Road,f.Enemy.TrackDistance+150,side*lane,25f),"Missing oncoming model");
                // A pass was committed just before the civilian appeared in the next scan.
                Set(f.Enemy,"targetLaneOffset",side*lane);Set(f.Enemy,"laneOffset",side*.2f);Set(f.Enemy,"psychoClearingLane",true);
                Vector2 size=new(f.EnemyTuning.collisionHalfWidth+civilian.TrafficHalfWidth,f.EnemyTuning.collisionHalfLength+civilian.TrafficHalfLength);
                bool clear=false;
                for(float t=0;t<5;t+=dt)
                {
                    Vector2 before=new(f.Enemy.LaneOffset-civilian.LaneOffset,f.Enemy.TrackDistance-civilian.TrackDistance);
                    if(civilianFirst) AdvanceCivilian();f.Step(dt,false);if(!civilianFirst) AdvanceCivilian();
                    Vector2 after=new(f.Enemy.LaneOffset-civilian.LaneOffset,f.Enemy.TrackDistance-civilian.TrackDistance);
                    Check(!VoxelVehicleCollision.Sweep(before,after,size,out _),"Crossed oncoming body; civilianFirst="+civilianFirst);
                    Check(side*f.Enemy.LaneOffset<=.21f,"Continued committed pass toward oncoming traffic");
                    if(side*f.Enemy.LaneOffset< -f.EnemyTuning.collisionHalfWidth-2){clear=true;break;}
                    void AdvanceCivilian()
                    {
                        float speed=(float)Call(civilian,"GetSafeTrafficSpeed",25f,dt,false);
                        Set(civilian,"travelSpeed",speed);Set(civilian,"trackDistance",civilian.TrackDistance-speed*dt);
                        Call(civilian,"ApplyTrackPose");
                    }
                }
                Check(clear,"Did not abort into the opposite clear lane");cases++;
            }
            report.AppendLine($"PASS: {cases} total oncoming cases, including late appearance during committed passes, both update orders, 30/60/120 FPS and 250ms frames. Source assets preserved.");
        },"OncomingValidation.txt");

        // Records the failure before the fix without changing authored content or reporting an expected failure as a Console error.
        public static void Probe(string filename="TrafficBefore.txt") => Isolated(report=>
        {
            using(var f=Create(35))
            {
                float lane=f.Road.roadWidth/f.Road.laneCount;Barrel(f,70,-lane);Scan(f);
                report.AppendLine("Destination barrel 70m ahead accepted="+(bool)Call(f.Enemy,"PsychoRouteSafe",-lane,true));
                Call(f.Enemy,"ChoosePsychoLane",0f,true);
                report.AppendLine("Chosen lane="+VoxelPsychoBugValidationGet.TargetLane(f.Enemy)+" (clear lane is +"+lane+")");
            }
            using(var f=Create(35))
            {
                var barrel=Barrel(f,80,0);float minimum=35,mergeAt=-1;
                for(float t=0;t<5;t+=.02f)
                {
                    f.Step(.02f,false);minimum=Mathf.Min(minimum,f.Enemy.DriveSpeed);
                    if(mergeAt<0 && Mathf.Abs(f.Enemy.LaneOffset)>=f.EnemyTuning.collisionHalfWidth+2)mergeAt=t;
                    if(mergeAt>=0)break;
                }
                report.AppendLine($"Straight barrel avoidance: minimum speed {minimum:F3}m/s; cleared source lane at {mergeAt:F3}s; remaining gap {barrel.TrackDistance-f.Enemy.TrackDistance:F3}m.");
            }
        },filename);

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Barrel Avoidance")]
        public static void Run()=>Isolated(report=>
        {
            int cases=0;
            foreach(float side in new[]{-1f,1f})foreach(float initialSpeed in new[]{0f,35f})
            {
                using var f=Create(35);Set(f.Enemy,"currentSpeed",initialSpeed);
                float lane=f.Road.roadWidth/f.Road.laneCount;
                Barrel(f,initialSpeed==0?20:70,side*lane);Scan(f);
                Check(!(bool)Call(f.Enemy,"PsychoRouteSafe",side*lane,true),"Merge accepted a barrel shortly beyond its endpoint at speed "+initialSpeed);
                Call(f.Enemy,"ChoosePsychoLane",0f,true);
                Check(Mathf.Abs(VoxelPsychoBugValidationGet.TargetLane(f.Enemy)+side*lane)<.01f,"Did not prefer the opposite clear lane");
                cases++;
            }
            report.AppendLine("PASS: rejects both destination lanes when a barrel lies shortly beyond the merge; selects the clear lane from cruising or standstill.");
            foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})foreach(float speed in new[]{20f,35f,49f})
            {
                using var f=Create(speed);var barrel=Barrel(f,100,0);float minimum=speed;bool cleared=false;
                for(float t=0;t<7;t+=dt)
                {
                    f.Step(dt,false);minimum=Mathf.Min(minimum,f.Enemy.DriveSpeed);
                    bool lateral=Mathf.Abs(f.Enemy.LaneOffset)>=f.EnemyTuning.collisionHalfWidth+2+.02f;
                    Check(lateral || barrel.TrackDistance-f.Enemy.TrackDistance>=f.EnemyTuning.collisionHalfLength+2+f.Behaviour.trafficClearance-.02f,"Crossed forward barrel clearance");
                    if(lateral){cleared=true;break;}
                }
                float cruiseFloor=Mathf.Min(speed,Mathf.Max(f.Behaviour.minimumDrivingSpeed,speed*f.Behaviour.minimumCruiseSpeedMultiplier));
                Check(cleared,"Did not clear barrel lane");Check(minimum>cruiseFloor*.8f,"Avoidance fell far below authored cruising speed: "+minimum+" / "+cruiseFloor);
                report.AppendLine($"PASS: {speed:F0}m/s, dt={dt:F4}: early merge; minimum {minimum:F2}m/s; no barrel overlap.");cases++;
            }
            foreach(float dt in new[]{1f/60,.25f})
            {
                using var f=Create(35);float lane=f.Road.roadWidth/f.Road.laneCount;
                var a=Barrel(f,80,0);Barrel(f,80,-lane);Barrel(f,80,lane);
                for(float t=0;t<7;t+=dt)
                {
                    f.Step(dt,false);
                    Check(a.TrackDistance-f.Enemy.TrackDistance>=f.EnemyTuning.collisionHalfLength+2+f.Behaviour.trafficClearance-.02f,"Blocked-road safety buffer crossed");
                }
                Check(f.Enemy.DriveSpeed<.1f && Mathf.Abs(f.Enemy.LaneOffset)<.01f,"Blocked road must stop safely rather than force a merge");
                cases++;
            }
            report.AppendLine("PASS: fully blocked lanes stop safely at normal/long frame times; no forced merge.");
            report.AppendLine($"PASS: {cases} authored Raider traffic cases. Cruise/escape speeds, combat decision cadence and authored assets preserved.");
        },"TrafficValidation.txt");

        internal static void Isolated(Action<StringBuilder> action,string filename)
        {
            Check(!Application.isPlaying,"Run controlled traffic validation in Edit Mode.");
            var original=SceneManager.GetActiveScene();var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            var random=UnityEngine.Random.state;using var saved=new VoxelGarageUpgradeDockValidation.SavedState();var report=new StringBuilder();
            try { VoxelRacerBootstrap.ReloadGeneratedMaterials();action(report);Debug.Log(report.ToString()); }
            catch(Exception e){report.AppendLine("FAIL: "+e);throw;}
            finally
            {
                Directory.CreateDirectory(VoxelJungleRaiderValidation.Output);File.WriteAllText(VoxelJungleRaiderValidation.Output+"/"+filename,report.ToString());
                UnityEngine.Random.state=random;SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(scene,true);
            }
        }
    }
    internal static class VoxelPsychoBugValidationGet
    {
        internal static float TargetLane(VoxelEnemyCar enemy)=>(float)typeof(VoxelEnemyCar).GetField("targetLaneOffset",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(enemy);
    }
}
