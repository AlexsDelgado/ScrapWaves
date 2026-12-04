Shader "ScrapWaves/Level/Below Level Fog"
{
    Properties
    {
        _BaseColor("Fog Color", Color) = (0.83, 0.93, 0.80, 0.65)
        _Density("Density Per Metre", Range(0, 1)) = 0.22
        _NoiseScale("Bank Noise Frequency", Range(0.01, 1)) = 0.075
        _NoiseStrength("Bank Contrast", Range(0, 1)) = 1
        _Wind("Wind Velocity (Metres Per Second)", Vector) = (0.23, 0, 0.11, 0)
        _EdgeFade("Edge Softness", Range(0.01, 0.5)) = 0.08
        _Scattering("Direct Light Scattering", Range(0, 4)) = 1.2
        _Visibility("Visibility", Range(0, 1)) = 1
        [HideInInspector] _WakeMap("Actor wakes", 2D) = "black" {}
        [HideInInspector] _WakeActive("Actor wakes active", Float) = 0
        [HideInInspector] _WakeMapping("Wake UV scale and offset", Vector) = (1,1,0.5,0.5)
        [HideInInspector] _PlayerWake("Player body centre and wake radius", Vector) = (0,0,0,0)
        [HideInInspector] _PlayerWakeHalfHeight("Player half height", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            // Draw after heat distortion, which samples the opaque camera texture (queue 2995).
            "Queue"="Transparent-1"
            "RenderPipeline"="UniversalPipeline"
            "DisableBatching"="True"
        }

        Pass
        {
            Name "GroundFog"
            Tags { "LightMode"="UniversalForwardOnly" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ SHADOWS_SHADOWMASK
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _LIGHT_LAYERS

            // For transparent receivers URP samples the light-space shadow atlas at each position.
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _Wind;
                float _Density;
                float _NoiseScale;
                float _NoiseStrength;
                float _EdgeFade;
                float _Scattering;
                float _Visibility;
                float _WakeActive;
                float4 _WakeMapping;
                float4 _PlayerWake;
                float _PlayerWakeHalfHeight;
            CBUFFER_END
            TEXTURE2D(_WakeMap);
            SAMPLER(sampler_WakeMap);

            struct Attributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            float HashCell(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float BankNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                float2 t = f * f * (3.0 - 2.0 * f);
                float a = lerp(HashCell(cell), HashCell(cell + float2(1, 0)), t.x);
                float b = lerp(HashCell(cell + float2(0, 1)), HashCell(cell + 1.0), t.x);
                return lerp(a, b, t.y);
            }

            float SampleDensity(float3 positionWS, float3 positionOS, out float crest)
            {
                float3 p = (positionWS - _Wind.xyz * _Time.y) * _NoiseScale;
                float playerDistance = 2.0;
                if (_PlayerWake.w > 0)
                {
                    float3 delta = positionWS - _PlayerWake.xyz;
                    delta.y = sign(delta.y) * max(abs(delta.y) - _PlayerWakeHalfHeight * 0.65, 0.0);
                    playerDistance = length(delta) / _PlayerWake.w;
                    // Trace nearby noise back towards the moving body to push wisps outward with the rim.
                    float push = saturate(1.0 - abs(playerDistance - 0.82) * 1.8);
                    p -= delta * (_NoiseScale * 0.7 * push * push);
                }
                float billow = BankNoise(p.xz + p.y * float2(0.55, -0.8));
                float2 wispUV = float2(p.x + p.z, p.z - p.x) * 1.85 + p.y * 2.6;
                float wisp = BankNoise(wispUV + billow + _Time.y * float2(0.012, -0.009));
                float banks = smoothstep(0.30, 0.70, 0.70 * billow + 0.30 * wisp);

                float shell = saturate(1.0 - 4.0 * dot(positionOS, positionOS));
                float edge = smoothstep(0.0, _EdgeFade * 3.0, shell);
                float height = 1.0 - smoothstep(-0.3, 0.5, positionOS.y) * 0.75;
                float density = lerp(1.0, banks, _NoiseStrength);
                float wake = 0;
                UNITY_BRANCH if (_WakeActive > 0.5)
                {
                    float2 uv = positionOS.xz * _WakeMapping.xy + _WakeMapping.zw;
                    if (all(uv > 0) && all(uv < 1))
                    {
                        float2 trail = SAMPLE_TEXTURE2D_LOD(_WakeMap, sampler_WakeMap, uv, 0).rg;
                        float bodyY = trail.g / max(trail.r, 0.004) - 0.5;
                        float bankHeight = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                        float2 border = min(uv, 1.0 - uv);
                        float fade = smoothstep(0.0, 0.04, min(border.x, border.y));
                        wake = trail.r * fade * (1.0 - smoothstep(0.7, 2.5, abs(positionOS.y - bodyY) * bankHeight));
                    }
                }
                crest = 0.5 * smoothstep(0.04, 0.22, wake) * (1.0 - smoothstep(0.28, 0.65, wake));
                float cavity = smoothstep(0.25, 0.86, wake);
                if (_PlayerWake.w > 0)
                {
                    // Read the actor directly in metres, including between trail updates and while jumping.
                    float d = playerDistance + (wisp - 0.5) * 0.18;
                    cavity = max(cavity, 1.0 - smoothstep(0.62, 0.93, d));
                    crest = max(crest, smoothstep(0.66, 0.94, d) * (1.0 - smoothstep(0.99, 1.38, d)));
                }
                // The compressed outer shoulder remains visible against the darker cleared core.
                density = density * (1.0 - 0.98 * cavity) + crest * (0.55 + 1.35 * density);
                return _Density * edge * height * density;
            }

            float3 ScatterLight(Light light, float3 rayDir)
            {
                #if defined(_LIGHT_LAYERS)
                    if (!IsMatchingLightLayer(light.layerMask, GetMeshRenderingLayer()))
                        return 0;
                #endif
                float forward = saturate(dot(rayDir, light.direction) * 0.5 + 0.5);
                float phase = 0.45 + 0.55 * forward * forward * forward;
                return light.color * (phase * light.distanceAttenuation * light.shadowAttenuation);
            }

            float3 SampleLighting(float3 positionWS, float3 rayDir, float2 screenUV)
            {
                half4 shadowMask = unity_ProbesOcclusion;
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, shadowMask);
                float3 direct = ScatterLight(mainLight, rayDir);

                #if USE_CLUSTER_LIGHT_LOOP
                    for (uint i = 0; i < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++i)
                        direct += ScatterLight(GetAdditionalLight(i, positionWS, shadowMask), rayDir);
                #endif
                #if defined(_ADDITIONAL_LIGHTS)
                    // The Forward+ iterator selects the cluster for this depth along the ray.
                    InputData inputData = (InputData)0;
                    inputData.positionWS = positionWS;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        direct += ScatterLight(GetAdditionalLight(lightIndex, positionWS, shadowMask), rayDir);
                    LIGHT_LOOP_END
                #endif

                // Preserve the spotlight hue while rolling off intense cores inside the mist.
                return direct * (_Scattering / (1.0 + Max3(direct.r, direct.g, direct.b) * 0.35));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(input.screenPos.xy / input.screenPos.w);
                float sceneDepth = IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams)
                                                             : LinearDepthToEyeDepth(rawDepth);
                float3 viewForward = GetViewForwardDir();
                float3 cameraToFace = input.positionWS - GetCameraPositionWS();
                float3 rayDir = IsPerspectiveProjection() ? normalize(cameraToFace) : viewForward;
                float faceDepth = dot(cameraToFace, viewForward);
                float eyeToRay = rcp(max(0.0001, dot(rayDir, viewForward)));

                // A unit sphere of radius 0.5 becomes an ellipsoid under the proxy cube's scale.
                // Measure distances from its back face so distant banks retain numerical precision.
                float3 originOS = TransformWorldToObject(input.positionWS);
                float3 dirOS = TransformWorldToObjectDir(rayDir, false);
                float a = dot(dirOS, dirOS);
                float b = dot(originOS, dirOS);
                float c = dot(originOS, originOS) - 0.25;
                float discriminant = b * b - a * c;
                if (discriminant <= 0.0) return 0;
                float root = sqrt(discriminant);
                float entry = max((-b - root) / a, (_ProjectionParams.y - faceDepth) * eyeToRay);
                float exitDistance = min((-b + root) / a, (sceneDepth - faceDepth) * eyeToRay);
                float span = exitDistance - entry;
                if (span <= 0.0) return 0;

                #if defined(SHADER_API_MOBILE)
                    const int maxSteps = 8;
                #else
                    const int maxSteps = 16;
                #endif
                int steps = (int)clamp(ceil(span / 0.9), 4.0, (float)maxSteps);
                float focusStart = entry;
                float focusEnd = entry;
                int beforeSteps = 0;
                int focusSteps = 0;
                // Reserve samples at the actor even when the rest of the ray crosses hundreds of metres.
                if (_PlayerWake.w > 0)
                {
                    float3 toPlayer = _PlayerWake.xyz - input.positionWS;
                    float centreT = dot(toPlayer, rayDir);
                    float3 perpendicular = toPlayer - centreT * rayDir;
                    float reach = 1.5 * _PlayerWake.w + _PlayerWakeHalfHeight;
                    float halfChord = sqrt(max(0.0, reach * reach - dot(perpendicular, perpendicular)));
                    focusStart = clamp(centreT - halfChord, entry, exitDistance);
                    focusEnd = clamp(centreT + halfChord, entry, exitDistance);
                    float detailSpan = focusEnd - focusStart;
                    if (detailSpan > 0.01)
                    {
                        float front = focusStart - entry;
                        float back = exitDistance - focusEnd;
                        int minFront = front > 0.001 ? 1 : 0;
                        int minBack = back > 0.001 ? 1 : 0;
                        int detailBudget = front + back > 0.9 ? 3 * maxSteps / 4 : maxSteps;
                        focusSteps = min((int)ceil(detailSpan / 0.46), min(detailBudget, maxSteps - minFront - minBack));
                        int otherSteps = min(maxSteps - focusSteps, max(minFront + minBack, (int)ceil((front + back) / 0.9)));
                        beforeSteps = clamp((int)round(otherSteps * front / max(front + back, 0.001)), minFront, otherSteps - minBack);
                        steps = otherSteps + focusSteps;
                    }
                }
                float jitter = lerp(0.25, 0.75, InterleavedGradientNoise(input.positionCS.xy, 0));
                float opacityScale = _BaseColor.a * _Visibility;
                float3 ambient = 0.16 + 0.45 * SampleSH(float3(0, 1, 0));
                float3 radiance = 0;
                float transmission = 1.0;

                [loop] for (int i = 0; i < steps; ++i)
                {
                    float start = entry;
                    float stepSize = span / steps;
                    int segmentIndex = i;
                    if (focusSteps > 0)
                    {
                        if (i < beforeSteps)
                            stepSize = (focusStart - entry) / max(1, beforeSteps);
                        else if (i < beforeSteps + focusSteps)
                        {
                            start = focusStart;
                            stepSize = (focusEnd - focusStart) / focusSteps;
                            segmentIndex -= beforeSteps;
                        }
                        else
                        {
                            start = focusEnd;
                            stepSize = (exitDistance - focusEnd) / max(1, steps - beforeSteps - focusSteps);
                            segmentIndex -= beforeSteps + focusSteps;
                        }
                    }
                    float t = start + (segmentIndex + jitter) * stepSize;
                    float3 positionWS = input.positionWS + t * rayDir;
                    float crest;
                    float density = SampleDensity(positionWS, originOS + t * dirOS, crest);
                    if (density < 0.0001) continue;

                    float opacity = 1.0 - exp(-density * opacityScale * stepSize);
                    radiance += transmission * opacity * (1.0 + 0.75 * crest) * (ambient + SampleLighting(positionWS, rayDir, screenUV));
                    transmission *= 1.0 - opacity;
                    if (transmission < 0.02) break;
                }

                return half4(_BaseColor.rgb * radiance, 1.0 - transmission);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
