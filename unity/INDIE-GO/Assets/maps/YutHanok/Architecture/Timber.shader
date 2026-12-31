Shader "YutHanok/Giwa and wood" {
Properties {
   [MainTexture] _MainTex ("Timber plaster stone clay", 2D)="white" {}
   _Bake ("Sun and eave occlusion", 2D)="white" {}
}
SubShader {
 Tags { "Queue"="Geometry" "RenderType"="Opaque" }
 Pass {
   ZWrite On Cull Back
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"
   sampler2D _MainTex,_Bake;
   struct App {float4 v:POSITION;float2 uv:TEXCOORD0;float3 n:NORMAL;};
   struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 n:TEXCOORD1;float3 w:TEXCOORD2;float3 q:TEXCOORD3;};
   V vert(App i){
      V o;o.pos=UnityObjectToClipPos(i.v);o.uv=i.uv;
      o.n=UnityObjectToWorldNormal(i.n);
      o.w=mul(unity_ObjectToWorld,i.v).xyz;
      float3 p=i.v.xyz;
      float d=22.5-p.y*.727-p.z*.68663746;
      o.q=float3(.5*d-1.119375*p.x,(-1.43)*d-11.19375*(p.z*.727-p.y*.68663746),d);
      return o;
   }
   float4 frag(V p):SV_Target {
      float2 tag=floor(p.uv);
      float k=tag.x;
      float3 v=tex2D(_MainTex,frac(p.uv)).rgb;
      #if !defined(UNITY_COLORSPACE_GAMMA)
      v=LinearToGammaSpace(v);
      #endif
      float3 N=normalize(p.n);
      float3 sun=normalize(float3(.67,1,.48));
      float3 V0=normalize(_WorldSpaceCameraPos.xyz-p.w);
      float3 h=normalize(sun+V0);
      float3 hemi=lerp(float3(.89,.85,.84),float3(1.06,1.065,1.13),N.y*.5+.5);
      float visibility=tex2D(_Bake,p.q.xy/p.q.z).r;
      float spec=pow(saturate(dot(h,N)),20.);
      float key=saturate(dot(N,sun));
      float lit=.76+.36*key+.090*N.y;
      float3 gloss=float3(1,.85,.66)*spec*.065;
      if (k<.5) {v=v*float3(.97,.97,1.01)+.032;}
      else if(k<1.5) {v*=float3(1.085,1.09,1.11);}
      else if(k<2.5) {v=lerp(v, float3(.72,.69,.67),.47);v*=1.1;}
      else if(k<3.5) {
         v=v*float3(1.18,1.14,1.11);
         lit=.48+.68*key+.1*N.y;
         gloss=float3(1,.97,.94)*(.225*spec+.05*pow(saturate(dot(N,V0)),5.));
      }
      else if(k<4.5) {v*=float3(.74,.61,.55);gloss*=2.;}
      else if(k<5.5) {v=float3(.95,.68,.32);gloss*=4.;}
      else if(k<6.5) {
         float a=saturate(1.-abs(p.w.y/0.945-.948)*7.9);
         float e=saturate(1.-abs(abs(p.w.x)-1.734)*8.0);
         float mainLight=sqrt(a*e)*(.85+.15*cos(160.*p.w.y/0.945));
         v=lerp(float3(.57,.078,.046),float3(1.08,.37,.073),mainLight);
         lit=.89+.1*key;gloss+=float3(.17,.24,.09)*mainLight;visibility=.95;
      }
      else if(k<7.5) {v*=float3(.77,.74,.72);}
      else {v*=1.2;}
      float3 color=(hemi*v*lit*(.50+.05*tag.y)+gloss)*visibility;
      color+=float3(.042,.034,.05)*(1.-visibility);
      float center=abs(p.w.x);
      float ledge=(1.-smoothstep(0.,.145,p.w.y))*(1.-step(1.5,p.w.y));
      color*=1.-.23*ledge;
      if(center<1.20 && k>1.5 && k<2.5 && p.w.y<.007){
         color.rgb*=float3(1.12,1.,.83)*(1.-.31*smoothstep(.84,1.19,center));
      }
      if(center>1.55 && p.w.y<1.03 && k<3.5){
          float a=smoothstep(.58,1.00,p.w.y);
          float2 t=float2(center,p.w.y);
          float leaves=.5+.25*sin(4.13*t.x+5.9*t.y)+.13*cos(17.*t.x-19.*t.y)+.12*sin(33.*t.x+8.*t.y);
          color*=1.-.15*a-.19*smoothstep(.50,.85,leaves);
          float2 e=float2((center-1.734)*3.7,(p.w.y-.8)*2.85);
          color+=float3(.16,.045,.013)*saturate(1.-dot(e,e));
      }
      #if !defined(UNITY_COLORSPACE_GAMMA)
         color=GammaToLinearSpace(color);
      #endif
      return float4(color,1.);
   }
   ENDCG
 }
}
Fallback Off
}
