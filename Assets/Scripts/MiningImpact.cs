using UnityEngine;
using UnityEngine.Rendering;

// Reuse two world-space emitters across swings, with no physics bodies per chip.
public sealed class MiningImpact : MonoBehaviour
{
    static MiningImpact current;
    ParticleSystem sparks, stones;
    Material hot, rock;

    public static void Play(Vector3 contact, Vector3 outward)
    {
        if (!current)
        {
            current = new GameObject("Mining impacts").AddComponent<MiningImpact>();
            current.Configure();
        }
        outward.Normalize();
        current.transform.position = contact + outward * .07f;
        current.Burst(current.sparks, outward, 13, true);
        current.Burst(current.stones, outward, 7, false);
    }

    void Configure()
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.SetActive(false);
        Mesh mesh = cube.GetComponent<MeshFilter>().sharedMesh;
        Destroy(cube);
        Shader lit = Resources.Load<Shader>("WoodChips");
        rock = new Material(lit) { name = "Stone chips", color = new Color(.55f, .56f, .61f) };
        // Vertex tint supplies the cooling gradient. Keep the existing lit shader as a build fallback.
        Shader glow = Shader.Find("UI/Default");
        hot = new Material(glow ? glow : lit) { name = "Pick sparks", color = Color.white * (glow ? 1f : 12f) };
        sparks = Emitter(hot, mesh, true);
        stones = Emitter(rock, mesh, false);
    }

    ParticleSystem Emitter(Material material, Mesh mesh, bool spark)
    {
        var obj = new GameObject(material.name);
        obj.transform.SetParent(transform, false);
        var ps = obj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1;
        main.maxParticles = 48;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = spark ? .75f : 1f;
        main.startSize3D = true;
        main.startRotation3D = true;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        var render = ps.GetComponent<ParticleSystemRenderer>();
        render.renderMode = ParticleSystemRenderMode.Mesh;
        render.mesh = mesh;
        render.sharedMaterial = material;
        render.alignment = spark ? ParticleSystemRenderSpace.Velocity : ParticleSystemRenderSpace.World;
        render.receiveShadows = !spark;
        render.shadowCastingMode = ShadowCastingMode.Off;
        var gradient = new Gradient();
        gradient.SetKeys(new[] {
            new GradientColorKey(spark ? new Color(1,.95f,.6f) : Color.white, 0),
            new GradientColorKey(spark ? new Color(1,.28f,.035f) : Color.white, .8f)
        }, new[] {new GradientAlphaKey(1,0), new GradientAlphaKey(1,.55f), new GradientAlphaKey(0,1)});
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        fade.color = gradient;
        if (!spark)
        {
            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.quality = ParticleSystemCollisionQuality.Medium;
            collision.enableDynamicColliders = false;
            collision.bounce = .18f;
            collision.dampen = .6f;
            collision.lifetimeLoss = .18f;
            collision.collidesWith = Physics.DefaultRaycastLayers;
        }
        return ps;
    }

    void Burst(ParticleSystem ps, Vector3 outward, int count, bool spark)
    {
        ps.Play(false);
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = (outward + Random.insideUnitSphere * .96f).normalized;
            float size = Random.Range(.03f, .067f);
            var p = new ParticleSystem.EmitParams {
                position = transform.position + Random.insideUnitSphere * .035f,
                velocity = direction * (spark ? Random.Range(1.7f,4.2f) : Random.Range(.6f,1.6f))
                    + Vector3.up * Random.Range(.25f,1.65f),
                startLifetime = spark ? Random.Range(.1f,.27f) : Random.Range(.58f,.92f),
                startSize3D = spark ? new Vector3(.012f,.012f,Random.Range(.052f,.14f))
                    : new Vector3(size, size*.64f, size*1.35f),
                rotation3D = spark ? Vector3.zero : Random.rotation.eulerAngles,
                angularVelocity3D = spark ? Vector3.zero : Random.onUnitSphere * 560f
            };
            ps.Emit(p,1);
        }
    }

    void OnDestroy()
    {
        if (hot) Destroy(hot);
        if (rock) Destroy(rock);
    }
}
