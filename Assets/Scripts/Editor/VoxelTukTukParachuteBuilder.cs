using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTukTukParachuteBuilder
    {
        public const string SettingsPath="Assets/Resources/EnemyVehicles/TropicalTukTukParachute.asset";
        public const string PrefabPath="Assets/Prefabs/Cars/TropicalTukTukParachute.prefab";
        private const string Art="Assets/Resources/EnemyVehicles/TropicalTukTukArt/";
        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Build or Update Parachute Arrival")]
        public static void Build()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Author parachute in Edit Mode.");
            var olive=Material("Canopy Olive",new Color(.36f,.43f,.18f));
            var tan=Material("Canopy Tan",new Color(.71f,.65f,.38f));
            var rope=Material("Canopy Rope",new Color(.65f,.62f,.47f));
            var trim=AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/EnemyVehicles/JungleRaiderArt/Charcoal Trim.mat");
            string geometry=Art+"ParachuteGeometry.asset";
            var library=AssetDatabase.LoadAssetAtPath<Mesh>(geometry);
            if(library==null){library=new Mesh{name="Parachute Geometry"};AssetDatabase.CreateAsset(library,geometry);}
            var owned=AssetDatabase.LoadAllAssetsAtPath(geometry).OfType<Mesh>().ToDictionary(m=>m.name);
            var vertices=new[]{new List<Vector3>(),new List<Vector3>()};var triangles=new[]{new List<int>(),new List<int>()};
            float Height(float x,float z)=>1.75f-.75f*Mathf.Pow(x/3.2f,2)-.65f*Mathf.Pow(z/2.1f,2);
            Vector3 Point(float x,float z)=>new Vector3(x,Height(x,z),z);
            void Quad(int colour,Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool up)
            {
                int i=vertices[colour].Count;vertices[colour].AddRange(new[]{a,b,c,d});
                bool winding=Vector3.Cross(b-a,c-a).y>=0;
                triangles[colour].AddRange(winding==up?new[]{i,i+1,i+2,i,i+2,i+3}:new[]{i,i+2,i+1,i,i+3,i+2});
            }
            for(int x=0;x<8;x++)for(int z=0;z<6;z++)
            {
                float xa=-3.2f+x*.8f,xb=xa+.8f,za=-2.1f+z*.7f,zb=za+.7f;int colour=x%3==1?1:0;
                var a=Point(xa,za);var b=Point(xb,za);var c=Point(xb,zb);var d=Point(xa,zb);
                Quad(colour,a,b,c,d,true);Quad(colour,a-Vector3.up*.07f,b-Vector3.up*.07f,c-Vector3.up*.07f,d-Vector3.up*.07f,false);
                // A short fabric valance closes the canopy perimeter.
                if(x==0)Quad(colour,a,a-Vector3.up*.28f,d-Vector3.up*.28f,d,true);
                if(x==7)Quad(colour,b,c,c-Vector3.up*.28f,b-Vector3.up*.28f,true);
                if(z==0)Quad(colour,a,b,b-Vector3.up*.28f,a-Vector3.up*.28f,true);
                if(z==5)Quad(colour,d,d-Vector3.up*.28f,c-Vector3.up*.28f,c,true);
            }
            Mesh Save(string name,Mesh generated)
            {
                if(!owned.TryGetValue(name,out var mesh)){mesh=generated;mesh.name=name;AssetDatabase.AddObjectToAsset(mesh,library);}
                else{EditorUtility.CopySerialized(generated,mesh);mesh.name=name;Object.DestroyImmediate(generated);EditorUtility.SetDirty(mesh);}
                return mesh;
            }
            var root=new GameObject("Tuk Tuk Parachute");
            try
            {
                var rig=root.AddComponent<VoxelParachuteRig>();rig.ropeMaterial=rope;
                for(int i=0;i<2;i++)
                {
                    var mesh=new Mesh();mesh.SetVertices(vertices[i]);mesh.SetTriangles(triangles[i],0);mesh.RecalculateNormals();mesh.RecalculateBounds();
                    Part(root.transform,i==0?"Olive canopy panels":"Tan canopy panels",Save("Canopy panels "+i,mesh),i==0?olive:tan);
                }
                // Stitching follows the actual cloth surface. Combine into one static mesh.
                var seamPieces=new List<CombineInstance>();var cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                void Seam(Vector3 a,Vector3 b)
                {seamPieces.Add(new CombineInstance{mesh=cube,transform=Matrix4x4.TRS((a+b)*.5f,Quaternion.FromToRotation(Vector3.up,b-a),new Vector3(.035f,Vector3.Distance(a,b),.035f))});}
                for(int x=0;x<=8;x++)for(int z=0;z<6;z++)Seam(Point(-3.2f+x*.8f,-2.1f+z*.7f)+Vector3.up*.025f,Point(-3.2f+x*.8f,-2.1f+(z+1)*.7f)+Vector3.up*.025f);
                var seams=new Mesh();seams.CombineMeshes(seamPieces.ToArray(),true,true);Part(root.transform,"Canopy stitched ribs",Save("Canopy stitching",seams),trim);
                rig.attachments=new Transform[4];rig.ropes=new Transform[4];
                for(int i=0;i<4;i++)
                {
                    float x=(i%2==0?-1:1)*2.8f,z=(i<2?1:-1)*1.8f;
                    var anchor=new GameObject("Suspension attachment "+i).transform;anchor.SetParent(root.transform,false);anchor.localPosition=Point(x,z)-Vector3.up*.1f;rig.attachments[i]=anchor;
                    var line=Part(root.transform,"Cuttable rope "+i,cube,rope);line.localScale=new Vector3(.035f,3,.035f);line.localPosition=anchor.localPosition-Vector3.up*1.5f;rig.ropes[i]=line;
                }
                PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
            }
            finally{Object.DestroyImmediate(root);}
            var settings=AssetDatabase.LoadAssetAtPath<VoxelParachuteArrivalTuning>(SettingsPath);
            if(settings==null){settings=ScriptableObject.CreateInstance<VoxelParachuteArrivalTuning>();AssetDatabase.CreateAsset(settings,SettingsPath);}
            settings.parachutePrefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);EditorUtility.SetDirty(settings);AssetDatabase.SaveAssetIfDirty(settings);
            var vehicle=AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(VoxelTropicalTukTukBuilder.TuningPath);
            if(vehicle!=null&&vehicle.parachuteArrival==null){vehicle.parachuteArrival=settings;EditorUtility.SetDirty(vehicle);AssetDatabase.SaveAssetIfDirty(vehicle);}
            AssetDatabase.SaveAssetIfDirty(library);AssetDatabase.SaveAssets();
            Debug.Log("Built saved Tuk Tuk parachute and four suspension ropes; connected independent editable arrival tuning. Existing arrival settings preserved.");
        }
        public static void Ensure(VoxelEnemyVehicleTuning vehicle)
        {
            var settings=AssetDatabase.LoadAssetAtPath<VoxelParachuteArrivalTuning>(SettingsPath);
            if(settings==null||settings.parachutePrefab==null){Build();settings=AssetDatabase.LoadAssetAtPath<VoxelParachuteArrivalTuning>(SettingsPath);}
            if(vehicle.parachuteArrival==null){vehicle.parachuteArrival=settings;EditorUtility.SetDirty(vehicle);}
        }
        private static Transform Part(Transform parent,string name,Mesh mesh,Material material)
        {var t=new GameObject(name).transform;t.SetParent(parent,false);t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;return t;}
        private static Material Material(string name,Color colour)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(Art+name+".mat");if(material!=null)return material;
            material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Tuk Tuk "+name,color=colour,enableInstancing=true};
            material.SetFloat("_Smoothness",.12f);material.SetFloat("_Cull",0);AssetDatabase.CreateAsset(material,Art+name+".mat");return material;
        }
    }
}
