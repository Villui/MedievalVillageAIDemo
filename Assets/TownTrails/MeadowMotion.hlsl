// Included after each URP pass defines its Attributes and Varyings.
// The baker needs the original resting mesh, so Meta keeps URP's stock vertex.
#if defined(MEADOW_MOTION)
    // Bounds are constant for an entire instanced draw. XYZ is the tuft's
    // bottom centre in mesh space, W is the reciprocal of its local height.
    float4 _MeadowBounds;
    // World position and bend radius. A zero radius disables the source.
    float4 _MeadowPlayer, _MeadowHorse0, _MeadowHorse1;

    float3 MeadowPush(float3 root, float4 source)
    {
        float3 delta = root - source.xyz;
        float d2 = dot(delta, delta);
        float r2 = source.w * source.w;
        float3 push = float3(0,0,0);
        UNITY_BRANCH if (d2 < r2)
        {
            float falloff = 1 - d2 / max(r2, .0001);
            // Soften the centre so the direction cannot flip abruptly as a hoof passes.
            push = float3(delta.xz * rsqrt(dot(delta.xz, delta.xz) + .0144), 1)
                * (falloff * falloff);
        }
        return push;
    }

    float3 MeadowPosition(float3 vertex)
    {
        float height = max(0, vertex.y - _MeadowBounds.y);
        float tip = saturate(height * _MeadowBounds.w);
        float3 root = GetAbsolutePositionWS(TransformObjectToWorld(_MeadowBounds.xyz));
        // Two travelling waves share a direction but vary across each patch.
        float2 wave = sin(float2(dot(root.xz, float2(.76,.38)), dot(root.xz, float2(1.81,-.92)))
            - _Time.y * float2(1.77,3.06));
        float2 wind = float2(.050,.021) * wave.x + float2(.024,-.016) * wave.y;
        float3 push = MeadowPush(root, _MeadowPlayer) + MeadowPush(root, _MeadowHorse0)
            + MeadowPush(root, _MeadowHorse1);
        float2 lateral = wind + .79 * push.xy * rsqrt(max(1, dot(push.xy,push.xy)));
        float drop = -.40 * saturate(push.z);
        // Preserve the per-instance rotation and scale, even on banks.
        float lengthWS = height * length(GetObjectToWorldMatrix()._m01_m11_m21);
        return vertex + TransformWorldToObjectDir(float3(lateral.x,drop,lateral.y) * (lengthWS * tip), false);
    }
#endif

Varyings VillageVertex(Attributes input)
{
    #if defined(MEADOW_MOTION)
        UNITY_SETUP_INSTANCE_ID(input);
        input.VILLAGE_POSITION.xyz = MeadowPosition(input.VILLAGE_POSITION.xyz);
    #endif
    return VILLAGE_BASE_VERTEX(input);
}
#undef VILLAGE_POSITION
#undef VILLAGE_BASE_VERTEX