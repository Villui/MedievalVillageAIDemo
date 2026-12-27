Shader "Village/FocusOutline"
{
    Properties
    {
        _DepthTest ("Depth test", Float) = 4
        _Compare ("Comparison", Float) = 8
        _Op ("Operation", Float) = 2
        _Channels ("Channels", Float) = 0
        _Offset ("Pixel offset", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            ZWrite Off
            ZTest [_DepthTest]
            ColorMask [_Channels]
            Stencil
            {
                Ref 2
                ReadMask 2
                WriteMask 2
                Comp [_Compare]
                Pass [_Op]
            }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Offset;
            CBUFFER_END
            float4 Vert(float3 positionOS : POSITION) : SV_POSITION
            {
                float4 clip = TransformObjectToHClip(positionOS);
                clip.xy += 2.0 * _Offset.xy * clip.w / _ScaledScreenParams.xy;
                return clip;
            }
            half4 Frag() : SV_Target { return half4(1,1,1,1); }
            ENDHLSL
        }
    }
}