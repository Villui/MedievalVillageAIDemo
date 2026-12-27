Shader "Village/Campfire"
{
    Properties
    {
        _Shape("Shape: 0 flame, 1 smoke, 2 ember", Float) = 0
        _Brightness("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // Premultiplied, so fire can glow over what is behind it while smoke covers it.
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Shape, _Brightness;
            CBUFFER_END

            struct Input { float4 positionOS:POSITION; float3 normalOS:NORMAL; half4 color:COLOR; float3 uv:TEXCOORD0; };
            struct Output { float4 pos:SV_POSITION; half4 color:COLOR; float3 uv:TEXCOORD0; float fog:TEXCOORD1; float3 world:TEXCOORD2; float3 normal:TEXCOORD3; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            Output Vert(Input v)
            {
                Output o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                if (_Shape < .5)
                {
                    // Waves travel up each tongue, stronger towards its tip.
                    float h = v.uv.y, seed = v.uv.z * 31, climb = h * 3 - _Time.y * 3.2;
                    float2 sway = float2(Noise(float2(climb, seed)), Noise(float2(climb, seed + 9))) - .5;
                    world.xz += sway * .17 * h;
                }
                o.world = world;
                o.normal = TransformObjectToWorldNormal(v.normalOS);
                o.pos = TransformWorldToHClip(world);
                o.color = v.color;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 Frag(Output i) : SV_Target
            {
                float2 uv = i.uv.xy, p = uv * 2 - 1;
                float seed = i.uv.z * 31;

                if (_Shape < .5)
                {
                    // Thin at the outline, so each shape reads as glowing gas, not a solid.
                    float facing = abs(dot(normalize(i.normal), GetWorldSpaceNormalizeViewDir(i.world)));
                    float h = uv.y, angle = uv.x * 6.2831853;
                    // Rising noise tears the upper part into licks. Sampled on a circle to hide the seam.
                    float2 around = float2(cos(angle), sin(angle)) * 1.6;
                    float tear = Noise(float2(around.x + seed, h * 4 - _Time.y * 3.6))
                               + Noise(float2(around.y - seed, h * 6 - _Time.y * 4.4));
                    float alpha = lerp(.55, 1, smoothstep(.05, .6, facing)) * saturate((tear * .5 + (1 - h) * 1.15 - .72) * 2.6)
                                * i.color.a;
                    float3 colour = lerp(i.color.rgb, float3(.85, .12, .02), saturate(h * 1.4 - .5));
                    colour = lerp(colour, float3(1, .76, .28), saturate(1 - h * 2.4) * facing) * _Brightness;
                    return half4(colour * alpha, alpha * .78);
                }

                if (_Shape < 1.5)
                {
                    float billow = Noise(p * 2.2 + seed + float2(0, -_Time.y * .25));
                    float soft = saturate(1 - length(p + (billow - .5) * .5));
                    float alpha = smoothstep(0, .75, soft) * (.55 + .65 * billow) * i.color.a;
                    Light moon = GetMainLight();
                    float3 lit = i.color.rgb * max(.55, SampleSH(half3(0, 1, 0)) + moon.color * .45);
                    lit = MixFog(lit, i.fog);
                    return half4(lit * alpha, alpha);
                }

                float dotAlpha = saturate(1 - dot(p, p));
                dotAlpha *= dotAlpha * i.color.a;
                float twinkle = .75 + .25 * sin(_Time.y * 14 + seed * 7);
                return half4(i.color.rgb * _Brightness * twinkle * dotAlpha, dotAlpha * .35);
            }
            ENDHLSL
        }
    }
}
