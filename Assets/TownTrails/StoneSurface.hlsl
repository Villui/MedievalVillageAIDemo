// Palette meshes have tiny UV islands. Use stable local coordinates for rigid props
// and the original UVs on animated skin and clothing.
TEXTURE2D(_StoneGrain);
SAMPLER(sampler_StoneGrain);
half VillageGrain(float2 coord)
{
    return SAMPLE_TEXTURE2D(_StoneGrain, sampler_StoneGrain, coord).r - 0.5h;
}

void StoneSurface(float2 uv, float3 world, half3 normal, out SurfaceData surface)
{
    InitializeStandardLitSurfaceData(uv, surface);
    // Uniform per material. Share lighting variants across all grain styles.
    UNITY_BRANCH if (GRAIN_FABRIC || GRAIN_FINE)
    {
        float2 scale = GRAIN_FABRIC ? float2(4.5, 6.5) : float2(5, 5);
        half detail = VillageGrain(uv * scale) * (GRAIN_FABRIC ? .23h : .095h);
        surface.albedo *= 1.0h + detail;
        return;
    }
    float3 pos = GetAbsolutePositionWS(world);
    float3 p = pos * .32;
    half3 axis = normal;
    half strength = .36h;
    bool localGrain = GRAIN_PROP || GRAIN_POST || GRAIN_TARGET;
    if (localGrain)
    {
        p = TransformWorldToObject(world);
        axis = TransformWorldToObjectNormal(normal);
        if (GRAIN_TARGET)
        {
            // The combined training post is modelled in metres. Keep grain on the
            // moving mesh and run it vertically up the post, across the painted face.
            half rim = smoothstep(.20h, .40h, surface.smoothness);
            half face = smoothstep(.49h, .62h, p.y) * smoothstep(.01h, .09h, p.z);
            p *= lerp(float3(1.35, .39, 1.15), float3(.56, 1.75, 1.10), face);
            strength = lerp(lerp(.49h, .38h, face), .16h, rim);
        }
        else if (GRAIN_POST)
        {
            p *= float3(.95, .19, .95);
            strength = .42h;
        }
        else
        {
            half3 base = surface.albedo;
            half leaf = smoothstep(.015h, .12h, base.g - base.r);
            half timber = smoothstep(.025h, .2h, base.r - base.b) * (1.0h - leaf);
            p *= lerp(float3(.65, .65, .65), float3(.32, .94, .72), timber);
            strength = lerp(.35h, .18h, leaf);
        }
    }
    half3 w = axis * axis;
    w /= max(w.x + w.y + w.z, .0001h);
    half fleck = dot(half3(VillageGrain(p.zy), VillageGrain(p.xz), VillageGrain(p.xy)), w);
    if (localGrain)
    {
        // One finer, tilted sample breaks up repeated patterns on long boards.
        float2 fineUV = float2(p.x + .61 * p.z, p.y - .73 * p.z);
        half fineGrain = VillageGrain(fineUV * 2.37 + float2(.23, .57));
        fleck = .96h * fleck + .32h * fineGrain;
    }
    surface.albedo *= 1.0h + fleck * strength * half3(1.05h, 1.0h, .92h);

    if (!GRAIN_PROP && !GRAIN_TARGET)
    {
        // VikingVillage water mesh center and half-width, in metres.
        float2 offset = abs(pos.xz - float2(1.6, 205.2));
        float height = pos.y + .98873;
        half lake = 1.0h - smoothstep(86.7, 86.995, max(offset.x, offset.y));
        float top = GRAIN_POST ? .22 : .27;
        half darken = GRAIN_POST ? .28h : .24h;
        half wet = lake * (1.0h - smoothstep(.012, top, height + fleck * .064));
        surface.albedo *= 1.0h - darken * wet;
        surface.smoothness = lerp(surface.smoothness, max(surface.smoothness, .32h), wet);
    }
}
#ifndef REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
#define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
#endif
#define InitializeStandardLitSurfaceData(uvArg, dataArg) StoneSurface(uvArg, input.positionWS, input.normalWS, dataArg)
