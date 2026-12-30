Shader "Village/Deer Veins"
{
    SubShader
    {
        Tags { "Queue"="Transparent-100" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest Equal Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _EyeGlow;
                float _BlackExtent;
                float _ScarExtent;
                float4 _VeinState; // extent, visibility, contraction, impact
            CBUFFER_END
            struct Input { float3 pos : POSITION; float3 normal : NORMAL; float3 rest : TEXCOORD5; float2 cut : TEXCOORD0; float2 anatomy : TEXCOORD6; };
            struct Output { float4 pos : SV_POSITION; float3 rest : TEXCOORD0; float cut : TEXCOORD1; half light : TEXCOORD2; float2 anatomy : TEXCOORD3; };
            Output Vert(Input v)
            {
                Output o;
                o.pos = TransformObjectToHClip(v.pos);
                o.rest = v.rest;
                o.cut = v.cut.x;
                o.anatomy = v.anatomy;
                o.light = saturate(dot(TransformObjectToWorldNormal(v.normal), half3(.28,.92,-.27)));
                return o;
            }

            // Tapered branches share their end points, including across material seams.
            float2 Branch(float2 p, float2 a, float2 b, float width)
            {
                float2 d = b - a;
                float t = saturate(dot(p-a,d) / dot(d,d));
                float2 nearest = a+d*t;
                float lateral = length(p-nearest);
                // Travel quickly along a vessel and more slowly out into the coat.
                return float2(lateral - width * (1-.32*t), length(nearest) + 1.65*lateral);
            }

            half4 Frag(Output i) : SV_Target
            {
                // Let the infection travel over the recessed cuts and the blood trail.
                float2 p = i.rest.xz;
                float radius = length(float3(p, i.rest.y * .48)) + i.anatomy.y;
                float spread = _VeinState.x;
                float mask = (1-smoothstep(spread-.095, spread+.025, radius)) * _VeinState.y * saturate(spread*40);
                p += .012 * sin(p.yx * float2(32,26)) + .005 * sin(p.yx * 67);
                float2 root = float2(0,0), a = float2(-.055,-.15), b = float2(.031,-.34);
                float2 c = float2(-.062,-.49), d = float2(.123,.047), e = float2(-.123,.094);
                float2 rump = float2(-.03,-.69), shoulder = float2(-.218,.29);
                float2 field = Branch(p,root,a,.019);
                field = min(field, Branch(p,a,b,.016));
                field = min(field, Branch(p,b,c,.014));
                field = min(field, Branch(p,c,rump,.013));
                field = min(field, Branch(p,rump,float2(.078,-.89),.011));
                field = min(field, Branch(p,rump,float2(-.158,-.81),.010));
                field = min(field, Branch(p,b,float2(.206,-.58),.011));
                field = min(field, Branch(p,a,float2(-.214,-.262),.012));
                field = min(field, Branch(p,root,d,.016));
                field = min(field, Branch(p,d,float2(.199,-.142),.011));
                field = min(field, Branch(p,root,e,.016));
                field = min(field, Branch(p,e,shoulder,.013));
                field = min(field, Branch(p,shoulder,float2(-.19,.47),.011));
                field = min(field, Branch(p,e,float2(-.253,.034),.010));
                // The cut walls and blood trail are marked in UV0. Treat them as
                // branches so they glow and scar even away from a vein centreline.
                float dist = field.x;
                float aa = max(.002, .65*fwidth(dist));
                dist = lerp(dist, min(dist, -.009), saturate(i.cut));
                float vessel = 1-smoothstep(-aa,aa,dist);
                float halo = 1-smoothstep(0,.078,dist);
                float core = 1-smoothstep(-.012,aa,dist);
                half energy = .9 + .46*_VeinState.z + .68*_VeinState.w;
                half3 green = half3(.065,1.08,.17) * energy;
                half3 colour = green * (.32*halo*halo + .74*vessel)
                    + half3(.41,.89,.34) * core * energy;
                // The black front stays put while the luminous veins drain back.
                float arrival = field.y + i.anatomy.y + .16 * abs(i.rest.y);
                arrival = lerp(arrival, radius, i.cut);
                float black = _VeinState.y * smoothstep(arrival-.08, arrival+.28, _BlackExtent);
                float trace = 1-smoothstep(_ScarExtent-.095, _ScarExtent+.025, radius);
                float scar = step(.01,_ScarExtent) * trace * (.87*vessel + .09*halo) * (1-mask);
                // Keep faint cool highlights on the facets of the black coat.
                half3 coat = half3(.001,.0012,.0016) + half3(.004,.0045,.005)*i.light;
                coat = lerp(coat,half3(.0003,.0002,.0003),scar);
                float eyes = i.anatomy.x * _EyeGlow;
                float alpha = max(max(black, mask * max(vessel,halo)), eyes);
                half3 emission = colour * mask + half3(.28,2.4,.48) * eyes;
                return half4(coat + emission / max(.0001,alpha), alpha);
            }
            ENDHLSL
        }
    }
}