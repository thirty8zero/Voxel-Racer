Shader "Voxel Racer/Tropical Sandy Road"
{
    Properties
    {
        [MainColor] _BaseColor("Asphalt Colour",Color)=(.50,.49,.46,1)
        _SandColor("Sand Colour",Color)=(.73,.67,.44,1)
        _Variation("Asphalt Patch Contrast",Range(0,.35))=.08
        _PatchSize("Patch Width / Length (m)",Vector)=(.65,7,0,0)
        _EdgeWaviness("Edge Waviness (m)",Range(0,.3))=.12
        _EdgeDetail("Sandy Edge Detail (m)",Range(0,.3))=.16
        _SandWidth("Sandy Shoulder Width (m)",Range(.35,1))=.60
        [NoScaleOffset] _EdgeNoise("Rounded Sand Detail",2D)="gray"{}
        _EdgeSeed("Edge Seed",Float)=92417
        [Toggle] _OuterEdgeClip("Natural Outer Sand Edge",Float)=1
        [HideInInspector] _RoadHalfWidth("Road Half Width",Float)=6
        [HideInInspector] _UseRoadUV("Sampled Road Coordinates",Float)=1
        [HideInInspector] _Shoulder("Shoulder Surface",Float)=0
        [HideInInspector] _Horizon("Horizon",Float)=0
        [HideInInspector] _HorizonFadeStart("Horizon Fade Start",Float)=470
        [HideInInspector] _HorizonFadeEnd("Horizon Fade End",Float)=715
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor,_SandColor;
            float4 _PatchSize;
            float _Variation,_EdgeWaviness,_EdgeDetail,_EdgeSeed,_RoadHalfWidth,_UseRoadUV;
            float _Horizon,_HorizonFadeStart,_HorizonFadeEnd,_OuterEdgeClip,_SandWidth,_Shoulder;
        CBUFFER_END
        TEXTURE2D(_EdgeNoise); SAMPLER(sampler_EdgeNoise);
        float Hash(float2 p)
        {
            p=frac(p*float2(123.34,456.21));p+=dot(p,p+45.32);return frac(p.x*p.y);
        }
        half2 SandNoise(float2 road,float phase)
        {
            // Isotropic, rotated, filtered detail avoids the old rectangular streaks.
            float2 p=float2(road.x*.8+road.y*.6,-road.x*.6+road.y*.8);
            return SAMPLE_TEXTURE2D(_EdgeNoise,sampler_EdgeNoise,p*.25+phase*.071).rg;
        }
        void ClipRoadEdge(float2 road,float3 world,float2 pixel)
        {
            float viewDistance=distance(world,_WorldSpaceCameraPos);
            if(_Horizon>.5)
            {
                float fade=saturate((_HorizonFadeEnd-viewDistance)/max(1,_HorizonFadeEnd-_HorizonFadeStart));
                float dither=frac(52.9829189*frac(dot(floor(pixel),float2(.06711056,.00583715))));
                clip(fade-dither);
            }
            if(_OuterEdgeClip>.5 && abs(road.x)>_RoadHalfWidth+.04)
            {
                float fineFade=1-smoothstep(30,110,viewDistance);
                float phase=(road.x<0?19:53)+_EdgeSeed*.013;
                float broad=(sin(road.y*.17+phase)*.65+sin(road.y*.37+phase*1.7)*.35)*min(.14,_EdgeWaviness)*.75;
                float outerDistance=_RoadHalfWidth+.38+broad-abs(road.x);
                half2 detail=SandNoise(road,phase);
                float wear=(detail.r-.5)*min(.2,_EdgeDetail)*fineFade;
                float grainEnvelope=1-smoothstep(0,max(.001,.10*fineFade),-outerDistance);
                float looseGrains=smoothstep(.59,.72,detail.g)*grainEnvelope-.5;
                // Reveal the real terrain beneath the rim, including gaps between isolated grains.
                clip(max(outerDistance+wear,looseGrains));
            }
        }
        struct RoadDepthAttributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
        struct RoadDepthVaryings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float2 road:TEXCOORD1; };
        RoadDepthVaryings RoadDepthVert(RoadDepthAttributes i)
        {
            i.positionOS.y-=_Shoulder*.01;
            RoadDepthVaryings o;o.world=TransformObjectToWorld(i.positionOS.xyz);o.road=i.uv;
            o.positionCS=TransformWorldToHClip(o.world);return o;
        }
        float3 _LightDirection,_LightPosition;
        RoadDepthVaryings RoadShadowVert(RoadDepthAttributes i)
        {
            RoadDepthVaryings o=RoadDepthVert(i);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirection=normalize(_LightPosition-o.world);
            #else
                float3 lightDirection=_LightDirection;
            #endif
            o.positionCS=TransformWorldToHClip(ApplyShadowBias(o.world,TransformObjectToWorldNormal(i.normalOS),lightDirection));
            o.positionCS=ApplyShadowClamping(o.positionCS);return o;
        }
        half4 RoadDepthFrag(RoadDepthVaryings i):SV_Target
        {
            ClipRoadEdge(i.road,i.world,i.positionCS.xy);return 0;
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float2 road:TEXCOORD1; half3 normal:TEXCOORD2; half fog:TEXCOORD3; };
            Varyings Vert(Attributes i)
            {
                // Sandy strips meet the asphalt flush; their original collision geometry is retained.
                i.positionOS.y-=_Shoulder*.01;
                Varyings o;VertexPositionInputs pos=GetVertexPositionInputs(i.positionOS.xyz);
                o.world=pos.positionWS;o.positionCS=pos.positionCS;o.road=i.uv;
                o.normal=TransformObjectToWorldNormal(i.normalOS);o.fog=ComputeFogFactor(pos.positionCS.z);return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float viewDistance=distance(i.world,_WorldSpaceCameraPos);
                ClipRoadEdge(i.road,i.world,i.positionCS.xy);
                float2 patch=i.road/max(_PatchSize.xy,float2(.1,.5));
                patch.y+=Hash(float2(floor(patch.x),13))*8;
                float shade=(Hash(floor(patch))*2-1)*_Variation;
                float fineFade=1-smoothstep(30,110,viewDistance);
                shade+=(Hash(floor(i.road/float2(.12,.3)))-.5)*.025*fineFade;
                half3 n=normalize(i.normal);
                Light sun;
                if(_Horizon>.5) sun=GetMainLight();
                else sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 illumination=SampleSH(n)+sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation;
                half3 colour=_BaseColor.rgb*(1+shade)*illumination;
                float edgeBand=abs(i.road.x)-_RoadHalfWidth;
                float sandInset=max(.02,_SandWidth-.38);
                // Include the full moving inner edge and its loose grains at every width.
                // A fixed strip clips the pattern into a straight line on wider shoulders.
                float edgeReach=sandInset+_EdgeWaviness+_EdgeDetail+.075;
                if(edgeBand>-edgeReach)
                {
                    // Absolute arc distance and lateral UVs match across chunks and the horizon mesh.
                    float phase=(i.road.x<0?0:37)+_EdgeSeed*.013;
                    float broad=(sin(i.road.y*.17+phase)*.65+sin(i.road.y*.37+phase*1.7)*.35)*_EdgeWaviness;
                    float signedEdge=edgeBand+sandInset+broad;
                    half2 detail=SandNoise(i.road,phase);
                    float wear=(detail.r-.5)*_EdgeDetail*fineFade;
                    float sand=smoothstep(-.022,.022,signedEdge+wear);
                    float flecks=smoothstep(.59,.72,detail.g)*
                        (1-smoothstep(0,max(.01,_EdgeDetail),abs(signedEdge+.05)))*fineFade;
                    sand=max(sand,flecks*.85);
                    // Match the existing tropical beach's lighting so the shoulder blends into its sand.
                    float2 cell=floor(i.world.xz*2);
                    float noise=frac(sin(dot(cell,float2(12.9898,78.233)))*43758.5453);
                    half3 sandLight=half3(.43,.48,.49)+sun.color*(.40*max(0,dot(n,sun.direction)));
                    half3 sandy=_SandColor.rgb*sandLight*(1+(noise-.5)*.2);
                    colour=lerp(colour,sandy,sand);
                }
                return half4(MixFog(colour,i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma vertex RoadDepthVert
            #pragma fragment RoadDepthFrag
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex RoadShadowVert
            #pragma fragment RoadDepthFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            ENDHLSL
        }
    }
}
