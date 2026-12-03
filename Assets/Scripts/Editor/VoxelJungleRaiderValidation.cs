using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderValidation
    {
        public const string Output = "Temp/JungleRaider";
        private static void Check(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Render on Tropical Road")]
        public static void RenderTropical()
        {
            Directory.CreateDirectory(Output);
            VoxelTropicalPreview.Inspect((root,road,player,scenery,camera)=>
            {
                var model=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(VoxelJungleRaiderBuilder.PrefabPath),root.transform);
                foreach(float distance in new[]{350f,650f})
                {
                    VoxelTropicalPreview.Reframe(road,player,distance);
                    var pose=road.Evaluate(distance);var enemyPose=road.Evaluate(distance+13);
                    model.transform.SetPositionAndRotation(enemyPose.position,enemyPose.rotation);
                    var tuning=VoxelCameraTuning.Load();camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                    camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                    foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                    scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+"/TropicalChase_"+distance.ToString("0")+".png");
                }
            });
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Render Model and Suspension")]
        public static void Render()
        {
            Directory.CreateDirectory(Output);
            var directions=new[]{new Vector3(6,3.4f,8),new Vector3(-6,3.4f,-8),new Vector3(-10,.05f,0),new Vector3(10,.05f,0),new Vector3(0,10,.001f),new Vector3(0,-8,5),new Vector3(0,.1f,10),new Vector3(0,.1f,-10),new Vector3(6,2.8f,8)};
            var names=new[]{"Front","Rear","Left","Right","Top","Underbody","StraightFront","StraightRear","Suspension"};
            for(int i=0;i<directions.Length;i++)
            {
                var preview=new PreviewRenderUtility();
                try
                {
                    var go=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(VoxelJungleRaiderBuilder.PrefabPath));
                    preview.AddSingleGO(go);
                    if(i==8)for(int step=0;step<50;step++)go.GetComponent<VoxelJungleRaiderSuspension>().Advance(.02f,5,6,16);
                    var centre=new Vector3(0,1.32f,0);
                    preview.camera.transform.position=centre+directions[i];preview.camera.transform.LookAt(centre);
                    preview.camera.orthographic=true;preview.camera.orthographicSize=i==4?2.85f:2.55f;
                    preview.camera.nearClipPlane=.1f;preview.camera.farClipPlane=50;preview.camera.clearFlags=CameraClearFlags.SolidColor;
                    preview.camera.backgroundColor=new Color(.13f,.17f,.16f);
                    preview.lights[0].intensity=1.7f;preview.lights[0].transform.rotation=Quaternion.Euler(40,30,0);
                    preview.lights[1].intensity=1.2f;preview.lights[1].transform.rotation=Quaternion.Euler(25,210,0);preview.ambientColor=new Color(.45f,.48f,.43f);
                    preview.BeginStaticPreview(new Rect(0,0,1100,750));preview.Render(true);var texture=preview.EndStaticPreview();
                    File.WriteAllBytes(Output+"/"+names[i]+".png",texture.EncodeToPNG());Object.DestroyImmediate(texture);
                }
                finally { preview.Cleanup(); }
            }
        }

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Enemy")]
        public static void Run()
        {
            Check(!Application.isPlaying,"Use Edit Mode validation outside Play Mode.");
            var original=SceneManager.GetActiveScene();var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            var random=UnityEngine.Random.state;
            using var saved=new VoxelGarageUpgradeDockValidation.SavedState();
            var report=new StringBuilder();Directory.CreateDirectory(Output);
            try
            {
                VoxelRacerBootstrap.ReloadGeneratedMaterials();
                var tuning=AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(VoxelJungleRaiderBuilder.TuningPath);
                var standard=Resources.Load<VoxelPsychoBugTuning>("EnemyVehicles/PsychoBugBehaviour");
                Check(tuning!=null && tuning.modelPrefab!=null && tuning.psychoBug!=null,"Missing authored assets");
                var preview=VoxelMissionBriefingSettings.Load()?.PreviewRecordFor(tuning);
                Check(preview!=null && preview.image!=null && preview.portrait!=null,"Missing registered enemy preview card");
                var briefing=VoxelMissionBriefingContent.Enemies(Resources.Load<VoxelTrackDefinition>("Tracks/TropicalParadise1"));
                Check(briefing.Single(e=>e.Source==tuning).Name==tuning.displayName,"Briefing uses another enemy's name");
                Check(tuning.psychoBug!=standard,"Behaviour must be independent");
                Check(tuning.psychoBug.laneChangeSpeed<standard.laneChangeSpeed && tuning.psychoBug.minimumAttackCooldown>standard.maximumAttackCooldown,"Calmer manoeuvres");
                foreach(string guid in AssetDatabase.FindAssets("t:VoxelTrackDefinition"))
                {
                    string path=AssetDatabase.GUIDToAssetPath(guid);
                    foreach(var traffic in AssetDatabase.LoadAllAssetsAtPath(path).OfType<VoxelObstacleCarTuning>())
                    {
                        int count=(traffic.enemyVehicleSpawns??Array.Empty<VoxelEnemyVehicleSpawnEntry>()).Count(e=>e!=null && e.vehicle==tuning);
                        Check(count==(path.EndsWith("TropicalParadise1.asset")?1:0),"Registration scope "+path);
                    }
                }
                report.AppendLine("PASS: independent tuning; single registration in Tropical Paradise 1 only.");
                var model=Object.Instantiate(tuning.modelPrefab);
                try
                {
                    var renderers=model.GetComponentsInChildren<MeshRenderer>();var bounds=renderers[0].bounds;
                    foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                    int triangles=renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3);
                    Check(model.GetComponentsInChildren<Collider>().Length==0,"Decorative model colliders");
                    Check(model.GetComponentsInChildren<Transform>().Count(t=>t.name==VoxelVehicleDriveline.WheelName)==4,"Four wheels");
                    Check(bounds.size.x<=tuning.collisionHalfWidth*2 && bounds.size.z<=tuning.collisionHalfLength*2,"Collision envelope must cover model");
                    int before=renderers.Length;VoxelVehicleDriveline.Ensure(model);VoxelVehicleDriveline.Ensure(model);
                    Check(model.GetComponentsInChildren<MeshRenderer>().Length==before,"Idempotent authored structure");
                    Check(bounds.min.y>-.03f,"Resting tyres below road");
                    report.AppendLine($"Geometry: {bounds.size}; {renderers.Length} renderers; {triangles} triangles; {renderers.Select(r=>r.sharedMaterial).Distinct().Count()} materials; zero colliders.");
                    var rig=model.GetComponent<VoxelJungleRaiderSuspension>();
                    CheckPanelFit(model,rig,report);
                    CheckMountStructure(rig,report);
                    int protectedCount=renderers.Count(r=>r.GetComponentInParent<VoxelIndestructiblePart>()!=null);
                    int blocks=renderers.Count(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount==24 && r.GetComponent<MeshFilter>().sharedMesh.triangles.Length==36);
                    report.AppendLine($"Authored pieces: {renderers.Length-protectedCount} destructible voxel/damage pieces + {protectedCount} protected structural pieces = {renderers.Length}. Of these, {blocks} are cuboid blocks; {renderers.Length-blocks} are shaped tyre/rim/coil meshes.");
                    var wheels=model.GetComponentsInChildren<Transform>().Where(t=>t.name==VoxelVehicleDriveline.WheelName).ToArray();
                    var positions=wheels.Select(t=>t.position).ToArray();
                    foreach(float dt in new[]{1f/30,1f/60,1f/120,.25f})
                    foreach(float side in new[]{-1f,1f})
                    {
                        for(float t=0;t<1.5f;t+=dt)rig.Advance(dt,side*5,side*8,16);
                        var e=Signed(rig.body.localEulerAngles);
                        Check(e.x< -1 && e.z*side>1,"Weight transfer direction");
                        Check(Mathf.Abs(e.x)<=rig.maximumPitch+.01f && Mathf.Abs(e.z)<=rig.maximumRoll+.01f,"Suspension limits");
                        for(int i=0;i<wheels.Length;i++)Check(Vector3.Distance(wheels[i].position,positions[i])<.001f,"Tyres must stay grounded while body articulates");
                        for(int i=0;i<rig.links.Length;i++)
                        {
                            var link=rig.links[i];var upper=rig.body.localPosition+rig.body.localRotation*rig.bodyAnchors[i];
                            Check(Vector3.Distance(link.localPosition+link.localRotation*Vector3.down*link.localScale.y*.5f,upper)<.002f,"Spring body attachment");
                            Check(Vector3.Distance(link.localPosition+link.localRotation*Vector3.up*link.localScale.y*.5f,rig.axleAnchors[i])<.002f,"Spring axle attachment");
                        }
                        for(float t=0;t<3;t+=dt)rig.Advance(dt,0,0,0);
                        Check(Quaternion.Angle(rig.body.localRotation,Quaternion.identity)<.02f,"Damped settling");
                        for(float t=0;t<1;t+=dt)rig.Advance(dt,0,0,-16);
                        Check(Signed(rig.body.localEulerAngles).x>1,"Braking must pitch nose down");
                        for(float t=0;t<3;t+=dt)rig.Advance(dt,0,0,0);
                    }
                    report.AppendLine("PASS: left/right roll, acceleration pitch, grounded wheels, attached springs, damping at 30/60/120 FPS and 250ms frames.");
                    var panels=rig.body.GetComponentsInChildren<MeshRenderer>();
                    foreach(float side in new[]{-1f,1f})foreach(float acceleration in new[]{-16f,16f})
                    {
                        for(int step=0;step<100;step++)rig.Advance(.02f,side*5,side*8,acceleration);
                        foreach(var wheel in wheels)foreach(var tyre in wheel.GetComponentsInChildren<MeshFilter>())
                        foreach(var vertex in tyre.sharedMesh.vertices)
                        {
                            Vector3 point=tyre.transform.TransformPoint(vertex);
                            foreach(var panel in panels)
                                if(panel.bounds.Contains(point) && panel.GetComponent<MeshFilter>().sharedMesh.bounds.Contains(panel.transform.InverseTransformPoint(point)))
                                    throw new InvalidOperationException("Combined suspension/steering tyre intersection: "+panel.name);
                        }
                    }
                    report.AppendLine("PASS: sampled actual tyre/tread vertices clear shell, door fittings and sprung chassis at combined left/right roll, acceleration/braking and steering limits.");
                    var track=Resources.Load<VoxelTrackDefinition>("Tracks/TropicalParadise1");
                    float laneWidth=track.roadTuning.roadWidth/track.roadTuning.laneCount,maxHalfWidth=0;
                    foreach(float side in new[]{-1f,0,1f})foreach(float acceleration in new[]{-16f,16f})
                    {
                        for(int step=0;step<100;step++)rig.Advance(.02f,side*7,side*8,acceleration);
                        foreach(float spin in new[]{0f,15f})
                        {
                            foreach(var wheel in wheels)wheel.localRotation=Quaternion.Euler(spin,0,0);
                            foreach(var renderer in renderers)
                                maxHalfWidth=Mathf.Max(maxHalfWidth,Mathf.Abs(renderer.bounds.min.x),Mathf.Abs(renderer.bounds.max.x));
                        }
                    }
                    Check(maxHalfWidth<=tuning.collisionHalfWidth && tuning.collisionHalfWidth*2<laneWidth,"Widened stance/steering must fit collision envelope and tropical lane");
                    report.AppendLine($"Lane fit: maximum swept model width {maxHalfWidth*2:F3}m, collision envelope {tuning.collisionHalfWidth*2:F3}m, tropical lane {laneWidth:F3}m ({(laneWidth-tuning.collisionHalfWidth*2)*.5f:F3}m clearance each side of collision envelope).");
                    VoxelPsychoBugValidation.Call(rig,"OnDisable");
                    Check(Quaternion.Angle(rig.body.localRotation,Quaternion.identity)<.001f,"Disabled preview body must restore rest pose");
                    for(int i=0;i<rig.links.Length;i++)
                        Check(Vector3.Distance(rig.links[i].TransformPoint(Vector3.down*.5f),rig.upperMounts[i].position)<.002f &&
                            Vector3.Distance(rig.links[i].TransformPoint(Vector3.up*.5f),rig.lowerMounts[i].position)<.002f,"Disable must restore attached links with the body");
                }
                finally { Object.DestroyImmediate(model); }
                CheckBehaviourAndDamage(tuning,report);
                report.AppendLine("PASS — Edit Mode real-controller simulation. Device frame time remains unmeasured.");
                File.WriteAllText(Output+"/Validation.txt",report.ToString());Debug.Log(report.ToString());
            }
            finally { UnityEngine.Random.state=random;SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(scene,true); }
        }

        private static void CheckPanelFit(GameObject model,VoxelJungleRaiderSuspension rig,StringBuilder report)
        {
            var pieces=rig.body.GetComponentsInChildren<MeshRenderer>();
            var worldBounds=pieces.Select(r=>r.bounds).ToArray();
            var localBounds=pieces.Select(r=>r.GetComponent<MeshFilter>().sharedMesh.bounds).ToArray();
            var matrices=pieces.Select(r=>r.transform.worldToLocalMatrix).ToArray();
            int samples=0;
            void Covered(Vector3 local,string label)
            {
                Vector3 p=model.transform.TransformPoint(local);samples++;
                for(int i=0;i<pieces.Length;i++)
                    if(worldBounds[i].Contains(p) && localBounds[i].Contains(matrices[i].MultiplyPoint3x4(p)))return;
                throw new InvalidOperationException("Uncovered shell surface: "+label+" at "+local);
            }
            Check(!model.GetComponentsInChildren<Transform>().Any(t=>t.name.Contains("arch flare")),"Remove separate guards");
            foreach(int side in new[]{-1,1})
            {
                for(float z=-2.295f;z<2.33f;z+=.025f)
                for(float y=1.465f;y<1.82f;y+=.025f)Covered(new Vector3(side*.98f,y,z),"continuous quarter panel above wheels");
                for(float y=1.825f;y<2.42f;y+=.025f)
                {
                    int row=Mathf.Clamp(Mathf.FloorToInt((y-1.82f)/.10f),0,5);float front=.78f-row*.06f;
                    for(float z=-2.295f;z<front+.075f;z+=.025f)Covered(new Vector3(side*.98f,y,z),"side glazing/pillars/corners");
                }
            }
            for(float x=-1.035f;x<1.04f;x+=.025f)
            {
                for(float y=1.085f;y<2.42f;y+=.025f)Covered(new Vector3(x,y,-2.24f),"rear skin/glass/corners");
                for(float z=-2.295f;z<.50f;z+=.025f)Covered(new Vector3(x,2.48f,z),"roof");
                for(float z=.675f;z<2.29f;z+=.025f)Covered(new Vector3(x,z<.90f?1.795f:1.75f,z),"hood and raised scuttle");
                for(int row=0;row<6;row++)Covered(new Vector3(x,1.87f+row*.10f,.78f-row*.06f),"stepped windscreen/pillars");
            }
            foreach(var pane in pieces.Where(r=>r.name=="Stepped windscreen voxel"))
                Check(Quaternion.Angle(pane.transform.localRotation,Quaternion.identity)<.001f,"Windscreen must use stepped blocks");
            report.AppendLine($"PASS: {samples} sampled shell coverage points across quarter panels, hood, roof, side/rear glass, stepped windscreen and cabin corners; guards absent.");
        }

        private static void CheckMountStructure(VoxelJungleRaiderSuspension rig,StringBuilder report)
        {
            var bodyParts=rig.body.Find("Protected Sprung Chassis").GetComponentsInChildren<MeshRenderer>();
            var axleParts=rig.transform.Find(VoxelVehicleDriveline.StructureName).GetComponentsInChildren<MeshRenderer>()
                .Where(r=>!rig.links.Contains(r.transform)).ToArray();
            Check(rig.upperMounts.Length==rig.links.Length && rig.lowerMounts.Length==rig.links.Length,"Every articulated link needs physical mount references");
            for(int i=0;i<rig.links.Length;i++)
            {
                Check(Connected(rig.upperMounts[i],bodyParts,r=>r.name=="Frame rail"),"Upper mount disconnected from frame: "+rig.upperMounts[i].name);
                Check(Connected(rig.lowerMounts[i],axleParts,r=>r.name=="Front Axle" || r.name=="Rear Axle"),"Lower mount disconnected from axle: "+rig.lowerMounts[i].name);
            }
            report.AppendLine($"PASS: all {rig.links.Length} springs, dampers, control arms and driveshafts terminate in rendered protected mounts, connected through overlapping physical brackets to frame rails and axles.");
        }

        private static bool Connected(Transform mount,MeshRenderer[] parts,Func<MeshRenderer,bool> target)
        {
            var visited=new System.Collections.Generic.HashSet<MeshRenderer>();var queue=new System.Collections.Generic.Queue<MeshRenderer>();
            var start=mount.GetComponent<MeshRenderer>();if(start==null || mount.GetComponentInParent<VoxelIndestructiblePart>()==null)return false;
            queue.Enqueue(start);visited.Add(start);
            while(queue.Count>0)
            {
                var part=queue.Dequeue();if(target(part))return true;
                var bounds=part.bounds;bounds.Expand(.001f);
                foreach(var other in parts)if(!visited.Contains(other) && bounds.Intersects(other.bounds)){visited.Add(other);queue.Enqueue(other);}
            }
            return false;
        }

        private static void CheckBehaviourAndDamage(VoxelEnemyVehicleTuning tuning,StringBuilder report)
        {
            using var f=new VoxelPsychoBugValidation.Fixture();
            EditorUtility.CopySerialized(tuning,f.EnemyTuning);EditorUtility.CopySerialized(tuning.psychoBug,f.Behaviour);f.EnemyTuning.psychoBug=f.Behaviour;
            var roadTuning=Resources.Load<VoxelTrackDefinition>("Tracks/TropicalParadise1").roadTuning;
            f.Road.laneCount=roadTuning.laneCount;f.Road.roadWidth=roadTuning.roadWidth;
            float lane=roadTuning.roadWidth/roadTuning.laneCount;
            VoxelPsychoBugValidation.Set(f.Player,"currentLane",1);VoxelPsychoBugValidation.Set(f.Player,"previousLane",1);
            f.Player.SetLaneLayout(roadTuning.laneCount,lane);VoxelPsychoBugValidation.Call(f.Player,"ApplyTrackPose");
            var spawnerObject=new GameObject("Raider pool spawn QA");spawnerObject.transform.SetParent(f.Root.transform,false);
            var spawner=spawnerObject.AddComponent<VoxelObstacleSpawner>();spawner.enabled=false;spawner.SetTarget(f.Player);
            spawner.obstacleCarTuning=f.Traffic;spawner.laneCount=1;
            f.Traffic.obstacleCarSpawnChance=f.Traffic.enemyCarSpawnChance=1;
            f.Traffic.enemyVehicleSpawns=new[]{new VoxelEnemyVehicleSpawnEntry{vehicle=f.EnemyTuning,spawnWeight=1}};
            VoxelPsychoBugValidation.Call(spawner,"SpawnObject",null,165f);
            var spawned=spawner.GetComponentInChildren<VoxelEnemyCar>();
            Check(spawned!=null && spawned.Tuning==f.EnemyTuning && spawned.IsPsychoBug && spawned.GetComponentInChildren<VoxelJungleRaiderSuspension>()!=null,"Actual pool spawn lost raider model/behaviour");
            foreach(var bar in spawnerObject.GetComponentsInChildren<VoxelEnemyHealthBar>())VoxelPsychoBugValidation.Call(bar,"OnDestroy");
            Object.DestroyImmediate(spawnerObject);report.AppendLine("PASS: actual weighted SpawnObject path created Jungle Raider with health, AI and suspension.");
            f.Spawn(lane,25);int held=0;
            UnityEngine.Random.InitState(9417);
            for(int i=0;i<500;i++)
            {
                VoxelPsychoBugValidation.Set(f.Enemy,"targetLaneOffset",lane);
                VoxelPsychoBugValidation.Call(f.Enemy,"BeginPsychoDamageEscape");
                if(Mathf.Abs((float)f.Enemy.GetType().GetField("targetLaneOffset",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(f.Enemy)-lane)<.01f)held++;
            }
            Check(held>350 && held<450,"80% hold-lane escape choice: "+held);
            // Force the authored forward-escape branch, retaining its actual speed/traffic limits.
            f.Behaviour.damageEscapeHoldLaneChance=1;f.Behaviour.sideRamEnabled=false;f.Behaviour.shootingWindows=false;
            f.Spawn(lane,25);VoxelPsychoBugValidation.Call(f.Enemy,"BeginPsychoDamageEscape");
            float start=f.Enemy.DriveSpeed;
            for(int i=0;i<35;i++)f.Step(.02f,false);
            Check(f.Enemy.DriveSpeed>start+1 && Mathf.Abs(f.Enemy.LaneOffset-lane)<.01f,"Hold-lane forward acceleration");
            report.AppendLine($"PASS: {held}/500 damage escapes held lane; authored acceleration burst gained speed without a lane change.");
            // The new escape preference must still stop for traffic, never tunnel through an occupied lane.
            var blocker=new GameObject("Raider safety blocker");blocker.transform.SetParent(f.Root.transform,false);
            var obstacle=blocker.AddComponent<VoxelObstacleCar>();obstacle.enabled=false;
            Check(obstacle.Configure(f.Player,f.Traffic,true,f.Road,f.Enemy.TrackDistance+12,lane,0),"Safety blocker configured");
            float closest=float.MaxValue;
            for(int i=0;i<80;i++)
            {
                VoxelPsychoBugValidation.Call(f.Enemy,"BeginPsychoDamageEscape");f.Step(.02f,false);
                closest=Mathf.Min(closest,Mathf.Abs(f.Enemy.TrackDistance-obstacle.TrackDistance));
            }
            Check(closest>=f.EnemyTuning.collisionHalfLength+2.3f,"Burst ignored traffic clearance");
            Object.DestroyImmediate(blocker);report.AppendLine("PASS: acceleration escape retains shared traffic braking/clearance.");
            f.Spawn(lane,25);f.EnemyTuning.explosionVoxelCount=1;f.EnemyTuning.weaponDebrisLifetime=.1f;
            var pieces=f.Enemy.GetComponentsInChildren<MeshRenderer>().Where(r=>r.GetComponentInParent<VoxelIndestructiblePart>()==null && r.GetComponentInParent<VoxelEnemyHealthBar>()==null).ToArray();
            float health=f.Enemy.CurrentHealth;
            var hit=pieces.First(r=>r.name.Contains("tailgate"));
            f.Enemy.TakeProjectileHit(hit.transform,2,hit.transform.position,Vector3.forward);
            Check(f.Enemy.CurrentHealth<health && !hit.gameObject.activeSelf,"Actual projectile damage");
            Check(f.Enemy.GetComponentsInChildren<VoxelIndestructiblePart>().All(p=>p.gameObject.activeInHierarchy),"Protected running gear survives");
            report.AppendLine("PASS: authored model through Configure, independent AI and projectile damage; protected suspension remains intact. Lethal paths covered separately by Play Mode wreck validation.");
        }
        private static Vector3 Signed(Vector3 e) => new(Mathf.DeltaAngle(0,e.x),Mathf.DeltaAngle(0,e.y),Mathf.DeltaAngle(0,e.z));
    }
}
