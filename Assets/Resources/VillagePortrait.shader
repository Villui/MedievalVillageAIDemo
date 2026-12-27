Shader "Hidden/VillagePortrait"
{
    Properties { _MainTex ("Albedo", 2D) = "white" {} _Tint ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Tint;
            float4x4 _PortraitVP;
            float3 _KeyDirection;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half light : TEXCOORD1; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = mul(_PortraitVP, mul(unity_ObjectToWorld, v.vertex));
                o.uv = v.texcoord.xy;
                o.light = .42 + .8 * saturate(dot(UnityObjectToWorldNormal(v.normal), _KeyDirection));
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv) * _Tint;
                clip(c.a - .3);
                return half4(c.rgb * i.light, 1);
            }
            ENDHLSL
        }
    }
}
