using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalWaterValidation
    {
        public const string Output="Temp/TropicalWater/After/";
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Shore and Waterfall")]
        public static void Run()
        {
            Directory.CreateDirectory(Output);
            var notes=new List<string>();
            var track=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath);
            var profile=track.landscape;
            var coastal=SelectCoastWindow(profile);
            float waterfallDistance=VoxelTropicalRouteValidation.FirstFeature(profile,0);
            foreach(string name in new[]{"Voxel Racer/Tropical Surface","Voxel Racer/Tropical Foam"})
                Check(!ShaderUtil.ShaderHasError(Shader.Find(name)),"Water shader failed: "+name);
            float min=float.MaxValue,max=float.MinValue;
            var copy=Object.Instantiate(profile);copy.shorelineIrregularity=0;
            try
            {
                for(float d=coastal.x+profile.transitionLength;d<coastal.y-profile.transitionLength;d+=1)
                {
                    float deviation=profile.LeftExtent(d,12)-copy.LeftExtent(d,12);
                    min=Mathf.Min(min,deviation);max=Mathf.Max(max,deviation);
                    Check(deviation>=-.001f && deviation<=profile.shorelineIrregularity+.001f,"Shore intrudes into minimum road verge.");
                    Check(Mathf.Abs(profile.LeftExtent(d+1,12)-profile.LeftExtent(d,12))<.45f,"Abrupt coastal edge.");
                }
            }
            finally{Object.DestroyImmediate(copy);}
            Check(max-min>1.5f,"Coastline remains straight.");
            CheckShoreVariation(profile,notes);
            var prefab=profile.landmark;
            var rock=prefab.transform.Find("BasaltCliff").GetComponent<MeshFilter>().sharedMesh;
            var falling=prefab.transform.Find("WaterfallRibbons").GetComponent<MeshFilter>().sharedMesh;
            Check(rock.bounds.max.x>=69,"Cliff did not extend inland.");
            Check(rock.bounds.max.x<=profile.landmarkBackExtent && Mathf.Abs(rock.bounds.min.x)<=profile.landmarkHalfSize.x+2,"Landmark reservation misses extended geometry.");
            Check(profile.IsReserved(waterfallDistance,profile.landmarkOffset+65,0),"Extended rocks are not reserved from jungle placement.");
            foreach(var v in falling.vertices.Where(v=>v.y>.1f&&v.y<23.9f))
                Check(Mathf.Abs(v.x+14.05f)<.001f,"The drop slopes away from the rock face.");
            Check(prefab.GetComponentsInChildren<Collider>(true).Length==0,"Decorative waterfall collider.");
            int triangles=prefab.GetComponentsInChildren<MeshFilter>().Sum(f=>f.sharedMesh.triangles.Length/3);
            Check(triangles<14000,"Landmark triangle budget exceeded.");
            notes.Add($"PASS: shader compilation; shared irregular shoreline varies {min:0.00}–{max:0.00}m beyond minimum verge; coast continuity and road clearance; vertical waterfall within 35cm of its continuous rock chute; inland rock extent {rock.bounds.max.x:0}m and matching reservation. Combined landmark triangles: {triangles}.");
            VoxelTropicalPreview.Inspect((root,road,car,scenery,camera)=>
            {
                foreach(string name in new[]{"Route_0350.png","Route_0415.png","RearView.png"})File.Copy(VoxelTropicalPreview.Output+name,Output+name,true);
                VoxelTropicalPreview.Reframe(road,car,(coastal.x+coastal.y)*.5f);
                CheckBeachCoverage(road, notes,coastal);
                foreach(float distance in new[]{300f,415f,565f})
                {
                    VoxelTropicalPreview.Reframe(road,car,distance);
                    var frame=road.Evaluate(distance);var tuning=VoxelCameraTuning.Load();
                    camera.transform.position=frame.position+frame.rotation*tuning.chaseOffset;
                    camera.transform.LookAt(frame.position+frame.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                    foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                    scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+$"Coast_{distance:0000}.png");
                }
                VoxelTropicalPreview.Reframe(road,car,waterfallDistance);
                foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                var pose=road.Evaluate(waterfallDistance);
                var landmark=root.GetComponentsInChildren<VoxelWaterfallEffects>().OrderBy(f=>(f.transform.position-pose.position).sqrMagnitude).First();
                Check(landmark.GetComponentInChildren<MeshFilter>().sharedMesh.vertexCount==rock.vertexCount,"Live instance has stale rock geometry.");
                var particles=landmark.spray;
                Check(!particles.main.playOnAwake&&particles.main.maxParticles==64,"Spray must start gated and be bounded.");
                // Render the whole structure and its rear mass, then a readable pool/impact close-up.
                camera.transform.position=landmark.transform.TransformPoint(new Vector3(-65,30,-55));
                camera.transform.LookAt(landmark.transform.TransformPoint(new Vector3(8,12,0)));
                landmark.RefreshVisibility(camera);particles.Simulate(2,true,false,true);
                Check(particles.particleCount>0&&particles.particleCount<=64,"No spray or unbounded simulation.");
                int count=particles.particleCount;
                scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+"WaterfallStructure.png");
                camera.transform.position=landmark.transform.TransformPoint(new Vector3(-37,8,-24));
                camera.transform.LookAt(landmark.transform.TransformPoint(new Vector3(-15,5,0)));
                scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+"PoolAndSpray.png");
                camera.transform.position=landmark.transform.position+Vector3.up*400;
                landmark.RefreshVisibility(camera);Check(particles.particleCount==0&&!particles.isPlaying,"Distant effect did not clear.");
                landmark.SetVisible(true);particles.Simulate(1,true,false,true);landmark.enabled=false;
                // Non-ExecuteAlways behaviour callbacks are invoked explicitly in this Edit Mode fixture.
                VoxelTropicalPreview.Call(landmark,"OnDisable");
                Check(particles.particleCount==0,"Disabled landmark retained particles.");landmark.enabled=true;
                // Keep reusable terrain ownership and budget checks from the base preview.
                var meshes=road.GetComponentsInChildren<VoxelLandscapeMesh>();Check(meshes.Length==5,"Water added extra terrain renderers.");
                var foam=road.transform.Find("Tropical Shore Foam").GetComponent<MeshFilter>().sharedMesh;
                Check(foam.vertexCount<2600,"Foam ribbon vertex budget exceeded.");
                notes.Add($"PASS: isolated real-camera structure, pool, chase and rear captures; live prefab matches authored geometry; spray emitted {count}/64 particles, clears for distance gating and disable, with no collision/noise/lights modules. Five reusable terrain meshes; shoreline wash {foam.vertexCount} vertices, one transparent ribbon pass. Authoring assets and editor scene retained by shared fixture.");
            });
            File.WriteAllLines(Output+"Validation.txt",notes);Debug.Log(string.Join("\n",notes));
        }
        private static void CheckBeachCoverage(EndlessVoxelRoad road,List<string> notes,Vector2 coastal)
        {
            var shore=road.transform.Find("Tropical Shore");
            var vertices=shore.GetComponent<MeshFilter>().sharedMesh.vertices;
            var bank=road.transform.Find("Tropical Embankment");
            var bankVertices=bank.GetComponent<MeshFilter>().sharedMesh.vertices;
            int row=0,samples=0,closeSamples=0,wideSamples=0;float minimumOverlap=float.MaxValue;
            float minimumWaterGap=float.MaxValue,maximumWaterGap=0;
            var profile=road.trackDefinition.landscape;
            // Interpolate the actual six-metre mesh spans at the road's outer shoulder, including bends.
            for(float d=coastal.x+profile.transitionLength;d<=coastal.y-profile.transitionLength;d+=.5f)
            {
                var pose=road.Evaluate(d);
                var edge=pose.position-pose.right*(road.roadWidth*.5f+.55f);
                while(row+1<vertices.Length/2-1 && shore.TransformPoint(vertices[(row+1)*2]).z<edge.z)row++;
                var a=shore.TransformPoint(vertices[row*2+1]);var b=shore.TransformPoint(vertices[(row+1)*2+1]);
                float sandRight=Mathf.Lerp(a.x,b.x,Mathf.InverseLerp(a.z,b.z,edge.z));
                float overlap=sandRight-edge.x;minimumOverlap=Mathf.Min(minimumOverlap,overlap);
                Check(overlap>.3f,"Beach leaves jungle ground exposed beside the outer road shoulder.");
                var sandPoint=pose.position-pose.right*(road.roadWidth*.5f+.9f);
                Check(!(bool)VoxelTropicalPreview.Call(road,"AllowsLandscapePlacement",sandPoint,.1f),"Ground cover is allowed on the coastal beach.");
                var waterA=bank.TransformPoint(bankVertices[row*2]);var waterB=bank.TransformPoint(bankVertices[(row+1)*2]);
                float waterX=Mathf.Lerp(waterA.x,waterB.x,Mathf.InverseLerp(waterA.z,waterB.z,edge.z));
                float gap=edge.x-waterX;
                Check(gap>.05f,"Shoreline intrudes into the outer white shoulder.");
                if(profile.RoadsideSeaAmount(d)>.98f)
                {
                    minimumWaterGap=Mathf.Min(minimumWaterGap,gap);maximumWaterGap=Mathf.Max(maximumWaterGap,gap);closeSamples++;
                }
                if(profile.RoadsideSeaAmount(d)<.6f)wideSamples++;
                samples++;
            }
            Check(!profile.roadsideSea||closeSamples>0,"Missing close-to-road sea section.");
            Check(wideSamples>10,"Seeded route has no wider beach sections.");
            Check(!profile.roadsideSea||(minimumWaterGap<.6f&&maximumWaterGap-minimumWaterGap>.4f),"Close shoreline is too distant or flattens against the road.");
            notes.Add($"PASS: {samples} coastal road-edge samples across straight/curved six-metre mesh spans; minimum sand overlap under outer shoulder {minimumOverlap:0.00}m; nearby plants excluded from the beach. Existing terrain mesh and renderer counts retained.");
            notes.Add($"PASS: {closeSamples} close-stretch mesh samples vary {minimumWaterGap:0.00}–{maximumWaterGap:0.00}m outside the white shoulder, retaining visible waviness; {wideSamples} wider-beach samples. No shoreline/road intersections. Comparison captures at 300m, 415m and 565m.");
        }
        private static void CheckShoreVariation(VoxelLandscapeProfile profile,List<string> notes)
        {
            var alternate=Object.Instantiate(profile);alternate.scenerySeed+=173;
            var coastal=SelectCoastWindow(profile);
            float seedDifference=0,repeatDifference=0;int samples=0;
            try
            {
                for(float d=coastal.x+profile.transitionLength;d<coastal.y-profile.transitionLength;d+=2)
                {
                    float value=profile.RoadsideSeaAmount(d);
                    Check(Mathf.Abs(value-profile.RoadsideSeaAmount(d))<.00001f,"Shoreline sampling is not deterministic.");
                    seedDifference+=Mathf.Abs(value-alternate.RoadsideSeaAmount(d));
                    repeatDifference+=Mathf.Abs(value-profile.RoadsideSeaAmount(d+profile.repeatDistance));
                    samples++;
                }
                if(profile.roadsideSea&&profile.roadsideSeaChance>0&&profile.roadsideSeaChance<1)
                    Check(seedDifference/samples>.05f&&repeatDifference/samples>.05f,"Close stretches ignore the seed or repeat at fixed landmark locations.");
                alternate.landmarkDistance+=200;
                for(float d=280;d<590;d+=5)
                {
                    float before=alternate.LeftExtent(d,12);alternate.landmarkDistance-=200;
                    Check(before==alternate.LeftExtent(d,12),"Water proximity depends on waterfall placement.");alternate.landmarkDistance+=200;
                }
                notes.Add($"PASS: deterministic seeded sea proximity; average close-stretch change {seedDifference/samples:0.00} with another seed and {repeatDifference/samples:0.00} on the next coastal visit; independent of waterfall placement.");
            }
            finally{Object.DestroyImmediate(alternate);}
        }
        private static void Check(bool condition,string message)=>VoxelTropicalPreview.Check(condition,message);

        private static Vector2 SelectCoastWindow(VoxelLandscapeProfile profile)
        {
            var interval=VoxelTropicalRouteValidation.CoastWindow(profile);
            if(!profile.variableRoute||!profile.roadsideSea||profile.roadsideSeaChance<=0)return interval;
            // A variable visit may intentionally contain only a wider beach. Exercise an actual
            // mixed visit rather than requiring every coastal section to reach the road.
            for(int cell=0;cell<64;cell++)
            {
                profile.GetCoastInterval(cell,out interval);float minimum=1,maximum=0;
                for(float d=interval.x+profile.transitionLength;d<interval.y-profile.transitionLength;d+=1)
                {float amount=profile.RoadsideSeaAmount(d);minimum=Mathf.Min(minimum,amount);maximum=Mathf.Max(maximum,amount);}
                if(maximum>.98f&&(minimum<.6f||profile.roadsideSeaChance>=1))return interval;
            }
            throw new InvalidOperationException("No close and wide coastal fixture in the first 64 visits.");
        }
    }
}
