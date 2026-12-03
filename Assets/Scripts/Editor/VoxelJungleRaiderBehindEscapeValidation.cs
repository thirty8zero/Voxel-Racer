using System;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderBehindEscapeValidation
    {
        private static void Check(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
        private static object Call(object obj,string name,params object[] args)=>VoxelPsychoBugValidation.Call(obj,name,args);
        private static void Set(object obj,string name,object value)=>VoxelPsychoBugValidation.Set(obj,name,value);
        private static void Property(object obj,string name,object value)=>VoxelPsychoBugValidation.Property(obj,name,value);
        private static VoxelPsychoBugValidation.Fixture Create(float side,float gap,float playerSpeed=35,float enemySpeed=6)
        {
            var f=VoxelJungleRaiderShotgunValidation.Create(side);
            // Pin the original one-metre trigger on disposable test clones;
            // authored Inspector edits remain untouched (edited thresholds below).
            f.Behaviour.behindPlayerEscapeDistance=1;
            Property(f.Player,"CurrentSpeed",playerSpeed);
            f.Spawn(side*16f/3,gap);Set(f.Enemy,"currentSpeed",enemySpeed);return f;
        }
        private static void Complete(VoxelPsychoBugValidation.Fixture f,float dt,float limit=10)
        {
            float time=0;
            while(f.Enemy.IsBehindPlayerEscaping && time<limit)
            {
                f.Step(dt,false);time+=dt;
                Check(f.Enemy.PsychoPhase!=PsychoBugPhase.Warning && f.Enemy.PsychoPhase!=PsychoBugPhase.Slamming,"Escape restarted the abandoned attack");
            }
            Check(!f.Enemy.IsBehindPlayerEscaping,"Behind escape did not complete: lead="+(f.Enemy.TrackDistance-f.Player.TrackDistance));
            Check(f.Enemy.TrackDistance-f.Player.CollisionTrackPosition.y>=f.Behaviour.recoveryDistanceAhead-.11f,"Escape ended before the lead point");
        }
        private static VoxelFuelDrumObstacle Barrel(VoxelPsychoBugValidation.Fixture f,float lane,float gap)
        {
            var go=new GameObject("Behind escape barrel QA");go.transform.SetParent(f.Root.transform,false);
            var barrel=go.AddComponent<VoxelFuelDrumObstacle>();barrel.enabled=false;
            barrel.Configure(f.Player,f.Road,Resources.Load<VoxelStaticObstacleDefinition>("StaticObstacles/FuelDrums"),f.Enemy.TrackDistance+gap,lane);
            return barrel;
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Lane Settlement")]
        public static void RunLaneSettlement()=>VoxelJungleRaiderTrafficValidation.Isolated(report=>
        {
            int cases=0,failures=0;
            foreach(float side in new[]{-1f,1f})foreach(float fraction in new[]{.25f,.5f,.75f})
            foreach(float speed in new[]{0f,35f})foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})
            foreach(bool releaseEarly in new[]{false,true})
            {
                using var f=Create(0,-20,speed,speed);float lane=16f/3;
                Set(f.Enemy,"laneOffset",side*lane*fraction);Set(f.Enemy,"targetLaneOffset",side*lane);Call(f.Enemy,"ApplyTrackPose");
                Barrel(f,-side*lane,220);var destination=Barrel(f,side*lane,220);
                bool centred=false,validTarget=true,reversed=false;float previous=Mathf.Abs(f.Enemy.LaneOffset);
                for(float t=0;t<2;t+=dt)
                {
                    f.Step(dt,false);
                    float target=(float)typeof(VoxelEnemyCar).GetField("targetLaneOffset",VoxelPsychoBugValidation.Private).GetValue(f.Enemy);
                    validTarget &= Mathf.Abs(target-(float)Call(f.Enemy,"NearestPsychoLane",target))<.04f;
                    float offset=Mathf.Abs(f.Enemy.LaneOffset);
                    if(offset>previous+.01f)reversed=true;
                    if(offset<.04f){centred=true;break;}
                    previous=offset;
                    if(releaseEarly)destination.gameObject.SetActive(false);
                }
                bool ok=centred && validTarget && !reversed;
                if(!ok)failures++;
                report.AppendLine($"{(ok?"PASS":"FAIL")}: side={side}, progress={fraction}, speed={speed}, dt={dt:F4}, earlyClear={releaseEarly}, lane={f.Enemy.LaneOffset:F3}, centre={centred}, validTarget={validTarget}, reversed={reversed}");
                if(ok)
                {
                    if(!releaseEarly)
                    {
                        for(float t=0;t<.4f;t+=dt){f.Step(dt,false);Check(Mathf.Abs(f.Enemy.LaneOffset)<.04f,"Blocked escape left its settled lane");}
                        destination.gameObject.SetActive(false);
                    }
                    Complete(f,dt);
                    Check(side*f.Enemy.LaneOffset>lane-.05f,"Escape did not resume after centring and clearance");
                }
                cases++;
            }
            report.AppendLine($"{cases} interrupted-merge cases; {failures} failed to settle. Safe lane centre reached without fractional targets or repeated direction changes; escape resumes only after centring. Source tuning and saved state preserved.");
            Check(failures==0,"Lane settlement failed in "+failures+" cases; see LaneSettlementValidation.txt");
        },"LaneSettlementValidation.txt");
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Behind Player Escape")]
        public static void Run()=>VoxelJungleRaiderTrafficValidation.Isolated(report=>
        {
            int cases=0;
            foreach(float side in new[]{-1f,0f,1f})foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})
            foreach(float playerSpeed in new[]{35f,49f})foreach(var phase in new[]{PsychoBugPhase.Hunting,PsychoBugPhase.Aligning,PsychoBugPhase.Warning,PsychoBugPhase.Recovering,PsychoBugPhase.PositioningForShot})
            {
                using var f=Create(side,-1.1f,playerSpeed);int health=f.Player.RemainingIntegrityVoxels;
                if(phase==PsychoBugPhase.Warning)
                {
                    Call(f.Enemy,"BeginPsychoRam");
                    Set(f.Enemy,"currentSpeed",6f);Set(f.Enemy,"shotgunPending",true);
                }
                else Call(f.Enemy,"SetPsychoPhase",phase);
                f.Step(dt,false);
                Check(f.Enemy.IsBehindPlayerEscaping && f.Enemy.PsychoPhase==PsychoBugPhase.Recovering,"Behind threshold did not immediately cancel "+phase);
                Check(f.Enemy.DriveSpeed>6,"Fail-safe did not immediately recover drive speed");
                Complete(f,dt);
                Check(f.Player.RemainingIntegrityVoxels==health,"Abandoned shotgun fired during escape");
                cases++;
            }
            report.AppendLine($"PASS: {cases} complete fail-safe escapes from cruising/alignment/pending warning/recovery/shot placement, either passing side or initially in the player's lane; player at 35m/s or boosted 49m/s, 30/60/120 FPS and 250ms frames. No abandoned shot/ram, no early timer exit; configured lead reached despite low cruise.");
            foreach(float gap in new[]{-.99f,-1f,-1.01f})
            {
                using var f=Create(1,gap);
                bool began=(bool)Call(f.Enemy,"TryBeginPsychoBehindEscape",f.Player.CollisionTrackPosition);
                Check(began==(gap< -1),"Strict one-metre threshold incorrect: "+gap);
            }
            using(var f=Create(1,-1.5f))
            {
                f.Behaviour.behindPlayerEscapeDistance=2;
                Check(!(bool)Call(f.Enemy,"TryBeginPsychoBehindEscape",f.Player.CollisionTrackPosition),"Edited threshold ignored");
                f.Behaviour.behindPlayerEscape=false;f.Step(.02f,false);
                Check(!f.Enemy.IsBehindPlayerEscaping,"Disabled fail-safe still active");
            }
            using(var f=Create(1,-2))
            {
                f.Behaviour.sideAttack=VoxelEnemySideAttack.Ram;
                Call(f.Enemy,"SetPsychoPhase",PsychoBugPhase.Slamming);f.Step(.02f,false);
                Check(f.Enemy.IsBehindPlayerEscaping,"Raider ram mode ignored enabled fail-safe");Complete(f,.02f);
            }
            foreach(float dt in new[]{1f/60,.25f})
            {
                using var f=Create(0,-2,0,0);float lane=16f/3;
                var source=Barrel(f,0,10);var left=Barrel(f,-lane,20);var right=Barrel(f,lane,20);
                for(float time=0;time<1;time+=dt)
                {
                    f.Step(dt,false);
                    Check(f.Enemy.IsBehindPlayerEscaping && Mathf.Abs(f.Enemy.LaneOffset)<.01f && f.Enemy.DriveSpeed<.01f,"Blocked escape forced a lane or ran through the player");
                }
                left.gameObject.SetActive(false);Complete(f,dt);
                Check(f.Enemy.LaneOffset< -lane+.05f,"Released escape did not take the cleared side");
            }
            using(var f=Create(0,-2))
            {
                Barrel(f,-16f/3,220);
                var go=new GameObject("Behind escape oncoming QA");go.transform.SetParent(f.Root.transform,false);
                var car=go.AddComponent<VoxelObstacleCar>();car.enabled=false;
                Check(car.Configure(f.Player,f.Traffic,false,f.Road,f.Enemy.TrackDistance+150,16f/3,25),"Missing oncoming traffic");
                for(int i=0;i<10;i++)f.Step(.02f,false);
                Check(f.Enemy.IsBehindPlayerEscaping && Mathf.Abs(f.Enemy.LaneOffset)<.01f,"Fail-safe accepted barrels/oncoming lane");
                go.SetActive(false);Complete(f,.02f);
                Check(f.Enemy.LaneOffset>5,"Fail-safe did not use cleared oncoming lane");
            }
            using(var f=Create(1,-2))
            {
                f.Step(.02f,false);Call(f.Enemy,"OnPsychoPlayerRam");
                f.Step(.1f,false);
                Check(!f.Enemy.IsBehindPlayerEscaping && f.Enemy.PsychoPhase==PsychoBugPhase.Staggered,"Fail-safe bypassed counter-ram stagger");
                for(int i=0;i<60 && !f.Enemy.IsBehindPlayerEscaping;i++)f.Step(.02f,false);
                Check(f.Enemy.IsBehindPlayerEscaping,"Fail-safe did not resume after stagger");
            }
            Check(!Resources.Load<VoxelPsychoBugTuning>("EnemyVehicles/PsychoBugBehaviour").behindPlayerEscape,"Original Bug fail-safe enabled");
            Check(!Resources.Load<VoxelPsychoBugTuning>("Bosses/BichoLocoBodyBehaviour").behindPlayerEscape,"Bicho fail-safe enabled");
            report.AppendLine("PASS: exact/edited/disabled threshold, optional ram mode, blocked lanes wait then resume, barrel/oncoming rejection and counter-ram stagger. Source assets, player damage, normal Bug/Bicho settings and saved state preserved.");
        },"BehindEscapeValidation.txt");
    }
}
