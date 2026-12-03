using System;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static partial class VoxelTropicalBuilder
    {
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Update Sandy Road and Fern Colours")]
        public static void UpdateRoadAppearance()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Update authored scenery in Edit Mode.");
            var track=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(TrackPath);
            if(track==null)throw new InvalidOperationException("Build the tropical prototype first.");
            string path=ResourceFolder+"/TropicalSandyRoad.mat";
            var road=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(road==null)
            {
                var shader=Shader.Find("Voxel Racer/Tropical Sandy Road");
                if(shader==null)throw new InvalidOperationException("Missing tropical road shader.");
                road=new Material(shader){name="Tropical Sandy Road"};
                road.SetColor("_BaseColor",new Color(.50f,.49f,.46f,1));
                road.SetColor("_SandColor",track.landscape.sandMaterial.GetColor("_Tint"));
                road.SetFloat("_EdgeSeed",track.landscape.scenerySeed);
                AssetDatabase.CreateAsset(road,path);
            }
            if(string.IsNullOrEmpty(AssetDatabase.GetAssetPath(road.GetTexture("_EdgeNoise"))))
            {
                road.SetTexture("_EdgeNoise",EnsureSandEdgeNoise());EditorUtility.SetDirty(road);
            }
            track.roadMaterial=road;track.shoulderMaterial=road;
            track.roadColour=road.GetColor("_BaseColor");track.shoulderColour=road.GetColor("_SandColor");
            EditorUtility.SetDirty(track);
            for(int i=0;i<4;i++)SaveMesh("Undergrowth"+i,Undergrowth(i));
            AssetDatabase.SaveAssets();
            Selection.activeObject=track;
            Debug.Log("Updated tropical sandy road and baked fern palette. Track route, scenery distribution, fern geometry and shared desert assets retained.");
        }

        private static Texture2D EnsureSandEdgeNoise()
        {
            string path=ResourceFolder+"/SandEdgeNoise.asset";
            var existing=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(existing!=null)return existing;
            const int size=128;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,true,true)
                {name="Rounded Sand Edge Noise",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=1};
            float TileNoise(float u,float v,float scale,float offset)
            {
                float x=u*scale+offset,y=v*scale+offset*.71f;
                float blendU=Mathf.SmoothStep(0,1,u),blendV=Mathf.SmoothStep(0,1,v);
                return Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(x,y),Mathf.PerlinNoise(x-scale,y),blendU),
                    Mathf.Lerp(Mathf.PerlinNoise(x,y-scale),Mathf.PerlinNoise(x-scale,y-scale),blendU),blendV);
            }
            var pixels=new Color[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float u=x/(float)size,v=y/(float)size;
                float coarse=TileNoise(u,v,15,31)*.65f+TileNoise(u,v,31,83)*.35f;
                float grains=TileNoise(u,v,45,117);
                pixels[y*size+x]=new Color(coarse,grains,0,1);
            }
            texture.SetPixels(pixels);texture.Apply(true,true);AssetDatabase.CreateAsset(texture,path);return texture;
        }
    }
}
