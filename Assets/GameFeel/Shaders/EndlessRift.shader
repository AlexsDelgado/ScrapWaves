Shader "ScrapWaves/GameFeel/Endless Rift"
{
    Properties
    {
        [HDR] _HotColor ("Molten seams", Color) = (2.5, .39, .035, 1)
        _CrustColor ("Fractured crust", Color) = (.24, .067, .032, 1)
        _DepthColor ("Depth", Color) = (.014, .008, .012, 1)
        _RiftBasis ("Width and length axes (world XZ)", Vector) = (1, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Name "EndlessRiftSurface"
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _HotColor, _CrustColor, _DepthColor;
                float4 _RiftBasis;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 openingEdges : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 openingEdges : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.uv = i.uv;
                o.positionWS = TransformObjectToWorld(i.positionOS);
                o.openingEdges = i.openingEdges;
                return o;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(.1031, .11369));
                p += dot(p, p.yx + 19.19);
                return frac((p.x + p.y) * p.x);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 h = frac(p);
                h = h * h * (3 - 2 * h);
                return lerp(lerp(Hash21(cell), Hash21(cell + float2(1, 0)), h.x),
                    lerp(Hash21(cell + float2(0, 1)), Hash21(cell + 1), h.x), h.y);
            }

            float RiftDistance(float2 p, float2 edges)
            {
                // Edges come from the same mesh rows used for gameplay hit detection.
                return min(min(p.x - edges.x, edges.y - p.x), (.91 - abs(p.y)) * 2.5);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float along = p.y;
                float t = _Time.y;
                float2 turbulenceUV = float2(p.x * 9 + 10, along * 20 + 15);
                float rough = Noise(turbulenceUV * 2.8);
                float grain = Noise(turbulenceUV * 7.1);
                float wallDistance = RiftDistance(p, i.openingEdges);
                float aa = max(.004, fwidth(wallDistance));
                float rimMask = smoothstep(-.19, aa, wallDistance);
                clip(rimMask - .008);
                float interior = smoothstep(-aa, aa * 1.5, wallDistance);
                float lip = 1 - smoothstep(.02, .18, abs(wallDistance - .017));
                float innerWall = (1 - smoothstep(.035, .29, wallDistance)) * interior;

                float layer = Noise(float2(p.x * 8 + along * 3, along * 14 - t * .66));
                float flow = Noise(float2(p.x * 12 + layer * 2, along * 25 - t * 1.1));
                float drift = .67 + .33 * sin(along * 29 - t * 2.15 + layer * 6);
                float filaments = smoothstep(.57, .86, flow) * smoothstep(.33, .70, layer);
                float thinSeam = (1 - smoothstep(aa, aa + .034, abs(wallDistance - .022))) * (.30 + .70 * flow);

                half3 crust = _CrustColor.rgb * (.54 + .68 * rough + .13 * grain);
                // Re-evaluate the hole at a lower apparent depth. At a shallow viewing angle
                // the bottom shifts behind the rim and exposes the opposite cutaway wall.
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float2 viewInRift = float2(dot(view.xz, _RiftBasis.xy), dot(view.xz, _RiftBasis.zw));
                float2 shift = clamp(viewInRift / max(.32, abs(view.y)), -2.6, 2.6);
                float2 recessed = p - shift * float2(.115, .065);
                float bottom = RiftDistance(recessed, i.openingEdges);
                float darkCore = smoothstep(-.08, .38, bottom);
                float exposedWall = interior * (1 - darkCore);
                float striation = .76 + .24 * sin((wallDistance - bottom) * 51 + layer * 2 + rough * 3);
                half3 cutRock = lerp(half3(.11, .085, .073), _CrustColor.rgb, .26 + .34 * innerWall)
                    * (.45 + .70 * rough) * striation;
                cutRock *= (.24 + .76 * smoothstep(-.09, .21, wallDistance));
                half3 color = lerp(crust, _DepthColor.rgb * (.72 + .65 * rough), interior);
                color = lerp(color, cutRock, exposedWall);
                color += _CrustColor.rgb * innerWall * (.46 + .45 * grain);
                color += _HotColor.rgb * (lip * .10 + thinSeam * (.16 + .24 * drift));
                color += _HotColor.rgb * filaments * exposedWall * (.07 + .16 * innerWall);

                float alpha = saturate(interior * .97 + (1 - interior) * rimMask * (.56 + .22 * rough));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
