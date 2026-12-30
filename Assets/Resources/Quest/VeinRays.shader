Shader "Village/Vein Rays"
{
    SubShader
    {
        Tags { "Queue"="Transparent+25" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            ColorMask RGB
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float3 pos:POSITION; float2 uv:TEXCOORD0; half4 colour:COLOR; };
            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 colour:COLOR; };
            Output Vert(Input v)
            {
                Output o;
                float3 view = TransformWorldToView(v.pos);
                view.x += v.uv.x * lerp(.018,.048,v.uv.y);
                o.pos = mul(UNITY_MATRIX_P, float4(view,1));
                o.uv = v.uv;
                o.colour = v.colour;
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                half side = saturate(1-abs(i.uv.x));
                half fade = 1-i.uv.y;
                return half4(i.colour.rgb * i.colour.a * side * side * fade * (1-.4*i.uv.y), 0);
            }
            ENDHLSL
        }
    }
}