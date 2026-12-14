Shader "ScrapWaves/GameFeel/Enemy Ground Hazard"
{
    Properties
    {
        _Body ("Body", Color) = (.1, .38, .05, 1)
        _Edge ("Readable edge", Color) = (.52, .92, .17, 1)
        _Accent ("Ripples or embers", Color) = (.74, 1, .29, 1)
        _Fire ("Fire pattern", Range(0,1)) = 0
        _Flow ("Animation speed", Range(0,4)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-15" }
        Pass
        {
            Name "GroundHazard"
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Body, _Edge, _Accent;
                half _Fire, _Flow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            float Hash(float2 x) { return frac(sin(dot(x, float2(127.1,311.7))) * 43758.5453); }
            float Noise(float2 x)
            {
                float2 i=floor(x), f=frac(x);
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }
            float RoundedBox(float2 p, float rounding)
            {
                float2 d=abs(p)-(.97-rounding);
                return length(max(d,0))+min(max(d.x,d.y),0)-rounding;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = 2*i.uv-1;
                float t = _Time.y*_Flow;
                float grain=Noise(p*23+6.2);
                float broad=Noise(p*6+14.1);
                float r=lerp(.27,.16,_Fire);
                float edge=RoundedBox(p,r)+(broad-.52)*.065+(grain-.5)*.022;
                float aa=max(.012,fwidth(edge));
                float coverage=1-smoothstep(-aa,aa*.35,edge);
                clip(coverage-.01);
                float lip=(1-smoothstep(.028,.11,abs(edge+.055)))*(.60+.40*grain);

                // Acid: a smooth, wet surface with expanding rings and sparse bubbles.
                float2 cell=p*5.5;
                float2 id=floor(cell);
                float seed=Hash(id+4.1);
                float2 center=float2(.23+.53*seed,.24+.5*Hash(id+9.2));
                float d=length(frac(cell)-center);
                float phase=frac(t*.73+seed*5.0);
                float bubble=(1-smoothstep(.012,.047,abs(d-(.035+.23*phase))))*(1-phase)*step(.56,seed);
                float ripple=pow(.5+.5*sin(length(p+float2(.13,.18))*31-t*4.5+broad*2),8);
                float film=Noise(p*7+float2(t*.22,-t*.13));
                half3 acid=lerp(_Body.rgb*.38,_Body.rgb*(.92+.48*film),smoothstep(.12,.75,broad));
                acid=lerp(acid,_Edge.rgb,lip*.88);
                acid+=_Accent.rgb*(bubble*.59+ripple*.13*film);

                // Fire: dark crust, branching incandescent fissures, and drifting embers.
                float2 q=p*5.3 + float2(.33*Noise(p*9),.3*Noise(p*9+4));
                float churn=Noise(q+float2(.12*t,-.25*t));
                float seam=1-smoothstep(.025,.109,abs(churn*.70+.30*Noise(q*2.1)-.52));
                float heat=.56+.44*Noise(p*6+float2(t*.76,t*.19));
                float2 sparks=p*12+float2(-.75*t,.53*t);
                float ember=(1-smoothstep(.025,.17,length(frac(sparks)-.5)))*step(.84,Hash(floor(sparks)));
                half3 fire=_Body.rgb*(.55+grain*.68);
                fire+=_Edge.rgb*(lip*.77+seam*heat*.71);
                fire+=_Accent.rgb*(ember*.8+seam*seam*heat*heat*.34);
                return half4(lerp(acid,fire,_Fire),coverage*lerp(.89,.94,_Fire));
            }
            ENDHLSL
        }
    }
}
