using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Explicit isolated live checks, with state restored before a domain reload.</summary>
    public static class VoxelTukTukRoofMissilePlayValidation
    {
        private const string Pending = "VoxelRacer.TukTukRoofMissileQA";
        private static VoxelPsychoBugValidation.Fixture fixture;
        private static VoxelRoofMissileTuning attack;
        private static VoxelGarageUpgradeDockValidation.SavedState saved;
        private static Scene previous, scene;
        private static UnityEngine.Random.State random;
        private static FieldInfo[] fields;
        private static object[] globals;
        private static float clock, fixedStep, began, pausedAt, pauseAngle;
        private static bool background, paused, resumed, sawClosed, sawFlight;
        private static bool ownsState;
        private static VoxelPauseMenu pause;
        private static VoxelTukTukRoofLauncher rig;
        private static int frames, baseline, normalDamage;
        private static string sourceBefore, weaponBefore;
        private static readonly StringBuilder report = new();
        private static void Check(bool value,string message)=>VoxelTukTukRoofMissileValidation.Check(value,message);
        private static object Call(object owner,string method,params object[] args)=>VoxelPsychoBugValidation.Call(owner,method,args);
        private static void Set(object owner,string field,object value)=>VoxelPsychoBugValidation.Set(owner,field,value);
        private static void Property(object owner,string name,object value)=>VoxelPsychoBugValidation.Property(owner,name,value);

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged-=Changed;EditorApplication.playModeStateChanged+=Changed;
            AssemblyReloadEvents.beforeAssemblyReload-=BeforeReload;AssemblyReloadEvents.beforeAssemblyReload+=BeforeReload;
        }
        private static void BeforeReload(){if(ownsState)Finish("FAIL: reload interrupted QA; captured state restored.");}
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Validate Roof Missile Attack in Play Mode")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Start in Edit Mode.");
            SessionState.SetBool(Pending,true);EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Pending,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Begin;
            if(state==PlayModeStateChange.ExitingPlayMode)
            {if(ownsState)Finish("FAIL: validation interrupted.");SessionState.SetBool(Pending,false);}
        }
        private static VoxelPsychoBugValidation.Fixture Create(float gap=60)
        {
            var f=new VoxelPsychoBugValidation.Fixture();
            EditorUtility.CopySerialized(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/TropicalTukTukTuning"),f.EnemyTuning);
            f.EnemyTuning.roofMissileAttack=attack;
            f.Player.topSpeed=35;Set(f.Player,"currentLane",1);Set(f.Player,"previousLane",1);f.Player.SetLaneLayout(3,16f/3);
            Property(f.Player,"CurrentSpeed",0f);f.Road.laneCount=3;f.Road.roadWidth=16;Call(f.Player,"ApplyTrackPose");
            f.Spawn(0,gap);return f;
        }
        private static void Begin()
        {
            previous=SceneManager.GetActiveScene();random=UnityEngine.Random.state;clock=Time.timeScale;fixedStep=Time.fixedDeltaTime;background=Application.runInBackground;
            saved=new VoxelGarageUpgradeDockValidation.SavedState();ownsState=true;report.Clear();
            fields=new[]{typeof(VoxelMissionProgress),typeof(VoxelStartCountdown),typeof(VoxelPauseMenu),typeof(VoxelLoadingScreen)}
                .Select(t=>t.GetField("<Active>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
            globals=fields.Select(f=>f.GetValue(null)).ToArray();foreach(var f in fields)f.SetValue(null,null);
            scene=SceneManager.CreateScene("Temporary Tuk Tuk roof missile QA");SceneManager.SetActiveScene(scene);
            try
            {
                Time.timeScale=1;Application.runInBackground=true;
                var source=Resources.Load<VoxelRoofMissileTuning>("EnemyVehicles/TropicalTukTukRoofMissile");
                sourceBefore=EditorJsonUtility.ToJson(source);weaponBefore=EditorJsonUtility.ToJson(Resources.Load<VoxelGunTuning>("Weapons/MissileWeaponTuning"));
                attack=Object.Instantiate(source);attack.damageVoxelsMin=attack.damageVoxelsMax=7;
                FlightMatrix();CloseRangeLaunch();TimingAndGates();HealthBarSequence();BlastChecks();
                EditorUtility.CopySerialized(source,attack);attack.initialDelay=.3f;attack.fireInterval=3;attack.fireChance=1;
                attack.damageVoxelsMin=attack.damageVoxelsMax=7;
                fixture=Create();rig=fixture.Enemy.GetComponentInChildren<VoxelTukTukRoofLauncher>();
                // Match the player's road speed to the native enemy, keeping a repeatable
                // firing gap while the actual movement and wheel controllers continue.
                Property(fixture.Player,"CurrentSpeed",fixture.Enemy.DriveSpeed);
                baseline=fixture.Player.RemainingIntegrityVoxels;normalDamage=fixture.Player.damageVoxelsPerHit;
                fixture.Enemy.enabled=true;began=Time.time;frames=0;paused=resumed=sawClosed=sawFlight=false;
                EditorApplication.update+=Tick;
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static VoxelMissileProjectile Launch(VoxelPsychoBugValidation.Fixture f)
        {
            var roof=f.Enemy.GetComponentInChildren<VoxelTukTukRoofLauncher>();roof.Present(VoxelRoofLauncherPhase.Ready,1);
            var m=VoxelMissileProjectile.CreateHostile(roof.muzzle.position,f.Enemy,f.Player,f.Road,attack);m.enabled=false;return m;
        }
        private static void Fly(VoxelPsychoBugValidation.Fixture f,VoxelMissileProjectile m,float dt,float playerSpeed=0)
        {
            for(float t=0;t<5 && m!=null&&!m.IsFinished;t+=dt)
            {
                Property(f.Player,"TrackDistance",f.Player.TrackDistance+playerSpeed*dt);Call(f.Player,"ApplyTrackPose");Call(m,"Advance",dt);
            }
            Check(m==null||m.IsFinished,"Missile never hit/expired.");
        }
        private static void FlightMatrix()
        {
            int cases=0;
            foreach(float dt in new[]{1f/30,1f/120,.25f})foreach(float speed in new[]{0f,35f,70f})foreach(float gap in new[]{30f,60f})
            {
                using var f=Create(gap);var m=Launch(f);int before=f.Player.RemainingIntegrityVoxels;
                Check(m.IsHostile,"Wrong missile faction.");
                Vector3 start=(Vector3)Call(m,"PositionAt",0f);Check((start-m.transform.position).magnitude<.005f,"Missile jumps at muzzle.");
                Vector3 end=(Vector3)Call(m,"PositionAt",attack.descentDistance);
                float distance=(float)typeof(VoxelMissileProjectile).GetField("startDistance",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
                var pose=f.Road.Evaluate(distance-attack.descentDistance);
                Check((end-(pose.position+Vector3.up*attack.cruiseHeight)).magnitude<.01f,"Rearward descent failed to reach centre lane / cruise height.");
                Fly(f,m,dt,speed);
                Check(before-f.Player.RemainingIntegrityVoxels==7,"Rearward missile loss="+(before-f.Player.RemainingIntegrityVoxels)+", dt="+dt+", speed="+speed+", gap="+gap+", endpoint="+m.transform.position+", player="+f.Player.transform.position+", lane="+f.Player.CollisionTrackPosition.x);
                Check(f.Enemy.CurrentHealth==f.EnemyTuning.vehicleHealth,"Missile hit its owner.");
                cases++;
            }
            report.AppendLine($"PASS: {cases} real rearward missile flights at 30/120 FPS and 250ms steps, player stopped/35/70m/s, 30/60m gaps; centre-lane descent, collider-free moving-player hits, exactly seven voxel damage and owner immunity.");
            foreach(bool adjacent in new[]{false,true})
            {
                using var f=Create();int before=f.Player.RemainingIntegrityVoxels;
                if(adjacent){Set(f.Player,"currentLane",0);Set(f.Player,"previousLane",0);f.Player.SetLaneLayout(3,16f/3);}
                var m=Launch(f);
                if(!adjacent)
                {
                    var wall=new GameObject("Nearer missile obstruction");wall.transform.SetParent(f.Root.transform,false);
                    var p=f.Road.Evaluate(f.Player.TrackDistance+25);wall.transform.SetPositionAndRotation(p.position+Vector3.up,p.rotation);
                    wall.AddComponent<BoxCollider>().size=new Vector3(3,5,.4f);Physics.SyncTransforms();
                }
                Fly(f,m,.02f);Check(f.Player.RemainingIntegrityVoxels==before,adjacent?"Missile homed into adjacent lane.":"Missile crossed a wall.");
            }
            report.AppendLine("PASS: adjacent-lane dodge and nearer wall block; no homing.");
        }
        private static void CloseRangeLaunch()
        {
            int cases=0;
            foreach(float dt in new[]{1f/120,1f/30,.25f})foreach(float gap in new[]{6f,12f,18f})
            {
                using var f=Create(gap);
                var roof=f.Enemy.GetComponentInChildren<VoxelTukTukRoofLauncher>();
                var m=Launch(f);var origin=roof.muzzle.position;
                Check((m.transform.position-origin).sqrMagnitude<.000001f,"Rocket did not start at the tube opening.");
                Check(((Vector3)Call(m,"PositionAt",0f)-origin).sqrMagnitude<.000001f,"Initial flight position jumps from launcher.");
                var smoke=m.GetComponentsInChildren<ParticleSystem>().Single(p=>p.main.simulationSpace==ParticleSystemSimulationSpace.World);
                var fire=m.GetComponentsInChildren<ParticleSystem>().Single(p=>p.main.simulationSpace==ParticleSystemSimulationSpace.Local);
                Check(smoke.particleCount>0&&fire.particleCount>0,"Missile effects wait until after launch to appear.");
                var particles=new ParticleSystem.Particle[smoke.main.maxParticles];
                int count=smoke.GetParticles(particles);
                Check((particles[0].position-origin).magnitude<.005f,"Initial smoke does not begin at the launcher.");
                // A collision on the very first flight frame must retain the launcher puff
                // and lay smoke along the checked path before the rocket is destroyed.
                var wall=new GameObject("Immediate launch obstruction");wall.transform.SetParent(f.Root.transform,false);
                wall.transform.SetPositionAndRotation(origin+roof.muzzle.forward*.2f,roof.muzzle.rotation);
                wall.AddComponent<BoxCollider>().size=new Vector3(2,2,.05f);Physics.SyncTransforms();
                Call(m,"Advance",dt);
                Check(m.IsFinished,"Near-launch obstruction was skipped.");
                Check(smoke!=null&&smoke.particleCount>=count&&!smoke.transform.IsChildOf(m.transform),"Immediate impact erased the launch smoke.");
                smoke.GetParticles(particles);
                Check((particles[0].position-origin).magnitude<.005f,"First-frame flight moved the launcher smoke away.");
                Object.DestroyImmediate(smoke.gameObject);Object.DestroyImmediate(fire.gameObject);Object.DestroyImmediate(m.gameObject);
                cases++;
            }
            report.AppendLine($"PASS: {cases} close-range launches at 6/12/18m, 30/120 FPS and 250ms steps: rocket at tube opening, immediate exhaust/smoke at launch, zero flight-origin jump and retained muzzle smoke after first-frame obstruction.");
        }
        private static void TimingAndGates()
        {
            attack.initialDelay=5;attack.fireInterval=7;attack.fireChance=0;
            using(var f=Create())
            {
                var roof=f.Enemy.GetComponentInChildren<VoxelTukTukRoofLauncher>();
                roof.Advance(4.9f);Check(roof.ChanceChecks==0,"Initial delay was skipped.");roof.Advance(.1f);Check(roof.ChanceChecks==1&&roof.ShotsFired==0,"Zero chance fired / first check missing.");
                roof.Advance(6.9f);Check(roof.ChanceChecks==1,"Failed chance retried before full interval.");roof.Advance(.1f);Check(roof.ChanceChecks==2,"Next scheduled chance check missing.");
                attack.fireChance=1;roof.Advance(7);
                Check(roof.ShotsFired==1&&roof.Phase==VoxelRoofLauncherPhase.Stowed,"Long-frame cycle failed single-shot / final stow.");
                Check(roof.LastMissile!=null&&roof.LastMissile.GetComponentsInChildren<ParticleSystem>().Length>=2,"Shared missile particles missing.");
                Object.DestroyImmediate(roof.LastMissile.gameObject);
                attack.attackEnabled=false;roof.Advance(20);Check(roof.ShotsFired==1,"Disabled attack fired.");attack.attackEnabled=true;
            }
            attack.initialDelay=0;attack.fireInterval=7;
            using(var f=Create())
            {
                var roof=f.Enemy.GetComponentInChildren<VoxelTukTukRoofLauncher>();
                var visual=f.Enemy.transform.GetChild(0);
                var bounce=VoxelLandingBounce.Play(f.Enemy,visual,f.EnemyTuning.parachuteArrival);
                roof.Advance(.1f);Check(roof.ChanceChecks==0&&roof.Phase==VoxelRoofLauncherPhase.Stowed,"Attack started during landing bounce.");
                bounce.Advance(3);roof.Advance(7);Check(roof.ShotsFired==1,"Attack did not arm after settling.");Object.DestroyImmediate(roof.LastMissile.gameObject);
                roof.launcherPieces[0].gameObject.SetActive(false);roof.Advance(20);Check(roof.ShotsFired==1&&roof.Phase==VoxelRoofLauncherPhase.Stowed,"Broken tube fired.");
            }
            using(var f=Create())
            {
                var roof=f.Enemy.GetComponentInChildren<VoxelTukTukRoofLauncher>();roof.Advance(.2f);
                Check(roof.Phase==VoxelRoofLauncherPhase.Opening,"Opening state missing.");
                f.Enemy.TakeHostileProjectileHit(null,10000,f.Enemy.transform.position,Vector3.forward);roof.Advance(.2f);
                Check(roof.ShotsFired==0&&roof.Phase==VoxelRoofLauncherPhase.Stowed,"Destroyed enemy completed an attack.");
            }
            report.AppendLine("PASS: five-second opening delay; zero/100% chance; failed chance waits seven seconds; long-frame phase boundaries fire once; stow after shot, disabled attack, landing bounce and destroyed weapon/enemy gates.");
        }
        private static void BlastChecks()
        {
            foreach(float radius in new[]{0f,.2f,2f})
            {
                using var f=Create();var m=Launch(f);int before=f.Player.RemainingIntegrityVoxels;int normal=f.Player.damageVoxelsPerHit;
                attack.areaOfEffectRadius=radius;
                // Place a near miss one metre in front of the player's front body, outside direct contact.
                Vector3 point=f.Player.transform.TransformPoint(new Vector3(0,.8f,3.3f));
                Call(m,"Detonate",point,-f.Player.transform.forward,null,null,false,false);
                bool expected=radius==2;
                Check(before-f.Player.RemainingIntegrityVoxels==(expected?7:0),"Splash radius not respected: "+radius);
                Check(f.Player.damageVoxelsPerHit==normal,"Hostile blast changed normal player damage.");
            }
            attack.areaOfEffectRadius=0;
            using(var f=Create())
            {
                var m=Launch(f);int before=f.Player.RemainingIntegrityVoxels;Fly(f,m,.02f);
                Check(before-f.Player.RemainingIntegrityVoxels==7,"Radius-zero direct hit failed.");
            }
            report.AppendLine("PASS: radius zero/small misses, two-metre splash and radius-zero direct hit; one damage event and player normal damage restored.");
        }
        private static void HealthBarSequence()
        {
            attack.initialDelay=0;attack.fireInterval=7;attack.fireChance=1;attack.healthBarMoveDuration=.2f;
            foreach(float dt in new[]{1f/30,1f/120,.25f})
            {
                using var f=Create();var roof=f.Enemy.GetComponentInChildren<VoxelTukTukRoofLauncher>();
                var bar=f.Enemy.GetComponentInChildren<VoxelEnemyHealthBar>().transform;
                // Capture an edited normal position as well as the authored one.
                var normal=new Vector3(.15f,3.1f,.1f);bar.localPosition=normal;
                roof.Configure(f.Enemy,f.Player,f.Road,attack);
                for(float t=0;t<5&&(roof.ShotsFired==0||roof.Phase!=VoxelRoofLauncherPhase.Stowed);t+=dt)
                {
                    roof.Advance(dt);
                    float height=bar.localPosition.y;
                    Check(height>=normal.y-.001f&&height<=attack.raisedHealthBarHeight+.001f,"Health bar overshot its height range.");
                    if(roof.Phase==VoxelRoofLauncherPhase.RaisingHealthBar||roof.Phase==VoxelRoofLauncherPhase.LoweringHealthBar)
                        Check(Quaternion.Angle(roof.leftDoor.localRotation,Quaternion.identity)<.001f&&Quaternion.Angle(roof.rightDoor.localRotation,Quaternion.identity)<.001f,"Hatches moved during health bar transition.");
                    else if(roof.Phase!=VoxelRoofLauncherPhase.Stowed)
                        Check(Mathf.Abs(height-attack.raisedHealthBarHeight)<.001f,"Health bar was not fully raised during hatch use.");
                }
                Check(roof.ShotsFired==1&&roof.Phase==VoxelRoofLauncherPhase.Stowed&&bar.localPosition==normal,"Health bar did not restore its exact normal position after closure.");
                Object.DestroyImmediate(roof.LastMissile.gameObject);
                roof.Configure(f.Enemy,f.Player,f.Road,attack);roof.Advance(.05f);
                Check(roof.Phase==VoxelRoofLauncherPhase.RaisingHealthBar&&bar.localPosition.y>normal.y,"Health bar did not ease upward before opening.");
                attack.attackEnabled=false;roof.Advance(.01f);
                Check(bar.localPosition==normal&&roof.Phase==VoxelRoofLauncherPhase.Stowed,"Cancelled attack left health bar raised.");attack.attackEnabled=true;
            }
            report.AppendLine("PASS: health bar rises before doors open, stays raised until fully closed, then restores its exact edited normal position at 30/120 FPS and 250ms steps; smooth bounded movement and cancellation reset.");
        }
        private static void Tick()
        {
            try
            {
                frames++;
                Property(fixture.Player,"TrackDistance",fixture.Player.TrackDistance+fixture.Enemy.DriveSpeed*Time.deltaTime);
                Call(fixture.Player,"ApplyTrackPose");
                var bar=fixture.Enemy.GetComponentInChildren<VoxelEnemyHealthBar>().transform;
                if(rig.Phase==VoxelRoofLauncherPhase.Stowed)
                    Check(Mathf.Abs(bar.localPosition.y-fixture.EnemyTuning.healthBarHeightOffset)<.001f,"Native stowed bar did not return to normal height.");
                else if(rig.Phase!=VoxelRoofLauncherPhase.RaisingHealthBar&&rig.Phase!=VoxelRoofLauncherPhase.LoweringHealthBar)
                    Check(Mathf.Abs(bar.localPosition.y-attack.raisedHealthBarHeight)<.001f,"Native hatch opened before health bar cleared.");
                if(!paused&&rig.Phase==VoxelRoofLauncherPhase.Rising)
                {
                    pause=new GameObject("Actual roof missile pause QA").AddComponent<VoxelPauseMenu>();pause.Configure(fixture.Player);
                    fixture.Player.enabled=true;pause.SetPaused(true);fixture.Player.enabled=false;
                    Check(VoxelPauseMenu.IsPaused,"Actual pause menu did not pause.");
                    pauseAngle=rig.leftDoor.localEulerAngles.z;pausedAt=Time.realtimeSinceStartup;paused=true;
                }
                if(paused&&!resumed)
                {
                    Check(rig.ShotsFired==0&&Mathf.Abs(rig.leftDoor.localEulerAngles.z-pauseAngle)<.001f,"Paused launcher advanced.");
                    if(Time.realtimeSinceStartup-pausedAt<.4f)return;
                    pause.SetPaused(false);Object.Destroy(pause.gameObject);pause=null;resumed=true;
                }
                if(rig.LastMissile!=null&&!rig.LastMissile.IsFinished)sawFlight=true;
                if(rig.ShotsFired==1&&rig.Phase==VoxelRoofLauncherPhase.Stowed)sawClosed=true;
                if(Time.time-began>10)throw new InvalidOperationException("Native roof missile cycle timed out: shots="+rig.ShotsFired+", checks="+rig.ChanceChecks+", phase="+rig.Phase+", loss="+(baseline-fixture.Player.RemainingIntegrityVoxels)+", gap="+(fixture.Enemy.TrackDistance-fixture.Player.TrackDistance));
                if(rig.ShotsFired<2||rig.Phase!=VoxelRoofLauncherPhase.Stowed||fixture.Player.RemainingIntegrityVoxels>baseline-14)return;
                Check(paused&&resumed&&sawClosed&&sawFlight,"Native pause/closure/flight not observed.");
                Check(fixture.Player.RemainingIntegrityVoxels==baseline-14&&fixture.Player.damageVoxelsPerHit==normalDamage,"Native repeated shots damage mismatch.");
                Check(EditorJsonUtility.ToJson(Resources.Load<VoxelRoofMissileTuning>("EnemyVehicles/TropicalTukTukRoofMissile"))==sourceBefore,"Source attack tuning changed.");
                Check(EditorJsonUtility.ToJson(Resources.Load<VoxelGunTuning>("Weapons/MissileWeaponTuning"))==weaponBefore,"Player missile tuning changed.");
                report.AppendLine($"PASS: {frames} native Play Mode frames; two full opening/rise/fire/lower/close cycles, same rocket effects, exact repeated damage, real pause/resume and ordinary enemy movement. Source assets and saved state preserved.");
                Finish("PASS: Tuk Tuk roof missile validation.");
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static void Finish(string message)
        {
            EditorApplication.update-=Tick;SessionState.SetBool(Pending,false);
            if(!ownsState)return;
            try
            {
                if(pause!=null){pause.SetPaused(false);Object.DestroyImmediate(pause.gameObject);pause=null;}
                fixture?.Dispose();fixture=null;if(attack!=null)Object.DestroyImmediate(attack);attack=null;
                foreach(var missile in Object.FindObjectsByType<VoxelMissileProjectile>(FindObjectsSortMode.None).Where(m=>m.gameObject.scene==scene))Object.DestroyImmediate(missile.gameObject);
                saved?.Dispose();saved=null;
            }
            finally
            {
                for(int i=0;i<fields.Length;i++)fields[i].SetValue(null,globals[i]);fields=null;
                UnityEngine.Random.state=random;Time.timeScale=clock;Time.fixedDeltaTime=fixedStep;Application.runInBackground=background;ownsState=false;
                if(previous.IsValid())SceneManager.SetActiveScene(previous);if(scene.IsValid())SceneManager.UnloadSceneAsync(scene);
                Directory.CreateDirectory(VoxelTukTukRoofMissileValidation.Output);report.AppendLine(message);File.WriteAllText(VoxelTukTukRoofMissileValidation.Output+"/PlayValidation.txt",report.ToString());
                if(message.StartsWith("FAIL"))Debug.LogError(message);else Debug.Log(message);EditorApplication.isPlaying=false;
            }
        }
    }
}
