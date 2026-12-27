// The survey map spans X -512..512 and Z -192..832 at one metre per pixel.
// RG encodes a smoothed normal of the highest surface. B fades out over 6 m.
TEXTURE2D(_GroundJoins);
SAMPLER(sampler_GroundJoins);
half3 JoinData(float2 p)
{
    return SAMPLE_TEXTURE2D(_GroundJoins,sampler_GroundJoins,(p+float2(512,192))/1024).rgb;
}
half3 JoinNormal(float2 p, half3 original)
{
    half3 data=JoinData(p);
    half2 slope=(data.rg*255-128)/127;
    half3 ground=half3(slope.x,sqrt(saturate(1-dot(slope,slope))),slope.y);
    return normalize(lerp(original,ground,data.b*smoothstep(.15h,.65h,original.y)));
}

#ifndef JOIN_DEPTH
TEXTURE2D(_TownGround);
TEXTURE2D(_GroundWarp);
TEXTURE2D(_CampGround);

void JoinedGround(float2 uv,float3 world,out SurfaceData surface)
{
    InitializeStandardLitSurfaceData(uv,surface);
    float2 p=GetAbsolutePositionWS(world).xz;
    half join=JoinData(p).b;
    // The eastern road crosses two mountain meshes before tapering at X=99.
    float road=smoothstep(69,77,p.x)*(1-smoothstep(98,100,p.x))
        *(1-smoothstep(2.6,6.0,abs(p.y-(122.5-.14*(p.x-66)))));
    float weight=max(join,road);
    // Match TownGround's denser UVs around the market and CampGround's rotated axes.
    float2 warped=p+1.45*clamp(p,float2(-34,98),float2(24,157));
    float2 townUV=(warped-float2(-149.3,240.1))/float2(284.1,285.55);
    townUV.y=1-townUV.y;
    // The original triangles interpolate across the breaks in the UV scale.
    // Store just that difference to keep sub-texel precision at the trail edges.
    float2 lookup=(p-float2(-100,98))/200;
    townUV+=(SAMPLE_TEXTURE2D_LOD(_GroundWarp,sampler_GroundJoins,lookup,0).rg*255-128)/3072;
    // Slowly narrow and break up the far end instead of a straight cutoff.
    float taper=smoothstep(90,99,p.x)*road;
    townUV.y-=taper*(p.y-118.7)*.006;
    float2 campUV=(p.yx+float2(93.7,100))/200;
    float2 dx=ddx(townUV),dy=ddy(townUV),cx=ddx(campUV),cy=ddy(campUV);
    UNITY_BRANCH if(weight>.001)
    {
        float town=smoothstep(98.4,105.6,p.y);
        half3 ground=surface.albedo;
        if(town>0) ground=SAMPLE_TEXTURE2D_GRAD(_TownGround,sampler_GroundJoins,townUV,dx,dy).rgb;
        if(town<1) ground=lerp(SAMPLE_TEXTURE2D_GRAD(_CampGround,sampler_GroundJoins,campUV,cx,cy).rgb,ground,town);
        float border=min(100-abs(p.x),min(p.y+93.7,298-p.y));
        float covered=max(road,smoothstep(.1,5,border));
        float endFade=smoothstep(92,99,p.x+sin(p.y*4)*.5)*road;
        weight*=covered*(1-endFade);
        surface.albedo=lerp(surface.albedo,ground,weight);
    }

    // The hills use palette UVs. Keep their grain in metres, including the island.
    // Town and camp retain the original 52 repeats across their own trail maps.
    bool palette=_DetailAlbedoMap_ST.x<1;
    float2 detailUV=(palette ? p : uv)*_DetailAlbedoMap_ST.xy;
    half grain=SAMPLE_TEXTURE2D(_DetailAlbedoMap,sampler_DetailAlbedoMap,detailUV).r-.5h;
    half strength=2*_DetailAlbedoMapScale;
    float2 gx=ddx(p)*.32,gy=ddy(p)*.32;
    UNITY_BRANCH if(weight>.001)
    {
        half sharedGrain=SAMPLE_TEXTURE2D_GRAD(_DetailAlbedoMap,sampler_DetailAlbedoMap,p*.32,
            gx,gy).r-.5h;
        grain=lerp(grain,sharedGrain,weight);
        strength=lerp(strength,.28h,weight);
    }
    surface.albedo*=1+grain*strength;
    if(palette)
    {
        float2 offset=abs(p-float2(1.6,205.2));
        half lake=1-smoothstep(86.7,86.995,max(offset.x,offset.y));
        half wet=lake*(1-smoothstep(.012,.27,world.y+.98873+grain*.064));
        surface.albedo*=1-wet*.24h;
        surface.smoothness=wet*.32h;
    }
}
#ifndef REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
#define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
#endif
#define InitializeStandardLitSurfaceData(uvArg,dataArg) JoinedGround(uvArg,input.positionWS,dataArg)
#endif
