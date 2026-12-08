Shader "DumpsterFire/Prototype/PickupReadability"
{
 Properties {
  [MainTexture] _BaseMap("Original texture",2D)="white"{}
  [MainColor] _BaseColor("Original color",Color)=(1,1,1,1)
  [HDR] _Accent("Readability color",Color)=(0.2,1,0.7,1)
  _Rim("Fresnel intensity",Range(0,5))=0
  _RimPower("Fresnel power",Range(1,8))=3
  _Glow("Surface glow",Range(0,2))=0
  _Cel("Cel shading",Range(0,1))=0
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
  Pass {
   Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   struct A {float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0;};
   struct V {float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2;};
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   CBUFFER_START(UnityPerMaterial)
   float4 _BaseMap_ST,_BaseColor,_Accent;
   float _Rim,_RimPower,_Glow,_Cel;
   CBUFFER_END
   V vert(A a) {V v; v.positionWS=TransformObjectToWorld(a.positionOS.xyz); v.positionCS=TransformWorldToHClip(v.positionWS); v.normalWS=TransformObjectToWorldNormal(a.normalOS); v.uv=TRANSFORM_TEX(a.uv,_BaseMap);return v;}
   half4 frag(V i):SV_Target {
    float3 n=normalize(i.normalWS), view=GetWorldSpaceNormalizeViewDir(i.positionWS);
    Light light=GetMainLight();
    float ndl=saturate(dot(n,light.direction));
    float band=ndl<0.3?0.16:(ndl<0.7?0.55:1);
    float3 albedo=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_BaseColor.rgb;
    float3 lit=albedo*(max(SampleSH(n),0.18)+light.color*lerp(ndl,band,_Cel));
    float rim=pow(1-saturate(dot(n,view)),_RimPower);
    return half4(lit+_Accent.rgb*rim*_Rim+albedo*_Glow,1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}
