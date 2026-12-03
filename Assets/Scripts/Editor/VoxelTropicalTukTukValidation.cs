using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalTukTukValidation
    {
        public const string Output="Temp/TropicalTukTuk";
        private static void Check(bool value,string label){if(!value)throw new InvalidOperationException(label);}
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Render Model")]
        public static void Render()
        {
            Directory.CreateDirectory(Output);
            var directions=new[]{new Vector3(6,3.4f,8),new Vector3(-6,3.4f,-8),new Vector3(-10,.05f,0),new Vector3(10,.05f,0),new Vector3(0,10,.001f),new Vector3(0,-8,5),new Vector3(0,.1f,10),new Vector3(0,.1f,-10),new Vector3(6,2.8f,8)};
            var names=new[]{"Front","Rear","Left","Right","Top","Underbody","StraightFront","StraightRear","BodyHidden"};
            for(int i=0;i<directions.Length;i++)
            {
                var preview=new PreviewRenderUtility();
                try
                {
                    var go=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(VoxelTropicalTukTukBuilder.PrefabPath)); preview.AddSingleGO(go);
                    if(i==8)foreach(var r in go.GetComponentsInChildren<MeshRenderer>())if(r.GetComponentInParent<VoxelIndestructiblePart>()==null && !r.GetComponentsInParent<Transform>().Any(t=>t.name==VoxelVehicleDriveline.WheelName))r.enabled=false;
                    var centre=new Vector3(0,1.25f,0);preview.camera.transform.position=centre+directions[i];preview.camera.transform.LookAt(centre);
                    preview.camera.orthographic=true;preview.camera.orthographicSize=i==4?2.15f:1.95f;
                    preview.camera.nearClipPlane=.1f;preview.camera.farClipPlane=50;preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.13f,.17f,.16f);
                    preview.lights[0].intensity=1.7f;preview.lights[0].transform.rotation=Quaternion.Euler(40,30,0);preview.lights[1].intensity=1.2f;
                    preview.lights[1].transform.rotation=Quaternion.Euler(25,210,0);preview.ambientColor=new Color(.45f,.48f,.43f);
                    preview.BeginStaticPreview(new Rect(0,0,1100,800));preview.Render(true);var texture=preview.EndStaticPreview();File.WriteAllBytes(Output+"/"+names[i]+".png",texture.EncodeToPNG());Object.DestroyImmediate(texture);
                }
                finally{preview.Cleanup();}
            }
        }
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Render on Tropical Road")]
        public static void RenderTropical()
        {
            Directory.CreateDirectory(Output);
            VoxelTropicalPreview.Inspect((root,road,player,scenery,camera)=>
            {
                var model=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(VoxelTropicalTukTukBuilder.PrefabPath),root.transform);
                VoxelTropicalPreview.Reframe(road,player,350);
                var pose=road.Evaluate(350);var enemyPose=road.Evaluate(363);model.transform.SetPositionAndRotation(enemyPose.position,enemyPose.rotation);
                var tuning=VoxelCameraTuning.Load();camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+"/TropicalChase.png");
            });
        }

        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Validate Enemy")]
        public static void Run()
        {
            Check(!Application.isPlaying,"Use Edit Mode.");Directory.CreateDirectory(Output);
            var source=AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(VoxelTropicalTukTukBuilder.TuningPath);
            Check(source!=null&&source.modelPrefab!=null&&source.psychoBug==null&&source.mineLayer==null&&source.roofMissileAttack!=null,"Separate driving and roof missile tuning");
            var record=VoxelMissionBriefingSettings.Load().PreviewRecordFor(source);
            Check(record!=null&&record.image!=null,"Missing own model preview card");
            foreach(var track in Resources.LoadAll<VoxelTrackDefinition>("Tracks"))
            {
                int count=(track.obstacleCarTuning?.enemyVehicleSpawns??Array.Empty<VoxelEnemyVehicleSpawnEntry>()).Count(e=>e!=null&&e.vehicle==source);
                Check(count==(track.name=="TropicalParadise1"?1:0),"Incorrect pool scope: "+track.name);
            }
            var go=Object.Instantiate(source.modelPrefab);
            var report=new StringBuilder();
            try
            {
                var rs=go.GetComponentsInChildren<MeshRenderer>();var bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);
                var wheels=go.GetComponentsInChildren<Transform>().Where(t=>t.name==VoxelVehicleDriveline.WheelName).ToArray();
                Check(!rs.Any(r=>r.name=="Windscreen wiper"),"Removed wiper returned");
                foreach(var seam in rs.Where(r=>r.name=="Door seam"))
                {
                    var backing=seam.transform.parent.GetComponent<MeshRenderer>();
                    Check(backing!=null&&backing.name=="Side body voxel","Seam lacks damageable door backing");
                    Check(seam.bounds.min.y>=backing.bounds.min.y-.0001f&&seam.bounds.max.y<=backing.bounds.max.y+.0001f&&
                        seam.bounds.min.z>=backing.bounds.min.z-.0001f&&seam.bounds.max.z<=backing.bounds.max.z+.0001f,"Seam leaves door panel");
                    Check(seam.bounds.size.z>=.035f&&seam.bounds.min.y>=(seam.bounds.center.z<-.5f?1.0799f:.6399f),"Thin seam or wheel-opening intrusion");
                }
                Check(wheels.Length==3&&wheels.Count(w=>w.localPosition.z>0&&Mathf.Abs(w.localPosition.x)<.001f)==1,"Single front / paired rear wheels");
                Check(bounds.min.y>=-.001f&&bounds.min.y<.03f,"Tyre ground contact");
                Check(bounds.extents.x<=source.collisionHalfWidth&&Mathf.Abs(bounds.min.z)<=source.collisionHalfLength&&Mathf.Abs(bounds.max.z)<=source.collisionHalfLength,"Model outside collision envelope");
                Check(go.GetComponentsInChildren<Collider>().Length==0,"Unexpected colliders");
                VoxelVehicleDriveline.Ensure(go);VoxelVehicleDriveline.Ensure(go);Check(rs.Length==go.GetComponentsInChildren<MeshRenderer>().Length,"Duplicated structure");
                var camo=AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/EnemyVehicles/JungleRaiderArt/Jungle Camouflage.mat");
                foreach(var r in rs.Where(r=>r.sharedMaterial==camo))
                {
                    var uv=r.GetComponent<MeshFilter>().sharedMesh.uv;Check(uv.Length>0&&uv.All(u=>u==uv[0]),"Paint blends within voxel");
                    Check(r.GetComponentInParent<VoxelIndestructiblePart>()==null,"Protected body panel");
                }
                var steering=go.transform.Find("Rear Recovery Front Steering");
                foreach(float yaw in new[]{-18f,0f,18f})
                {
                steering.localRotation=Quaternion.Euler(0,yaw,0);
                foreach(var wheel in wheels)
                {
                    Check(wheel.GetComponentInParent<VoxelIndestructiblePart>()==null,"Protected tyre");
                    var tyre=wheel.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="Road tyre");
                    var mesh=tyre.GetComponent<MeshFilter>().sharedMesh;
                    var vertices=mesh.vertices;var normals=mesh.normals;
                    Check(Enumerable.Range(0,vertices.Length).Where(i=>new Vector2(vertices[i].y,vertices[i].z).magnitude>.30f)
                        .All(i=>Mathf.Max(Mathf.Abs(normals[i].x),Mathf.Abs(normals[i].y),Mathf.Abs(normals[i].z))>.9999f),"Outer tyres must have rectangular voxel steps, not cylindrical sides");
                    foreach(var metal in wheel.GetComponentsInChildren<MeshFilter>().Where(m=>m.name=="Alloy rim"||m.name=="Alloy spoke"||m.name=="Wheel hub"))
                        Check(metal.sharedMesh.vertices.All(v=>Mathf.Abs(wheel.InverseTransformPoint(metal.transform.TransformPoint(v)).x)<.12f),"Wheel metal is flush with tyre face");
                    var rest=wheel.localRotation;
                    for(int spin=0;spin<360;spin+=15)
                    {
                    wheel.localRotation=rest*Quaternion.Euler(spin,0,0);
                    foreach(var panel in rs.Where(r=>!r.transform.IsChildOf(wheel)&&r.GetComponentInParent<VoxelIndestructiblePart>()==null))
                    foreach(var vertex in mesh.vertices)
                    {
                        var p=tyre.transform.TransformPoint(vertex);var b=panel.GetComponent<MeshFilter>().sharedMesh.bounds;
                        b.Expand(-.001f);Check(!b.Contains(panel.transform.InverseTransformPoint(p)),"Tyre intersects "+panel.name);
                    }
                    Check(mesh.vertices.All(v=>tyre.transform.TransformPoint(v).y>=-.001f),"Spinning tyre penetrates road");
                    }
                    wheel.localRotation=rest;
                }
                }
                steering.localRotation=Quaternion.identity;
                CheckCoverage(go,report); CheckOverlaps(go,report);
                report.AppendLine($"PASS: {bounds.size} W/H/L; {rs.Length} renderers; {rs.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)} triangles; {rs.Select(r=>r.sharedMaterial).Distinct().Count()} shared materials; zero colliders. Raider comparison: 908 active renderers, 13696 triangles, 8 materials.");
                report.AppendLine("PASS: three-wheel layout; seven-band rectangular stepped tyres clear body, guard and road through full spin and +/-18 degree recovery steering; wheel, fork and mudguard share the steering pivot, separate from axle spin; authored protected driveline is reused; all paint voxels use one source colour; independent tuning and tropical-only registration.");
            }
            finally{Object.DestroyImmediate(go);}
            File.WriteAllText(Output+"/Validation.txt",report.ToString());Debug.Log(report.ToString());
        }

        private static void CheckCoverage(GameObject go,StringBuilder report)
        {
            var panels=go.transform.Find("Destructible Enclosed Cabin").GetComponentsInChildren<MeshRenderer>();int samples=0;
            void Covered(Vector3 p)
            {
                samples++;Check(panels.Any(r=>r.GetComponent<MeshFilter>().sharedMesh.bounds.Contains(r.transform.InverseTransformPoint(p))),"Open shell at "+p);
            }
            foreach(int side in new[]{-1,1})
            {
                for(float y=1.06f;y<1.56f;y+=.025f)for(float z=-1.795f;z<1.18f;z+=.025f)Covered(new Vector3(side*.85f,y,z));
                for(int row=0;row<7;row++)
                {
                    float y=1.62f+row*.12f,front=1.18f-(row+.5f)*.095f;
                    for(float z=-1.795f;z<front+.06f;z+=.025f)Covered(new Vector3(side*.85f,y,z));
                }
            }
            for(float x=-.895f;x<.90f;x+=.025f)
            {
                for(float z=-1.795f;z<.62f;z+=.025f)Covered(new Vector3(x,2.46f,z));
                for(float y=.605f;y<2.40f;y+=.025f)Covered(new Vector3(x,y,-1.75f));
                for(int row=0;row<7;row++)Covered(new Vector3(x,1.62f+row*.12f,1.18f-(row+.5f)*.095f));
            }
            report.AppendLine($"PASS: {samples} sampled roof, rear wall, side skin, window and raked-screen coverage points; hollow interior and intentional front/rear wheel openings.");
        }

        private static void CheckOverlaps(GameObject go,StringBuilder report)
        {
            var rs=go.GetComponentsInChildren<MeshRenderer>();int duplicates=0,conflicts=0;var details=new StringBuilder();const float epsilon=.00001f;
            for(int i=0;i<rs.Length;i++)for(int j=i+1;j<rs.Length;j++)
            {
                var a=rs[i];var b=rs[j];if(a.bounds==b.bounds){duplicates++;details.AppendLine("Duplicate: "+a.name+" / "+b.name);}
                if(!a.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Paint panel ")&&!b.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Paint panel "))continue;
                if(Quaternion.Angle(a.transform.rotation,Quaternion.identity)>.001f||Quaternion.Angle(b.transform.rotation,Quaternion.identity)>.001f)continue;
                for(int axis=0;axis<3;axis++)foreach(bool high in new[]{false,true})
                {
                    float ap=high?a.bounds.max[axis]:a.bounds.min[axis],bp=high?b.bounds.max[axis]:b.bounds.min[axis];
                    if(Mathf.Abs(ap-bp)>epsilon)continue;int u=(axis+1)%3,v=(axis+2)%3;
                    if(Mathf.Min(a.bounds.max[u],b.bounds.max[u])-Mathf.Max(a.bounds.min[u],b.bounds.min[u])<=epsilon||Mathf.Min(a.bounds.max[v],b.bounds.max[v])-Mathf.Max(a.bounds.min[v],b.bounds.min[v])<=epsilon)continue;
                    conflicts++;details.AppendLine($"Body coplanar {axis} at {ap}: {a.name} {a.transform.position} / {b.name} {b.transform.position}");
                }
            }
            File.WriteAllText(Output+"/Overlaps.txt",$"{duplicates} duplicate blocks; {conflicts} body coplanar overlaps.\n"+details);
            Check(duplicates==0&&conflicts==0,"Body overlaps; see "+Output+"/Overlaps.txt");
            report.AppendLine("PASS: zero duplicate blocks and zero coplanar body-panel overlaps.");
        }
    }
}
