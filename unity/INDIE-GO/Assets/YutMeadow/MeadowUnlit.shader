Shader "YutMeadow/Sunlit Meadow"
{
    Properties
    {
        [MainTexture] _MainTex ("Surface", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _Surface ("Surface type", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination", Float) = 0
        [Toggle] _ZWrite ("Depth write", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Toggle] _OutlineUnderlay ("Draw destination border before the tile", Float) = 0
        _Enamel ("Board gilding", Range(0,1)) = 0
        _Sheen ("Reflected light", Range(0,1)) = 0.68
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Enamel, _Sheen;
            CBUFFER_END
            struct Attributes { float4 vertex:POSITION; float2 uv:TEXCOORD0; float3 n:NORMAL; };
            struct Varyings { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; float3 n:TEXCOORD2; };
            Varyings vert(Attributes v) {
                Varyings o;
                o.clip=TransformObjectToHClip(v.vertex.xyz);
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.uv=v.uv; o.n=TransformObjectToWorldNormal(v.n);
                return o;
            }
            float4 frag(Varyings i):SV_Target {
                float4 col=SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                if(_Enamel>.5){
                    float2 dx=ddx(i.uv)*1024;
                    float2 dy=ddy(i.uv)*1024;
                    float lod=clamp(.5*log2(max(1.,max(dot(dx,dx),dot(dy,dy))))-.18,0.,2.6);
                    col=SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, i.uv, i.uv.y>.25?lod:0.);
                    float3 N=normalize(i.n);
                    float3 V=normalize(_WorldSpaceCameraPos.xyz-i.world);
                    float3 sun=normalize(float3(.63,1,-.36));
                    float3 R=reflect(-V,N);
                    float ndl=saturate(dot(N,sun));
                    float trim=1-step(.25,i.uv.y);
                    float coin=step(.5,i.uv.y);
                    float gold=max(trim*.90,coin*saturate((col.r-col.b)*2.5));
                    float s=dot(R,sun);
                    float spark=pow(saturate(s),42);
                    float silk=pow(saturate(dot(R,normalize(float3(-.5,.72,-.61)))),14);
                    float sky=pow(saturate(1.-abs(R.y-.32)),9);
                    float edge=pow(1.-saturate(dot(N,V)),3);
                    float3 key=float3(1.,.92,.72)*(spark*.9+sky*.22);
                    float3 fill=float3(.95,1.,1.)*(silk*.27+edge*.15);
                    col.rgb*=lerp(.85+ndl*.185,.72+.345*ndl,gold);
                    col.rgb+=_Sheen*(key+fill)*lerp(.048,gold+.10,gold)+coin*silk*.028;
                }
                return col * _BaseColor;
            }
            ENDHLSL
        }
    }
    Fallback Off
}

