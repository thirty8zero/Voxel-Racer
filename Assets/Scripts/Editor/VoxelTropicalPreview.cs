using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalPreview
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public const string Output = "Temp/TropicalParadise/";
        internal static T Field<T>(object owner,string name) => (T)owner.GetType().GetField(name,Private).GetValue(owner);
        internal static object Call(object owner,string name,params object[] args) => owner.GetType().GetMethod(name,Private).Invoke(owner,args);
        internal static void Check(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Render and Validate Prototype")]
        public static void Run()=>Inspect(null);

        internal static void Inspect(Action<GameObject,EndlessVoxelRoad,VoxelCarController,VoxelDistantScenery,Camera> inspect)
        {
            Check(!Application.isPlaying,"Render in Edit Mode."); Directory.CreateDirectory(Output);
            var source=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath);
            Check(source!=null,"Build Tropical Paradise 1 first.");
            var original=Resources.Load<VoxelTrackDefinition>("Tracks/Track01");
            var authored=new Object[]{source,source.roadTuning,source.obstacleCarTuning,source.missionTuning,source.landscape,source.scenerySet,
                source.scenerySet.groundCover,original,original.roadTuning,original.obstacleCarTuning,original.missionTuning};
            var snapshots=authored.Select(o=>EditorJsonUtility.ToJson(o)).ToArray();
            Check(source.displayName=="Tropical Paradise 1" && source.missionTuning.displayName==source.displayName,"Track/mission naming.");
            Check(source.missionTuning!=original.missionTuning && source.roadTuning!=original.roadTuning && source.obstacleCarTuning!=original.obstacleCarTuning,"Copied tuning isolation.");
            Check(AssetDatabase.GetAssetPath(source.roadTuning)==VoxelTropicalBuilder.TrackPath &&
                AssetDatabase.GetAssetPath(source.obstacleCarTuning)==VoxelTropicalBuilder.TrackPath,"Copied embedded tunings.");
            Check(VoxelTrackSequence.Load().tracks.Count(t=>t==source)==1,"Campaign entry must exist once.");
            foreach(string name in new[]{"Voxel Racer/Tropical Surface","Voxel Racer/Tropical Vegetation"})
                Check(Shader.Find(name)!=null && !ShaderUtil.ShaderHasError(Shader.Find(name)),"Shader errors: "+name);
            foreach(var entry in source.scenerySet.entries)
            {
                Check(entry.prefab.GetComponentsInChildren<Collider>(true).Length==0,"Decorative tree collider.");
                Check(entry.prefab.GetComponentsInChildren<MeshRenderer>(true).Length==1,"Tree must use one combined renderer.");
                Check(entry.prefab.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3<1800,"Tree mesh triangle budget.");
            }
            var active=SceneManager.GetActiveScene(); var random=UnityEngine.Random.state;
            var materialFields=typeof(VoxelRacerBootstrap).GetFields(BindingFlags.NonPublic|BindingFlags.Static).Where(f=>f.FieldType==typeof(Material)).ToArray();
            var savedMaterials=materialFields.Select(f=>f.GetValue(null)).ToArray();
            var knownMaterials=new HashSet<Material>(Resources.FindObjectsOfTypeAll<Material>());
            var lights=Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l=>l.enabled).ToArray();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene); foreach(var light in lights)light.enabled=false;
                typeof(VoxelRacerBootstrap).GetMethod("PrepareTrackMaterials",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{source});
                var root=new GameObject("Temporary Tropical Paradise Preview");
                CheckOpeningChunkCreation(root.transform,source);
                var roadObject=new GameObject("Tropical Road"); roadObject.transform.SetParent(root.transform);
                var road=roadObject.AddComponent<EndlessVoxelRoad>(); road.enabled=false; road.trackDefinition=source;
                road.SetTuning(source.roadTuning); road.BuildInitialRoad();
                var definition=Resources.Load<VoxelCarDefinition>("Cars/SpyCar2PlayerCar");
                var model=Object.Instantiate(definition.visualPrefab,root.transform);
                var car=model.AddComponent<VoxelCarController>();car.enabled=false;car.SetLaneLayout(road.laneCount,road.roadWidth/road.laneCount);
                car.SetTrack(road,0);road.SetTarget(car.transform);
                var scenery=roadObject.AddComponent<VoxelDistantScenery>();scenery.enabled=false;
                var camera=new GameObject("Tropical Chase Camera").AddComponent<Camera>();camera.transform.SetParent(root.transform);
                camera.enabled=false;camera.clearFlags=CameraClearFlags.Skybox;camera.fieldOfView=58;camera.farClipPlane=1000;
                camera.allowHDR=true;camera.cullingMask=1<<31;camera.aspect=16f/9;
                var lightObject=new GameObject("Tropical Sun");lightObject.transform.SetParent(root.transform);
                var sun=lightObject.AddComponent<Light>();sun.type=LightType.Directional;sun.cullingMask=1<<31;
                VoxelTrackEnvironment.ApplyLighting(sun,source);RenderSettings.sun=sun;
                VoxelTrackEnvironment.ApplyFog(source);RenderSettings.skybox=VoxelTrackEnvironment.ResolveSkybox(source);
                VoxelMobilePostProcessing.Configure(camera);camera.GetUniversalAdditionalCameraData().volumeLayerMask=1<<31;
                var report=new List<string>{"PASS: isolated Edit Mode prototype checks and renders. No target-phone performance claim.",
                    "Independent Track/Mission copies; embedded road/traffic ownership; campaign discovery; shaders compile; combined collider-free tree assets."};
                var tuning=VoxelCameraTuning.Load();
                float[] distances={70,230,350,415,650,810};
                foreach(float d in distances)
                {
                    Reframe(road,car,d);
                    var pose=road.Evaluate(d);camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                    camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                    foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                    foreach(var growth in root.GetComponentsInChildren<VoxelSpawnScaleIn>())growth.Complete();
                    Check(road.transform.Find("Continuous Brown Ground").GetComponent<MeshRenderer>().enabled==false,"Desert ground must not cover the ocean.");
                    Check(road.GetComponent<VoxelRoadLandscape>().ActiveLandmarks<=VoxelTropicalRouteValidation.FeatureLimit(source.landscape),"Feature streaming is unbounded.");
                    Check(road.GetComponent<VoxelRoadLandscape>().TerrainVertexCount<1000,"Terrain budget.");
                    foreach(var instance in road.GetComponentsInChildren<VoxelSceneryInstance>())
                        Check((bool)Call(road,"AllowsLandscapePlacement",instance.transform.position,Mathf.Max(.1f,instance.radius-.08f)),"Near tree overlaps coast or reserved landmark.");
                    scenery.SubmitDraws(camera);
                    report.Add($"Distance {d:0}m: coast {source.landscape.CoastAmount(d):0.00}; full-size forest detail {scenery.VisibleForestDetailCount}, canopy {scenery.VisibleForestCanopyCount}, tree batches {scenery.ForestDrawCallCount}; visible other props {scenery.VisiblePropCount}; visible horizon clumps {scenery.VisibleHorizonClumpCount}; landmarks {road.GetComponent<VoxelRoadLandscape>().ActiveLandmarks}.");
                    Render(camera,Output+$"Route_{d:0000}.png");
                }
                // Rear view exercises the same around-camera scenery cache used at mission end.
                var rear=road.Evaluate(415);Reframe(road,car,415);
                camera.transform.position=rear.position+rear.rotation*new Vector3(-12,9,15);
                camera.transform.LookAt(rear.position-rear.forward*18+Vector3.up*2);
                foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                scenery.SubmitDraws(camera);Render(camera,Output+"RearView.png");
                inspect?.Invoke(root,road,car,scenery,camera);
                // Coast is periodic and gradual; no section seams or sudden land swaps.
                VoxelTropicalRouteValidation.CheckPlan(source.landscape);
                for(float d=0;d<source.landscape.repeatDistance;d+=1)
                {
                    Check(source.landscape.CoastAmount(d)==source.landscape.CoastAmount(d),"Coast determinism.");
                    Check(Mathf.Abs(source.landscape.CoastAmount(d+1)-source.landscape.CoastAmount(d))<.025f,"Abrupt shoreline transition.");
                }
                for(int i=0;i<authored.Length;i++)Check(snapshots[i]==EditorJsonUtility.ToJson(authored[i]),"Preview changed an authored asset: "+authored[i].name);
                report.Add("Gradual repeatable coast plan; matching land/foliage reservations; rear camera; bounded landmarks and reusable terrain. Source assets unchanged; temporary scene, material cache and RNG restored.");
                File.WriteAllLines(Output+"Validation.txt",report);Debug.Log(string.Join("\n",report));
            }
            finally
            {
                var generated=materialFields.Select(f=>f.GetValue(null)as Material).Where(m=>m!=null&&!knownMaterials.Contains(m)&&!EditorUtility.IsPersistent(m)).Distinct().ToArray();
                EditorSceneManager.CloseScene(scene,true);SceneManager.SetActiveScene(active);
                for(int i=0;i<materialFields.Length;i++)materialFields[i].SetValue(null,savedMaterials[i]);
                foreach(var material in generated)Object.DestroyImmediate(material);
                foreach(var light in lights)if(light!=null)light.enabled=true;
                UnityEngine.Random.state=random;
            }
        }

        internal static void Reframe(EndlessVoxelRoad road,VoxelCarController car,float distance)
        {
            road.EnsurePathCovers(distance+road.horizonRoadDistance+100);
            Call(road,"DestroyRoadSegments",true);
            var paths=Field<IList>(road,"pathSegments");var visible=Field<IList>(road,"visibleSegments");visible.Clear();
            int first=Mathf.Max(0,Mathf.FloorToInt((distance+road.segmentLength*1.5f)/road.segmentLength)-3);
            for(int i=first;i<Mathf.Min(paths.Count,first+road.segmentCount+3);i++)
            {
                var data=paths[i];var visual=(Transform)Call(road,"CreateSegmentVisual",data,false);
                data.GetType().GetField("visual").SetValue(data,visual);visible.Add(data);
            }
            car.SetTrack(road,distance);Call(road,"RefreshHorizonRoad");Call(road,"UpdateContinuousGroundPosition");
        }

        private static void CheckOpeningChunkCreation(Transform parent,VoxelTrackDefinition track)
        {
            var go=new GameObject("Temporary mid-countdown chunk QA");go.transform.SetParent(parent,false);
            try
            {
                var road=go.AddComponent<EndlessVoxelRoad>();road.enabled=false;road.trackDefinition=track;road.SetTuning(track.roadTuning);
                Call(road,"BeginStraightOpening");road.BuildInitialRoad();Call(road,"PlanOpeningTurns",0f,150f);Call(road,"BlendOpeningTurns",.5f);
                var paths=Field<IList>(road,"pathSegments");object candidate=null;
                foreach(var item in paths)
                    if(item.GetType().GetField("visual").GetValue(item)==null && Mathf.Abs((float)item.GetType().GetField("turnAngle").GetValue(item))>.01f)
                    {candidate=item;break;}
                Check(candidate!=null,"Countdown fixture needs an unbuilt curved chunk.");
                var visual=(Transform)Call(road,"CreateSegmentVisual",candidate,true);
                Check(visual.GetComponent<VoxelRoadsideInstances>()!=null,"A mid-countdown chunk lost its instanced scenery.");
                Call(road,"BlendOpeningTurns",1f);
            }
            finally{Object.DestroyImmediate(go);}
        }

        internal static void Render(Camera camera,string path)
        {
            var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);var saved=RenderTexture.active;
            try
            {
                camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
                texture.ReadPixels(new Rect(0,0,1600,900),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
            }
            finally { camera.targetTexture=null;RenderTexture.active=saved;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(texture); }
        }
    }
}
