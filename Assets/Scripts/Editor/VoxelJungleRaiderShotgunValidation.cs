using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderShotgunValidation
    {
        private static void Check(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
        private static object Call(object obj,string name,params object[] args)=>VoxelPsychoBugValidation.Call(obj,name,args);
        private static void Set(object obj,string name,object value)=>VoxelPsychoBugValidation.Set(obj,name,value);
        private static void Property(object obj,string name,object value)=>VoxelPsychoBugValidation.Property(obj,name,value);
        internal static VoxelPsychoBugValidation.Fixture Create(float side)
        {
            var f=new VoxelPsychoBugValidation.Fixture();
            var source=Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning");
            EditorUtility.CopySerialized(source,f.EnemyTuning);EditorUtility.CopySerialized(source.psychoBug,f.Behaviour);f.EnemyTuning.psychoBug=f.Behaviour;
            f.Road.laneCount=3;f.Road.roadWidth=16;
            Set(f.Player,"currentLane",1);Set(f.Player,"previousLane",1);f.Player.SetLaneLayout(3,16f/3);
            f.Player.topSpeed=35;Property(f.Player,"CurrentSpeed",35f);Call(f.Player,"ApplyTrackPose");
            f.Behaviour.shootingWindows=false;f.Behaviour.damageEvasion=false;f.Behaviour.weaveThroughTraffic=false;
            f.Spawn(side*16f/3);Set(f.Enemy,"currentSpeed",35f);Set(f.Player,"nextDamageTime",-1f);
            return f;
        }
        private static void Align(VoxelPsychoBugValidation.Fixture f)=>Call(f.Enemy,"SetPsychoPhase",PsychoBugPhase.Aligning);
        private static void WaitForWarning(VoxelPsychoBugValidation.Fixture f)
        {
            Align(f);f.Wait(PsychoBugPhase.Warning,2);
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Window Shotgun")]
        public static void Run()
        {
            Check(!Application.isPlaying,"Run controlled shotgun validation in Edit Mode.");
            var active=SceneManager.GetActiveScene();var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            var random=UnityEngine.Random.state;using var saved=new VoxelGarageUpgradeDockValidation.SavedState();var report=new StringBuilder();
            var source=Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning");
            string before=EditorJsonUtility.ToJson(source.psychoBug);
            try
            {
                VoxelRacerBootstrap.ReloadGeneratedMaterials();
                Check(source.psychoBug.sideAttack==VoxelEnemySideAttack.WindowShotgun,"Raider attack mode not assigned");
                Check(source.psychoBug.initialRamDelay==5 && source.psychoBug.minimumAttackCooldown==5 && source.psychoBug.maximumAttackCooldown==8,"Requested attack timings");
                Check(Resources.Load<VoxelPsychoBugTuning>("EnemyVehicles/PsychoBugBehaviour").sideAttack==VoxelEnemySideAttack.Ram,"Psycho Bug changed attack mode");
                int cases=0;
                foreach(float side in new[]{-1f,1f})foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})
                foreach(int damage in new[]{5,9,-1})
                {
                    using var f=Create(side);
                    if(damage>=0)f.Behaviour.shotgunDamageMin=f.Behaviour.shotgunDamageMax=damage;
                    var gun=f.Enemy.GetComponentInChildren<VoxelWindowShotgun>();Check(gun!=null,"Missing saved shotgun rig");
                    float lane=f.Enemy.LaneOffset;int integrity=f.Player.RemainingIntegrityVoxels,original=f.Player.damageVoxelsPerHit;
                    WaitForWarning(f);float time=0;
                    while(f.Enemy.PsychoPhase==PsychoBugPhase.Warning && time<2)
                    {
                        f.Step(dt);time+=dt;
                        Check(Mathf.Abs(f.Enemy.LaneOffset-lane)<.001f,"Shotgun attack performed a lateral ram");
                        if(time<f.Behaviour.warningDuration-.03f)Check(f.Player.RemainingIntegrityVoxels==integrity,"Shotgun fired before warning finished");
                        Check(gun.Extension((int)side)<.001f,"Window on the side away from the player deployed");
                    }
                    int lost=integrity-f.Player.RemainingIntegrityVoxels;
                    Check(damage<0?lost>=f.Behaviour.shotgunDamageMin && lost<=f.Behaviour.shotgunDamageMax:lost==damage,"Expected one shotgun damage roll; got "+lost+" at dt="+dt+" side="+side);
                    Check(f.Player.damageVoxelsPerHit==original,"Shotgun left a player damage override");
                    Check(f.Enemy.PsychoPhase==PsychoBugPhase.Recovering,"Shot did not enter recovery");
                    Set(f.Player,"nextDamageTime",-1f);
                    for(int step=0;step<30;step++)f.Step(1f/60,false);
                    Check(integrity-f.Player.RemainingIntegrityVoxels==lost,"Shotgun repeated blast damage during retraction");
                    Check(gun.Extension(-(int)side)<.001f,"Shotgun failed to retract");
                    cases++;
                }
                report.AppendLine($"PASS: {cases} actual attacks, both facing windows, 30/60/120 FPS and 250ms frames; warning, one 5/9/author-configured-range hit, no lateral lunge, unchanged player damage setting and complete retraction.");
                foreach(string dodge in new[]{"lane","boost","interrupt","broken","wall"})
                {
                    using var f=Create(1);var gun=f.Enemy.GetComponentInChildren<VoxelWindowShotgun>();WaitForWarning(f);
                    int health=f.Player.RemainingIntegrityVoxels;
                    if(dodge=="lane") { Set(f.Player,"currentLane",0);Set(f.Player,"previousLane",0);Property(f.Player,"CurrentLaneOffset",-16f/3);Call(f.Player,"ApplyTrackPose"); }
                    if(dodge=="boost")Property(f.Player,"TrackDistance",f.Player.TrackDistance+20);
                    if(dodge=="interrupt")Call(f.Enemy,"OnPsychoPlayerRam");
                    if(dodge=="broken")gun.receivers[0].gameObject.SetActive(false);
                    if(dodge=="wall")
                    {
                        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.SetParent(f.Root.transform,false);
                        wall.transform.position=(f.Enemy.transform.position+f.Player.transform.position)*.5f+Vector3.up;
                        wall.transform.localScale=new Vector3(.8f,4,80);Physics.SyncTransforms();
                    }
                    for(int step=0;step<70;step++)f.Step(.02f,false);
                    Check(f.Player.RemainingIntegrityVoxels==health,"Shotgun ignored "+dodge);
                }
                report.AppendLine("PASS: lane/boost escape, player-ram interruption, destroyed receiver cancellation and physical cover block shotgun damage.");
                using(var f=Create(1))
                {
                    f.Behaviour.sideRamChance=1;
                    f.Behaviour.minimumCruiseSpeedMultiplier=f.Behaviour.maximumCruiseSpeedMultiplier=1;
                    Call(f.Enemy,"ConfigurePsychoBug");
                    for(int step=0;step<49;step++) { f.Step(.1f,false);Check(f.Enemy.PsychoPhase==PsychoBugPhase.Hunting,"Attack started before its five-second initial delay"); }
                    f.Wait(PsychoBugPhase.Warning,8);
                }
                Check(EditorJsonUtility.ToJson(source.psychoBug)==before,"Validation edited the authored behaviour");
                report.AppendLine("PASS: first attack cannot start before five seconds; 100% controlled eligible choice subsequently reaches the real window-shotgun warning. Raider/other enemy assets and saved run state preserved.");
                Debug.Log(report.ToString());
            }
            catch(Exception error) { report.AppendLine("FAIL: "+error);throw; }
            finally
            {
                Directory.CreateDirectory(VoxelJungleRaiderValidation.Output);File.WriteAllText(VoxelJungleRaiderValidation.Output+"/ShotgunValidation.txt",report.ToString());
                UnityEngine.Random.state=random;SceneManager.SetActiveScene(active);EditorSceneManager.CloseScene(scene,true);
            }
        }

        private static void FireForEscape(VoxelPsychoBugValidation.Fixture f)
        {
            f.Behaviour.shotgunDamageMin=f.Behaviour.shotgunDamageMax=0;
            WaitForWarning(f);
            for(int i=0;i<80 && !f.Enemy.IsShotgunEscaping;i++)f.Step(.02f,false);
            Check(f.Enemy.IsShotgunEscaping,"Actual shot did not start its escape immediately");
        }

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Shotgun Alignment")]
        public static void RunAlignment()=>VoxelJungleRaiderTrafficValidation.Isolated(report=>
        {
            int cases=0,failures=0;float worstFallBehind=0,slowest=0;
            foreach(float side in new[]{-1f,1f})foreach(float dt in new[]{1f/120,1f/60,1f/30,.25f})
            foreach(float speed in new[]{20f,35f,49f})foreach(float lead in new[]{20f,110f,-20f})
            {
                using var f=Create(side);
                f.Player.topSpeed=speed;Property(f.Player,"CurrentSpeed",speed);
                f.Spawn(side*16f/3,lead);Set(f.Enemy,"currentSpeed",speed*.55f);Align(f);
                float elapsed=0,minGap=lead,maxGap=lead;
                while(f.Enemy.PsychoPhase==PsychoBugPhase.Aligning && elapsed<18)
                {
                    f.Step(dt,false);elapsed+=dt;
                    float gap=f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y;
                    minGap=Mathf.Min(minGap,gap);maxGap=Mathf.Max(maxGap,gap);
                }
                float finalGap=f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y;
                bool shouldEscape=f.Behaviour.behindPlayerEscape && lead< -f.Behaviour.behindPlayerEscapeDistance;
                bool ok=shouldEscape ? f.Enemy.IsBehindPlayerEscaping && f.Enemy.PsychoPhase==PsychoBugPhase.Recovering :
                    f.Enemy.PsychoPhase==PsychoBugPhase.Warning &&
                    Mathf.Abs(finalGap)<=f.Behaviour.alignmentTolerance+.02f &&
                    Mathf.Abs(f.Enemy.DriveSpeed-speed)<.01f &&
                    (lead>0?minGap>=-.1f:maxGap<=.1f);
                if(!ok)failures++;
                worstFallBehind=Mathf.Max(worstFallBehind,lead>0?-minGap:0);slowest=Mathf.Max(slowest,elapsed);cases++;
                report.AppendLine($"{(ok?"PASS":"FAIL")}: side={side}, dt={dt:F4}, player={speed}, lead={lead}, time={elapsed:F2}, gap={finalGap:F3}, min={minGap:F3}, max={maxGap:F3}, drive={f.Enemy.DriveSpeed:F2}, phase={f.Enemy.PsychoPhase}");
            }
            report.AppendLine($"{cases} cases; {failures} failed; worst fall-behind from ahead={worstFallBehind:F2}m; slowest alignment={slowest:F2}s. Authored assets preserved.");
            Check(failures==0,"Shotgun alignment failed "+failures+" cases; see ShotgunAlignmentValidation.txt");
        },"ShotgunAlignmentValidation.txt");

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Shotgun Escape")]
        public static void RunEscape()=>VoxelJungleRaiderTrafficValidation.Isolated(report=>
        {
            int cases=0;float slowestEscape=0,fastestEscape=float.MaxValue;
            foreach(float side in new[]{-1f,1f})foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})
            foreach(var speeds in new[]{new Vector2(20,20),new Vector2(35,35),new Vector2(35,49),new Vector2(49,70)})
            {
                using var f=Create(side);
                f.Player.topSpeed=speeds.x;Property(f.Player,"CurrentSpeed",speeds.x);Set(f.Enemy,"currentSpeed",speeds.x);
                FireForEscape(f);Property(f.Player,"CurrentSpeed",speeds.y);
                float before=f.Enemy.DriveSpeed,leadBefore=f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y;
                var gun=f.Enemy.GetComponentInChildren<VoxelWindowShotgun>();int facing=-(int)side;
                float extension=gun.Extension(facing);
                f.Step(dt,false);
                Check(f.Enemy.DriveSpeed>before,"Escape did not accelerate on its first drive step");
                Check(gun.Extension(facing)<extension,"Gun did not retract during the first escape step");
                if(speeds.x==speeds.y)
                    Check(f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y>leadBefore,"First escape step did not pull away");
                float elapsed=dt,peak=f.Enemy.DriveSpeed;
                while(f.Enemy.IsShotgunEscaping && elapsed<3)
                {
                    f.Step(dt,false);elapsed+=dt;peak=Mathf.Max(peak,f.Enemy.DriveSpeed);
                    if(f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y<f.Behaviour.recoveryDistanceAhead-.11f)
                        Check(f.Enemy.IsShotgunEscaping,"Recovery timer ended escape before reaching its lead point");
                }
                Check(!f.Enemy.IsShotgunEscaping && elapsed<2.75f,"Escape failed to reach its lead promptly: "+elapsed);
                float lead=f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y;
                Check(lead>=f.Behaviour.recoveryDistanceAhead-.11f,"Escape ended short of its designated lead: "+lead);
                Check(lead<=f.Behaviour.recoveryDistanceAhead+.5f,"Escape overshot its designated lead: "+lead);
                Check(gun.Extension(facing)<.001f,"Gun remained extended after escape");
                Check(peak>f.Player.EffectiveTopSpeed*f.Behaviour.maximumSpeedMultiplier,"Normal cruise ceiling still limited escape speed");
                fastestEscape=Mathf.Min(fastestEscape,elapsed);slowestEscape=Mathf.Max(slowestEscape,elapsed);cases++;
            }
            report.AppendLine($"PASS: {cases} shot-to-escape cases on both sides, 20/35m/s driving and boosts from 35 to 49 / 49 to 70m/s, 30/60/120 FPS and 250ms frames. First-step acceleration overlaps retraction; slow authored cruise does not cap escape. Reached the 12m lead in {fastestEscape:F2}-{slowestEscape:F2}s and finished within 0.5m of the target.");
            using(var f=Create(1))
            {
                FireForEscape(f);Property(f.Player,"CurrentSpeed",0f);
                for(int i=0;i<150 && f.Enemy.IsShotgunEscaping;i++)f.Step(.02f,false);
                Check(!f.Enemy.IsShotgunEscaping && f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y>=f.Behaviour.recoveryDistanceAhead-.11f,"Player braking stranded escape");
            }
            using(var f=Create(-1))
            {
                FireForEscape(f);Property(f.Player,"CurrentSpeed",0f);
                var go=new GameObject("Shotgun escape blocked-road QA");go.transform.SetParent(f.Root.transform,false);
                var blocker=go.AddComponent<VoxelObstacleCar>();blocker.enabled=false;
                Check(blocker.Configure(f.Player,f.Traffic,true,f.Road,f.Enemy.TrackDistance+10,f.Enemy.LaneOffset,0),"Missing civilian blocker");
                Set(f.Enemy,"psychoNextScan",0f);
                float clearance=f.EnemyTuning.collisionHalfLength+blocker.TrafficHalfLength+f.Behaviour.trafficClearance;
                for(int i=0;i<40;i++)
                {
                    f.Step(.1f,false);
                    Check(blocker.TrackDistance-f.Enemy.TrackDistance>=clearance-.02f,"Post-shot escape crossed traffic clearance");
                }
                Check(f.Enemy.IsShotgunEscaping && f.Enemy.DriveSpeed<.1f,"Blocked escape ignored traffic or timed out before reaching its point");
                go.SetActive(false);
                for(int i=0;i<150 && f.Enemy.IsShotgunEscaping;i++)f.Step(.02f,false);
                Check(!f.Enemy.IsShotgunEscaping,"Escape did not resume after the lane cleared");
            }
            using(var f=Create(-1))
            {
                FireForEscape(f);
                var go=new GameObject("Shotgun escape oncoming forecast QA");go.transform.SetParent(f.Root.transform,false);
                var oncoming=go.AddComponent<VoxelObstacleCar>();oncoming.enabled=false;
                Check(oncoming.Configure(f.Player,f.Traffic,false,f.Road,f.Enemy.TrackDistance+220,0,25),"Missing oncoming forecast car");
                Set(f.Enemy,"psychoNextScan",0f);f.Step(.0001f,false);
                Check(!(bool)Call(f.Enemy,"PsychoRouteSafe",0f,false),"Escape lane planning used the old slow cruise forecast");
                Call(f.Enemy,"OnPsychoPlayerRam");
                Check(!f.Enemy.IsShotgunEscaping && f.Enemy.PsychoPhase==PsychoBugPhase.Staggered,"Counter-ram did not interrupt escape");
            }
            report.AppendLine("PASS: player braking, fully blocked-road stop/clear/resume, faster oncoming forecast and counter-ram interruption. Damage, chance, cruise, source assets and normal ram behavior preserved.");
        },"ShotgunEscapeValidation.txt");

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Render Window Shotguns")]
        public static void Render()
        {
            Directory.CreateDirectory(VoxelJungleRaiderValidation.Output);
            foreach(int side in new[]{-1,1})foreach(bool close in new[]{false,true})
            {
                var preview=new PreviewRenderUtility();
                try
                {
                    var model=Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning").modelPrefab);
                    preview.AddSingleGO(model);var gun=model.GetComponent<VoxelWindowShotgun>();
                    gun.Present(side,1,new Vector3(side,-.3f,0).normalized,.02f,.25f);
                    Vector3 centre=close?new Vector3(side*.8f,2.05f,.12f):new Vector3(0,1.32f,0);
                    preview.camera.transform.position=centre+new Vector3(side*6,3.4f,7);
                    preview.camera.transform.LookAt(centre);preview.camera.orthographic=true;preview.camera.orthographicSize=close?.8f:2.55f;
                    preview.camera.nearClipPlane=.1f;preview.camera.farClipPlane=50;preview.camera.clearFlags=CameraClearFlags.SolidColor;
                    preview.camera.backgroundColor=new Color(.13f,.17f,.16f);preview.ambientColor=new Color(.55f,.58f,.53f);
                    preview.lights[0].intensity=2;preview.lights[0].transform.rotation=Quaternion.Euler(40,30,0);
                    preview.lights[1].intensity=1.5f;preview.lights[1].transform.rotation=Quaternion.Euler(25,210,0);
                    preview.BeginStaticPreview(new Rect(0,0,1200,800));preview.Render(true);var image=preview.EndStaticPreview();
                    File.WriteAllBytes(VoxelJungleRaiderValidation.Output+"/Shotgun"+(side<0?"Left":"Right")+(close?"Close":"")+".png",image.EncodeToPNG());Object.DestroyImmediate(image);
                }
                finally { preview.Cleanup(); }
            }
        }

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Render Shotgun Fire and Smoke")]
        public static void RenderBurst()
        {
            Check(!Application.isPlaying,"Render effects in Edit Mode.");
            Directory.CreateDirectory(VoxelJungleRaiderValidation.Output);
            foreach(float age in new[]{.07f,.18f,.45f})
            {
                var preview=new PreviewRenderUtility();
                try
                {
                    var model=Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning").modelPrefab);
                    preview.AddSingleGO(model);var gun=model.GetComponent<VoxelWindowShotgun>();
                    gun.Present(1,1,new Vector3(1,-.3f,0).normalized,.02f,.25f);
                    var muzzle=gun.Muzzle(1);var ends=new Vector3[5];
                    for(int i=0;i<5;i++)ends[i]=muzzle.position+(Quaternion.AngleAxis((i-2)*3,Vector3.up)*muzzle.forward)*4;
                    gun.Flash(1,ends);
                    var burst=gun.GetComponentInChildren<VoxelShotgunBurst>();
                    foreach(var ps in burst.GetComponentsInChildren<ParticleSystem>())ps.Simulate(age,false,false,false);
                    if(age>.1f)gun.Present(1,1,muzzle.forward,age,.25f);
                    var centre=new Vector3(.65f,1.45f,0);
                    preview.camera.transform.position=centre+new Vector3(7,4.5f,9);preview.camera.transform.LookAt(centre);
                    preview.camera.orthographic=true;preview.camera.orthographicSize=3;
                    preview.camera.nearClipPlane=.1f;preview.camera.farClipPlane=50;preview.camera.clearFlags=CameraClearFlags.SolidColor;
                    preview.camera.backgroundColor=new Color(.13f,.17f,.16f);preview.ambientColor=new Color(.55f,.58f,.53f);
                    preview.lights[0].intensity=2;preview.lights[0].transform.rotation=Quaternion.Euler(40,30,0);
                    preview.lights[1].intensity=1.5f;preview.lights[1].transform.rotation=Quaternion.Euler(25,210,0);
                    preview.BeginStaticPreview(new Rect(0,0,1400,900));preview.Render(true);var image=preview.EndStaticPreview();
                    File.WriteAllBytes(VoxelJungleRaiderValidation.Output+"/ShotgunBurst_"+age.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+".png",image.EncodeToPNG());Object.DestroyImmediate(image);
                }
                finally { preview.Cleanup(); }
            }
            VoxelTropicalPreview.Inspect((root,road,player,scenery,camera)=>
            {
                const float distance=650;
                VoxelTropicalPreview.Reframe(road,player,distance);
                var pose=road.Evaluate(distance);var enemyPose=road.Evaluate(distance);
                var model=Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/JungleRaiderTuning").modelPrefab,root.transform);
                model.transform.SetPositionAndRotation(enemyPose.position+enemyPose.right*(road.roadWidth/road.laneCount),enemyPose.rotation);
                var gun=model.GetComponent<VoxelWindowShotgun>();var aim=(pose.position+Vector3.up*.8f-model.transform.position).normalized;
                gun.Present(-1,1,aim,.02f,.25f);var muzzle=gun.Muzzle(-1);var ends=new Vector3[5];
                for(int i=0;i<5;i++)ends[i]=muzzle.position+(Quaternion.AngleAxis((i-2)*3,Vector3.up)*muzzle.forward)*4;
                gun.Flash(-1,ends);
                var burst=gun.GetComponentInChildren<VoxelShotgunBurst>();
                var tuning=VoxelCameraTuning.Load();camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                foreach(float age in new[]{.07f,.45f})
                {
                    if(age>.1f)gun.Present(-1,1,aim,age,.25f);
                    foreach(var ps in burst.GetComponentsInChildren<ParticleSystem>())ps.Simulate(age>.1f?.38f:age,false,false,false);
                    foreach(var item in root.GetComponentsInChildren<Transform>(true))item.gameObject.layer=31;
                    scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,VoxelJungleRaiderValidation.Output+"/ShotgunBurstChase_"+age.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+".png");
                }
            });
        }
    }
}
