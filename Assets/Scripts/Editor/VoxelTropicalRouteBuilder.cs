using System;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static partial class VoxelTropicalBuilder
    {
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Update Route Composition")]
        public static void UpdateRouteComposition()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Author route composition in Edit Mode.");
            var profile=AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder+"/TropicalLandscape.asset");
            if(profile==null)throw new InvalidOperationException("Build the tropical prototype first.");
            // Reuse the waterfall's rock/foliage palette, without any water, effect or collider.
            var stone=Material("BasaltAndMoss","Voxel Racer/Tropical Surface",Color.white,0);
            var vegetation=Material("TropicalVegetation","Voxel Racer/Tropical Vegetation",Color.white,0);
            var rocks=new Draft();var plants=new Draft();
            var random=new System.Random(4291);
            float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
            Color Stone()=>Color.Lerp(new Color(.17f,.22f,.215f,1),new Color(.38f,.40f,.33f,1),Rand(0,1));
            var rows=new Vector3[25,5];
            for(int row=0;row<25;row++)
            {
                float z=(row-12)*5;
                // Height and width taper into the terrain at both ends, rather than a vertical cut.
                float envelope=Mathf.Pow(Mathf.Clamp01(Mathf.Sin(row*Mathf.PI/24)),.85f);
                float height=envelope*(18+Mathf.Sin(z*.19f)*2.5f);
                rows[row,0]=new Vector3(-14*envelope,-.22f,z);
                rows[row,1]=new Vector3(-12*envelope+Rand(0,1)*envelope,height*.57f,z);
                rows[row,2]=new Vector3(2*envelope,height,z);
                rows[row,3]=new Vector3(29*envelope,height*.76f,z);
                rows[row,4]=new Vector3(60*envelope,-.22f,z);
                if(row==0)continue;
                for(int cross=0;cross<4;cross++)
                {
                    // Front faces look towards the road (-X); upper/back faces close the mass.
                    rocks.Quad(rows[row-1,cross],rows[row,cross],rows[row,cross+1],rows[row-1,cross+1],Stone());
                }
                if(row>2&&row<23&&row%2==0)
                {
                    rocks.Boulder(new Vector3(-12*envelope,1.2f,z),new Vector3(3.4f,2.7f,4.2f),Stone(),row*31);
                    rocks.Boulder(new Vector3(-9*envelope,height*.48f,z+1),new Vector3(4,4,4.5f),Stone(),row*53);
                    plants.Ellipsoid(new Vector3(9*envelope,height+1,z),new Vector3(4.5f,1.8f,3.8f),row%4==0?DarkLeaf:Leaf,6,2);
                    plants.Ellipsoid(new Vector3(40*envelope,height*.4f,z),new Vector3(4,1.8f,3),DarkLeaf,6,2);
                }
            }
            AddFeatureGrounding(rocks,plants,false);
            var root=new GameObject("TropicalRockCliff");
            try
            {
                Child(root,"RockCliff",rocks,stone);Child(root,"CliffPlants",plants,vegetation);
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,Folder+"/TropicalRockCliff.prefab");
                if(profile.cliff==null){profile.cliff=prefab;profile.variableRoute=true;}
            }
            finally{Object.DestroyImmediate(root);}
            EditorUtility.SetDirty(profile);AssetDatabase.SaveAssets();
            Debug.Log("Updated independent seeded coast, jungle, rock and waterfall composition. Existing road, mission, materials and distribution tuning retained; restart the race to regenerate every scenery layer.");
        }
    }
}
