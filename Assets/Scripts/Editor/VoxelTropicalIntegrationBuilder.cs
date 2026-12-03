using System;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static partial class VoxelTropicalBuilder
    {
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Update Scenery Integration")]
        public static void UpdateSceneryIntegration()
        {
            UpdateSceneryIntegrationAssets();
            var profile=AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder+"/TropicalLandscape.asset");
            profile.integratedScenery=true;EditorUtility.SetDirty(profile);AssetDatabase.SaveAssets();
        }

        private static void UpdateSceneryIntegrationAssets()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Author scenery integration in Edit Mode.");
            var profile=AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder+"/TropicalLandscape.asset");
            if(profile==null)throw new InvalidOperationException("Build the tropical prototype first.");
            UpdateRouteComposition();
            BuildWaterfall(Material("BasaltAndMoss","Voxel Racer/Tropical Surface",Color.white,0),
                Material("Waterfall","Voxel Racer/Tropical Surface",new Color(.26f,.73f,.76f),2),
                Material("ShoreFoam","Voxel Racer/Tropical Foam",new Color(.94f,.99f,.97f),0),
                Material("TropicalVegetation","Voxel Racer/Tropical Vegetation",Color.white,0));
            // Rock skirting remains outside the driving surface at the largest authored width scale.
            profile.cliffHalfSize.x=Mathf.Max(profile.cliffHalfSize.x,23);
            EditorUtility.SetDirty(profile);AssetDatabase.SaveAssets();
            Debug.Log("Integrated tropical rock/pool skirts and seeded, feathered foliage clearings. Existing renderers/materials, fern caps, route seed, road and mission tuning retained. Restart the race for a complete refresh.");
        }

        private static void AddFeatureGrounding(Draft rocks,Draft plants,bool waterfall)
        {
            var random=new System.Random(waterfall?8123:4567);
            float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
            int count=waterfall?12:16;
            for(int i=0;i<count;i++)
            {
                float z=(i+.25f+Rand(0,.5f))/count*(waterfall?78:116)-(waterfall?39:58);
                float envelope=Mathf.Pow(Mathf.Clamp01(Mathf.Cos(z*Mathf.PI/120)),.85f);
                // The pool stays clear; its outer banks get the low fringe instead of its water.
                float x=waterfall?(Mathf.Abs(z)<18?-29.5f:-19.5f+Rand(-1.4f,.3f)):-14*envelope-Rand(2.3f,3.6f);
                var centre=new Vector3(x,-.14f,z);
                float fernSize=Rand(.7f,1.2f);
                for(int blade=0;blade<3;blade++)
                    Blade(plants,centre+Vector3.up*.32f,Quaternion.Euler(0,i*137+blade*120,0)*Vector3.forward,
                        fernSize,.18f,blade%2==0?DarkLeaf:Leaf);
                // Low-poly embedded stones, rather than additional boulder objects or colliders.
                for(int stone=0;stone<2;stone++)
                {
                    var point=centre+new Vector3(Rand(-.6f,.5f),Rand(-.02f,.08f),Rand(-1.6f,1.6f));
                    float size=Rand(.25f,.65f);
                    rocks.Ellipsoid(point,new Vector3(size,size*.5f,size*.8f),new Color(.28f,.32f,.27f,1),5,2);
                }
            }
        }
    }
}
