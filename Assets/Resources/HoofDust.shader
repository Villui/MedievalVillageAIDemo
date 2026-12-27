Shader "Village/Hoof Dust"
{
 SubShader
 {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
  Pass
  {
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   struct Input { float4 positionOS:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
   struct Output { float4 pos:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
   Output Vert(Input v)
   {
       Output o;
       o.pos=TransformObjectToHClip(v.positionOS.xyz);
       Light moon=GetMainLight();
       half3 light=max(.15h,SampleSH(half3(0,1,0))+moon.color*.45h);
       o.color=half4(v.color.rgb*light,v.color.a);
       o.uv=v.uv*2-1;
       return o;
   }
   half4 Frag(Output i):SV_Target
   {
       float2 p=i.uv;
       p.x+=.12*sin(6*p.y);
       p.y+=.10*cos(7*p.x);
       float soft=saturate(1-dot(p,p));
       return half4(i.color.rgb,i.color.a*soft*sqrt(soft));
   }
   ENDHLSL
  }
 }
}
