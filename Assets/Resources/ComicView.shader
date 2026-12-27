Shader "Hidden/Village/ComicView"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Comic
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _InkSettings;
            float4 _RideMotion;
            float _Saturation;
            static const float3 LumaWeights = float3(.2126, .7152, .0722);

            // Pair depth with visible contrast to pick up paint, foliage and water.
            float2 EdgeSample(float2 uv)
            {
                float depth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float3 rgb = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
                return float2(depth, sqrt(max(0, dot(rgb, LumaWeights))));
            }

            half4 Comic(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float4 source = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                float2 span = _BlitTexture_TexelSize.xy * max(.65, _InkSettings.x * _ScaledScreenParams.y / 1080);
                float2 a = EdgeSample(uv + span);
                float2 b = EdgeSample(uv - span);
                span.y = -span.y;
                float2 c = EdgeSample(uv + span);
                float2 d = EdgeSample(uv - span);
                float2 edge = max(abs(a-b), abs(c-d));
                float nearZ = min(min(a.x,b.x),min(c.x,d.x));
                float silhouette = smoothstep(.009, .034, edge.x / max(nearZ,.1));
                float detail = smoothstep(.045,.17,edge.y);
                float ink = max(silhouette, detail * .79) * _InkSettings.y;

                // Lift shadow midtones before stepping perceptual brightness. Keep
                // the step boundaries soft so moving lights don't make hard rings.
                float3 rgb = max(source.rgb, 0);
                float luma = dot(rgb, LumaWeights);
                float value = sqrt(luma);
                float lifted = value * (1 + .34 * (1 - smoothstep(.02,.65,value)));
                float band = lifted * _InkSettings.z;
                float shaded = (floor(band) + smoothstep(.28,.72,frac(band))) / _InkSettings.z;
                float tone = lerp(lifted, shaded, _InkSettings.w * smoothstep(.015,.105,value));
                rgb = max(0, lerp(luma.xxx, rgb, _Saturation)) * (tone*tone / max(luma, .000001));
                // Keep bright highlights and the white interaction outline readable.
                ink *= 1 - .85 * smoothstep(.65,.97,value);
                rgb = lerp(rgb, rgb * float3(.038,.045,.072), ink);
                // Blur along the projected direction of travel towards
                // the rear of the view, keeping the rider and central scene sharp.
                float speed = _RideMotion.z;
                float2 border = min(uv, 1-uv);
                float edgeDistance = min(border.x,border.y);
                UNITY_BRANCH if (speed > .001 && edgeDistance < .25*speed)
                {
                    float fade = 1-smoothstep(0,.25*speed,edgeDistance);
                    float2 dir = _RideMotion.xy;
                    #if UNITY_UV_STARTS_AT_TOP
                        dir.y = -dir.y;
                    #endif
                    float2 stepUV = dir * _BlitTexture_TexelSize.xy * (speed*2.15*fade);
                    float3 blur=source.rgb*2;
                    [unroll] for(int k=1;k<=2;k++)
                    {
                        blur+=SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv+k*stepUV,0).rgb;
                        blur+=SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv-k*stepUV,0).rgb;
                    }
                    rgb=lerp(rgb,blur/6,.53*fade*speed);

                }
                return half4(rgb, source.a);
            }
            ENDHLSL
        }
    }
}