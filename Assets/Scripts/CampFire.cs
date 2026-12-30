using UnityEngine;
using UnityEngine.Rendering.Universal;

// Flames, smoke, rising embers and a flickering light for the campfire model.
// The sizes suit the sticks inside its ring of rocks. Flame Size scales the lot.
public sealed class CampFire : MonoBehaviour
{
    [Tooltip("Middle of the fire, measured from the model's pivot.")]
    [SerializeField] Vector3 centre = new(.02f, 0f, .02f);
    [SerializeField, Range(.5f, 2f)] float flameSize = 1f;
    [Header("Light")]
    [SerializeField] Color lightColour = new(1f, .56f, .22f);
    [SerializeField, Min(0)] float lightIntensity = 2.1f;
    [SerializeField, Min(0)] float lightRange = 5f;
    [SerializeField, Range(0, .5f)] float flicker = .16f;

    [SerializeField, Range(0, .2f)] float flameDrift = .095f;
    float noiseOffset;
    Light glow;
    Transform rig;
    Material flameMaterial, smokeMaterial, emberMaterial;
    Vector3 lightHome;
    Mesh flameMesh;

    void Start()
    {
        var shader = Resources.Load<Shader>("Campfire");
        if (!shader) { Debug.LogWarning("Campfire shader missing.", this); return; }

        rig = new GameObject("Campfire effects").transform;
        rig.SetParent(transform, false);
        rig.localPosition = centre;

        // Soft transparent layers, drawn back to front: smoke, then fire, then sparks.
        smokeMaterial = Paint(shader, 1, 1f, 0);
        flameMaterial = Paint(shader, 0, 1.3f, 1);
        emberMaterial = Paint(shader, 2, 3.2f, 2);
        Flames();
        Smoke();
        Embers();
        foreach (var system in rig.GetComponentsInChildren<ParticleSystem>()) system.Play();

        lightHome = new Vector3(0, .9f, 0) * flameSize;
        var lamp = new GameObject("Firelight");
        lamp.transform.SetParent(rig, false);
        lamp.transform.localPosition = lightHome;
        glow = lamp.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = lightColour;
        glow.intensity = lightIntensity;
        glow.range = lightRange;
        glow.shadows = LightShadows.Soft;
        glow.shadowStrength = .78f;
        glow.shadowNearPlane = .14f;
        var shadows = glow.GetUniversalAdditionalLightData();
        shadows.additionalLightsShadowResolutionTier = 1;
        shadows.softShadowQuality = SoftShadowQuality.Medium;
        noiseOffset = Mathf.Repeat(transform.position.x * 7.31f + transform.position.z * 13.57f, 997f);
    }

    static Material Paint(Shader shader, float shape, float brightness, int order)
    {
        var material = new Material(shader) { renderQueue = 3000 + order };
        material.SetFloat("_Shape", shape);
        material.SetFloat("_Brightness", brightness);
        return material;
    }

    // A looping system that is already burning when the village loads.
    ParticleSystem Emitter(string name, Material material, float height, float radius,
        float rate, int limit, Vector2 life, out ParticleSystemRenderer renderer)
    {
        var go = new GameObject(name);
        go.transform.SetParent(rig, false);
        go.transform.localPosition = Vector3.up * (height * flameSize);
        var particles = go.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = particles.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 5;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
        main.startSpeed = 0;
        main.maxParticles = limit;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = particles.emission;
        emission.rateOverTime = rate;

        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius * flameSize;
        shape.rotation = new Vector3(90, 0, 0);

        renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        // The third UV value gives each particle its own flicker.
        renderer.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream> {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV, ParticleSystemVertexStream.StableRandomX });
        return particles;
    }

    static ParticleSystem.MinMaxCurve Between(float low, float high) => new(low, high);

    static void Rise(ParticleSystem particles, Vector2 up, Vector2 x, Vector2 z)
    {
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = Between(x.x, x.y);
        velocity.y = Between(up.x, up.y);
        velocity.z = Between(z.x, z.y);
    }

    static void Tint(ParticleSystem particles, GradientColorKey[] colours, GradientAlphaKey[] alphas)
    {
        var gradient = new Gradient();
        gradient.SetKeys(colours, alphas);
        var module = particles.colorOverLifetime;
        module.enabled = true;
        module.color = gradient;
    }

    static void Grow(ParticleSystem particles, params Keyframe[] keys)
    {
        var size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(keys));
    }

    // Solid tongues of flame standing in the world: they light at the foot of the
    // sticks and climb, so they look right from every side.
    void Flames()
    {
        var fire = Emitter("Flames", flameMaterial, .02f, .17f, 30, 48, new(.5f, .95f), out var renderer);
        var main = fire.main;
        main.startSize3D = true;
        main.startSizeX = Between(.15f * flameSize, .26f * flameSize);
        main.startSizeY = Between(.5f * flameSize, .9f * flameSize);
        main.startSizeZ = Between(.15f * flameSize, .26f * flameSize);
        main.startRotation3D = true;
        main.startRotationX = Between(-.08f, .08f);
        main.startRotationY = Between(0, Mathf.PI * 2);
        main.startRotationZ = Between(-.08f, .08f);
        // Drawn towards the middle as they rise, the way hot air pulls a fire together.
        Rise(fire, new(.12f * flameSize, .42f * flameSize), new(-.03f, .03f), new(-.03f, .03f));
        var velocity = fire.velocityOverLifetime;
        velocity.radial = Between(-.16f, -.05f);

        var size = fire.sizeOverLifetime;
        size.enabled = true;
        size.separateAxes = true;
        var width = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new(0, .8f), new(.25f, 1), new(1, .2f)));
        size.x = width;
        size.z = width;
        size.y = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new(0, .3f), new(.45f, 1), new(1, .7f)));

        Tint(fire,
            new[] { new GradientColorKey(new Color(1f, .7f, .2f), 0), new GradientColorKey(new Color(1f, .42f, .06f), .5f),
                    new GradientColorKey(new Color(.8f, .15f, .03f), 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .12f), new GradientAlphaKey(.75f, .65f),
                    new GradientAlphaKey(0, 1) });

        flameMesh = Tongue();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = flameMesh;
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.enableGPUInstancing = false;
        renderer.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream> {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
            ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
            ParticleSystemVertexStream.StableRandomX });
    }

    // A teardrop one unit tall with its foot at the origin, round below and pointed above.
    internal static Mesh Tongue()
    {
        const int sides = 10, rings = 12;
        var points = new Vector3[(sides + 1) * (rings + 1)];
        var uv = new Vector2[points.Length];
        var triangles = new int[sides * rings * 6];
        for (int r = 0, k = 0; r <= rings; r++)
        {
            float h = r / (float)rings;
            float radius = .66f * Mathf.Sqrt(Mathf.Clamp01(h * 3.5f)) * Mathf.Pow(1 - h, .85f);
            for (int s = 0; s <= sides; s++)
            {
                int at = r * (sides + 1) + s;
                float angle = s * Mathf.PI * 2 / sides;
                points[at] = new Vector3(Mathf.Cos(angle) * radius, h, Mathf.Sin(angle) * radius);
                uv[at] = new Vector2(s / (float)sides, h);
                if (r == rings || s == sides) continue;
                int up = at + sides + 1;
                triangles[k++] = at; triangles[k++] = up; triangles[k++] = at + 1;
                triangles[k++] = at + 1; triangles[k++] = up; triangles[k++] = up + 1;
            }
        }
        var mesh = new Mesh { name = "Flame tongue", vertices = points, uv = uv, triangles = triangles };
        mesh.RecalculateNormals();
        return mesh;
    }
    void Smoke()
    {
        var smoke = Emitter("Smoke", smokeMaterial, .85f, .08f, 6, 40, new(3.2f, 4.6f), out _);
        var main = smoke.main;
        main.startSize = Between(.3f * flameSize, .46f * flameSize);
        main.startRotation = Between(0, Mathf.PI * 2);
        // A light breeze leans the column as it climbs.
        Rise(smoke, new(.42f, .6f), new(.05f, .17f), new(0, .08f));
        Grow(smoke, new(0, .7f), new(1, 3.1f));
        var turn = smoke.rotationOverLifetime;
        turn.enabled = true;
        turn.z = Between(-.35f, .35f);
        Tint(smoke,
            new[] { new GradientColorKey(new Color(.5f, .34f, .24f), 0), new GradientColorKey(new Color(.46f, .45f, .47f), .3f),
                    new GradientColorKey(new Color(.38f, .4f, .46f), 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.34f, .18f), new GradientAlphaKey(.18f, .6f),
                    new GradientAlphaKey(0, 1) });
    }

    void Embers()
    {
        var sparks = Emitter("Embers", emberMaterial, .3f, .14f, 7, 40, new(1.1f, 2.8f), out _);
        var main = sparks.main;
        main.startSize = Between(.028f * flameSize, .055f * flameSize);
        Rise(sparks, new(.55f, 1.15f), new(-.06f, .16f), new(-.08f, .12f));
        var wander = sparks.noise;
        wander.enabled = true;
        wander.strength = .28f;
        wander.frequency = .9f;
        wander.scrollSpeed = .5f;
        Grow(sparks, new(0, 1), new(.7f, .8f), new(1, .2f));
        Tint(sparks,
            new[] { new GradientColorKey(new Color(1f, .75f, .32f), 0), new GradientColorKey(new Color(1f, .4f, .08f), .5f),
                    new GradientColorKey(new Color(.7f, .12f, .03f), 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.9f, .6f), new GradientAlphaKey(0, 1) });
    }

    void Update()
    {
        if (!glow) return;
        float t = Time.time;
        // A broad flame rocks slowly while its brightness crackles more quickly.
        float swell = Noise(t * 1.8f, 0);
        float heat = .68f * swell + .32f * Noise(t * 6.4f, 6);
        glow.intensity = lightIntensity * (1f + Mathf.Clamp(heat, -1f, 1f) * flicker);
        glow.range = lightRange * (1f + swell * flicker * .12f);
        Vector3 offset = new(Noise(t * 2.1f, 11), .65f * heat, Noise(t * 1.85f, 24));
        glow.transform.localPosition = lightHome + offset * (flameSize * flameDrift);
    }

    float Noise(float time, float channel) => Mathf.PerlinNoise(noiseOffset + channel, time) * 2f - 1f;
    void OnDestroy()
    {
        if (flameMesh) Destroy(flameMesh);
        if (flameMaterial) Destroy(flameMaterial);
        if (smokeMaterial) Destroy(smokeMaterial);
        if (emberMaterial) Destroy(emberMaterial);
    }
}
