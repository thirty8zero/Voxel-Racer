using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalVegetationValidation
    {
        public const string Output="Temp/TropicalVegetation/";
        private static void Check(bool value,string message)=>VoxelTropicalPreview.Check(value,message);
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Regional Vegetation")]
        public static void Run()
        {
            Check(!Application.isPlaying,"Start regional vegetation checks in Edit Mode.");
            Directory.CreateDirectory(Output+"Before");Directory.CreateDirectory(Output+"After");
            var profile=Resources.Load<VoxelLandscapeProfile>("Scenery/Tropical/TropicalLandscape");
            var set=Resources.Load<VoxelScenerySet>("Scenery/Tropical/TropicalScenerySet");
            var palette=profile.forestPalette;
            var report=new List<string>();
            Check(profile.regionalVegetation,"Regional vegetation is not enabled.");
            foreach(string name in VoxelTropicalBuilder.MiddlePlantNames)
            {
                var model=palette.entries.Single(e=>e.prefab.name==name);
                Check(model.middleLayer&&set.entries.Count(e=>e.prefab==model.prefab)==1,"Missing or duplicated middle plant: "+name);
                Check(model.prefab.GetComponentsInChildren<MeshRenderer>().Length==1&&model.prefab.GetComponentsInChildren<Collider>().Length==0,"Middle plants need one combined renderer and no collider.");
                Check(model.detailedMesh.GetIndexCount(0)/3<=600&&model.canopyMesh.GetIndexCount(0)<=model.detailedMesh.GetIndexCount(0)*.2f,"Plant geometry/LOD budget exceeded: "+name);
                Check((model.detailedMesh.bounds.size-model.canopyMesh.bounds.size).sqrMagnitude<.001f,"Plant LOD changes silhouette bounds: "+name);
                Check(model.material==palette.entries[0].material,"Middle plants add a material.");
                report.Add($"{name}: {model.detailedMesh.GetIndexCount(0)/3} detailed / {model.canopyMesh.GetIndexCount(0)/3} distant triangles, one shared vegetation material.");
            }
            CheckRecipes(profile,report);
            VoxelTropicalPreview.Inspect((root,road,car,scenery,camera)=>
            {
                var original=road.trackDefinition;var track=Object.Instantiate(original);var clone=Object.Instantiate(profile);track.landscape=clone;
                var positions=FindViews(profile);
                try
                {
                    road.trackDefinition=track;
                    foreach(bool after in new[]{false,true})
                    {
                        clone.regionalVegetation=after;
                        VoxelTropicalPreview.Call(scenery,"OnDisable");
                        foreach(var view in positions)
                        {
                            VoxelTropicalPreview.Reframe(road,car,view.Value);
                            var pose=road.Evaluate(view.Value);var tuning=VoxelCameraTuning.Load();
                            camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                            camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                            foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                            scenery.SubmitDraws(camera);
                            if(after)InspectForest(road,scenery,report,view.Key);
                            else Check(scenery.VisibleMiddlePlantCount==0,"Disabled regional vegetation retained middle plants.");
                            VoxelTropicalPreview.Render(camera,Output+(after?"After/":"Before/")+view.Key+".png");
                            report.Add($"{(after?"After":"Before")} {view.Key} at {view.Value:0}m: {scenery.VisibleMiddlePlantCount} visible middle plants; {scenery.ForestDrawCallCount} forest batches; {scenery.ForestTriangleCount} submitted triangles.");
                        }
                    }
                    for(int i=0;i<20;i++)scenery.Prepare(camera);
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    for(int i=0;i<100;i++)scenery.Prepare(camera);
                    long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
                    Check(bytes==0,"Cached scenery Prepare allocates after regional vegetation changes.");
                    report.Add("PASS: cached whole-scenery Prepare allocated zero managed bytes over 100 calls; before/after use the same road, scenery seed and camera with source profiles untouched.");
                }
                finally
                {road.trackDefinition=original;VoxelTropicalPreview.Call(scenery,"OnDisable");Object.DestroyImmediate(clone);Object.DestroyImmediate(track);}
            });
            RenderPlants();
            report.Add("PASS: regional vegetation geometry, composition, bounded instancing, clearances and matched chase views. Editor checks; phone GPU performance is not measured.");
            File.WriteAllLines(Output+"Validation.txt",report);Debug.Log(string.Join("\n",report));
        }
        private static void CheckRecipes(VoxelLandscapeProfile source,List<string> report)
        {
            var clone=Object.Instantiate(source);var random=UnityEngine.Random.state;
            try
            {
                int[] zones=new int[4];float min=1,max=0;
                for(int seed=0;seed<8;seed++)
                {
                    clone.scenerySeed=source.scenerySeed+seed*173;
                    for(float d=0;d<12000;d+=10)foreach(float side in new[]{-20f,20f})
                    {
                        var a=clone.VegetationRegion(d,side);var b=clone.VegetationRegion(d+.1f,side);
                        Check(Mathf.Abs(a.mix.x+a.mix.y+a.mix.z+a.mix.w-1)<.001f,"Regional weights do not blend to one.");
                        Check((a.mix-b.mix).magnitude<.02f,"Abrupt vegetation transition.");
                        Check(a.treeDensity>=0&&a.treeDensity<=1&&a.middleDensity>=0&&a.middleDensity<=1,"Region exceeds its plant budget.");
                        Check(a.mix==clone.VegetationRegion(d,side).mix,"Region depends on query order.");
                        min=Mathf.Min(min,a.treeDensity);max=Mathf.Max(max,a.treeDensity);
                        for(int i=0;i<4;i++)if(a.mix[i]>.85f)zones[i]++;
                    }
                }
                Check(zones.All(n=>n>20)&&min<.3f&&max>.9f,"Coast/jungle/grove/rock recipes or clearings are missing.");
                UnityEngine.Random.InitState(771);float expected=UnityEngine.Random.value;UnityEngine.Random.InitState(771);
                for(int i=0;i<100;i++)clone.VegetationRegion(i*67,20);
                Check(UnityEngine.Random.value==expected,"Regional sampling consumes gameplay RNG.");
                report.Add($"PASS: eight seeds over 12km on both road sides, all four dominant recipes, continuous blends, tree density {min:0.00}–{max:0.00}, deterministic query order and gameplay RNG isolation.");
            }
            finally{Object.DestroyImmediate(clone);UnityEngine.Random.state=random;}
        }
        private static Dictionary<string,float> FindViews(VoxelLandscapeProfile p)
        {
            var result=new Dictionary<string,float>();
            for(float d=100;d<12000;d+=10)
            {
                var right=p.VegetationRegion(d,20);
                if(!result.ContainsKey("Jungle")&&right.mix.y>.95f&&right.treeDensity>.9f&&p.CoastAmount(d)<.1f)result["Jungle"]=d;
                if(!result.ContainsKey("Coast")&&p.CoastAmount(d)>.95f&&right.mix.w<.3f)result["Coast"]=d;
                if(!result.ContainsKey("BananaGrove")&&right.mix.z>.95f&&right.treeDensity>.8f)result["BananaGrove"]=d;
                if(!result.ContainsKey("RockyEdge")&&right.mix.w>.95f)result["RockyEdge"]=d;
                if(!result.ContainsKey("Clearing")&&right.mix.y>.9f&&right.treeDensity<.3f)result["Clearing"]=d;
                if(result.Count==5)break;
            }
            Check(result.Count==5,"Could not locate all five authored composition examples.");return result;
        }
        private static void InspectForest(EndlessVoxelRoad road,VoxelDistantScenery scenery,List<string> report,string label)
        {
            var species=VoxelTropicalPreview.Field<IList>(scenery,"forestSpecies");
            var cells=VoxelTropicalPreview.Field<IDictionary>(scenery,"forestCells");
            var samples=VoxelTropicalPreview.Field<object>(scenery,"forestRoadSamples");
            var allows=samples.GetType().GetMethod("AllowsLandscape",BindingFlags.Public|BindingFlags.Instance);
            int middle=0,trees=0;var populations=new Dictionary<string,int>();
            foreach(DictionaryEntry cell in cells)
            {
                var entries=(IList)cell.Value.GetType().GetField("trees").GetValue(cell.Value);
                int middleInCell=0;
                foreach(var plant in entries)
                {
                    var type=plant.GetType();int index=(int)type.GetField("species").GetValue(plant);
                    var model=(VoxelForestPalette.Entry)species[index].GetType().GetField("model").GetValue(species[index]);
                    var matrix=(Matrix4x4)type.GetField("matrix").GetValue(plant);
                    float radius=(float)type.GetField("radius").GetValue(plant),lateral=(float)type.GetField("lateral").GetValue(plant);
                    Vector3 position=matrix.GetColumn(3);
                    float clearance=model.middleLayer?road.trackDefinition.landscape.middlePlantRoadClearance:road.trackDefinition.landscape.largeTreeRoadClearance;
                    Check(Mathf.Abs(lateral)-radius>=road.roadWidth*.5f+clearance-.01f,"Vegetation crosses road setback.");
                    Check((bool)allows.Invoke(samples,new object[]{position,radius,road,false}),"Vegetation crosses coast/feature reservation.");
                    if(model.middleLayer){middle++;middleInCell++;}else trees++;
                    if(!populations.ContainsKey(model.prefab.name))populations[model.prefab.name]=0;populations[model.prefab.name]++;
                }
                Check(middleInCell<=road.trackDefinition.landscape.middlePlantsPerSection,"Middle population exceeded its per-section cap.");
            }
            Check(middle>0&&trees>0&&scenery.VisibleMiddlePlantCount>0,"Regional rendering lacks middle/tall vegetation.");
            Check(scenery.ForestDrawCallCount<=24&&scenery.CachedForestTreeCount<9000,"Regional forest exceeded bounded rendering/cache budget.");
            report.Add($"{label} cached populations: "+string.Join(", ",populations.OrderBy(k=>k.Key).Select(k=>k.Key+"="+k.Value)));
        }
        private static void RenderPlants()
        {
            var preview=new PreviewRenderUtility();
            try
            {
                for(int i=0;i<VoxelTropicalBuilder.MiddlePlantNames.Length;i++)
                {
                    var model=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(VoxelTropicalBuilder.Folder+"/"+VoxelTropicalBuilder.MiddlePlantNames[i]+".prefab"));
                    preview.AddSingleGO(model);model.transform.position=new Vector3((i-1.5f)*5.5f,0,0);
                }
                preview.camera.transform.position=new Vector3(0,6,14);preview.camera.transform.LookAt(new Vector3(0,1.2f,0));
                preview.camera.orthographic=true;preview.camera.orthographicSize=4.2f;preview.camera.nearClipPlane=.1f;preview.camera.farClipPlane=60;
                preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.15f,.19f,.17f);
                preview.lights[0].intensity=1.7f;preview.lights[0].transform.rotation=Quaternion.Euler(40,30,0);preview.lights[1].intensity=1.1f;
                preview.lights[1].transform.rotation=Quaternion.Euler(25,210,0);preview.ambientColor=new Color(.45f,.48f,.43f);
                preview.BeginStaticPreview(new Rect(0,0,1800,650));preview.Render(true);var image=preview.EndStaticPreview();
                File.WriteAllBytes(Output+"NewPlants.png",image.EncodeToPNG());Object.DestroyImmediate(image);
            }
            finally{preview.Cleanup();}
        }
    }
}
