Shader "ScrapWaves/Vegas Trim"
{
    Properties
    {
        [Toggle(_RUST)] _UseRust ("Weathered iron", Float) = 0
        _RustMap ("Rust", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma shader_feature_local _RUST
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END
            TEXTURE2D(_RustMap);
            SAMPLER(sampler_RustMap);
            struct Varyings { float4 position : SV_POSITION; half3 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION, half3 normal : NORMAL, half4 color : COLOR)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position);
                half3 n = TransformObjectToWorldNormal(normal);
                Light sun = GetMainLight();
                half3 light = SampleSH(n) + saturate(dot(n,sun.direction)) * sun.color;
                output.color = color.rgb * _Tint.rgb * (0.48 + 0.23*n.y + light * 0.55);
                output.uv = (position.xz + position.y * float2(0.71,0.7)) * 130;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half3 color = input.color;
                #if defined(_RUST)
                    color *= SAMPLE_TEXTURE2D(_RustMap, sampler_RustMap, input.uv).rgb * 5;
                #endif
                return half4(color,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}

