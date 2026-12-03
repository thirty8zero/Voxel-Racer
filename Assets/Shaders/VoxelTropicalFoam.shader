Shader "Voxel Racer/Tropical Foam"
{
    Properties
    {
        [MainColor] _Tint("Foam Colour", Color) = (.92,.98,.96,1)
        _Mode("0 Shore, 1 Pool, 2 Spray", Float) = 0
        _Speed("Wave Speed", Range(.1,2)) = .6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint; float _Mode, _Speed;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 colour:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; float3 local:TEXCOORD2; half4 colour:COLOR; };
            Varyings Vert(Attributes i)
            {
                Varyings o; o.world=TransformObjectToWorld(i.positionOS.xyz); o.local=i.positionOS.xyz;
                o.positionCS=TransformWorldToHClip(o.world); o.uv=i.uv; o.colour=i.colour; return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float alpha;
                float t=_Time.y*_Speed;
                if (_Mode<.5)
                {
                    float rangeFade=1-smoothstep(130,340,distance(i.world.xz,_WorldSpaceCameraPos.xz));
                    clip(rangeFade-.005);
                    float along=i.uv.y;
                    float scallop=sin(along*.53+t*.8)*.17+sin(along*1.19-t)*.08;
                    // Two travelling fronts advance up the bank, dissipate, and repeat out at sea.
                    float phase=frac(t*.16+along*.004);
                    float front=lerp(4.5,.28,phase)+scallop;
                    float band=1-smoothstep(.08,.36,abs(i.uv.x-front));
                    float envelope=smoothstep(0,.12,phase)*(1-smoothstep(.78,1,phase));
                    float phaseB=frac(phase+.5);
                    float frontB=lerp(4.5,.28,phaseB)+scallop;
                    float bandB=1-smoothstep(.06,.27,abs(i.uv.x-frontB));
                    float envelopeB=smoothstep(0,.12,phaseB)*(1-smoothstep(.78,1,phaseB));
                    float breakup=.70+.30*sin(along*2.8+sin(along*.71)*2-i.uv.x*6+t*2);
                    float wash=(1-smoothstep(.08,.8,abs(i.uv.x-1.15-scallop)))*.16;
                    alpha=(band*envelope*.82+bandB*envelopeB*.65+wash)*breakup;
                    alpha*=rangeFade;
                }
                else if (_Mode<1.5)
                {
                    float2 p=(i.local.xz-float2(-18,0))/float2(9.5,15);
                    float r=length(p);
                    float edge=1-smoothstep(.016,.10,abs(r-(.91+.018*sin(p.x*17+p.y*12+t))));
                    float impact=length((i.local.xz-float2(-14.9,0))/float2(3.3,6.2));
                    float churn=(1-smoothstep(.35,1.1,impact))*(.50+.18*sin(i.local.z*3+i.local.x*4+t*5));
                    float ringPhase=impact*17-t*6+sin(i.local.z*1.7)*.8;
                    float rings=pow(saturate(sin(ringPhase)),10)*(1-smoothstep(.5,1.8,impact))*.23;
                    rings*=saturate(sin(i.local.z*2.7+i.local.x*2.1+t)*1.4);
                    alpha=saturate(edge*.62+churn+rings)*(1-smoothstep(.98,1,r));
                }
                else
                {
                    float2 p=i.uv*2-1;
                    float radial=saturate(1-dot(p,p));
                    alpha=radial*radial*i.colour.a;
                }
                real fog=InitializeInputDataFog(float4(i.world,1),0);
                return half4(MixFog(_Tint.rgb*i.colour.rgb,fog),saturate(alpha)*_Tint.a);
            }
            ENDHLSL
        }
    }
}
