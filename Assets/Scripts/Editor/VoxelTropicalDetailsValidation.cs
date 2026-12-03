using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalDetailsValidation
    {
        public const string Output="Temp/TropicalDetails/";
        private static void Check(bool condition,string message)=>VoxelTropicalPreview.Check(condition,message);
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Ground Details and Landmarks")]
        public static void Run()
        {
            Check(!Application.isPlaying,"Start scenery checks in Edit Mode.");
            Directory.CreateDirectory(Output+"Before");Directory.CreateDirectory(Output+"After");
            var p=Resources.Load<VoxelLandscapeProfile>("Scenery/Tropical/TropicalLandscape");
            var cover=Resources.Load<VoxelDesertFoliageTuning>("Scenery/Tropical/TropicalGroundCover");
            var report=new List<string>();
            string source=EditorJsonUtility.ToJson(p),coverJson=EditorJsonUtility.ToJson(cover);
            VoxelTropicalBuilder.UpdateGroundDetailsAndLandmarks();
            Check(source==EditorJsonUtility.ToJson(p)&&coverJson==EditorJsonUtility.ToJson(cover),"Repeat authoring changed tuning or distribution.");
            Check(p.groundDetailMeshes.Length==4&&p.groundDetails&&p.scenicLandmarks,"Missing detail integration.");
            foreach(var mesh in p.groundDetailMeshes)
            {
                Check(mesh.GetIndexCount(0)/3<=168&&mesh.bounds.min.y>=-.2f,"Debris budget/ground contact failed.");
                report.Add(mesh.name+": "+mesh.GetIndexCount(0)/3+" triangles, combined in existing ground cover.");
            }
            foreach(var model in new[]{p.fishingShelter,p.jungleRuin})
            {
                Check(model.GetComponentsInChildren<Renderer>().Length==1&&model.GetComponentsInChildren<Collider>().Length==0&&
                    model.GetComponentsInChildren<Light>().Length==0&&model.GetComponentsInChildren<ParticleSystem>().Length==0,"Landmark component budget failed.");
                var r=model.GetComponent<MeshRenderer>();var mesh=model.GetComponent<MeshFilter>().sharedMesh;
                Check(mesh.GetIndexCount(0)/3<=800&&r.shadowCastingMode==ShadowCastingMode.Off&&!r.receiveShadows,"Landmark geometry/shadow budget.");
                Check(r.sharedMaterial==p.forestPalette.entries[0].material,"Landmark added a material.");
                Check(mesh.bounds.min.x>=-6&&mesh.bounds.max.x<=6&&mesh.bounds.min.z>=-8&&mesh.bounds.max.z<=8,"Landmark exceeds reservation.");
                report.Add(model.name+": "+mesh.GetIndexCount(0)/3+" triangles, one existing shared material/renderer, no shadows, colliders, lights or particles.");
            }
            CheckPlan(p,report);
            VoxelTropicalPreview.Inspect((root,road,car,scenery,camera)=>
            {
                var original=road.trackDefinition;var track=Object.Instantiate(original);var clone=Object.Instantiate(p);track.landscape=clone;
                var views=new Dictionary<string,float>();
                var baselineTriangles=new Dictionary<string,long>();
                for(int cell=0;cell<60&&views.Count<2;cell++)if(p.TryGetScenicLandmark(cell,road.roadWidth,out var f))
                {
                    string name=f.kind==VoxelLandscapeFeatureKind.FishingShelter?"FishingShelter":"JungleRuin";
                    if(!views.ContainsKey(name))views[name]=f.distance-22;
                }
                Check(views.Count==2,"Authored seed does not supply both landmark types.");
                try
                {
                    road.trackDefinition=track;
                    foreach(bool after in new[]{false,true})
                    {
                        clone.groundDetails=clone.scenicLandmarks=after;
                        foreach(var view in views)
                        {
                            road.GetComponent<VoxelRoadLandscape>().Clear();VoxelTropicalPreview.Call(scenery,"OnDisable");
                            VoxelTropicalPreview.Reframe(road,car,view.Value);
                            var pose=road.Evaluate(view.Value);var tuning=VoxelCameraTuning.Load();
                            camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                            camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                            foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                            scenery.SubmitDraws(camera);
                            var landscape=road.GetComponent<VoxelRoadLandscape>();
                            var covers=road.GetComponentsInChildren<VoxelDesertGroundCover>();
                            foreach(var c in covers)
                                Check(c.ClumpCount<=cover.clumpsPerSegment&&c.GetComponentsInChildren<Renderer>().Length==1,"Ground details increased the cap/renderers.");
                            int details=covers.Sum(c=>c.DetailCount);
                            long coverTriangles=covers.Sum(c=>(long)c.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)/3);
                            if(!after)baselineTriangles[view.Key]=coverTriangles;
                            else Check(coverTriangles<=baselineTriangles[view.Key],"Ground details increased the matched near-cover triangle budget.");
                            if(after)
                            {
                                Check(details>0&&landscape.ActiveScenicLandmarks>0,"No actual streamed new details/landmarks.");
                                Check(landscape.ActiveScenicLandmarks<=Mathf.CeilToInt(2400/clone.ScenicCellLength)+2,"Scenic cache is unbounded.");
                                Check(scenery.ForestDrawCallCount<=24,"New detail work expanded forest batches.");
                                CheckPlants(road,scenery);
                                var instances=VoxelTropicalPreview.Field<Dictionary<int,GameObject>>(landscape,"scenicInstances");
                                foreach(var pair in instances)
                                {
                                    Check(clone.TryGetScenicLandmark(pair.Key,road.roadWidth,out var f),"Unknown streamed landmark.");
                                    var centre=pair.Value.transform.position;
                                    for(float d=f.distance-40;d<=f.distance+40;d+=2)
                                        Check((road.Evaluate(d).position-centre).sqrMagnitude>=Mathf.Pow(road.roadWidth*.5f+10.5f,2),"Landmark overlaps curved road clearance.");
                                }
                            }
                            else Check(details==0&&landscape.ActiveScenicLandmarks==0,"Disabled details remain active.");
                            VoxelTropicalPreview.Render(camera,Output+(after?"After/":"Before/")+view.Key+".png");
                            report.Add($"{(after?"After":"Before")} {view.Key} at {view.Value:0}m: {details} new ground details within {covers.Sum(c=>c.ClumpCount)} cover placements / {coverTriangles} combined cover triangles, {landscape.ActiveScenicLandmarks} cached scenic renderers / {landscape.ActiveScenicTriangles} triangles; forest {scenery.ForestDrawCallCount} batches.");
                        }
                    }
                    for(int i=0;i<20;i++)scenery.Prepare(camera);
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    for(int i=0;i<100;i++)scenery.Prepare(camera);
                    Check(GC.GetAllocatedBytesForCurrentThread()==before,"Cached scenery update allocates.");
                    var streamed=road.GetComponent<VoxelRoadLandscape>();
                    var meshes=VoxelTropicalPreview.Field<Dictionary<int,GameObject>>(streamed,"scenicInstances").Values.ToArray();
                    streamed.Clear();Check(streamed.ActiveScenicLandmarks==0&&streamed.ActiveScenicTriangles==0&&meshes.All(m=>m==null),"Scenic cleanup leaked instances/counters.");
                    report.Add("PASS: actual combined cover and forest placements avoid scenic footprints; bounded streaming, both toggles, native Edit Mode cleanup and zero managed bytes over 100 cached whole-scenery Prepare calls.");
                }
                finally{road.trackDefinition=original;VoxelTropicalPreview.Call(scenery,"OnDisable");road.GetComponent<VoxelRoadLandscape>().Clear();Object.DestroyImmediate(track);Object.DestroyImmediate(clone);}
            });
            RenderModels(p);
            report.Add("PASS: matched chase captures, repeat authoring preserves source settings. Editor budgets do not measure target-phone CPU/GPU frame time.");
            File.WriteAllLines(Output+"Validation.txt",report);Debug.Log(string.Join("\n",report));
        }

        private static void CheckPlan(VoxelLandscapeProfile p,List<string> report)
        {
            var clone=Object.Instantiate(p);var random=UnityEngine.Random.state;
            try
            {
                int huts=0,ruins=0;
                float width=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath).roadTuning.roadWidth;
                for(int seed=0;seed<8;seed++)
                {
                    clone.scenerySeed=p.scenerySeed+seed*173;float previous=-1000;
                    for(int cell=0;cell<30;cell++)if(clone.TryGetScenicLandmark(cell,width,out var a))
                    {
                        Check(clone.TryGetScenicLandmark(cell,width,out var b)&&a.distance==b.distance&&a.offset==b.offset,"Plan depends on query order.");
                        Check(a.distance-previous>100,"Scenic landmarks are crowded.");previous=a.distance;
                        if(a.kind==VoxelLandscapeFeatureKind.FishingShelter)
                        {
                            huts++;Check(a.offset<0&&clone.CoastAmount(a.distance)>.8f,"Fishing shelter is not coastal.");
                            for(float d=a.distance-8;d<=a.distance+8;d+=8)Check(clone.LeftExtent(d,width)>-a.offset+7,"Shelter sits in water.");
                        }
                        else ruins++;
                        Func<float,VoxelTrackPose> straight=d=>new VoxelTrackPose(new Vector3(0,0,d),0);
                        Check(!clone.AllowsScenicVegetation(new Vector3(a.offset,0,a.distance),.5f,a.distance,straight,width),"Scenic footprint has no vegetation exclusion.");
                    }
                }
                Check(huts>0&&ruins>0,"Missing landmark variety.");
                UnityEngine.Random.InitState(472);float expected=UnityEngine.Random.value;UnityEngine.Random.InitState(472);
                for(int i=0;i<30;i++)clone.TryGetScenicLandmark(i,9,out _);
                Check(UnityEngine.Random.value==expected,"Scenery layout consumes gameplay RNG.");
                clone.scenicLandmarks=false;Check(!clone.TryGetScenicLandmark(0,9,out _),"Disabled plan still spawns.");
                report.Add($"PASS: eight seeds over 24km each, {huts} coastal shelters / {ruins} jungle ruins, deterministic sparse plan, coastal land checks and RNG isolation.");
            }
            finally{Object.DestroyImmediate(clone);UnityEngine.Random.state=random;}
        }

        private static void CheckPlants(EndlessVoxelRoad road,VoxelDistantScenery scenery)
        {
            var samples=VoxelTropicalPreview.Field<object>(scenery,"forestRoadSamples");
            var allows=samples.GetType().GetMethod("AllowsLandscape",BindingFlags.Instance|BindingFlags.Public);
            var cells=VoxelTropicalPreview.Field<IDictionary>(scenery,"forestCells");
            foreach(DictionaryEntry c in cells)foreach(var tree in (IList)c.Value.GetType().GetField("trees").GetValue(c.Value))
            {
                var t=tree.GetType();var matrix=(Matrix4x4)t.GetField("matrix").GetValue(tree);
                float radius=(float)t.GetField("radius").GetValue(tree);
                Check((bool)allows.Invoke(samples,new object[]{(Vector3)matrix.GetColumn(3),radius,road,false}),"Forest grows through landmark reservation.");
            }
            foreach(var cover in road.GetComponentsInChildren<VoxelDesertGroundCover>())
            {
                var mesh=cover.GetComponent<MeshFilter>().sharedMesh;var pivots=new List<Vector3>();mesh.GetUVs(1,pivots);
                Vector3? previous=null;
                foreach(var pivot in pivots)
                {
                    if(previous==pivot)continue;previous=pivot;
                    Check((bool)VoxelTropicalPreview.Call(road,"AllowsLandscapeGroundCover",cover.transform.TransformPoint(pivot),0f),"Combined cover grows in reserved/wet terrain.");
                }
            }
        }

        private static void RenderModels(VoxelLandscapeProfile p)
        {
            var preview=new PreviewRenderUtility();
            try
            {
                foreach(var model in new[]{p.fishingShelter,p.jungleRuin})
                {
                    var instance=Object.Instantiate(model);preview.AddSingleGO(instance);
                    preview.camera.transform.position=new Vector3(-13,9,-13);preview.camera.transform.LookAt(new Vector3(0,2,0));
                    preview.camera.orthographic=true;preview.camera.orthographicSize=7;preview.camera.nearClipPlane=.1f;preview.camera.farClipPlane=80;
                    preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.18f,.24f,.22f);
                    preview.lights[0].intensity=1.6f;preview.lights[0].transform.rotation=Quaternion.Euler(40,-30,0);
                    preview.lights[1].intensity=1;preview.ambientColor=new Color(.5f,.5f,.45f);
                    preview.BeginStaticPreview(new Rect(0,0,1200,900));preview.Render(true);var image=preview.EndStaticPreview();
                    File.WriteAllBytes(Output+model.name+".png",image.EncodeToPNG());Object.DestroyImmediate(image);Object.DestroyImmediate(instance);
                }
            }
            finally{preview.Cleanup();}
        }
    }
}
