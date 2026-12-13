Shader "So1Mate/SeasideRoom" {
 SubShader {
  Tags { "RenderType"="Opaque" }
  Pass {
   Cull Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct input {float4 pos:POSITION; float3 normal:NORMAL; fixed4 color:COLOR;};
   struct output {float4 pos:SV_POSITION; float3 n:TEXCOORD0; float3 p:TEXCOORD1; fixed4 color:COLOR;};
   float4x4 _ToRoom;
   float4 _Pet;
   float _Dusk, _Clock, _Fold, _Spread, _Open, _Fixture;
   float3 _Threshold;
   output vert(input v){
    output o; o.pos=UnityObjectToClipPos(v.pos);
    o.n=UnityObjectToWorldNormal(v.normal);
    o.p=mul(_ToRoom,mul(unity_ObjectToWorld,v.pos)).xyz;
    o.color=v.color;return o;
   }
   float halo(float3 d){return 1/(1+dot(d,d));}
   float ao(float2 d){return saturate(1-dot(d,d));}
   fixed4 frag(output i):SV_Target {
    float3 n=normalize(i.n),p=i.p;
    float3 l=normalize(float3(.32,.85,-.6));
    float3 door=p-_Threshold;
    float dist=length(door*float3(1,.65,1));
    float reveal=8.9*_Spread-dist;
    if(_Fixture<.5) clip(reveal);
    float3 c=i.color.rgb;
    float light=.74+.3*saturate(.25+dot(n,l)*.78);
    float3 col=c*light + .05*pow(saturate(dot(n,normalize(l+float3(0,0,-1)))),13);
    col+=float3(.055,.041,.03)*pow(1-abs(n.z),3);
    float lamp=halo((p-float3(3.24,2.08,2.08))*1.55);
    float water=halo((p-float3(3.05,1.45,-1.8))*1.65);
    float window=halo((p-float3(-3.96,3.17,-.24))*.8);
    float bulb=saturate(1-abs(p.z-2.75)*.9)*saturate(1-abs(p.y-4.14)*1.4);
    col*=lerp(float3(1,.99,.98),float3(.49,.59,.83),_Dusk);
    col+=float3(1,.61,.23)*(lamp*(.22+_Dusk*.65)+bulb*(.06+.22*_Dusk));
    col+=float3(.12,.43,.56)*(water+window)*(.18+.38*_Dusk);
    float floor=saturate(1-p.y*3.7)*step(-.018,p.y);
    float occl=ao((p.xz-_Pet.xz)/float2(.78,.52))*_Pet.w*.3;
    occl+=ao((p.xz-float2(-2.52,.51))/float2(1.85,2.7))*.4;
    occl+=ao((p.xz-float2(2.4,2.04))/float2(2.15,1.52))*.36;
    occl+=ao((p.xz-float2(3.05,-1.8))/float2(1.11,.91))*.38;
    float corners=min(abs(p.x+4),abs(3-p.z));
    col*=1-(floor*occl+.13*saturate(1-corners*1.9))*(1-_Fold);
    // Small contact shadows, with a pool of light on the desktop and floor.
    float bedShade=ao((p.xz-float2(-2.51,1.42))/float2(.78,.57))*saturate(1-abs(p.y-1.24)*3);
    float deskShade=ao((p.xz-float2(2.04,1.94))/float2(1.24,.83))*saturate(1-abs(p.y-1.33)*12);
    float plants=ao((p.xz-float2(-3.22,-2.32))/float2(.74,.68))*floor;
    float shelf=ao((p.xy-float2(2.42,2.82))/float2(1.8,.42))*saturate(1-abs(p.z-3)*6);
    float seat=ao((p.xz-_Pet.xz)/float2(.63,.39))*saturate(1-abs(p.y-1.13)*6);
    col*=1-(bedShade*.26+deskShade*.18+plants*.35+shelf*.23+seat*.33)*(1-_Fold);
    col+=float3(1,.57,.23)*_Dusk*ao((p.xz-float2(3.22,2.02))/float2(1.25,.86))*saturate(1-abs(p.y-1.33)*8)*.32;
    col+=float3(.14,.65,.79)*_Dusk*floor*ao((p.xz-float2(2.99,-1.92))/float2(1.75,1.57))*.44;
    float glow=1-i.color.a;
    col=lerp(col,c*(1.06+.055*sin(_Clock*2+p.x*2)),glow);
    // Warm pool of light at the threshold, soft string lights and reflected skylight.
    float shade=ao((door.xy-float2(0,1.3))/float2(1.68,2.91))*saturate(1-abs(p.z-3)*5);
    col*=1-.23*shade*(1-_Fixture);
    float strand=abs(sin((p.x+3.91)*.80554));
    float dx=frac((p.x+3.91)/.65)-.5;
    float dy=p.y-4.55+.46*strand;
    float glint=halo(float3(dx*3.6,dy*5.4,(p.z-2.72)*3.3));
    col+=float3(1,.56,.19)*glint*(.2+.45*_Dusk)*(1-_Fold);
    float shine=ao((door.xz+float2(0,1.25))/float2(1.4,1.69));
    col+=float3(1,.7,.32)*_Open*shine*saturate(1-abs(p.y)*2)*.42;
    col+=float3(.07,.14,.25)*window*saturate(1-abs(p.x+4));
    if(_Fixture<.5&&_Spread<1)
      col=lerp(col,float3(1,.88,.53),saturate(1-reveal*5));
    if(_Fixture>.5 && i.color.a<.5 && c.r<.3)
      col+=float3(.19,.32,.5)*saturate(1-door.y/3.1);
    return fixed4(col,1);
   }
   ENDCG
  }
 }
}