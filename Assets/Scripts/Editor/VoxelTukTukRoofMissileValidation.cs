using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTukTukRoofMissileValidation
    {
        public const string Output = "Temp/TropicalTukTuk/RoofMissile";
        internal static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Validate Roof Launcher Geometry")]
        public static void Run()
        {
            Check(!Application.isPlaying, "Run geometry validation in Edit Mode.");
            Directory.CreateDirectory(Output);
            var source = Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/TropicalTukTukTuning");
            var weapon = Resources.Load<VoxelGunTuning>("Weapons/MissileWeaponTuning");
            Check(source.roofMissileAttack != null && source.roofMissileAttack.missilePrefab == weapon.missilePrefab, "Missile prefab differs from player rocket.");
            var model = Object.Instantiate(source.modelPrefab); var report = new StringBuilder();
            try
            {
                var rig = model.GetComponentInChildren<VoxelTukTukRoofLauncher>();
                Check(rig != null && !rig.IsConfigured && rig.CanFire(), "Unarmed preview / intact launcher references.");
                Check(model.GetComponentsInChildren<VoxelGunMount>(true).Length == 0, "Enemy contains a player input mount.");
                Check(model.GetComponentsInChildren<Collider>(true).Length == 0, "Model gained colliders.");
                Check(rig.launchBurst != null && !rig.launchBurst.main.playOnAwake, "Shared launch burst is missing or emits while idle.");
                var left = rig.leftDoor.GetComponentsInChildren<MeshRenderer>(); var right = rig.rightDoor.GetComponentsInChildren<MeshRenderer>();
                Check(left.Length > 0 && left.Length == right.Length, "Hatch doors are missing/asymmetric.");
                var fixedRoof = model.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Roof" && !r.transform.IsChildOf(rig.leftDoor) && !r.transform.IsChildOf(rig.rightDoor)).ToArray();
                var moving = left.Concat(right).ToArray();
                var frame=rig.transform.Find("Protected hatch lift frame");
                var cylinder=frame.Find("Hydraulic lift cylinder").GetComponent<MeshRenderer>();
                var basePlate=frame.Find("Lift chassis cross member").GetComponent<MeshRenderer>();
                Check(Mathf.Abs(basePlate.bounds.min.y-.60f)<.001f && cylinder.bounds.min.y<=basePlate.bounds.max.y+.001f,"Hydraulic lift base floats above cabin floor.");
                foreach(var phase in new[]{VoxelRoofLauncherPhase.Opening,VoxelRoofLauncherPhase.Rising,VoxelRoofLauncherPhase.Lowering,VoxelRoofLauncherPhase.Closing})
                for(int step=0;step<=40;step++)
                {
                    rig.Present(phase,step/40f);
                    Check(rig.liftRod.GetComponent<MeshRenderer>().bounds.min.y<cylinder.bounds.max.y &&
                        rig.liftRod.GetComponent<MeshRenderer>().bounds.max.y>=rig.lift.position.y-.001f,"Lift ram is disconnected from cylinder/platform.");
                    // Moving skin must clear the neighbouring fixed skin throughout the hinge sweep.
                    foreach(var panel in moving)
                    foreach(var vertex in panel.GetComponent<MeshFilter>().sharedMesh.vertices)
                    foreach(var roof in fixedRoof)
                    {
                        var bounds=roof.GetComponent<MeshFilter>().sharedMesh.bounds; bounds.Expand(-.0005f);
                        Check(!bounds.Contains(roof.transform.InverseTransformPoint(panel.transform.TransformPoint(vertex))),"Hatch intersects fixed roof during "+phase);
                    }
                    if(phase==VoxelRoofLauncherPhase.Rising||phase==VoxelRoofLauncherPhase.Lowering)
                    foreach(var renderer in rig.launcherPieces)
                    {
                        var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                        foreach(var vertex in mesh.vertices)
                        foreach(var door in moving)
                        {
                            var bounds=door.GetComponent<MeshFilter>().sharedMesh.bounds;bounds.Expand(-.0005f);
                            Check(!bounds.Contains(door.transform.InverseTransformPoint(renderer.transform.TransformPoint(vertex))),"Launcher intersects an open door.");
                        }
                    }
                }
                rig.Present(VoxelRoofLauncherPhase.Ready,1);
                Check(Vector3.Dot(rig.muzzle.forward,-model.transform.forward)>.999f,"Muzzle does not face backwards.");
                Check((rig.muzzle.localPosition-new Vector3(0,.17f,.59f)).sqrMagnitude<.000001f,"Enemy missile starts ahead of the tube opening.");
                float highest=model.GetComponentsInChildren<MeshRenderer>().Max(r=>r.bounds.max.y);
                Check(Mathf.Max(source.healthBarHeightOffset,source.roofMissileAttack.raisedHealthBarHeight)-source.healthBarHeight*.5f>highest+.1f,"Raised health bar clips deployed launcher.");
                foreach(var renderer in rig.launcherPieces)Check(renderer.GetComponentInParent<VoxelIndestructiblePart>()==null,"Launcher accidentally protected from weapon damage.");
                var intact=rig.launcherPieces[0];intact.gameObject.SetActive(false);Check(!rig.CanFire(),"Destroyed launcher can still fire.");intact.gameObject.SetActive(true);
                rig.Stow();Check(Quaternion.Angle(rig.leftDoor.localRotation,Quaternion.identity)<.001f && rig.lift.localPosition==rig.stowedPosition,"Stow does not close/reset rig.");
                int before=model.GetComponentsInChildren<MeshRenderer>(true).Length;
                Check(!VoxelTukTukRoofMissileBuilder.Install(model)&&before==model.GetComponentsInChildren<MeshRenderer>(true).Length,"Repeated install duplicated geometry.");
                var rs=model.GetComponentsInChildren<MeshRenderer>(true);
                report.AppendLine($"PASS: {rs.Length} mesh renderers / {rs.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)} triangles / {rs.Select(r=>r.sharedMaterial).Distinct().Count()} shared materials / zero colliders. Base tuk tuk: 860 / 11388 / 9.");
                report.AppendLine("PASS: twin camouflaged hatch doors, complete closed roof (vehicle coverage validator), 164 articulated sweep poses, launcher clearance, backwards muzzle, raised health bar, damage cancellation, shared player rocket/burst and repeat-safe installation.");
            }
            finally{Object.DestroyImmediate(model);}
            File.WriteAllText(Output+"/GeometryValidation.txt",report.ToString());Debug.Log(report.ToString());
        }

        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Render Roof Missile Launcher")]
        public static void Render()
        {
            Directory.CreateDirectory(Output);
            foreach(var view in new[]{"Closed","Opening","ReadyRear","ReadyFront","Top","Underbody","BodyHidden"})
            {
                var preview=new PreviewRenderUtility();
                try
                {
                    var model=Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/TropicalTukTukTuning").modelPrefab);preview.AddSingleGO(model);
                    var rig=model.GetComponentInChildren<VoxelTukTukRoofLauncher>();
                    rig.Present(view=="Closed"?VoxelRoofLauncherPhase.Stowed:view=="Opening"?VoxelRoofLauncherPhase.Opening:VoxelRoofLauncherPhase.Ready,view=="Opening"?.6f:1);
                    if(view=="BodyHidden")foreach(var r in model.GetComponentsInChildren<MeshRenderer>())if(!r.transform.IsChildOf(rig.transform))r.enabled=false;
                    Vector3 centre=new Vector3(0,1.65f,-.1f);
                    Vector3 offset=view=="Top"?new Vector3(0,9,-.001f):view=="Underbody"?new Vector3(-6,-4,-8):view=="ReadyFront"?new Vector3(6,3,8):new Vector3(-6,3.8f,-8);
                    preview.camera.transform.position=centre+offset;preview.camera.transform.LookAt(centre);
                    preview.camera.orthographic=true;preview.camera.orthographicSize=2.20f;preview.camera.nearClipPlane=.1f;preview.camera.farClipPlane=50;
                    preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.13f,.17f,.16f);
                    preview.lights[0].intensity=1.7f;preview.lights[0].transform.rotation=Quaternion.Euler(40,30,0);preview.lights[1].intensity=1.2f;
                    preview.lights[1].transform.rotation=Quaternion.Euler(25,210,0);preview.ambientColor=new Color(.45f,.48f,.43f);
                    preview.BeginStaticPreview(new Rect(0,0,1100,900));preview.Render(true);var image=preview.EndStaticPreview();
                    File.WriteAllBytes(Output+"/"+view+".png",image.EncodeToPNG());Object.DestroyImmediate(image);
                }
                finally{preview.Cleanup();}
            }
            VoxelTropicalPreview.Inspect((root,road,player,scenery,camera)=>
            {
                VoxelTropicalPreview.Reframe(road,player,350);
                var source=Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/TropicalTukTukTuning");
                var model=Object.Instantiate(source.modelPrefab,root.transform);
                var rig=model.GetComponentInChildren<VoxelTukTukRoofLauncher>();rig.Present(VoxelRoofLauncherPhase.Ready,1);
                var pose=road.Evaluate(350);var ep=road.Evaluate(370);model.transform.SetPositionAndRotation(ep.position,ep.rotation);
                var bar=VoxelEnemyHealthBar.Create(model.transform,source);bar.SetHealth(1);
                bar.transform.localPosition=Vector3.up*Mathf.Max(source.healthBarHeightOffset,source.roofMissileAttack.raisedHealthBarHeight);
                var cam=VoxelCameraTuning.Load();camera.transform.position=pose.position+pose.rotation*cam.chaseOffset;camera.transform.LookAt(pose.position+pose.forward*cam.chaseLookAhead+Vector3.up*.5f);
                foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+"/TropicalChase.png");
                VoxelPsychoBugValidation.Call(bar,"OnDestroy");
            });
        }
    }
}
