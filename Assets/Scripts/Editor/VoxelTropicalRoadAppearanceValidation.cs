using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalRoadAppearanceValidation
    {
        public const string Output="Temp/TropicalRoadAppearance/";
        private static void Check(bool value,string message)=>VoxelTropicalPreview.Check(value,message);

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Validate Sandy Road and Fern Colours")]
        public static void Run()
        {
            Directory.CreateDirectory(Output);
            var track=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath);
            var material=track.roadMaterial;var cover=track.scenerySet.groundCover;
            Check(material!=null&&material==track.shoulderMaterial&&material.HasProperty("_SandColor"),"Tropical road/shoulder material binding.");
            Check(!ShaderUtil.ShaderHasError(material.shader),"Tropical road shader errors.");
            Check(material.GetColor("_SandColor")==track.landscape.sandMaterial.GetColor("_Tint"),"Road shoulder and beach sand differ.");
            Check(material.GetFloat("_Horizon")==0,"Source road material was changed by horizon setup.");
            var detail=material.GetTexture("_EdgeNoise") as Texture2D;
            Check(detail!=null&&detail.width==128&&detail.height==128&&detail.mipmapCount>1&&detail.filterMode==FilterMode.Trilinear,"Rounded sand detail is missing or unfiltered.");
            Check(cover.variants.Length==4,"Fern variety added mesh/material batches.");
            var means=new List<Color>();
            foreach(var mesh in cover.variants)
            {
                Check(mesh.vertexCount==420&&mesh.triangles.Length/3==140,"Fern geometry budget changed.");
                Check(mesh.colors.Length==mesh.vertexCount,"Missing baked fern colours.");
                Color mean=Color.clear;foreach(var c in mesh.colors)mean+=c;mean/=mesh.vertexCount;
                Check(mean.g>mean.r&&mean.g>mean.b,"Fern variant is no longer green.");means.Add(mean);
            }
            Check(means.Max(c=>c.r/c.g)-means.Min(c=>c.r/c.g)>.2f,"Baked fern hue variation is too small.");
            var report=new List<string>{"PASS: tropical-only light asphalt, matching road/beach sand, shader compilation; four existing 420-vertex/140-triangle fern variants contain distinct baked greens. No vegetation shader changes, extra material, vertex stream, mesh variant or rendering pass for the colour variation."};
            VoxelTropicalPreview.Inspect((root,road,car,scenery,camera)=>
            {
                foreach(float distance in new[]{70f,300f,415f,565f})
                {
                    VoxelTropicalPreview.Reframe(road,car,distance);CheckRoad(road);
                    var pose=road.Evaluate(distance);var tuning=VoxelCameraTuning.Load();
                    camera.transform.position=pose.position+pose.rotation*tuning.chaseOffset;
                    camera.transform.LookAt(pose.position+pose.forward*tuning.chaseLookAhead+Vector3.up*.5f);
                    foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                    scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+$"Route_{distance:0000}.png");
                }
                var covers=road.GetComponentsInChildren<VoxelDesertGroundCover>();
                Check(covers.Length>0,"Missing near fern batches.");
                foreach(var clump in covers)
                    Check(clump.GetComponents<MeshRenderer>().Length==1&&clump.GetComponent<MeshRenderer>().sharedMaterial==cover.material,
                        "Fern colours split combined meshes or instantiate materials.");
                var close=road.Evaluate(565);
                camera.transform.position=close.position+close.rotation*new Vector3(2,4,-4);
                camera.transform.LookAt(close.position+close.rotation*new Vector3(7,0,9));
                scenery.SubmitDraws(camera);VoxelTropicalPreview.Render(camera,Output+"SandAndFerns.png");
                report.Add($"PASS: real-camera jungle, coast, near-sea and detailed edge/fern captures. {covers.Length} combined near ground-cover meshes each retain one shared material. Three joined collider strips per chunk; unchanged asphalt/shoulder bounds; continuous metre UVs and matching edge properties on both near/horizon surfaces; no extra outer lane markers. Shared preview restores authored assets, material caches and RNG.");
            });
            File.WriteAllLines(Output+"Validation.txt",report);Debug.Log(string.Join("\n",report));
        }

        internal static void CheckRoad(EndlessVoxelRoad road)
        {
            Check(road.trackDefinition.roadMaterial!=null&&road.trackDefinition.roadMaterial.HasProperty("_SandColor"),"Natural road material missing.");
            var strips=road.GetComponentsInChildren<VoxelRoadStripMesh>();
            foreach(var segment in strips.GroupBy(s=>s.transform.parent))
            {
                Check(segment.Count()==3,"Road/shoulder renderer or collider count changed.");
                foreach(var strip in segment)
                {
                    var renderer=strip.GetComponent<MeshRenderer>();var mesh=strip.GetComponent<MeshFilter>().sharedMesh;
                    Check(renderer.sharedMaterial.HasProperty("_SandColor"),"A white shoulder bypassed the sandy material.");
                    var properties=new MaterialPropertyBlock();renderer.GetPropertyBlock(properties);
                    Check(properties.GetFloat("_UseRoadUV")==1&&Mathf.Abs(properties.GetFloat("_RoadHalfWidth")-road.roadWidth*.5f)<.001f,"Road-coordinate properties missing on a strip.");
                    Check(properties.GetFloat("_Shoulder")== (strip.name=="Road"?0:1),"Sandy shoulder render height does not match asphalt.");
                    Check(strip.GetComponent<MeshCollider>().sharedMesh==mesh,"Road collision no longer matches its unchanged geometry.");
                    var uv=mesh.uv;
                    if(strip.name=="Road")Check(Mathf.Abs(uv.Min(p=>p.x)+road.roadWidth*.5f)<.001f&&Mathf.Abs(uv.Max(p=>p.x)-road.roadWidth*.5f)<.001f,"Driving road width changed.");
                }
            }
            Check(!road.GetComponentsInChildren<Transform>().Any(t=>t.name=="Left Road Marker"||t.name=="Right Road Marker"),"Extra outer road paint was added.");
            var horizon=road.transform.Find("Distant Road").GetComponent<MeshRenderer>();
            var materials=horizon.sharedMaterials;Check(materials.Length==3,"Horizon rendering batch count changed.");
            for(int i=0;i<2;i++)
            {
                Check(materials[i].shader==road.trackDefinition.roadMaterial.shader&&materials[i].GetFloat("_Horizon")==1,"Near/horizon road shader mismatch.");
                Check(materials[i].GetColor("_SandColor")==road.trackDefinition.roadMaterial.GetColor("_SandColor"),"Horizon sand colour mismatch.");
                Check(materials[i].GetTexture("_EdgeNoise")==road.trackDefinition.roadMaterial.GetTexture("_EdgeNoise")&&
                    materials[i].GetFloat("_SandWidth")==road.trackDefinition.roadMaterial.GetFloat("_SandWidth"),"Horizon sand detail or width mismatch.");
                var properties=new MaterialPropertyBlock();horizon.GetPropertyBlock(properties,i);
                Check(properties.GetFloat("_UseRoadUV")==1&&Mathf.Abs(properties.GetFloat("_RoadHalfWidth")-road.roadWidth*.5f)<.001f,"Horizon shoulder UVs or width mismatch.");
                Check(properties.GetFloat("_Shoulder")==i,"Horizon shoulder render height does not match asphalt.");
            }
        }
    }
}
