Shader "YutCrystal/Surface" {
 Properties{[MainTexture]_MainTex("Color",2D)="white"{} _Projected("Atlas",Float)=1 _Glint("Glints",Float)=0 _Shine("Gold",Float)=0
    [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
    [HideInInspector] _Surface ("Surface type", Float) = 0
    [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source", Float) = 1
    [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination", Float) = 0
    [Toggle] _ZWrite ("Depth write", Float) = 1
    [Toggle] _OutlineUnderlay ("Draw destination border before the tile", Float) = 0
 }
 SubShader{ Pass{
    Blend [_SrcBlend] [_DstBlend]
    ZWrite [_ZWrite]
    Cull Off
 CGPROGRAM
 #pragma target 3.0
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _MainTex;
 float _Projected,_Glint,_Shine;
 float4 _BaseColor;
 struct a2v{float4 v:POSITION;float2 uv:TEXCOORD0;float3 n:NORMAL;};
 struct interp{float4 clip:SV_POSITION; float3 uv:TEXCOORD0; float3 n:TEXCOORD1; float3 pos:TEXCOORD2;};
 interp vert(a2v i){
    interp o;
    o.clip=UnityObjectToClipPos(i.v);
    o.n=UnityObjectToWorldNormal(i.n);
    o.pos=mul(unity_ObjectToWorld,i.v).xyz;
    o.uv=float3(i.uv,1.)*lerp(1.,o.clip.w,_Projected);
    return o;
 }
 float4 frag(interp i):SV_Target{
    float2 u=i.uv.xy/i.uv.z;
    float3 rgb=tex2D(_MainTex,u).rgb;
    if(_Glint+_Shine>.001){
        #if !defined(UNITY_COLORSPACE_GAMMA)
          rgb=LinearToGammaSpace(rgb);
        #endif
        float3 N=normalize(i.n),V=normalize(_WorldSpaceCameraPos.xyz-i.pos);
        float3 R=reflect(-V,N);
        float3 sunlight=normalize(float3(.63,1.,-.36));
        float nv=saturate(abs(dot(V,N)));
        float glint=pow(saturate(dot(R,sunlight)),27);
        float silk=pow(saturate(dot(R,normalize(float3(-.5,.72,-.61)))),14);
        float sky=pow(saturate(1.-abs(R.y-.32)),9);
        float edge=pow(1.-nv,3);
        if(_Shine>.001){
           float trim=max(1-step(.25,u.y),step(.5,u.y)*saturate((rgb.r-rgb.b)*2.5));
           float ndl=saturate(dot(N,sunlight));
           rgb*=lerp(.87+ndl*.173,.72+.345*ndl,trim);
           rgb+=_Shine*(float3(1.,.92,.72)*(glint*.83+sky*.22)+float3(.95,1.,1.)*(silk*.27+edge*.15))*lerp(.039,1.05,trim);
        } else {
           rgb+=_Glint*(float3(.42,.6,1.)*(glint*.08+silk*.053+edge*.036)+rgb*.029*(abs(N.y)-.55));
        }
        #if !defined(UNITY_COLORSPACE_GAMMA)
          rgb=GammaToLinearSpace(saturate(rgb));
        #endif
    }
    return float4(rgb,1.) * _BaseColor;
 }
 ENDCG
 }} Fallback Off
}