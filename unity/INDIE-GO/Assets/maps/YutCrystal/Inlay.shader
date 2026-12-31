Shader "YutCrystal/Inlay" {
 Properties{_Map("Theme", Float)=0 _Shadow("Ground contacts",Float)=0 _ContactOpacity("Contact opacity",Range(0,1))=1 }
 SubShader { Tags{ "Queue"="Transparent-50" "RenderType"="Transparent" }
 Pass { Cull Off Blend One OneMinusSrcAlpha ZWrite Off Offset -1,-1
 CGPROGRAM
 #pragma target 3.0
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 struct v2f { float4 pos : SV_POSITION; float2 p:TEXCOORD1; };
 v2f vert(float4 v:POSITION) {v2f o; o.pos=UnityObjectToClipPos(v); o.p=v.xz; return o;}
 float _Shadow, _ContactOpacity;
 float _Map;
 float coverage(float d){float aa=max(.001,fwidth(d)*.56);return 1-smoothstep(-aa,aa,d);}
 float stroke(float d,float w){return coverage(abs(d)-w);}
 float octa(float2 v){float2 q=abs(v);return max(max(q.x,q.y),.70710678*(q.x+q.y))-.545;}
 float shape(float2 p) {
    float2 a=abs(p);
    float2 q=float2(max(a.x,a.y),min(a.x,a.y));
    float2 h=q-3.94;
    float edge=octa(float2(h.x,min(abs(q.y-.788),abs(q.y-2.364))));
    float diag=min(octa(a-1.32),octa(a-2.64));
    float corner=max(max(h.x,-h.y)-.813,(-h.x-h.y-1.13)*.7071);
    float mid=(a.x+a.y-1.23)*.70710678;
    return min(min(mid,corner),min(edge,diag));
 }


 float4 frag(v2f i):SV_Target {
    float2 p=i.p;
    float2 a=abs(p);
    float u=max(a.x,a.y),t=min(a.x,a.y),sum=u+t;
    const float w=4.89;
    float e=u-w;
    float inner=coverage(e+.074);
    float aspect=(_Map<.5)?1:(_Map<1.5?2:3);
    float3 theme=(_Map<.5)?float3(.036,.24,.46):(_Map<1.5?float3(.40,.055,.026):float3(.18,.09,.43));

    if(_Shadow>.5){
        float d=shape(p),d2=shape(p-float2(-.035,.045));
        float s=.24*(1-smoothstep(-.04,.16,d2))+.34*(1-smoothstep(-.026,.042,d))+.14*(1-smoothstep(-.02,.078,d2));
        #if !defined(UNITY_COLORSPACE_GAMMA)
           s=1.-pow(1.-s,2.15);
        #endif
        s *= _ContactOpacity;
        return float4(0,0,.009*s,s);
    }
    float4 col=0;
    float wav=sin(p.y*.81+p.x*1.34)*.05+sin(p.y*8.-p.x*4.0)*.022;
    float3 metal=lerp(float3(.83,.58,.30),float3(1,.89,.58),saturate(.56+wav*2+sin(p.x*2+p.y)*.16+.12));
    if(_Map>1.5)metal=lerp(metal,float3(.98,.84,1.),.21);
    float3 midGold=metal*float3(.93,.86,.76);
    float mist=saturate(.48+wav);
    float radius=length(a);
    float fine=stroke(radius-1.325,.008);
    if(_Map<.5) fine=max(fine,stroke(sum-2.16,.011)*.73);
    if(_Map>1.5) {
        fine=max(fine,stroke(length(a*float2(.48,1.2))-1.31,.007));
        fine=max(fine,stroke(radius-1.381,.006)*step(0.,sin(atan2(p.y,p.x)*90.)));
    }
    if(_Map>.5 && _Map<1.5) {
        fine=max(fine,stroke(radius-1.38,.012)*.48*step(.15,cos(atan2(p.x,p.y)*40.)));
        fine=max(fine,stroke(sum-2.15,.009)*.40);
    }
    col=lerp(col,float4(metal,1),fine*.66);
    float path=stroke(min(abs(u-3.94),(u-t)*.7071068),.0135);
    path=max(path,stroke(t,.008)*.64);
    col=lerp(col,float4(metal,1),inner*path*.98);
    float node=min(abs(u-3.94)+min(t,abs(t-1.576)),abs(u-1.98)+abs(t-1.98));
    node=min(node,abs(u-3.29)+abs(t-3.29));
    node=min(node,(abs(u-2.16)+t)*.75);
    col=lerp(col,float4(midGold,1),coverage(node-.1));
    col=lerp(col,float4(theme,1),coverage(node-.064));
    col=lerp(col,float4(metal,1),coverage(node-.027));
    // the thin keyed border belongs to the very same surface
    float band=coverage(abs(e)-.082);
    col=lerp(col,float4(theme,1),band*.70);
    float ri=abs(e);
    float gold=max(stroke(ri-.082,.013),stroke(ri-.057,.0045)*.58);
    float2 tv=abs(float2(frac(t*2.45+.5)-.5,e));
    float motif=tv.x*.19+tv.y;
    float pat=stroke(motif-.046,.007);
    if(_Map>.5 && _Map<1.5) pat=stroke(abs(tv.x-.25)*.215-tv.y,.006);
    if(_Map>1.5) pat=max(coverage(motif-.027),coverage(.53*tv.x+tv.y-.048));
    pat=max(pat,coverage(length(float2(.5-tv.x,tv.y*2.))-.031));
    col=lerp(col,float4(metal,1),_Map<.5?max(gold,.89*pat*band):.79*gold);
    float knot=ri+t*.78;
    col=lerp(col,float4(metal,1),coverage(knot-.169));
    col=lerp(col,float4(theme,1),coverage(knot-.13));
    col=lerp(col,float4(metal,1),coverage(knot-.09));
    col=lerp(col,float4(theme*1.48+float3(.03,.025,.012),1),coverage(knot-.062));

    #if !defined(UNITY_COLORSPACE_GAMMA)
      col.rgb=GammaToLinearSpace(col.rgb/max(.001,col.a))*col.a;
    #endif
    return col;
 }
 ENDCG
 }}
 Fallback Off
}