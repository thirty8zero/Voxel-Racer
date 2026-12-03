using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTukTukParachutePreview
    {
        private const string Output="Temp/TropicalTukTuk/Parachute";
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Render Parachute Arrival")]
        public static void Render()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Render in Edit Mode.");
            Directory.CreateDirectory(Output);
            var vehicle=Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/TropicalTukTukTuning"));
            var settings=Object.Instantiate(vehicle.parachuteArrival);vehicle.parachuteArrival=settings;
            var random=UnityEngine.Random.state;
            try
            {
                using(var preview=new PreviewScope())
                {
                    var root=new GameObject("Parachute preview assembly");preview.Utility.AddSingleGO(root);
                    var p=new GameObject("Preview player");p.transform.SetParent(root.transform,false);var player=p.AddComponent<VoxelCarController>();player.enabled=false;
                    var owner=new GameObject("Preview spawner");owner.transform.SetParent(root.transform,false);var spawner=owner.AddComponent<VoxelObstacleSpawner>();spawner.enabled=false;spawner.SetTarget(player);spawner.laneCount=3;spawner.laneWidth=16f/3;
                    var arrival=new GameObject("Saved parachute and tuk tuk").AddComponent<VoxelParachuteArrival>();arrival.transform.SetParent(owner.transform,false);
                    arrival.Configure(spawner,player,null,vehicle,1);
                    var renderers=arrival.GetComponentsInChildren<MeshRenderer>();var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                    Vector3 centre=bounds.center;
                    var camera=preview.Utility.camera;camera.transform.position=centre+new Vector3(11,5,15);camera.transform.LookAt(centre);camera.orthographic=true;camera.orthographicSize=5.8f;
                    float maxX=0,maxY=0;
                    for(int i=0;i<8;i++)
                    {
                        var projected=camera.transform.InverseTransformPoint(bounds.center+Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                        maxX=Mathf.Max(maxX,Mathf.Abs(projected.x));maxY=Mathf.Max(maxY,Mathf.Abs(projected.y));
                    }
                    camera.orthographicSize=Mathf.Max(maxY,maxX/(1000f/1100))*1.10f;
                    camera.nearClipPlane=.1f;camera.farClipPlane=200;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.17f,.16f);
                    preview.Utility.lights[0].intensity=1.7f;preview.Utility.lights[0].transform.rotation=Quaternion.Euler(40,30,0);preview.Utility.lights[1].intensity=1.2f;preview.Utility.lights[1].transform.rotation=Quaternion.Euler(25,210,0);preview.Utility.ambientColor=new Color(.45f,.48f,.43f);
                    preview.Utility.BeginStaticPreview(new Rect(0,0,1000,1100));preview.Utility.Render(true);var texture=preview.Utility.EndStaticPreview();File.WriteAllBytes(Output+"/ParachuteModel.png",texture.EncodeToPNG());Object.DestroyImmediate(texture);
                }
                VoxelTropicalPreview.Inspect((root,road,player,scenery,camera)=>
                {
                    VoxelTropicalPreview.Reframe(road,player,350);
                    var owner=new GameObject("Arrival preview spawner");owner.transform.SetParent(root.transform,false);var spawner=owner.AddComponent<VoxelObstacleSpawner>();spawner.enabled=false;spawner.SetTarget(player);spawner.laneCount=3;spawner.laneWidth=road.roadWidth/3;spawner.obstacleCarTuning=road.trackDefinition.obstacleCarTuning;
                    var arrival=new GameObject("Actual arrival preview").AddComponent<VoxelParachuteArrival>();arrival.transform.SetParent(owner.transform,false);arrival.Configure(spawner,player,road,vehicle,1);
                    var pose=road.Evaluate(player.TrackDistance);var tuning=VoxelCameraTuning.Load();camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                    void Capture(string name)
                    {
                        foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                        scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+"/"+name+".png");
                    }
                    for(int i=0;i<200&&arrival.Height>30;i++)arrival.Advance(.05f);Capture("GlidingChase");
                    for(int i=0;i<400&&arrival.Phase!=VoxelParachutePhase.Falling;i++)arrival.Advance(.05f);
                    Capture("RopeReleaseChase");arrival.Advance(.75f);
                    foreach(var detached in owner.GetComponentsInChildren<VoxelDetachedParachute>())detached.Advance(.75f);
                    Capture("FallingChase");
                });
                RenderBounce(vehicle,settings);
            }
            finally{Object.DestroyImmediate(settings);Object.DestroyImmediate(vehicle);UnityEngine.Random.state=random;}
        }
        private static void RenderBounce(VoxelEnemyVehicleTuning vehicle,VoxelParachuteArrivalTuning settings)
        {
            using var preview=new PreviewScope();
            var host=new GameObject("Landing bounce preview");preview.Utility.AddSingleGO(host);
            var enemy=host.AddComponent<VoxelEnemyCar>();enemy.enabled=false;
            var model=Object.Instantiate(vehicle.modelPrefab,host.transform,false);
            var bounce=VoxelLandingBounce.Play(enemy,model.transform,settings);
            var camera=preview.Utility.camera;camera.transform.position=new Vector3(6,4.5f,8);camera.transform.LookAt(new Vector3(0,1.55f,0));
            camera.orthographic=true;camera.orthographicSize=2.15f;camera.nearClipPlane=.1f;camera.farClipPlane=100;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.17f,.16f);
            preview.Utility.lights[0].intensity=1.7f;preview.Utility.lights[0].transform.rotation=Quaternion.Euler(40,30,0);preview.Utility.lights[1].intensity=1.2f;preview.Utility.lights[1].transform.rotation=Quaternion.Euler(25,210,0);preview.Utility.ambientColor=new Color(.45f,.48f,.43f);
            foreach(var stage in new[]{("LandingContact",0f),("LandingHop",.22f),("LandingRock",.45f),("LandingSettled",2f)})
            {
                bounce?.Advance(stage.Item2);
                preview.Utility.BeginStaticPreview(new Rect(0,0,1100,800));preview.Utility.Render(true);var texture=preview.Utility.EndStaticPreview();
                File.WriteAllBytes(Output+"/"+stage.Item1+".png",texture.EncodeToPNG());Object.DestroyImmediate(texture);
            }
        }
        private sealed class PreviewScope:IDisposable
        {internal readonly PreviewRenderUtility Utility=new();public void Dispose()=>Utility.Cleanup();}
    }
}
