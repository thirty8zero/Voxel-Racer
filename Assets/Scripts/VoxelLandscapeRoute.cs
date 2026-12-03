using UnityEngine;

namespace VoxelRacer
{
    public enum VoxelLandscapeFeatureKind { Waterfall, Cliff, FishingShelter, Ruin }

    public readonly struct VoxelLandscapeFeature
    {
        public readonly int key;
        public readonly VoxelLandscapeFeatureKind kind;
        public readonly GameObject prefab;
        public readonly float distance, offset, backExtent;
        public readonly Vector2 halfSize;
        public readonly Vector3 scale;

        public VoxelLandscapeFeature(int key, VoxelLandscapeFeatureKind kind, GameObject prefab,
            float distance, float offset, Vector2 halfSize, float backExtent, Vector3 scale)
        {
            this.key=key; this.kind=kind; this.prefab=prefab; this.distance=distance; this.offset=offset;
            this.halfSize=halfSize; this.backExtent=backExtent; this.scale=scale;
        }

        public bool Reserves(float along, float lateral, float radius) =>
            Mathf.Abs(along-distance)<halfSize.y+radius &&
            lateral>offset-halfSize.x-radius && lateral<offset+backExtent+radius;
    }

    public sealed partial class VoxelLandscapeProfile
    {
        [Header("Route Composition")]
        [Tooltip("Seeded variable coast and independent right-side features. Disable for the original showcase layout.")]
        public bool variableRoute;
        [Tooltip("Nominal coastal visit spacing. Length and position within each visit vary by seed; cells expand to fit the maximum length plus jungle gaps.")]
        [Min(600)] public float coastSpacing=1200;
        [Tooltip("Total coastal length, including both jungle transitions, in metres.")]
        public Vector2 coastLengthRange=new(340,800);
        [Header("Right Side Composition")]
        public GameObject cliff;
        [Tooltip("Nominal spacing of independently selected rock/jungle sections, in metres.")]
        [Min(300)] public float rightSectionLength=420;
        [Range(0,1)] public float cliffChance=.6f;
        public Vector2 cliffLengthRange=new(100,230);
        [Min(12)] public float cliffOffset=32;
        public Vector2 cliffHalfSize=new(18,70);
        [Min(0)] public float cliffBackExtent=66;
        [Header("Waterfall Spacing")]
        [Range(0,1)] public float waterfallChance=.75f;
        [Min(600)] public float waterfallSpacing=1500;
        [Min(400)] public float minimumWaterfallSeparation=900;
        [Tooltip("Clear longitudinal space between a waterfall footprint and neighbouring rock features.")]
        [Min(30)] public float featureQuietGap=100;

        private float MinimumCoastLength => Mathf.Max(2*Mathf.Max(20,transitionLength)+60,coastLengthRange.x);
        private float MaximumCoastLength => Mathf.Max(MinimumCoastLength,coastLengthRange.y);
        public float CoastCellLength => Mathf.Max(coastSpacing,MaximumCoastLength+240);
        public float RightCellLength => Mathf.Max(300,Mathf.Max(rightSectionLength,MaximumCliffLength+120));
        private float MaximumCliffLength => Mathf.Max(60,Mathf.Max(cliffLengthRange.x,cliffLengthRange.y));
        public float WaterfallCellLength => Mathf.Max(600,Mathf.Max(waterfallSpacing,
            Mathf.Max(minimumWaterfallSeparation,2*landmarkHalfSize.y+featureQuietGap)));
        public float MaximumFeatureHalfLength => Mathf.Max(landmarkHalfSize.y,MaximumCliffLength*.5f);

        // Each bounded cell contains one independently placed interval. No mutable RNG, growing route list,
        // or dependence on which distance the terrain/forest/opening layer happens to query first.
        public void GetCoastInterval(int cell, out Vector2 interval)
        {
            float length=Mathf.Lerp(MinimumCoastLength,MaximumCoastLength,RouteValue(cell,0x189abu));
            float start=cell*CoastCellLength+Mathf.Lerp(120,CoastCellLength-length-120,RouteValue(cell,0xc051u));
            interval=new Vector2(start,start+length);
        }

        public bool TryGetFeature(int key, out VoxelLandscapeFeature feature)
        {
            feature=default;
            if(key<0)return false;
            int cell=key/2;
            if(!variableRoute)
            {
                if((key&1)!=0||landmark==null)return false;
                feature=new VoxelLandscapeFeature(key,VoxelLandscapeFeatureKind.Waterfall,landmark,
                    cell*Mathf.Max(600,repeatDistance)+landmarkDistance,landmarkOffset,landmarkHalfSize,
                    Mathf.Max(landmarkHalfSize.x,landmarkBackExtent),Vector3.one);
                return true;
            }
            if((key&1)==0)
            {
                if(landmark==null||RouteValue(cell,0xfa11u)>=waterfallChance)return false;
                float spacing=WaterfallCellLength;
                float separation=Mathf.Max(minimumWaterfallSeparation,2*landmarkHalfSize.y+featureQuietGap);
                float jitter=Mathf.Min(spacing*.2f,(spacing-separation)*.5f);
                float distance=(cell+.5f)*spacing+(RouteValue(cell,0xd09u)*2-1)*jitter;
                feature=new VoxelLandscapeFeature(key,VoxelLandscapeFeatureKind.Waterfall,landmark,distance,
                    landmarkOffset,landmarkHalfSize,Mathf.Max(landmarkHalfSize.x,landmarkBackExtent),Vector3.one);
                return true;
            }
            if(cliff==null||RouteValue(cell,0xc11ffu)>=cliffChance)return false;
            float centre=(cell+.5f)*RightCellLength+(RouteValue(cell,0x110cu)*2-1)*RightCellLength*.12f;
            float length=Mathf.Lerp(Mathf.Max(60,Mathf.Min(cliffLengthRange.x,MaximumCliffLength)),MaximumCliffLength,RouteValue(cell,0x1e09u));
            float half=length*.5f;
            // Waterfalls reserve a quiet interval on either side, independently of the left coastline.
            int waterfallCell=Mathf.FloorToInt(centre/WaterfallCellLength);
            int neighbours=Mathf.CeilToInt((half+landmarkHalfSize.y+featureQuietGap)/WaterfallCellLength)+1;
            for(int i=Mathf.Max(0,waterfallCell-neighbours);i<=waterfallCell+neighbours;i++)
                if(TryGetFeature(i*2,out var waterfall)&&Mathf.Abs(waterfall.distance-centre)<half+waterfall.halfSize.y+featureQuietGap)
                    return false;
            float width=Mathf.Lerp(.85f,1.1f,RouteValue(cell,0xb04du));
            var scale=new Vector3(width,Mathf.Lerp(.8f,1.15f,RouteValue(cell,0xae19u)),length/Mathf.Max(1,2*cliffHalfSize.y));
            feature=new VoxelLandscapeFeature(key,VoxelLandscapeFeatureKind.Cliff,cliff,centre,cliffOffset,
                new Vector2(cliffHalfSize.x*width,half),Mathf.Max(cliffHalfSize.x,cliffBackExtent)*width,scale);
            return true;
        }

        private bool IsFeatureReserved(float distance,float lateral,float radius)
        {
            if(distance<0||lateral+radius<Mathf.Min(landmarkOffset-landmarkHalfSize.x,cliffOffset-cliffHalfSize.x*1.1f))return false;
            for(int kind=0;kind<2;kind++)
            {
                float spacing=kind==0?WaterfallCellLength:RightCellLength;
                int cell=Mathf.FloorToInt(distance/spacing);
                int neighbours=Mathf.CeilToInt((MaximumFeatureHalfLength+radius)/spacing)+1;
                for(int i=Mathf.Max(0,cell-neighbours);i<=cell+neighbours;i++)
                    if(TryGetFeature(i*2+kind,out var feature)&&feature.Reserves(distance,lateral,radius))return true;
            }
            return false;
        }

        private float RouteValue(int cell,uint salt)
        {
            uint bits=unchecked((uint)cell*0x9e3779b9u^(uint)scenerySeed^salt);
            bits=unchecked((bits^(bits>>16))*0x7feb352du);
            bits=unchecked((bits^(bits>>15))*0x846ca68bu);bits^=bits>>16;
            return (bits&0x00ffffffu)/16777215f;
        }
    }
}
