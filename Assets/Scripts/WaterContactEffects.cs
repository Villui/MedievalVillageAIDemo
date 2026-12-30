using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Render all contacts into a water-only mask. Never submit the quads to a scene camera.
[DefaultExecutionOrder(500)]
public sealed class WaterContactEffects : MonoBehaviour
{
    const int Capacity = 128;
    struct Ring
    {
        public Vector3 center, direction;
        public float birth, duration, radius, growth, alpha, arc, seed;
    }
    sealed class Contact
    {
        public Vector3 previous, lastMark;
        public float lastTime, lastSeen, lastPulse, spacingScale = 1f, idleDelay = 2.9f;
        public bool wet;
    }
    readonly Ring[] rings = new Ring[Capacity];
    readonly Dictionary<Object, Contact> contacts = new();
    readonly List<Object> stale = new();
    readonly List<Vector3> vertices = new(Capacity * 4);
    readonly List<Vector2> coords = new(Capacity * 4);
    readonly List<Vector4> parameters = new(Capacity * 4);
    readonly List<int> indices = new(Capacity * 6);
    Collider[] nearby = new Collider[256];
    MeshCollider surface;
    CharacterController player;
    const int Resolution = 1536;
    const float Span = 24f;
    static readonly int Mask = Shader.PropertyToID("_VillageRippleMask");
    static readonly int Region = Shader.PropertyToID("_VillageRippleRegion");
    RenderTexture mask;
    CommandBuffer commands;
    Mesh mesh;
    Material material;
    int cursor;
    float nextScan, nextCleanup;

    public void Initialize(MeshCollider water, CharacterController controller)
    {
        surface = water;
        player = controller;
        var shader = Resources.Load<Shader>("WaterRipples");
        if (!shader)
        {
            Debug.LogError("WaterRipples shader missing.", this);
            enabled = false;
            return;
        }
        material = new Material(shader);
        mesh = new Mesh { name = "Water contact rings and wakes" };
        mesh.MarkDynamic();
        var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8)
            ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
        mask = new RenderTexture(Resolution, Resolution, 0, format, RenderTextureReadWrite.Linear)
        {
            name = "Village ripple mask", wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear, useMipMap = false
        };
        mask.Create();
        commands = new CommandBuffer { name = "Village ripple mask" };
    }

    bool Level(Vector3 p, out float y)
    {
        Bounds bounds = surface.bounds;
        p.y = bounds.max.y + 1;
        bool found = surface.Raycast(new Ray(p, Vector3.down), out var hit, bounds.size.y + 2);
        y = hit.point.y;
        return found;
    }

    // Sample once per pulse without changing Unity's gameplay random sequence.
    readonly System.Random random = new System.Random();
    float Vary(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

    void Emit(Vector3 p, float radius, float growth, float alpha, float duration, float speed, Vector3 travel = default)
    {
        // Freeze the source speed at emission. Existing rings keep fading independently.
        if (speed < .008f) return;
        float strength = Mathf.Sqrt(Mathf.Clamp(speed / 3f, 0f, 1.65f));
        alpha *= strength;
        growth *= .38f + .72f * strength;
        duration *= .68f + .38f * strength;
        bool arc = travel.sqrMagnitude > .00001f;
        if (arc) travel = Quaternion.Euler(0, Vary(-7f, 7f), 0) * travel;
        rings[cursor] = new Ring {
            center = p, direction = arc ? travel.normalized : Vector3.forward,
            birth = Time.time, radius = radius * Vary(.89f, 1.11f), growth = growth * Vary(.85f, 1.15f),
            alpha = alpha * Vary(.94f, 1.06f), seed = Vary(0, 64f),
            duration = duration * Vary(.87f, 1.13f), arc = arc ? 1 : 0
        };
        cursor = (cursor + 1) % Capacity;
    }

    ParticleSystem spray;
    Material sprayMaterial;

    // A kick can disturb the surface without travelling far enough to leave a wake.
    internal void EmitKick(Vector3 contact, float strength)
    {
        if (!isActiveAndEnabled || !surface || !Level(contact, out float y)
            || contact.y > y + .07f || contact.y < y - .55f) return;
        contact.y = y;
        float kick = Mathf.Clamp01(strength);
        Emit(contact, .07f + .07f * kick, .78f, .52f, 1.12f, 3f * kick * kick);
        if (kick >= .45f) Splash(contact, Mathf.InverseLerp(.45f, 1f, kick));
    }

    void Splash(Vector3 center, float power)
    {
        if (!spray)
        {
            var shader = Resources.Load<Shader>("GallopTrail");
            if (!shader) return;
            var holder = new GameObject("Shallow water droplets");
            holder.transform.SetParent(transform, false);
            holder.transform.position = center;
            spray = holder.AddComponent<ParticleSystem>();
            spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = spray.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 48;
            main.gravityModifier = 1;
            var emission = spray.emission;
            emission.enabled = false;
            var shape = spray.shape;
            shape.enabled = false;
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = sprayMaterial = new Material(shader) { renderQueue = 3100 };
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 1.15f;
            renderer.velocityScale = .012f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            spray.Play();
        }
        int count = 3 + Mathf.RoundToInt(11 * power);
        float angle = Vary(0, 360);
        for (int i = 0; i < count; i++)
        {
            Vector3 radial = Quaternion.Euler(0, angle + i * 137.5f, 0) * Vector3.forward;
            float lift = Vary(.75f, 1.15f) * (1.1f + .94f * power);
            spray.Emit(new ParticleSystem.EmitParams {
                position = center + radial * Vary(.065f, .16f) + Vector3.up * .01f,
                velocity = radial * Vary(.32f, .85f + power * .5f) + Vector3.up * lift,
                startSize = Vary(.024f, .044f) * (1 + power * .4f),
                startColor = new Color(.59f, .84f, 1f, .78f),
                startLifetime = 2 * lift / Mathf.Max(1f, -Physics.gravity.y)
            }, 1);
        }
    }

    enum Kind { Prop, Walker, Hull, Blade }

    void Sample(Object key, Vector3 bottom, float height, float radius, Kind kind)
    {
        float now = Time.time;
        bool overWater = Level(bottom, out float y);
        bool onSurface = overWater && bottom.y <= y + .018f
            && bottom.y + height >= y - .018f;
        if (!contacts.TryGetValue(key, out var c))
        {
            // Keep dry samples so the first impact has a measured approach speed.
            contacts[key] = c = new Contact { previous = bottom, lastTime = now };
        }
        float dt = now - c.lastTime;
        Vector3 delta = bottom - c.previous;
        bool fresh = dt > .25f || delta.sqrMagnitude > 16f;
        if (fresh) c.wet = false;
        Vector3 velocity = !fresh && dt > .00001f ? delta / dt : Vector3.zero;
        if (key is Collider col && col.attachedRigidbody is Rigidbody body && !body.isKinematic)
        {
            Vector3 pointVelocity = body.GetPointVelocity(bottom);
            if (pointVelocity.sqrMagnitude > velocity.sqrMagnitude) velocity = pointVelocity;
        }
        float contactSpeed = velocity.magnitude;
        c.previous = bottom;
        c.lastTime = c.lastSeen = now;
        Vector3 p = new Vector3(bottom.x, y, bottom.z);
        bool hull = kind == Kind.Hull;
        bool blade = kind == Kind.Blade;
        if (!onSurface)
        {
            if (overWater && c.wet && !hull && Mathf.Abs(bottom.y - y) < .3f)
                Emit(p, radius * .55f, .34f, .24f, .72f, contactSpeed);
            c.wet = false;
            return;
        }
        if (!c.wet)
        {
            c.wet = true;
            c.lastMark = p;
            c.lastPulse = hull ? now - Mathf.Repeat(p.x * .57f + p.z * .37f, 1.8f) : now;
            if (!hull) Emit(p, radius * .65f, blade ? .42f : .76f,
                blade ? .38f : .48f, blade ? .85f : 1.15f, contactSpeed);
            return;
        }
        if (blade) return;
        velocity.y = 0;
        float speed = velocity.magnitude;
        float distance = Vector3.Distance(p, c.lastMark);
        if (distance > 4f) { c.lastMark = p; return; }
        float spacing = hull ? .32f : Mathf.Clamp(radius * .95f, .14f, .33f);
        if (speed > .07f && distance >= spacing * c.spacingScale && now - c.lastPulse >= .075f)
        {
            c.lastMark = p;
            c.lastPulse = now;
            c.spacingScale = Vary(.8f, 1.22f);
            if (hull)
            {
                Vector3 side = Vector3.Cross(Vector3.up, velocity.normalized);
                Vector3 stern = p - velocity.normalized * .79f;
                for (int sign = -1; sign <= 1; sign += 2)
                    Emit(stern + side * (.36f * sign), .18f, .95f, .38f,
                        1.65f, speed, velocity.normalized - side * (.8f * sign));
            }
            else Emit(p, radius * .72f, .69f, .39f, 1.02f, speed, velocity);
        }
        else if (hull && speed < .07f && now - c.lastPulse > c.idleDelay)
        {
            c.idleDelay = Vary(2.2f, 3.8f);
            Emit(p, .49f, .58f, .60f, 1.55f, contactSpeed);
            c.lastPulse = now;
        }
    }

    void ScanPhysics()
    {
        Bounds b = surface.bounds;
        Vector3 extent = b.extents + Vector3.up * 1.2f;
        int n = Physics.OverlapBoxNonAlloc(b.center, extent, nearby, Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        while (n == nearby.Length && n < 8192)
        {
            nearby = new Collider[n * 2];
            n = Physics.OverlapBoxNonAlloc(b.center, extent, nearby, Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }
        for (int i = 0; i < n; i++)
        {
            Collider col = nearby[i];
            if (col == surface || col == player || (!col.attachedRigidbody && !(col is CharacterController))) continue;
            if (col.GetComponentInParent<Rowboat>()) continue; // Hull and blades are sampled separately.
            if (col.GetComponentInParent<WaterRippleSource>()) continue;
            Bounds box = col.bounds;
            Vector3 bottom = box.center - Vector3.up * box.extents.y;
            Sample(col, bottom, box.size.y, Mathf.Clamp(Mathf.Min(box.extents.x, box.extents.z), .06f, .85f), Kind.Prop);
        }
    }

    void LateUpdate()
    {
        if (!surface || !player || !mesh) return;
        if (player.enabled)
            Sample(player, player.transform.position, player.bounds.size.y, .23f, Kind.Walker);
        else contacts.Remove(player);
        foreach (var boat in Rowboat.Active)
        {
            if (boat.gameObject.scene != gameObject.scene) continue;
            Sample(boat, boat.transform.TransformPoint(0, -.16f, 0), .54f, .51f, Kind.Hull);
            foreach (var oar in boat.oars)
                if (oar) Sample(oar, oar.TransformPoint(0, 0, 1.18f), .7f, .105f, Kind.Blade);
        }
        foreach (var source in WaterRippleSource.Active)
            if (source && source.gameObject.scene == gameObject.scene)
                Sample(source, source.transform.TransformPoint(source.localPoint), 2 * source.radius, source.radius, Kind.Prop);
        if (Time.time >= nextScan)
        {
            ScanPhysics();
            nextScan = Time.time + .05f;
        }
        if (Time.time >= nextCleanup)
        {
            stale.Clear();
            foreach (var pair in contacts)
                if (!pair.Key || Time.time - pair.Value.lastSeen > .5f) stale.Add(pair.Key);
            foreach (var key in stale) contacts.Remove(key);
            nextCleanup = Time.time + 1f;
        }
        Draw();
    }

    void Draw()
    {
        vertices.Clear(); coords.Clear(); parameters.Clear(); indices.Clear();
        foreach (var wave in rings)
        {
            float age = Time.time - wave.birth;
            if (age >= wave.duration || wave.duration <= 0) continue;
            float t = age / wave.duration;
            float size = wave.radius + wave.growth * t * (1.45f - .45f * t);
            float alpha = wave.alpha * Mathf.SmoothStep(0, 1, t * 9) * (1 - t * t);
            Vector3 z = wave.direction * size;
            Vector3 x = Vector3.Cross(Vector3.up, z);
            Vector4 data = new Vector4(t, alpha, wave.arc, wave.seed);
            int k = vertices.Count;
            for (int j = 0; j < 4; j++)
            {
                float u = (j & 1) == 0 ? -1 : 1;
                float v = j < 2 ? -1 : 1;
                vertices.Add(wave.center + x * u + z * v);
                coords.Add(new Vector2(u, v));
                parameters.Add(data);
            }
            indices.Add(k); indices.Add(k+2); indices.Add(k+1);
            indices.Add(k+1); indices.Add(k+2); indices.Add(k+3);
        }
        // Snap to whole texels to keep the noise steady while the camera follows the player.
        Vector3 p = player.transform.position;
        float texel = Span / Resolution;
        Vector4 region = new Vector4(Mathf.Round(p.x / texel) * texel,
            Mathf.Round(p.z / texel) * texel, 1f / Span, 1f);
        commands.Clear();
        commands.SetRenderTarget(mask);
        commands.ClearRenderTarget(false, true, Color.clear);
        commands.SetGlobalVector(Region, region);
        if (vertices.Count > 0)
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, coords);
            mesh.SetUVs(1, parameters);
            mesh.SetTriangles(indices, 0);
            commands.DrawMesh(mesh, Matrix4x4.identity, material, 0, 0);
        }
        commands.SetGlobalTexture(Mask, mask);
        Graphics.ExecuteCommandBuffer(commands);
    }

    void OnDisable()
    {
        Shader.SetGlobalVector(Region, Vector4.zero);
        Shader.SetGlobalTexture(Mask, Texture2D.blackTexture);
    }

    void OnDestroy()
    {
        if (sprayMaterial) Destroy(sprayMaterial);
        commands?.Release();
        if (mask) { mask.Release(); Destroy(mask); }
        if (mesh) Destroy(mesh);
        if (material) Destroy(material);
    }
}
