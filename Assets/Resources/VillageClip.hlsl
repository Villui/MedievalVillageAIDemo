// Only called from camera passes. The original Lit shadow caster and Meta pass
// keep the complete mesh, including roof geometry.
float4 _VillageEye;
float4 _VillageFocus;
float4 _VillageRoofPlane;
float4 _VillageTransition; // x: opening radius, y: roof reveal

void VillageClip(float4 pixel)
{
    if (dot(_WorldSpaceCameraPos - _VillageEye.xyz, _WorldSpaceCameraPos - _VillageEye.xyz) > .001)
        return;

    float2 uv = GetNormalizedScreenSpaceUV(pixel.xy);
    float depth = pixel.z;
    #if !UNITY_REVERSED_Z
        depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
    #endif
    float3 world = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
    // Keep a faint roof silhouette using the same coverage in all camera passes.
    float roofHeight = dot(_VillageRoofPlane, float4(world, 1));
    float roof = smoothstep(0.0, .19, roofHeight) * _VillageTransition.y;

    // Project the circle through foreground geometry only. Reject the floor
    // and anything behind the player, even on a large single-mesh building.
    float3 sight = _VillageFocus.xyz - _VillageEye.xyz;
    float3 ray = world - _VillageEye.xyz;
    float t = dot(ray, sight) / max(.001, dot(sight, sight));
    float3 offset = ray - t * sight;
    float radius = _VillageFocus.w * t * _VillageTransition.x;
    float opening = 0.0;
    if (radius > 0 && world.y > _VillageEye.w && t > 0 && t < .998)
    {
        float r2 = dot(offset, offset) / max(1e-6, radius * radius);
        opening = 1.0 - smoothstep(.66, 1.0, sqrt(saturate(r2)));
    }

    // Leave the roof visible even when the circle covers the whole building.
    float roofOpacity = lerp(.22, .09, opening);
    float opacity = lerp(1.0 - opening, roofOpacity, roof);
    float threshold = frac(52.9829189 * frac(dot(floor(pixel.xy), float2(.06711056, .00583715))));
    if (opacity <= threshold) discard;
}
