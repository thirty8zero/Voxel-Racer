using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalIntegrationValidation
    {
        public const string Output="Temp/TropicalIntegration/";
        private static void Check(bool value,string message)=>VoxelTropicalPreview.Check(value,message);

        public static void CaptureBefore()=>Capture("Before",false);
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Scenery Integration")]
        public static void Run()=>Capture("After",true);

        private static void Capture(string folder,bool validate)
        {
            string output=Output+folder+"/";Directory.CreateDirectory(output);
            var report=new List<string>();
            VoxelTropicalPreview.Inspect((root,road,car,scenery,camera)=>
            {
                var profile=road.trackDefinition.landscape;
                if(validate)
                {
                    Check(profile.integratedScenery,"Enable Integrated Scenery first.");
                    CheckFeature(profile,road,VoxelTropicalRouteValidation.FirstFeature(profile,1),1);
                    CheckFeature(profile,road,VoxelTropicalRouteValidation.FirstFeature(profile,0),0);
                    var densities=new List<float>();
                    for(int i=0;i<300;i++)densities.Add(profile.UndergrowthDensity(new Vector3(i*3.7f,0,i*1.3f)));
                    Check(densities.Max()-densities.Min()>.35f,"Undergrowth lacks dense pockets and openings.");
                    Check(densities.All(v=>v>=0&&v<=1),"Patch density increases the authored population cap.");
                    report.Add($"PASS: feature-local rock/pool exclusion on bends, a clear waterfall view with low undergrowth allowed, and seeded undergrowth density {densities.Min():0.00}–{densities.Max():0.00}; existing species/materials retained.");
                }
                float cliff=VoxelTropicalRouteValidation.FirstFeature(profile,1),fall=VoxelTropicalRouteValidation.FirstFeature(profile,0);
                float[] locations={70,cliff-28,fall-35,cliff+35};
                string[] names={"Jungle","CliffApproach","WaterfallApproach","CliffEnd"};
                var coverCounts=new List<int>();
                for(int i=0;i<locations.Length;i++)
                {
                    float d=locations[i];VoxelTropicalPreview.Reframe(road,car,d);
                    var pose=road.Evaluate(d);var tuning=VoxelCameraTuning.Load();
                    camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                    camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                    foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                    foreach(var growth in root.GetComponentsInChildren<VoxelSpawnScaleIn>())growth.Complete();
                    scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,output+names[i]+".png");
                    foreach(var cover in road.GetComponentsInChildren<VoxelDesertGroundCover>())
                    {
                        coverCounts.Add(cover.ClumpCount);
                        if(!validate)continue;
                        Check(cover.ClumpCount<=road.trackDefinition.scenerySet.groundCover.clumpsPerSegment,"Ground-cover cap increased.");
                        var renderer=cover.GetComponent<MeshRenderer>();
                        Check(renderer.sharedMaterials.Length==1&&renderer.sharedMaterial==road.trackDefinition.scenerySet.groundCover.material,"Ground-cover material or renderer batching changed.");
                        var pivots=new List<Vector3>();cover.GetComponent<MeshFilter>().sharedMesh.GetUVs(1,pivots);
                        Vector3 previous=new(float.NaN,0,0);
                        foreach(var pivot in pivots)
                        {
                            if(pivot==previous)continue;previous=pivot;
                            var world=cover.transform.TransformPoint(pivot);
                            Check((bool)VoxelTropicalPreview.Call(road,"AllowsLandscapeGroundCover",world,0f),"Combined fern grows inside protected rock/pool/coast.");
                        }
                    }
                    var landscape=road.GetComponent<VoxelRoadLandscape>();
                    report.Add($"{names[i]} at {d:0}m: {scenery.ForestDrawCallCount} forest batches, {scenery.VisibleForestDetailCount} detail/{scenery.VisibleForestCanopyCount} canopy; {landscape.ActiveFeatureTriangles} cached feature triangles/{landscape.ActiveFeatureRenderers} renderers.");
                }
                if(validate)
                {
                    Check(coverCounts.Max()<=190&&coverCounts.Max()-coverCounts.Min()>15,"Understory population does not vary within its original cap.");
                    for(int i=0;i<20;i++)scenery.Prepare(camera);
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    for(int i=0;i<100;i++)scenery.Prepare(camera);
                    Check(GC.GetAllocatedBytesForCurrentThread()==before,"Cached scenery preparation allocates managed memory.");
                    report.Add($"PASS: combined fern centres remain outside protected surfaces; {coverCounts.Min()}–{coverCounts.Max()} clumps per chunk within the original 190 cap, one existing material per combined mesh; cached whole-scenery Prepare allocated zero managed bytes over 100 calls.");
                }
            });
            report.Add("Isolated Edit Mode captures/checks; source assets, material caches and RNG restored. These are not phone CPU/GPU frame timings.");
            File.WriteAllLines(output+"Validation.txt",report);Debug.Log(string.Join("\n",report));
        }

        private static void CheckFeature(VoxelLandscapeProfile profile,EndlessVoxelRoad road,float distance,int kind)
        {
            int cell=Mathf.FloorToInt(distance/(kind==0?profile.WaterfallCellLength:profile.RightCellLength));
            Check(profile.TryGetFeature(cell*2+kind,out var feature),"Feature fixture not found.");
            var pose=road.Evaluate(distance);
            Vector3 Point(float x,float z)=>pose.position+pose.right*feature.offset+pose.rotation*Vector3.Scale(new Vector3(x,0,z),feature.scale);
            var filters=feature.prefab.GetComponentsInChildren<MeshFilter>();
            int triangles=filters.Sum(f=>(int)f.sharedMesh.GetIndexCount(0)/3);
            Check(filters.Length==(kind==0?5:2)&&triangles<(kind==0?14000:3500),"Grounding added renderers or exceeded the mesh budget.");
            Check(feature.prefab.GetComponentsInChildren<Collider>(true).Length==0,"Grounding adds decorative colliders.");
            Check(!profile.AllowsFeatureVegetation(Point(5,0),.2f,distance,road.Evaluate,true),"Ferns can grow in solid rock.");
            if(kind==0)
            {
                Check(!profile.AllowsFeatureVegetation(Point(-18,0),.2f,distance,road.Evaluate,true),"Ferns can grow in the pool.");
                var bank=Point(-30,20);
                Check(profile.AllowsFeatureVegetation(bank,.2f,distance,road.Evaluate,true),"The waterfall clearing remains bare of low plants.");
                Check(!profile.AllowsFeatureVegetation(bank,.2f,distance,road.Evaluate,false),"Trees obstruct the waterfall view corridor.");
            }
            int kept=0,removed=0;
            for(int i=0;i<100;i++)
            {
                var point=Point(kind==0?-35:-23,(i-50)*.5f);
                bool value=profile.AllowsFeatureVegetation(point,.5f,distance,road.Evaluate,false);
                Check(value==profile.AllowsFeatureVegetation(point,.5f,distance,road.Evaluate,false),"Clearing feather is not deterministic.");
                if(value)kept++;else removed++;
            }
            Check(kept>0&&removed>0,"Clearing edge is a uniform rectangular cutoff.");
        }
    }
}
