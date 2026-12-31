Shader "YutHanok/Hand Painted Court"
{
    Properties
    {
        [MainTexture] _MainTex ("Surface", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _Surface ("Surface type", Float) = 0
        [Toggle] _OutlineUnderlay ("Draw destination border before the tile", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination", Float) = 0
        [Toggle] _ZWrite ("Depth write", Float) = 1
        _Projection ("Camera-matched UV", Range(0,1)) = 0
        _Enamel ("Board gilding", Range(0,1)) = 0
        _InnerHouse ("Shaded inner yard", Float) = 0
        _Sheen ("Reflected light", Range(0,1)) = 0.68
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            ZWrite [_ZWrite]
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _BaseColor;
            float _Enamel, _InnerHouse, _Sheen, _Projection, _SrcBlend;
            struct Attributes { float4 vertex:POSITION; float2 uv:TEXCOORD0; float3 n:NORMAL; };
            struct Varyings { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; float3 n:TEXCOORD2; float q:TEXCOORD3; };
            Varyings vert(Attributes v) {
                Varyings o;
                o.clip=UnityObjectToClipPos(v.vertex);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.q=lerp(1.,o.clip.w,_Projection); o.uv=v.uv*o.q; o.n=mul((float3x3)unity_ObjectToWorld,v.n);
                return o;
            }
            float4 frag(Varyings i):SV_Target {
                float4 col=tex2D(_MainTex, i.uv/i.q);
                if(_Enamel>.5){
                    float2 dx=ddx(i.uv)*1024;
                    float2 dy=ddy(i.uv)*1024;
                    float lod=clamp(.5*log2(max(1.,max(dot(dx,dx),dot(dy,dy))))-.18,0.,2.6);
                    col=tex2Dlod(_MainTex,float4(i.uv,0,(i.uv.y>.25?lod:0.)));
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
                if(_Projection>.5 && _SrcBlend<1.5 && i.world.y<.001){
                    float post=smoothstep(.97,1.24,abs(i.world.x));
                    float t=max(i.world.z+5.366,0.);
                    float plinthShadow=.40*exp(-21.*t)+.13*exp(-3.7*t);
                    float shade=.075*exp(-3.2*t)+.22*(1.-smoothstep(-5.53,-5.02,i.world.z));
                    col.rgb*=1.-lerp(shade,plinthShadow,post);
                }
                if(_InnerHouse>.5){
                    float2 u=i.uv/i.q;
                    float edge=min(u.x,1.-u.x);
                    col.rgb*=1.-.27*smoothstep(.55,.78,u.y)-.29*(1.-smoothstep(.03,.235,edge))-.19*(1.-smoothstep(.085,.29,u.y));
                }
                if(_SrcBlend<1.5) col.a=1;
                return col * _BaseColor;
            }
            ENDCG
        }
    }
    Fallback Off
}

