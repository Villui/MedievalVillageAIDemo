Shader "Hidden/VikingVillage/WaterRipples"
{
    SubShader
    {
        Tags { "Queue"="Transparent+40" "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _VillageRippleRegion;
            struct Input { float3 pos : POSITION; float2 uv : TEXCOORD0; float4 data : TEXCOORD1; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 data : TEXCOORD1; };
            Output Vert(Input v)
            {
                Output o;
                float2 clipXY = (v.pos.xz - _VillageRippleRegion.xy) * (2.0 * _VillageRippleRegion.z);
                #if UNITY_UV_STARTS_AT_TOP
                clipXY.y = -clipXY.y;
                #endif
                o.pos = float4(clipXY, 0.5, 1.0);
                o.uv = v.uv;
                o.data = v.data;
                return o;
            }
            float HashCell(float2 cell)
            {
                float3 q = frac(cell.xyx * float3(.1031, .1030, .0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float WaterNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 u = frac(p);
                u = u * u * (3.0 - 2.0 * u);
                return lerp(lerp(HashCell(cell), HashCell(cell + float2(1,0)), u.x),
                            lerp(HashCell(cell + float2(0,1)), HashCell(cell + 1.0), u.x), u.y);
            }
            half4 Frag(Output i) : SV_Target
            {
                float2 p = i.uv;
                float age = i.data.x;
                // Drift smoothly through two noise scales for the life of each ring.
                float2 seed = float2(i.data.w, i.data.w * 1.731);
                float swell = WaterNoise(p * 2.7 + seed + age * float2(.51, -.37));
                float detail = WaterNoise(p * 8.5 - seed + age * float2(-.65, .84));
                float r = length(p) + (swell - .5) * .099 + (detail - .5) * .033;
                float width = max(lerp(.024, .044, detail), fwidth(r) * 1.12);
                float crest = 1 - smoothstep(.004, width, abs(r - .86));
                float echo = 1 - smoothstep(.008, width * 1.35, abs(r - .64 + .028 * (detail - .5)));
                float arc = lerp(1, 1 - smoothstep(-.35, .48, p.y), i.data.z);
                float glint = lerp(.24, 1.08, smoothstep(.12, .75, detail * .62 + swell * .38));
                float alpha = (crest + echo * lerp(.19, .52, swell)) * i.data.y * arc * glint;
                return half4(1, 1, 1, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
