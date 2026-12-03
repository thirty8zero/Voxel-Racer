using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalRouteValidation
    {
        public const string Output="Temp/TropicalRouteComposition/";
        private static void Check(bool condition,string message)=>VoxelTropicalPreview.Check(condition,message);

        public static int FeatureLimit(VoxelLandscapeProfile profile)
        {
            if(!profile.variableRoute)return 3;
            return Mathf.CeilToInt((2400+2*profile.MaximumFeatureHalfLength)/profile.RightCellLength)+3+
                Mathf.CeilToInt((2400+2*profile.MaximumFeatureHalfLength)/profile.WaterfallCellLength)+3;
        }

        public static void CheckPlan(VoxelLandscapeProfile profile,bool requireVariety=false)
        {
            if(!profile.variableRoute)
            {
                Check(profile.CoastAmount(70)==0&&profile.CoastAmount(350)>.99f&&profile.CoastAmount(810)==0,"Legacy showcase sequence.");
                return;
            }
            var lengths=new List<float>();var gaps=new List<float>();var falls=new List<VoxelLandscapeFeature>();
            float previousEnd=0;int cliffs=0,jungleCoast=0,rockCoast=0,fallCoast=0;
            for(int cell=0;cell<32;cell++)
            {
                profile.GetCoastInterval(cell,out var interval);
                lengths.Add(interval.y-interval.x);if(cell>0)gaps.Add(interval.x-previousEnd);previousEnd=interval.y;
                Check(profile.CoastAmount(interval.x)==0&&profile.CoastAmount(interval.y)==0,"Coast transition does not return to jungle.");
                Check(profile.CoastAmount((interval.x+interval.y)*.5f)>.99f,"Missing full coastal stretch.");
                if(profile.TryGetFeature(cell*2,out var waterfall))falls.Add(waterfall);
                if(profile.TryGetFeature(cell*2+1,out var cliff))
                {
                    cliffs++;
                    Check(profile.IsReserved(cliff.distance,cliff.offset,0),"Rock footprint differs from jungle reservation.");
                }
            }
            if(requireVariety)Check(lengths.Max()-lengths.Min()>50&&gaps.Max()-gaps.Min()>50,"Coast lengths or spacing remain repetitive.");
            for(int i=1;i<falls.Count;i++)
                Check(falls[i].distance-falls[i-1].distance>=profile.minimumWaterfallSeparation-.01f,"Waterfalls ignore minimum separation.");
            for(int cell=0;cell<100;cell++)if(profile.TryGetFeature(cell*2+1,out var cliff))
                foreach(var waterfall in falls)
                    Check(Mathf.Abs(waterfall.distance-cliff.distance)>=waterfall.halfSize.y+cliff.halfSize.y+profile.featureQuietGap-.01f,"Cliff crowds waterfall quiet interval.");
            for(float d=0;d<24000;d+=8)
            {
                Check(profile.CoastAmount(d)==profile.CoastAmount(d),"Coast layout depends on query order.");
                Check(Mathf.Abs(profile.CoastAmount(d+1)-profile.CoastAmount(d))<.025f,"Abrupt jungle/sea transition.");
                if(profile.CoastAmount(d)<.99f)continue;
                bool occupied=false;
                for(int kind=0;kind<2;kind++)
                {
                    float spacing=kind==0?profile.WaterfallCellLength:profile.RightCellLength;
                    int cell=Mathf.FloorToInt(d/spacing);
                    for(int i=Mathf.Max(0,cell-1);i<=cell+1;i++)
                        if(profile.TryGetFeature(i*2+kind,out var feature)&&Mathf.Abs(feature.distance-d)<feature.halfSize.y)
                        {occupied=true;if(kind==0)fallCoast++;else rockCoast++;}
                }
                if(!occupied)jungleCoast++;
            }
            if(requireVariety)
            {
                Check(cliffs>0&&falls.Count>0,"Missing rock/waterfall variety.");
                Check(jungleCoast>0&&rockCoast>0&&fallCoast>0,"Sea always pairs with the same right-side scenery.");
            }
        }

        public static float FirstFeature(VoxelLandscapeProfile profile,int kind)
        {
            for(int i=0;i<100;i++)if(profile.TryGetFeature(i*2+kind,out var feature))return feature.distance;
            throw new InvalidOperationException("No feature of kind "+kind+" in the first 100 cells.");
        }

        public static Vector2 CoastWindow(VoxelLandscapeProfile profile)
        {
            if(!profile.variableRoute)return new Vector2(profile.coastStart,profile.coastEnd);
            profile.GetCoastInterval(0,out var interval);return interval;
        }

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Route Composition")]
        public static void Run()
        {
            Check(!Application.isPlaying,"Render route composition in Edit Mode.");Directory.CreateDirectory(Output);
            var track=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath);
            var profile=track.landscape;Check(profile.variableRoute,"Enable Variable Route first.");
            string before=EditorJsonUtility.ToJson(profile),rng=JsonUtility.ToJson(UnityEngine.Random.state);
            var notes=new List<string>();var copy=Object.Instantiate(profile);
            try
            {
                int changed=0;
                for(int seed=0;seed<8;seed++)
                {
                    copy.scenerySeed=profile.scenerySeed+seed*173;CheckPlan(copy,true);
                    for(int cell=0;cell<12;cell++)
                    {
                        copy.GetCoastInterval(cell,out var a);profile.GetCoastInterval(cell,out var b);
                        if((a-b).sqrMagnitude>1)changed++;
                        copy.GetCoastInterval(30-cell,out _);copy.GetCoastInterval(cell,out var repeated);
                        Check(a==repeated,"Coastal interval changed after out-of-order queries.");
                    }
                }
                Check(changed>60,"Changing the seed does not produce a different coastal plan.");
                copy.scenerySeed=profile.scenerySeed;
                var originalIntervals=new Vector2[12];
                for(int i=0;i<12;i++)copy.GetCoastInterval(i,out originalIntervals[i]);
                copy.waterfallChance=0;copy.cliffChance=1;copy.waterfallSpacing+=1000;
                for(int i=0;i<12;i++){copy.GetCoastInterval(i,out var interval);Check(interval==originalIntervals[i],"Right-side settings alter the coastline.");}
                copy.waterfallChance=profile.waterfallChance;copy.waterfallSpacing=profile.waterfallSpacing;copy.cliffChance=profile.cliffChance;
                var features=new List<VoxelLandscapeFeature>();
                for(int i=0;i<40;i++)if(copy.TryGetFeature(i,out var feature))features.Add(feature);
                copy.coastSpacing+=500;copy.coastLengthRange=new Vector2(500,900);
                foreach(var expected in features)
                    Check(copy.TryGetFeature(expected.key,out var actual)&&actual.distance==expected.distance&&actual.kind==expected.kind&&actual.scale==expected.scale,"Coastal settings move right-side features.");
                Check(JsonUtility.ToJson(UnityEngine.Random.state)==rng,"Route sampling consumed gameplay RNG.");
                notes.Add("PASS: eight seeds over 24km each; varying coast lengths/gaps; complete smooth jungle/sea/jungle transitions; sea paired with jungle, rock and waterfall; minimum waterfall separation and quiet gaps; query-order determinism; independent left/right settings; gameplay RNG retained.");
            }
            finally{Object.DestroyImmediate(copy);}
            var filters=profile.cliff.GetComponentsInChildren<MeshFilter>();
            int cliffTriangles=filters.Sum(f=>f.sharedMesh.triangles.Length/3);
            Check(cliffTriangles<3500&&filters.Length==2,"Rock section exceeds two-renderer/3,500-triangle budget.");
            Check(profile.cliff.GetComponentsInChildren<Collider>(true).Length==0&&profile.cliff.GetComponentsInChildren<ParticleSystem>(true).Length==0,"Rock section adds physics or particles.");
            foreach(var filter in filters)
                foreach(var v in filter.sharedMesh.vertices)
                    Check(float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z)&&v.x>=-profile.cliffHalfSize.x&&v.x<=profile.cliffBackExtent&&Mathf.Abs(v.z)<=profile.cliffHalfSize.y,"Rock geometry escapes its reserved footprint.");
            VoxelTropicalPreview.Inspect((root,road,car,scenery,camera)=>
            {
                profile.GetCoastInterval(0,out var firstCoast);
                var locations=new List<float>{70f,(firstCoast.x+firstCoast.y)*.5f,FirstFeature(profile,1),FirstFeature(profile,0)};
                var names=new List<string>{"Jungle","Coast","RockSection","Waterfall"};
                for(int i=0;i<100;i++)if(profile.TryGetFeature(i*2+1,out var feature)&&profile.CoastAmount(feature.distance)>.99f)
                {locations.Add(feature.distance);names.Add("CoastWithRock");break;}
                for(int i=0;i<100;i++)if(profile.TryGetFeature(i*2,out var feature)&&profile.CoastAmount(feature.distance)<.01f)
                {locations.Add(feature.distance);names.Add("InlandWaterfall");break;}
                var meshes=road.GetComponentsInChildren<VoxelLandscapeMesh>().Select(m=>m.Mesh).ToArray();
                for(int i=0;i<locations.Count;i++)
                {
                    float d=locations[i];VoxelTropicalPreview.Reframe(road,car,d);
                    var pose=road.Evaluate(d);var tuning=VoxelCameraTuning.Load();
                    camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                    camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                    foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                    foreach(var growth in root.GetComponentsInChildren<VoxelSpawnScaleIn>())growth.Complete();
                    scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+names[i]+".png");
                    var landscape=road.GetComponent<VoxelRoadLandscape>();
                    Check(landscape.ActiveLandmarks<=FeatureLimit(profile),"Unbounded feature cache.");
                    Check(road.GetComponentsInChildren<VoxelLandscapeMesh>().All(m=>meshes.Contains(m.Mesh)),"Route changes replaced terrain mesh owners.");
                    Check(landscape.ActiveFeatureTriangles<60000&&landscape.ActiveFeatureRenderers<40,"Cached right-side render budget exceeded.");
                    for(int key=0;key<20;key++)if(profile.TryGetFeature(key,out var feature)&&Mathf.Abs(feature.distance-d)<1000)
                    {
                        var featurePose=road.Evaluate(feature.distance);
                        var point=featurePose.position+featurePose.right*feature.offset;
                        Check(!(bool)VoxelTropicalPreview.Call(road,"AllowsLandscapePlacement",point,1f),"Road vegetation ignores feature reservation.");
                    }
                    notes.Add($"{names[i]} at {d:0}m: coast {profile.CoastAmount(d):0.00}; cached features {landscape.ActiveLandmarks}, triangles {landscape.ActiveFeatureTriangles}, renderers {landscape.ActiveFeatureRenderers}; forest batches {scenery.ForestDrawCallCount}.");
                }
            });
            Check(EditorJsonUtility.ToJson(profile)==before,"Validation changed the source profile.");
            notes.Add($"PASS: real chase captures, shared vegetation reservations, bounded full-size feature streaming and reused terrain; new tapered rock section {cliffTriangles} triangles/two renderers, no particles/colliders. Editor rendering only; target-phone timings still required.");
            File.WriteAllLines(Output+"Validation.txt",notes);Debug.Log(string.Join("\n",notes));
        }
    }
}
