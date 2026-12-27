Shader "Village/Gallop Trail"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Vertex { float4 position:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Output { float4 position:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            Output Vert(Vertex v)
            {
                Output o;
                o.position=TransformObjectToHClip(v.position.xyz);
                o.color=v.color;
                o.uv=v.uv;
                return o;
            }
            half4 Frag(Output i):SV_Target {
                half core=saturate(1-abs(i.uv.y*2-1));
                half opacity=smoothstep(0,.54h,core);
                return half4(i.color.rgb*(.82h+.34h*core),i.color.a*opacity);
            }
            ENDHLSL
        }
    }
}
