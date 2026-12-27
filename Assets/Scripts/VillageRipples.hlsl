#ifndef VILLAGE_WATER_RIPPLES_INCLUDED
#define VILLAGE_WATER_RIPPLES_INCLUDED
TEXTURE2D(_VillageRippleMask);
SAMPLER(sampler_VillageRippleMask);
float4 _VillageRippleRegion;

void VillageRipples_float(float3 WaterColor, float WaterAlpha, float3 ObjectPoint,
                          out float3 Tint, out float Opacity)
{
    Tint = WaterColor;
    Opacity = WaterAlpha;
    #if !defined(SHADERGRAPH_PREVIEW)
    float2 pos = TransformObjectToWorld(ObjectPoint).xz;
    float2 uv = (pos - _VillageRippleRegion.xy) * _VillageRippleRegion.z + .5;
    float2 margin = min(uv, 1.0 - uv);
    float fade = smoothstep(0.0, .055, min(margin.x, margin.y));
    float wave = SAMPLE_TEXTURE2D(_VillageRippleMask, sampler_VillageRippleMask, saturate(uv)).r;
    wave *= fade * _VillageRippleRegion.w;
    // Preserve the original ripple contrast over both clear shallows and deep water.
    Opacity = WaterAlpha + wave * (1.0 - WaterAlpha);
    Tint = lerp(WaterColor, float3(.63, .93, 1.0), wave / max(Opacity, .0001));
    #endif
}
void VillageRipples_half(half3 WaterColor, half WaterAlpha, half3 ObjectPoint,
                         out half3 Tint, out half Opacity)
{
    float3 c;
    float a;
    VillageRipples_float(WaterColor, WaterAlpha, ObjectPoint, c, a);
    Tint = c;
    Opacity = a;
}
#endif
