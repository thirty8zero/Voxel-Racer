Shader "Voxel Racer/Tropical Vegetation"
{
    Properties
    {
        [MainColor] _Tint("Tint",Color)=(1,1,1,1)
        _FadeStart("Fade Start",Float)=280
        _DrawDistance("Draw Distance",Float)=340
        [HideInInspector] _FadeInStart("Fade In Start",Float)=0
        [HideInInspector] _FadeInEnd("Fade In End",Float)=0
        _Wind("Wind Strength",Range(0,.5))=.13
        [HideInInspector] _LodMode("0 Full, 1 Detailed, 2 Canopy",Float)=0
        [HideInInspector] _LodStart("LOD Start",Float)=170
        [HideInInspector] _LodEnd("LOD End",Float)=245
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint; float _FadeStart,_DrawDistance,_FadeInStart,_FadeInEnd,_Wind,_LodMode,_LodStart,_LodEnd;
            CBUFFER_END
            float4 _VoxelFoliageFocusA,_VoxelFoliageFocusB,_VoxelFoliageVisibility;
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float3 pivot:TEXCOORD1; half4 colour:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; half3 colour:COLOR; half fog:TEXCOORD0; float fade:TEXCOORD1; float3 world:TEXCOORD2; float lod:TEXCOORD3; };
            Varyings Vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i); Varyings o;
                float3 anchor=TransformObjectToWorld(i.pivot); float d=distance(anchor,_WorldSpaceCameraPos);
                float fade=saturate((_DrawDistance-d)/max(1,_DrawDistance-_FadeStart));
                if(_FadeInEnd>0) fade*=saturate((d-_FadeInStart)/max(1,_FadeInEnd-_FadeInStart));
                // Every representation retains its authored size. Only coverage changes during distance/LOD fades.
                float3 world=TransformObjectToWorld(i.positionOS.xyz);
                float wind=sin(_Time.y*1.2+anchor.x*.17+anchor.z*.09+i.positionOS.y*.24);
                world.xz+=float2(wind,wind*.45)*_Wind*saturate((i.positionOS.y-i.pivot.y)*.18)*i.colour.a;
                o.positionCS=TransformWorldToHClip(world);
                o.world=world;o.lod=smoothstep(_LodStart,max(_LodStart+1,_LodEnd),d);
                float3 n=TransformObjectToWorldNormal(i.normalOS); Light sun=GetMainLight();
                half3 light=half3(.44,.49,.47)+sun.color*(.38*abs(dot(n,sun.direction)));
                o.colour=i.colour.rgb*_Tint.rgb*light;
                o.fog=ComputeFogFactor(o.positionCS.z); o.fade=fade; return o;
            }
            float RayMask(float3 world,float4 focus)
            {
                float3 sightRay=focus.xyz-_WorldSpaceCameraPos;
                float t=dot(world-_WorldSpaceCameraPos,sightRay)/max(.01,dot(sightRay,sightRay));
                float radius=lerp(focus.w*.45,focus.w,saturate(t));
                float3 delta=world-(_WorldSpaceCameraPos+sightRay*t);
                float inner=radius*(1-_VoxelFoliageVisibility.y);
                float mask=1-smoothstep(inner*inner,radius*radius,dot(delta,delta));
                return mask*step(.015,t)*(1-step(1,t));
            }
            half4 Frag(Varyings i):SV_Target
            {
                float dither=frac(52.9829189*frac(dot(floor(i.positionCS.xy),float2(.06711056,.00583715))));
                clip(i.fade-dither);
                if(_LodMode>.5&&_LodMode<1.5)clip(dither-i.lod);
                if(_LodMode>1.5)clip(i.lod-dither);
                if(_VoxelFoliageVisibility.x>.5)
                {
                    float clear=max(RayMask(i.world,_VoxelFoliageFocusA),RayMask(i.world,_VoxelFoliageFocusB));
                    clip(1-clear*_VoxelFoliageVisibility.z-dither);
                }
                return half4(MixFog(i.colour,i.fog),1);
            }
            ENDHLSL
        }
    }
}
