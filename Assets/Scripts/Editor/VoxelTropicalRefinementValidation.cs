using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalRefinementValidation
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        public const string Output="Temp/TropicalRefinement/After/";
        private static void Check(bool condition,string message)=>VoxelTropicalPreview.Check(condition,message);

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Visual Refinements")]
        public static void Run()
        {
            Directory.CreateDirectory(Output);
            VoxelTropicalPreview.Inspect(Inspect);
            foreach(var path in Directory.GetFiles(VoxelTropicalPreview.Output,"*.png"))File.Copy(path,Output+Path.GetFileName(path),true);
        }
        private static void Inspect(GameObject root,EndlessVoxelRoad road,VoxelCarController car,VoxelDistantScenery scenery,Camera camera)
        {
            var report=new List<string>{"PASS (isolated Edit Mode visual refinement checks). These are render/CPU checks, not phone GPU timings."};
            var profile=road.trackDefinition.landscape;
            Check(profile.forestPalette!=null,"Forest palette missing.");
            foreach(var model in profile.forestPalette.entries)
            {
                Check(model.canopyMesh.GetIndexCount(0)<=model.detailedMesh.GetIndexCount(0)*.2f,"Canopy mesh exceeds 20% of detailed triangles.");
                Check((model.detailedMesh.bounds.size-model.canopyMesh.bounds.size).sqrMagnitude<.001f,"LOD height/footprint changed.");
            }
            VoxelTropicalPreview.Reframe(road,car,70);
            foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
            SetChase(camera,road,car);scenery.Prepare(camera);
            Check(scenery.VisibleForestCanopyCount>40,"The distant forest has no visible canopy.");
            Check(scenery.ForestDrawCallCount<=24,"Forest batching budget exceeded.");
            var matrices=SnapshotForest(scenery);
            int distant=0;
            foreach(var group in matrices.Values)foreach(var matrix in group)
            {
                Vector3 delta=(Vector3)matrix.GetColumn(3)-camera.transform.position;delta.y=0;
                if(delta.magnitude>350&&delta.magnitude<650)distant++;
            }
            Check(distant>100,"Full-height trees are missing beyond the former 330m tree range.");
            camera.transform.position+=road.Evaluate(70).forward*140;
            scenery.Prepare(camera);CheckSame(matrices,SnapshotForest(scenery));
            VoxelTropicalPreview.Call(scenery,"OnDisable");SetChase(camera,road,car);scenery.Prepare(camera);
            CheckSame(matrices,SnapshotForest(scenery));
            report.Add($"Stable authored matrices across camera distance changes and full cache rebuild; {distant} trees beyond the old detailed-tree range; all canopy meshes retain height/footprint with at least 80% fewer triangles.");
            SetChase(camera,road,car);for(int i=0;i<12;i++)scenery.Prepare(camera);
            long before=GC.GetAllocatedBytesForCurrentThread();var timer=Stopwatch.StartNew();
            for(int i=0;i<100;i++)scenery.Prepare(camera);
            timer.Stop();long allocation=GC.GetAllocatedBytesForCurrentThread()-before;
            // Stopwatch itself is the single QA-side allocation, outside the measured render loop below.
            before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<100;i++)scenery.Prepare(camera);
            allocation=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(allocation==0,"Cached forest/scenery preparation allocates managed memory.");
            report.Add($"Cached whole-scenery Prepare: {allocation} managed bytes per 100 calls; {timer.Elapsed.TotalMilliseconds/100:0.000}ms/call on this editor CPU; forest {scenery.VisibleForestDetailCount} detailed + {scenery.VisibleForestCanopyCount} canopy instances, {scenery.ForestTriangleCount} submitted tree triangles in {scenery.ForestDrawCallCount} batches.");

            var renderers=car.GetComponentsInChildren<MeshRenderer>(true);
            var saved=new Material[renderers.Length][];
            var marker=new Material(Shader.Find("Universal Render Pipeline/Unlit"));marker.SetColor("_BaseColor",new Color(1,0,1));
            var tree=Object.Instantiate(profile.forestPalette.entries[4].prefab,root.transform);tree.name="Temporary foreground canopy obstruction";
            var treeMaterial=new Material(tree.GetComponent<MeshRenderer>().sharedMaterial);treeMaterial.SetFloat("_Wind",0);
            tree.GetComponent<MeshRenderer>().sharedMaterial=treeMaterial;
            foreach(var child in tree.GetComponentsInChildren<Transform>())child.gameObject.layer=31;
            var view=camera.GetComponent<VoxelFoliageVisibility>();
            var cameraData=camera.GetUniversalAdditionalCameraData();bool post=cameraData.renderPostProcessing;
            try
            {
                tree.SetActive(false);
                for(int lane=0;lane<road.laneCount;lane++)
                {
                    typeof(VoxelCarController).GetField("currentLane",Private).SetValue(car,lane);car.SetTrack(road,70);SetChase(camera,road,car);
                    scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+$"Lane{lane}_Gameplay.png");
                }
                cameraData.renderPostProcessing=false;
                for(int i=0;i<renderers.Length;i++)
                {
                    saved[i]=renderers[i].sharedMaterials;var replacement=new Material[saved[i].Length];
                    for(int j=0;j<replacement.Length;j++)replacement[j]=marker;renderers[i].sharedMaterials=replacement;
                }
                for(int lane=0;lane<road.laneCount;lane++)
                {
                    typeof(VoxelCarController).GetField("currentLane",Private).SetValue(car,lane);car.SetTrack(road,70);SetChase(camera,road,car);
                    tree.SetActive(false);view.PreviewEnabled=false;scenery.SubmitDraws(camera);
                    int clear=Capture(camera,Output+$"Lane{lane}_Reference.png");
                    Vector3 target=car.transform.position+Vector3.up*.85f;
                    Vector3 obstruct=Vector3.Lerp(camera.transform.position,target,.32f);
                    var bounds=tree.GetComponent<MeshFilter>().sharedMesh.bounds;
                    tree.transform.SetPositionAndRotation(obstruct-new Vector3(bounds.center.x,bounds.max.y-2,bounds.center.z),road.Evaluate(70).rotation);
                    tree.SetActive(true);scenery.SubmitDraws(camera);int blocked=Capture(camera,Output+$"Lane{lane}_Blocked.png");
                    view.PreviewEnabled=true;scenery.SubmitDraws(camera);int recovered=Capture(camera,Output+$"Lane{lane}_Cleared.png");
                    Check(clear>300,"Player visibility reference is empty.");
                    Check(blocked<clear*.88f,"The forced foreground canopy did not exercise an obstructed view.");
                    Check(recovered>clear*.80f&&recovered>blocked*1.15f,"Dithering did not recover the player in lane "+lane);
                    report.Add($"Lane {lane}: unobstructed player pixels {clear}, blocked {blocked}, protected {recovered} ({100f*recovered/clear:0.0}% of reference).");
                }
                var method=typeof(VoxelFoliageVisibility).GetMethod("RayMask",BindingFlags.Static|BindingFlags.NonPublic);
                Vector3 eye=camera.transform.position;Vector4 focus=view.RoadFocus;Vector3 end=new(focus.x,focus.y,focus.z);
                float Test(Vector3 world)=>(float)method.Invoke(null,new object[]{eye,world,focus,profile.visibilitySoftness});
                Check(Test(Vector3.Lerp(eye,end,.5f))>.99f,"Foreground mask centre failed.");
                Check(Test(end+(end-eye).normalized*20)==0,"Mask removes foliage behind the protected road.");
                Check(Test(Vector3.Lerp(eye,end,.5f)+Vector3.up*30)==0,"Mask removes unrelated canopy.");
                typeof(EndlessVoxelRoad).GetField("recyclingSuspended",Private).SetValue(road,true);
                scenery.SubmitDraws(camera);Capture(camera,null);
                Check(Shader.GetGlobalVector("_VoxelFoliageVisibility").x==0,"Finish presentation retained the gameplay mask.");
                typeof(EndlessVoxelRoad).GetField("recyclingSuspended",Private).SetValue(road,false);
                var other=new GameObject("Temporary unbound camera").AddComponent<Camera>();other.enabled=false;other.cullingMask=0;
                try{Capture(other,null);Check(Shader.GetGlobalVector("_VoxelFoliageVisibility").x==0,"Mask leaked into another camera.");}
                finally{Object.DestroyImmediate(other.gameObject);}
                report.Add("Foreground-only soft masks recover every lane; foliage beyond the road target and outside the corridor remains opaque; finish presentation and other cameras clear the mask. No depth texture, extra pass or per-tree material copies.");
            }
            finally
            {
                for(int i=0;i<renderers.Length;i++)if(saved[i]!=null)renderers[i].sharedMaterials=saved[i];
                Object.DestroyImmediate(tree);Object.DestroyImmediate(treeMaterial);Object.DestroyImmediate(marker);cameraData.renderPostProcessing=post;view.PreviewEnabled=true;
                typeof(VoxelCarController).GetField("currentLane",Private).SetValue(car,1);car.SetTrack(road,70);
            }
            string beforeWater="Temp/TropicalRefinement/Before/Route_0350.png";
            if(File.Exists(beforeWater))
            {
                double old=WaterGradient(beforeWater),current=WaterGradient(VoxelTropicalPreview.Output+"Route_0350.png");
                Check(current<old*.5,"Water still has the previous repeated high-contrast bands.");
                report.Add($"Matched open-water crop mean adjacent-pixel contrast: {old:0.00000} before, {current:0.00000} after (image comparison, not GPU profiling).");
            }
            File.WriteAllLines("Temp/TropicalRefinement/Validation.txt",report);UnityEngine.Debug.Log(string.Join("\n",report));
        }

        private static void SetChase(Camera camera,EndlessVoxelRoad road,VoxelCarController car)
        {
            var pose=road.Evaluate(car.TrackDistance);var tuning=VoxelCameraTuning.Load();
            camera.transform.position=car.transform.position+pose.rotation*tuning.chaseOffset;
            camera.transform.LookAt(car.transform.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
        }
        private static Dictionary<int,List<Matrix4x4>> SnapshotForest(VoxelDistantScenery scenery)
        {
            var snapshot=new Dictionary<int,List<Matrix4x4>>();var cells=VoxelTropicalPreview.Field<IDictionary>(scenery,"forestCells");
            foreach(DictionaryEntry entry in cells)
            {
                var list=new List<Matrix4x4>();var trees=(IList)entry.Value.GetType().GetField("trees").GetValue(entry.Value);
                foreach(var tree in trees)list.Add((Matrix4x4)tree.GetType().GetField("matrix").GetValue(tree));
                snapshot.Add((int)entry.Key,list);
            }
            return snapshot;
        }
        private static void CheckSame(Dictionary<int,List<Matrix4x4>> before,Dictionary<int,List<Matrix4x4>> after)
        {
            Check(before.Count==after.Count,"Forest cache coverage changed at fixed focus.");
            foreach(var pair in before)
            {
                Check(after.TryGetValue(pair.Key,out var list)&&pair.Value.Count==list.Count,"Forest placements changed on rebuild.");
                for(int i=0;i<list.Count;i++)Check(pair.Value[i]==list[i],"Tree position/size changed during a distance transition.");
            }
        }
        private static int Capture(Camera camera,string path)
        {
            var rt=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);var previous=RenderTexture.active;
            var texture=new Texture2D(1280,720,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,1280,720),0,0);texture.Apply();
                if(path!=null)File.WriteAllBytes(path,texture.EncodeToPNG());
                int count=0;foreach(var pixel in texture.GetPixels32())if(pixel.r>100&&pixel.b>100&&pixel.g<80&&pixel.r>pixel.g*2&&pixel.b>pixel.g*2)count++;
                return count;
            }
            finally{camera.targetTexture=null;RenderTexture.active=previous;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(texture);}
        }
        private static double WaterGradient(string path)
        {
            var texture=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                texture.LoadImage(File.ReadAllBytes(path));double sum=0;int count=0;
                for(int y=220;y<650;y++)for(int x=60;x<320;x++)
                {sum+=Math.Abs(texture.GetPixel(x,y).grayscale-texture.GetPixel(x,y+1).grayscale);count++;}
                return sum/count;
            }
            finally{Object.DestroyImmediate(texture);}
        }
    }
}
