Shader "DumpsterFire/Prototype/PickupAura" {
 Properties { [HDR] _Color("Aura color",Color)=(0.1,1,0.6,1) _Intensity("Intensity",Range(0,4))=1 }
 SubShader { Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
  Pass { Blend SrcAlpha One ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct A {float4 p:POSITION;float2 uv:TEXCOORD0;};
   struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
   CBUFFER_START(UnityPerMaterial)
   float4 _Color; float _Intensity;
   CBUFFER_END
   V vert(A a){V v;v.p=TransformObjectToHClip(a.p.xyz);v.uv=a.uv;return v;}
   half4 frag(V v):SV_Target {
    float r=length(v.uv*2-1);
    float ring=(1-smoothstep(0.015,0.07,abs(r-0.76)))*0.8;
    float core=pow(saturate(1-r),3)*0.32;
    return half4(_Color.rgb*_Intensity,saturate(ring+core)*_Color.a);
   }
   ENDHLSL
  }
 }
}
