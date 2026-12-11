Shader "Mori/SoftToy" {
 Properties { _Color ("Color", Color) = (1,1,1,1) }
 SubShader {
  Tags { "RenderType"="Opaque" }
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; };
   struct v2f { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; float3 world:TEXCOORD1; };
   fixed4 _Color;
   v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.normal=UnityObjectToWorldNormal(v.normal); o.world=mul(unity_ObjectToWorld,v.vertex).xyz; return o; }
   fixed4 frag(v2f i):SV_Target {
    float3 n=normalize(i.normal); float3 l=normalize(float3(-.45,.8,-.65));
    float diffuse=saturate(dot(n,l)*.5+.5);
    float3 view=normalize(_WorldSpaceCameraPos-i.world);
    float rim=pow(1-saturate(dot(n,view)),3);
    float spec=pow(saturate(dot(n,normalize(l+view))),36)*.14;
    float3 c=_Color.rgb*(.60+.40*diffuse)+float3(.12,.17,.15)*rim+spec;
    return fixed4(c,1);
   }
   ENDCG
  }
 }
}
