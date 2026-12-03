using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalPlayValidation
    {
        private const string Pending="VoxelRacer.Tropical.LiveValidation";
        private static GameObject root;
        private static EndlessVoxelRoad road;
        private static VoxelCarController car;
        private static VoxelDistantScenery scenery;
        private static Camera camera;
        private static Mesh[] terrain;
        private static int frame,lastFrame,phase,maxTrees,maxCache,maxLandmarks;
        private static float began,savedScale;
        private static bool savedBackground;
        private static UnityEngine.Random.State random;
        private static long cachedAllocation;
        private static readonly List<string> notes=new();
        private static string[] sourceJson;
        private static Object[] sources;
        private static FieldInfo[] materialFields;
        private static object[] savedMaterials;
        private static HashSet<Material> knownMaterials;
        private static FieldInfo trackDistanceField,speedField;
        private static int laneDirection,lanesSeen;
        private static bool checkedSprayLifecycle;
        private static int maxScenic,maxDetails;
        private static readonly HashSet<GameObject> streamedScenic=new();
        private const int StreamingFrames=470;

        [InitializeOnLoadMethod]
        private static void Hook() { EditorApplication.playModeStateChanged-=Changed;EditorApplication.playModeStateChanged+=Changed; }
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Streaming in Play Mode")]
        public static void Run()
        {
            VoxelTropicalPreview.Check(!EditorApplication.isPlayingOrWillChangePlaymode,"Start from Edit Mode.");
            SessionState.SetBool(Pending,true);EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Pending,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Setup;
            if(state==PlayModeStateChange.ExitingPlayMode){EditorApplication.update-=Tick;SessionState.SetBool(Pending,false);}
        }
        private static void Setup()
        {
            random=UnityEngine.Random.state;savedScale=Time.timeScale;savedBackground=Application.runInBackground;
            Time.timeScale=1;Application.runInBackground=true;notes.Clear();
            try
            {
                var track=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath);
                VoxelTropicalPreview.Check(track!=null,"Build the prototype first.");
                sources=new Object[]{track,track.roadTuning,track.obstacleCarTuning,track.missionTuning,track.scenerySet,track.landscape};
                sourceJson=sources.Select(s=>EditorJsonUtility.ToJson(s)).ToArray();
                materialFields=typeof(VoxelRacerBootstrap).GetFields(BindingFlags.Static|BindingFlags.NonPublic).Where(f=>f.FieldType==typeof(Material)).ToArray();
                savedMaterials=materialFields.Select(f=>f.GetValue(null)).ToArray();knownMaterials=new HashSet<Material>(Resources.FindObjectsOfTypeAll<Material>());
                typeof(VoxelRacerBootstrap).GetMethod("PrepareTrackMaterials",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{track});
                root=new GameObject("Temporary Tropical Live Streaming QA");
                var roadObject=new GameObject("QA Road");roadObject.transform.SetParent(root.transform);
                road=roadObject.AddComponent<EndlessVoxelRoad>();road.trackDefinition=track;road.SetTuning(track.roadTuning);
                // Exercise the real countdown bend interpolation and its cached near-instance matrices.
                VoxelTropicalPreview.Call(road,"BeginStraightOpening");road.BuildInitialRoad();
                VoxelTropicalPreview.Call(road,"PlanOpeningTurns",0f,150f);
                car=new GameObject("QA Moving Anchor").AddComponent<VoxelCarController>();car.transform.SetParent(root.transform);
                car.enabled=false;car.SetTrack(road,0);road.SetTarget(car.transform);
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                trackDistanceField=typeof(VoxelCarController).GetField("<TrackDistance>k__BackingField",flags);
                speedField=typeof(VoxelCarController).GetField("<CurrentSpeed>k__BackingField",flags);
                speedField.SetValue(car,35f);laneDirection=-1;lanesSeen=0;checkedSprayLifecycle=false;
                scenery=road.GetComponent<VoxelDistantScenery>();scenery.enabled=false;
                camera=new GameObject("QA Camera").AddComponent<Camera>();camera.transform.SetParent(root.transform);camera.enabled=false;
                camera.farClipPlane=1000;camera.fieldOfView=58;camera.aspect=16f/9;
                ValidatePreparedOpening();
                VoxelTropicalPreview.Call(road,"UpdateContinuousGroundPosition");
                terrain=road.GetComponentsInChildren<VoxelLandscapeMesh>().Select(m=>m.Mesh).ToArray();
                VoxelTropicalPreview.Check(terrain.Length==5,"Expected exactly five reusable landscape meshes.");
                frame=phase=maxTrees=maxCache=maxLandmarks=0;lastFrame=-1;began=Time.realtimeSinceStartup;
                maxScenic=maxDetails=0;streamedScenic.Clear();
                EditorApplication.update+=Tick;
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static void Tick()
        {
            if(!Application.isPlaying||EditorApplication.isPaused||lastFrame==Time.frameCount)return;
            lastFrame=Time.frameCount;
            try
            {
                VoxelTropicalPreview.Check(Time.realtimeSinceStartup-began<90,"Live validation timed out.");
                if(phase==0)
                {
                    if(frame%35==0)
                    {
                        if(car.TargetLaneOffset<=-road.roadWidth/road.laneCount)laneDirection=1;
                        if(car.TargetLaneOffset>=road.roadWidth/road.laneCount)laneDirection=-1;
                        car.RequestLaneChangeDirection(laneDirection);
                    }
                    VoxelTropicalPreview.Call(car,"AdvanceLaneChange",1f/30);
                    VoxelTropicalPreview.Call(car,"ApplyTrackPose");
                    int lane=Mathf.RoundToInt(car.CurrentLaneOffset/(road.roadWidth/road.laneCount)+(road.laneCount-1)*.5f);
                    lanesSeen|=1<<Mathf.Clamp(lane,0,road.laneCount-1);
                    var pose=road.Evaluate(car.TrackDistance);
                    camera.transform.position=car.transform.position+pose.rotation*new Vector3(-8.5f,11,-11);
                    camera.transform.LookAt(car.transform.position+pose.forward*14);
                    scenery.Prepare(camera);
                    if(!checkedSprayLifecycle&&root.GetComponentsInChildren<VoxelWaterfallEffects>().Any())
                    {
                        var effect=root.GetComponentsInChildren<VoxelWaterfallEffects>()
                            .OrderBy(e=>(e.transform.position-camera.transform.position).sqrMagnitude).First();
                        var savedPosition=camera.transform.position;
                        camera.transform.position=effect.spray.transform.position+Vector3.up*10;
                        effect.RefreshVisibility(camera);effect.spray.Simulate(1,true,false,true);
                        VoxelTropicalPreview.Check(effect.spray.particleCount>0&&effect.spray.particleCount<=64,"Near waterfall spray did not emit within its cap.");
                        effect.enabled=false;
                        VoxelTropicalPreview.Check(effect.spray.particleCount==0,"Native OnDisable did not clear spray.");
                        effect.enabled=true;
                        camera.transform.position=effect.transform.position+Vector3.up*400;
                        effect.RefreshVisibility(camera);
                        VoxelTropicalPreview.Check(!effect.spray.isPlaying&&effect.spray.particleCount==0,"Distant waterfall retained spray.");
                        camera.transform.position=savedPosition;checkedSprayLifecycle=true;
                    }
                    if(frame%10==0)
                    {
                        VoxelTropicalRoadAppearanceValidation.CheckRoad(road);
                        int count=scenery.CachedForestTreeCount;
                        int landmarks=road.GetComponent<VoxelRoadLandscape>().ActiveLandmarks;
                        var landscapeDetails=road.GetComponent<VoxelRoadLandscape>();
                        maxScenic=Mathf.Max(maxScenic,landscapeDetails.ActiveScenicLandmarks);
                        VoxelTropicalPreview.Check(landscapeDetails.ActiveScenicLandmarks<=Mathf.CeilToInt(2400/road.trackDefinition.landscape.ScenicCellLength)+2,"Unbounded scenic landmark cache.");
                        var scenic=VoxelTropicalPreview.Field<Dictionary<int,GameObject>>(landscapeDetails,"scenicInstances");
                        foreach(var pair in scenic)streamedScenic.Add(pair.Value);
                        maxTrees=Mathf.Max(maxTrees,count);maxCache=Mathf.Max(maxCache,scenery.CachedPropCount);maxLandmarks=Mathf.Max(maxLandmarks,landmarks);
                        VoxelTropicalPreview.Check(count>0&&count<9000&&landmarks<=VoxelTropicalRouteValidation.FeatureLimit(road.trackDefinition.landscape),"Unbounded or absent forest/feature streaming.");
                        VoxelTropicalPreview.Check(scenery.ForestDrawCallCount<=24&&(frame<30||scenery.VisibleForestCanopyCount>0),"Forest LOD batching or distant canopy failed.");
                        foreach(var mesh in road.GetComponentsInChildren<VoxelLandscapeMesh>())
                            VoxelTropicalPreview.Check(terrain.Contains(mesh.Mesh),"Streaming replaced an owned terrain mesh.");
                        foreach(var cover in road.GetComponentsInChildren<VoxelDesertGroundCover>())
                        {
                            var mesh=cover.GetComponent<MeshFilter>().sharedMesh;
                            maxDetails=Mathf.Max(maxDetails,cover.DetailCount);
                            VoxelTropicalPreview.Check(cover.ClumpCount<=road.trackDefinition.scenerySet.groundCover.clumpsPerSegment&&cover.GetComponentsInChildren<Renderer>().Length==1,"Ground details exceeded the existing placement/renderer cap.");
                            VoxelTropicalPreview.Check(mesh.vertexCount<=65535||mesh.indexFormat==UnityEngine.Rendering.IndexFormat.UInt32,"Dense foliage index overflow.");
                        }
                        foreach(var instance in road.GetComponentsInChildren<VoxelSceneryInstance>())
                            VoxelTropicalPreview.Check(!instance.GetComponent<MeshRenderer>().enabled,"A tropical tree bypassed instancing.");
                    }
                    if(++frame<StreamingFrames){trackDistanceField.SetValue(car,frame*12f);return;}
                    VoxelTropicalPreview.Check(car.TrackDistance>2700,"Route did not cross multiple independently composed sections.");
                    VoxelTropicalPreview.Check(lanesSeen==(1<<road.laneCount)-1,"Moving visibility checks did not visit every lane.");
                    VoxelTropicalPreview.Check(checkedSprayLifecycle,"Live spray lifecycle check did not run.");
                    if(road.trackDefinition.landscape.scenicLandmarks)VoxelTropicalPreview.Check(maxScenic>0,"Live scenic landmarks never streamed.");
                    if(road.trackDefinition.landscape.groundDetails)VoxelTropicalPreview.Check(maxDetails>0,"Live ground details never streamed.");
                    var landscape=road.GetComponent<VoxelRoadLandscape>();
                    for(int i=0;i<20;i++)landscape.Refresh(road,road.trackDefinition.landscape);
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    for(int i=0;i<1000;i++)landscape.Refresh(road,road.trackDefinition.landscape);
                    cachedAllocation=GC.GetAllocatedBytesForCurrentThread()-before;
                    VoxelTropicalPreview.Check(cachedAllocation==0,"Cached landscape refresh allocated managed memory.");
                    for(int i=0;i<sources.Length;i++)VoxelTropicalPreview.Check(sourceJson[i]==EditorJsonUtility.ToJson(sources[i]),"Live QA changed an authored asset.");
                    Object.Destroy(root);root=null;phase=1;
                }
                else if(terrain.All(m=>m==null)&&streamedScenic.All(m=>m==null))
                    Finish($"PASS (Play Mode): {(StreamingFrames-1)*12:N0}m of real Update-driven road recycling with the car's lane-change controller visiting every lane; variable coastal intervals and independent right-side features; countdown bend integration and prepared-opening forest cache reuse without rebuilding; full-height forest LODs use instancing and bounded batches; dense undergrowth uses 32-bit indices when required; five terrain meshes and all tracked scenic instances released after deferred destruction. Ground details stay within existing section placement/renderer caps (maximum {maxDetails} details in a section). Maximum cached scenic landmarks {maxScenic}. Waterfall spray emits near the camera within its 64-particle cap, clears through native OnDisable, and remains stopped at distance. Maximum cached forest trees {maxTrees}, cached distant props {maxCache}, features {maxLandmarks}. Cached landscape refresh: {cachedAllocation} managed bytes over 1,000 calls. Source assets, material caches, RNG, clock and editor scene retained. This is editor validation, not phone CPU/GPU profiling.");
            }
            catch(Exception e){Finish("FAIL: "+e);}
        }
        private static void ValidatePreparedOpening()
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var prepared=typeof(VoxelDistantScenery).GetProperty("IsOpeningSceneryPrepared",flags);
            for(int i=0;i<240&&!(bool)prepared.GetValue(scenery);i++)scenery.Prepare(camera);
            VoxelTropicalPreview.Check((bool)prepared.GetValue(scenery),"Tropical opening did not finish its visible preparation.");
            int generation=VoxelTropicalPreview.Field<int>(scenery,"forestGeneration");
            var cells=VoxelTropicalPreview.Field<System.Collections.IDictionary>(scenery,"forestCells").Values.Cast<object>().ToArray();
            int trees=scenery.CachedForestTreeCount;
            VoxelTropicalPreview.Check(trees>0&&cells.Length>0,"Prepared-opening test did not populate the tropical forest.");
            for(int i=0;i<=10;i++)VoxelTropicalPreview.Call(road,"BlendOpeningTurns",i/10f);
            scenery.Prepare(camera);
            VoxelTropicalPreview.Check((bool)typeof(VoxelDistantScenery).GetProperty("IsOpeningSceneryReady",flags).GetValue(scenery),
                "Committing the prepared tropical opening queued more scenery work.");
            VoxelTropicalPreview.Check(generation==VoxelTropicalPreview.Field<int>(scenery,"forestGeneration")&&trees==scenery.CachedForestTreeCount&&
                cells.SequenceEqual(VoxelTropicalPreview.Field<System.Collections.IDictionary>(scenery,"forestCells").Values.Cast<object>()),
                "Committing the opening rebuilt prepared forest cells.");
            notes.Add("Prepared opening reused every tropical forest cell without another build.");
        }
        private static void Finish(string report)
        {
            Directory.CreateDirectory(VoxelTropicalPreview.Output);File.WriteAllText(VoxelTropicalPreview.Output+"PlayValidation.txt",report);
            EditorApplication.update-=Tick;if(root!=null)Object.Destroy(root);
            if(materialFields!=null&&savedMaterials!=null)
            {
                var generated=materialFields.Select(f=>f.GetValue(null)as Material).Where(m=>m!=null&&!knownMaterials.Contains(m)&&!EditorUtility.IsPersistent(m)).Distinct().ToArray();
                for(int i=0;i<materialFields.Length;i++)materialFields[i].SetValue(null,savedMaterials[i]);
                foreach(var m in generated)Object.Destroy(m);
            }
            Time.timeScale=savedScale;Application.runInBackground=savedBackground;UnityEngine.Random.state=random;
            Debug.Log(report);EditorApplication.isPlaying=false;
        }
    }
}
