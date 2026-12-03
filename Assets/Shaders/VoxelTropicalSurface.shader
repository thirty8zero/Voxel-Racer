Shader "Voxel Racer/Tropical Surface"
{
    Properties
    {
        [MainColor] _Tint("Colour", Color) = (1,1,1,1)
        _Mode("0 Terrain, 1 Sea, 2 Falls, 3 Legacy Foam, 4 Pool", Float) = 0
        _Detail("Detail Strength", Range(0,1)) = .2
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
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint; float _Mode, _Detail;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; half4 colour:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; half3 light:TEXCOORD2; float3 local:TEXCOORD3; half4 colour:COLOR; };
            Varyings Vert(Attributes input)
            {
                Varyings o; o.world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world); o.uv=input.uv;
                Light sun=GetMainLight(); float3 n=TransformObjectToWorldNormal(input.normalOS);
                o.light=half3(.43,.48,.49)+sun.color*(.40*max(0,dot(n,sun.direction)));
                o.colour=input.colour; o.local=input.positionOS.xyz; return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half3 c=_Tint.rgb * i.colour.rgb;
                float2 cell=floor(i.world.xz*2);
                float noise=frac(sin(dot(cell,float2(12.9898,78.233)))*43758.5453);
                if(_Mode < .5) c*=i.light*(1+(noise-.5)*_Detail);
                else if(_Mode < 1.5)
                {
                    float viewDistance=distance(i.world.xz,_WorldSpaceCameraPos.xz);
                    float swell=sin(dot(i.world.xz,float2(.045,.031))+_Time.y*.20);
                    float crossSwell=sin(dot(i.world.xz,float2(-.033,.056))-_Time.y*.17+swell*.7);
                    float ripple=sin(dot(i.world.xz,float2(.48,.29))+swell*2+crossSwell*2+_Time.y*.7);
                    float crossRipple=sin(dot(i.world.xz,float2(-.29,.37))+crossSwell*2+_Time.y*.53);
                    float detail=1-smoothstep(35,200,viewDistance);
                    float glint=pow(saturate(ripple*crossRipple),12)*detail;
                    c*=1+(swell*.035+crossSwell*.025)+(ripple*crossRipple)*.025*detail;
                    c+=glint*_Detail*half3(.08,.12,.11);
                    c=lerp(c,half3(.025,.25,.38),saturate(distance(i.world.xz,_WorldSpaceCameraPos.xz)/1600));
                }
                else if(_Mode < 2.5)
                {
                    float streak=sin(i.local.z*12+sin(i.local.z*3.1)*2)*.5+.5;
                    float flow=sin(i.local.y*1.7+_Time.y*10+sin(i.local.z*4)*2)*.5+.5;
                    float fine=sin(i.local.y*5+_Time.y*23+i.local.z*11)*.5+.5;
                    float edge=min(i.uv.x,1-i.uv.x);
                    clip(edge-(.012+.014*sin(i.local.y*2+_Time.y*3+i.local.z)));
                    float white=saturate(.20+streak*.43+flow*.21+fine*.10+pow(saturate(1-i.local.y/5),2)*.45);
                    c=lerp(c,half3(.94,.99,.98),white);
                }
                else if (_Mode<3.5) c*=.92+.08*sin(i.world.z*2+_Time.y*2);
                else
                {
                    float2 p=i.local.xz-float2(-14.9,0);
                    float radial=length(p*float2(.85,.6));
                    float ripple=sin(radial*3.8-_Time.y*4+sin(i.local.z*.8)*.8+sin(i.local.x*1.1)*.6);
                    float crossed=sin(i.local.x*1.8+i.local.z*2.4+_Time.y*1.1);
                    c*=.94+.025*ripple+.018*crossed;
                    c+=pow(saturate(ripple*crossed),10)*.025;
                    float shallow=saturate(length((i.local.xz-float2(-18,0))/float2(9.5,15)));
                    c=lerp(c,half3(.19,.65,.57),shallow*shallow*.5);
                }
                real fog=InitializeInputDataFog(float4(i.world,1),0);
                return half4(MixFog(c,fog),1);
            }
            ENDHLSL
        }
    }
}
