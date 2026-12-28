#ifndef VILLAGE_WATER_RIPPLES_INCLUDED
#define VILLAGE_WATER_RIPPLES_INCLUDED
TEXTURE2D(_VillageRippleMask);
SAMPLER(sampler_VillageRippleMask);
float4 _VillageRippleRegion;
float4 _VillageShoreBlood;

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
    float2 shore = pos - _VillageShoreBlood.xy;
    [branch] if (_VillageShoreBlood.w > 0 && dot(shore, shore) < 4.0)
    {
        float t = _Time.y * .55;
        shore += .085 * sin(shore.yx * float2(6, 8) + float2(t, -t));
        shore.x += .27 * shore.y;
        float stain = 1.0 - smoothstep(.12, 1.1, length(shore * float2(1.25, .92)));
        stain *= .84 + .12 * sin(shore.x * 11 + sin(shore.y * 9 + t) + t);
        WaterColor = lerp(WaterColor, float3(.19, .004, .008), stain);
        WaterAlpha = lerp(WaterAlpha, .92, stain);
    }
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
