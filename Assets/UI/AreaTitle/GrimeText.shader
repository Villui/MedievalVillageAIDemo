// Draws UI Toolkit text as usual, then wears it with stains, grain and small chips.
// Used by the area title through GrimeText.mat (see AreaTitle.uss).
Shader "Village/UI Grime Text"
{
    Properties
    {
        _Stain ("Stain strength", Range(0, 1)) = 0.5
        _Grain ("Grain strength", Range(0, 1)) = 0.45
        _Chips ("Chipped amount", Range(0, 1)) = 0.3
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex uie_std_vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _UIE_FORCE_GAMMA
            #pragma multi_compile_local _UIE_TEXTURE_SLOT_COUNT_8 _UIE_TEXTURE_SLOT_COUNT_4 _UIE_TEXTURE_SLOT_COUNT_2 _UIE_TEXTURE_SLOT_COUNT_1
            #pragma multi_compile_local _ _UIE_RENDER_TYPE_SOLID _UIE_RENDER_TYPE_TEXTURE _UIE_RENDER_TYPE_TEXT _UIE_RENDER_TYPE_GRADIENT
            #include "UnityCG.cginc"
            #include "Internal/UnityUIE.cginc"

            float _Stain, _Grain, _Chips;

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            // Smooth random blobs, one cell per unit.
            float Noise(float2 p)
            {
                float2 cell = floor(p), t = frac(p);
                t = t * t * (3 - 2 * t);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), t.x),
                            lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), t.x), t.y);
            }

            UIE_FRAG_T Frag(v2f i) : SV_Target
            {
                UIE_FRAG_T color = uie_std_frag(i);
                // Screen pixels as they would be at 1080p, so the wear keeps its size.
                float2 p = i.pos.xy * (1080 / _ScreenParams.y);

                float stain = smoothstep(.35, .75, Noise(p / 14) * .65 + Noise(p / 5) * .35);
                color.rgb *= lerp(1, half3(.55, .47, .36), stain * _Stain * 1.6);
                color.rgb *= 1 - _Grain * Hash(floor(p / 1.5));
                color.a *= 1 - step(1 - _Chips * .6, Noise(p / 2.5 + 37)) * .85;
                return color;
            }
            ENDCG
        }
    }
}
