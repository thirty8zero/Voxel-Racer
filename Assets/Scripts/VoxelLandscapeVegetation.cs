using UnityEngine;

namespace VoxelRacer
{
    public readonly struct VoxelVegetationRegion
    {
        public readonly Vector4 mix;
        public readonly float treeDensity, middleDensity;
        public VoxelVegetationRegion(Vector4 mix,float trees,float middle)
        {this.mix=mix;treeDensity=trees;middleDensity=middle;}
    }

    public sealed partial class VoxelLandscapeProfile
    {
        [Header("Regional Vegetation")]
        public bool regionalVegetation;
        [Min(100),InspectorName("Region Length (m)"),Tooltip("Typical length of a jungle/banana-grove/clearing patch along each side of the road.")]
        public float vegetationRegionLength=260;
        [Min(20),InspectorName("Transition Length (m)")] public float vegetationTransitionLength=65;
        [Range(0,1)] public float bananaGroveChance=.3f;
        [Range(0,1)] public float clearingChance=.2f;
        [Range(.05f,1)] public float clearingTreeDensity=.22f;
        [Range(0,1)] public float vegetationClustering=.65f;
        [Min(8),InspectorName("Cluster Size (m)")] public float vegetationClusterSize=32;
        [Header("Middle Layer Vegetation")]
        [Range(0,60),Tooltip("Separate plant budget per road section, shared across both sides. Does not replace tall trees.")]
        public int middlePlantsPerSection=24;
        [Min(0),InspectorName("Road Clearance (m)")] public float middlePlantRoadClearance=2;
        [Min(80),InspectorName("Draw Distance (m)")] public float middlePlantDistance=190;

        /// <summary>Pure road-coordinate recipe, shared by detailed and distant forest placement.</summary>
        public VoxelVegetationRegion VegetationRegion(float distance,float lateral)
        {
            if(!regionalVegetation)return new VoxelVegetationRegion(new Vector4(0,1,0,0),1,1);
            float span=Mathf.Max(100,vegetationRegionLength),x=Mathf.Max(0,distance)/span;
            int cell=Mathf.FloorToInt(x);bool right=lateral>=0;
            uint salt=right?0x21a5u:0x91c7u;
            float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1-Mathf.Clamp(vegetationTransitionLength/span,.05f,.49f),1,x-cell));
            float Grove(int index)=>RouteValue(index,salt)<bananaGroveChance?1:0;
            float Clearing(int index)=>RouteValue(index,salt^0xb83au)<clearingChance?1:0;
            float grove=Mathf.Lerp(Grove(cell),Grove(cell+1),blend);
            float clearing=Mathf.Lerp(Clearing(cell),Clearing(cell+1),blend);
            float coast=CoastAmount(distance)*(right?.72f:1);
            float rock=0;
            if(right)
            {
                int featureCell=Mathf.FloorToInt(Mathf.Max(0,distance)/RightCellLength);
                for(int i=Mathf.Max(0,featureCell-1);i<=featureCell+1;i++)
                    if(TryGetFeature(i*2+1,out var feature)&&feature.kind==VoxelLandscapeFeatureKind.Cliff)
                    {
                        float fringe=Mathf.Max(20,vegetationTransitionLength);
                        rock=Mathf.Max(rock,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(feature.halfSize.y,feature.halfSize.y+fringe,Mathf.Abs(distance-feature.distance))));
                    }
            }
            Vector4 mix=Vector4.Lerp(new Vector4(0,1,0,0),new Vector4(0,0,1,0),grove);
            mix=Vector4.Lerp(mix,new Vector4(1,0,0,0),coast);
            mix=Vector4.Lerp(mix,new Vector4(0,0,0,1),rock);
            float opening=Mathf.Lerp(1,Mathf.Clamp01(clearingTreeDensity),clearing);
            return new VoxelVegetationRegion(mix,opening*Mathf.Lerp(1,.72f,coast)*Mathf.Lerp(1,.58f,rock),
                Mathf.Lerp(1,.35f,clearing)*Mathf.Lerp(1,.75f,rock));
        }
        public float VegetationClumpDensity(float distance,float lateral)
        {
            if(!regionalVegetation)return 1;
            float size=Mathf.Max(8,vegetationClusterSize);
            float noise=Mathf.PerlinNoise(distance/size+scenerySeed*.0031f,lateral/size+19.73f);
            float clumps=Mathf.Lerp(.12f,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.28f,.65f,noise)));
            return Mathf.Lerp(1,clumps,vegetationClustering);
        }
    }
}
