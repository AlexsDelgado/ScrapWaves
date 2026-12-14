Shader "ScrapWaves/Vegas Marquee"
{
    Properties
    {
        [HDR] _BulbColor ("Bulb color", Color) = (1,0.56,0.055,1)
        _Intensity ("Emission intensity", Range(0,24)) = 10
        _Speed ("Chase speed", Range(-8,8)) = 1.4
        _Depth ("Animation amount", Range(0,1)) = 0.78
        _Arrow ("Arrow intensity", Range(0,4)) = 1.25
        _HousingGlow ("Light on housing", Range(0,1)) = 0.24
        _Housing ("Housing", Color) = (0.14,0.055,0.03,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BulbColor, _Housing;
                float _Intensity, _Speed, _Depth, _Arrow, _HousingGlow;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position);
                output.uv = uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float phase = _Time.y * _Speed;
                if (input.uv.y > 1.5)
                {
                    float pulse = 1 - 0.3 * _Depth * (1 + cos(TWO_PI * phase));
                    return half4(_BulbColor.rgb * (_Intensity * _Arrow * pulse), 1);
                }

                float cell = input.uv.x * 48;
                float2 local = float2((frac(cell) - 0.5) * 2.31, input.uv.y - 0.5);
                float radius = length(local);
                float aa = max(0.002, 0.5 * (abs(ddx(cell)) + abs(ddy(cell))) * 2.31
                    + 0.5 * fwidth(input.uv.y));
                float mask = 1 - smoothstep(0.38-aa, 0.38+aa, radius);
                float wave = 0.5 + 0.5 * cos(TWO_PI * (floor(cell) * 0.25 - phase));
                float strength = lerp(1, wave * wave, _Depth);
                float rim = 1 - smoothstep(0.48-aa, 0.48+aa, radius);
                half3 metal = _Housing.rgb + rim * half3(0.28,0.115,0.028);
                float filament = 1 - smoothstep(0.05, 0.32, length(local + float2(0.04, 0.06)));
                half peak = Max3(_BulbColor.r, _BulbColor.g, _BulbColor.b);
                half3 bulb = _BulbColor.rgb * (1.18 - 0.72 * saturate(radius * 2.5));
                bulb += peak * half3(0.6, 0.54, 0.4) * filament;

                // Let each bulb tint its own socket and the adjoining strip as the chase passes.
                float spill = 1 - smoothstep(0.3, 1.04, radius);
                float emission = strength * _Intensity;
                metal += _BulbColor.rgb * (emission * _HousingGlow * spill * spill);
                return half4(lerp(metal, bulb * emission, mask), 1);
            }
            ENDHLSL
        }
    }
}
