using System;
using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class VoxelLandscapeProfile
    {
        [Header("Scenery Integration")]
        public bool integratedScenery;
        [Min(1)] public float featureFringeWidth=8;
        [Min(8)] public float undergrowthPatchSize=34;
        [Range(0,1)] public float undergrowthPatchStrength=.85f;

        public float UndergrowthDensity(Vector3 position)
        {
            if(!integratedScenery)return 1;
            float size=Mathf.Max(8,undergrowthPatchSize);
            float noise=Mathf.PerlinNoise(position.x/size+scenerySeed*.0031f,position.z/size+37.1f)*.7f+
                Mathf.PerlinNoise(position.x/(size*2.7f)-19.4f,position.z/(size*2.7f)+scenerySeed*.007f)*.3f;
            float patches=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.68f,noise));
            return Mathf.Lerp(1,Mathf.Lerp(.08f,1,patches),undergrowthPatchStrength);
        }

        // Sample in each feature's real frame, including road bends and the prepared opening.
        // Both the combined near cover and instanced distant/opening vegetation use this predicate.
        public bool AllowsFeatureVegetation(Vector3 position,float radius,float distance,
            Func<float,VoxelTrackPose> evaluate,bool lowCover)
        {
            if(!integratedScenery)return true;
            float density=1;
            for(int kind=0;kind<(variableRoute?2:1);kind++)
            {
                float spacing=variableRoute?(kind==0?WaterfallCellLength:RightCellLength):Mathf.Max(600,repeatDistance);
                int cell=Mathf.FloorToInt(distance/spacing);
                // Horizontal terrain samples have a lateral-dependent arc offset on bends. Include
                // the complete footprint and a generous projection margin when selecting candidates.
                int reach=Mathf.CeilToInt((MaximumFeatureHalfLength+180+radius)/spacing)+1;
                for(int i=Mathf.Max(0,cell-reach);i<=cell+reach;i++)
                {
                    if(!TryGetFeature(i*2+kind,out var feature)||Mathf.Abs(feature.distance-distance)>MaximumFeatureHalfLength+180+radius)continue;
                    var pose=evaluate(feature.distance);
                    var delta=position-pose.position-pose.right*feature.offset;
                    float x=Vector3.Dot(delta,pose.right)/feature.scale.x;
                    float z=Vector3.Dot(delta,pose.forward)/feature.scale.z;
                    float clearance=radius/Mathf.Min(feature.scale.x,feature.scale.z);
                    float outside;
                    if(feature.kind==VoxelLandscapeFeatureKind.Cliff)
                    {
                        float envelope=Mathf.Pow(Mathf.Clamp01(Mathf.Cos(Mathf.Clamp(z,-60,60)*Mathf.PI/120)),.85f);
                        outside=Mathf.Max(Mathf.Max(-14*envelope-4-x,x-(60*envelope+4)),Mathf.Abs(z)-61);
                    }
                    else
                    {
                        float rock=Mathf.Max(Mathf.Max(-18-x,x-72),Mathf.Abs(z)-42);
                        float pool=(new Vector2((x+18)/10,z/16).magnitude-1)*10;
                        outside=Mathf.Min(rock,pool);
                        if(!lowCover)
                        {
                            // Protect a rounded view corridor; low plants can still carpet its ground.
                            float vista=(new Vector2((x+20)/20,z/32).magnitude-1)*20;
                            outside=Mathf.Min(outside,vista);
                        }
                    }
                    if(outside<=clearance)return false;
                    float fringe=Mathf.Max(1,featureFringeWidth)*(lowCover?.4f:1);
                    float noise=(Mathf.PerlinNoise(x*.11f+scenerySeed*.013f,z*.11f+13.7f)-.5f)*fringe*.8f;
                    float feather=Mathf.SmoothStep(0,1,Mathf.Clamp01((outside-clearance+noise)/fringe));
                    density=Mathf.Min(density,feather);
                }
            }
            return density>=1||PlacementValue(position)<density;
        }

        private float PlacementValue(Vector3 position)
        {
            uint bits=unchecked((uint)Mathf.FloorToInt(position.x*10)*0x9e3779b9u^
                (uint)Mathf.FloorToInt(position.z*10)*0x85ebca6bu^(uint)scenerySeed);
            bits=unchecked((bits^(bits>>16))*0x7feb352du);
            bits=unchecked((bits^(bits>>15))*0x846ca68bu);bits^=bits>>16;
            return (bits&0x00ffffffu)/16777215f;
        }
    }
}
