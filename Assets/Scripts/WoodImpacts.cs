using UnityEngine;

// Independent lifetime keeps landed splinters alive when the trunk is removed.
public sealed class WoodImpacts : MonoBehaviour
{
    int health, previousHealth, MaxHealth;
    readonly (float time, string text, float drift)[] popups = new (float, string, float)[4];
    int nextPopup;
    float lastHit = -10;
    Camera view;
    GUIStyle label;
    Vector3 labelAnchor;
    Transform owner;
    static Mesh cubeMesh;

    public static WoodImpacts Create(Transform source)
    {
        if (!cubeMesh)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.SetActive(false);
            cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(cube);
        }
        var go = new GameObject("Wood impact effects");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, source.gameObject.scene);
        go.transform.position = source.position;
        var effects = go.AddComponent<WoodImpacts>();
        effects.owner = source;
        effects.SetupSplinters(cubeMesh);
        return effects;
    }

    public void Hit(GameObject attacker, int amount, int before, int after, int maximum,
        Vector3 labelPoint, Vector3 contact, Vector3 direction)
    {
        labelAnchor = labelPoint;
        MaxHealth = maximum;
        previousHealth = before;
        health = after;
        view = attacker.GetComponentInChildren<Camera>();
        popups[nextPopup] = (Time.time, amount.ToString(), nextPopup % 2 == 0 ? 13f : -13f);
        nextPopup = (nextPopup + 1) % popups.Length;
        lastHit = Time.time;
        if (attacker.TryGetComponent<PlayerEquipment>(out var equipment)) equipment.PlayWoodChop();
        ScatterSplinters(contact, direction);
    }

    public void Burst(Vector3 from, Vector3 to, int count)
    {
        lastHit = Time.time;
        for (int i = 0; i < count; ++i)
            EmitChip(Vector3.Lerp(from, to, Random.value) + Random.insideUnitSphere * .095f,
                Random.insideUnitSphere * .95f + Vector3.up * Random.Range(.35f, 1.25f),
                new Vector3(.02f, Random.Range(.05f, .16f), .015f));
    }

    public void DummyBurst(Transform post)
    {
        for (int i = 0; i < 80; i++)
        {
            Vector2 disc = Random.insideUnitCircle * .45f;
            Vector3 local = i < 60
                ? new Vector3(disc.x, 1.12f + disc.y, .08f)
                : new Vector3(Random.Range(-.08f, .08f), Random.Range(.1f, 1f), -.08f);
            Vector3 radial = (local - Vector3.up * .94f + Random.insideUnitSphere * .37f).normalized;
            Vector3 velocity = post.TransformDirection(radial) * Random.Range(1.6f, 4.1f);
            velocity.y = Mathf.Abs(velocity.y) * .23f + Random.Range(.25f, .9f);
            // Keep the upward kick while dropping debris close to the post.
            velocity.x *= .22f;
            velocity.z *= .22f;
            EmitChip(post.TransformPoint(local), velocity, new Vector3(.022f, Random.Range(.06f, .18f), .016f));
        }
    }

    void LateUpdate()
    {
        UpdateSplinters();
        if (countActive == 0 && Time.time - lastHit > 2f) Destroy(gameObject);
    }

    // One mesh particle batch, no per-chip GameObjects or rigidbodies.
    const int Capacity = 192;
    const float Step = 1f / 30f;
    struct Chip
    {
        public Vector3 position, previous, velocity, spin;
        public float age, rest;
    }
    readonly Chip[] motion = new Chip[Capacity];
    readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[Capacity];
    readonly RaycastHit[] surfaces = new RaycastHit[12];
    int countActive;
    float accumulator;
    ParticleSystem chips;
    Material chipMaterial;
    Collider water;

    void SetupSplinters(Mesh wood)
    {
        var surface = GameObject.Find("Landscape/Water");
        if (surface) water = surface.GetComponent<MeshCollider>();
        var emitter = new GameObject("Wood splinters");
        emitter.transform.SetParent(transform, false);
        chips = emitter.AddComponent<ParticleSystem>();
        chips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = chips.main;
        main.playOnAwake = false;
        main.maxParticles = Capacity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSize3D = true;
        main.startRotation3D = true;
        var emission = chips.emission;
        emission.enabled = false;
        var shape = chips.shape;
        shape.enabled = false;
        var renderer = chips.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.mesh = wood;
        chipMaterial = new Material(Resources.Load<Shader>("WoodChips"));
        renderer.sharedMaterial = chipMaterial;
        renderer.receiveShadows = true;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        chips.Play(false);
        chips.Pause(false);
    }

    void EmitChip(Vector3 position, Vector3 velocity, Vector3 size)
    {
        if (countActive == Capacity) return;
        motion[countActive] = new Chip {
            position = position, previous = position, velocity = velocity, spin = Random.onUnitSphere * Random.Range(300f, 950f)
        };
        particles[countActive++] = new ParticleSystem.Particle {
            position = position, rotation3D = Random.rotation.eulerAngles, startSize3D = size,
            startLifetime = 10, remainingLifetime = 10, startColor = Color.white
        };
    }

    void AdvanceChip(ref Chip chip, ref ParticleSystem.Particle particle)
    {
        chip.age += Step;
        chip.previous = chip.position;
        if (chip.rest > 0) return;
        Vector3 delta = chip.velocity * Step + Physics.gravity * (.55f * Step * Step);
        chip.velocity += Physics.gravity * (1.1f * Step);
        particle.rotation3D += chip.spin * Step;
        // Sweep the entire segment so thin boards are caught even during slow frames.
        int n = Physics.RaycastNonAlloc(chip.position, delta.normalized, surfaces, delta.magnitude,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        int nearest = -1;
        for (int i = 0; i < n; i++)
        {
            var hit = surfaces[i];
            if (hit.collider == water || hit.collider is CharacterController ||
                (owner && hit.collider.transform.IsChildOf(owner)) || hit.normal.y < .35f) continue;
            if (nearest < 0 || hit.distance < surfaces[nearest].distance) nearest = i;
        }
        if (nearest < 0)
        {
            chip.position += delta;
            return;
        }
        var ground = surfaces[nearest];
        chip.position = ground.point + ground.normal * (particle.startSize3D.z * .5f + .002f);
        particle.rotation3D = (Quaternion.FromToRotation(Vector3.forward, ground.normal) *
            Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.forward)).eulerAngles;
        chip.rest = chip.age;
        chip.velocity = Vector3.zero;
    }

    void UpdateSplinters()
    {
        if (countActive == 0) return;
        accumulator += Time.deltaTime;
        int steps = Mathf.FloorToInt(accumulator / Step);
        accumulator -= steps * Step;
        for (int i = countActive - 1; i >= 0; i--)
        {
            ref Chip chip = ref motion[i];
            ref ParticleSystem.Particle particle = ref particles[i];
            for (int j = 0; j < steps; j++) AdvanceChip(ref chip, ref particle);
            // Discard stray chips that fly beyond the playable ground.
            float fade = chip.rest > 0 ? (chip.age - chip.rest - 3f) / .85f : (chip.age - 2f) / .5f;
            if (fade >= 1)
            {
                countActive--;
                chip = motion[countActive];
                particle = particles[countActive];
                continue;
            }
            particle.position = chip.rest > 0 ? chip.position : Vector3.Lerp(chip.previous, chip.position, accumulator / Step);
            particle.startColor = new Color(1, 1, 1, 1f - Mathf.Clamp01(fade));
        }
        chips.SetParticles(particles, countActive);
    }

    void ScatterSplinters(Vector3 contact, Vector3 direction)
    {
        Vector3 outward = -direction.normalized;
        int count = Random.Range(7, 12);
        for (int i = 0; i < count; i++)
        {
            EmitChip(contact + outward * .045f + Random.insideUnitSphere * .035f,
                outward * Random.Range(.25f, .65f) + Vector3.up * Random.Range(.22f, .85f)
                + Random.insideUnitSphere * .4f,
                new Vector3(Random.Range(.009f, .023f), Random.Range(.04f, .11f), Random.Range(.008f, .018f)));
        }
    }

    static Color HealthColor(float fraction)
    {
        float degrees = fraction >= .5f
            ? Mathf.Lerp(60f, 120f, Mathf.InverseLerp(.5f, 1f, fraction))
            : Mathf.Lerp(0f, 60f, Mathf.InverseLerp(.15f, .5f, fraction));
        return Color.HSVToRGB(degrees / 360f, .92f, .96f);
    }

    static void Paint(Rect rect, Color color, float alpha)
    {
        color.a *= alpha;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
    }

    void OnGUI()
    {
        float age = Time.time - lastHit;
        if (Time.timeScale == 0 || !view || age >= 2f || Event.current.type != EventType.Repaint) return;
        GUI.skin.font = GameFont.Regular;
        Vector3 p = view.WorldToScreenPoint(labelAnchor);
        if (p.z <= 0) return;

        Color old = GUI.color;
        float x = Mathf.Round(p.x), y = Mathf.Round(Screen.height - p.y) - 10;
        float fade = health == 0 ? 0f : Mathf.Clamp01((2f - age) / .4f);
        Paint(new Rect(x - 43, y, 86, 9), new Color(.05f,.035f,.025f,.95f), fade);
        Paint(new Rect(x - 41, y + 2, 82, 5), new Color(.24f,.1f,.075f), fade);
        float fraction = Mathf.Lerp(previousHealth, health, Mathf.SmoothStep(0f, 1f, age / .16f)) / MaxHealth;
        float fill = 82f * fraction;
        float trail = Mathf.Lerp(82f * previousHealth / MaxHealth, fill, Mathf.SmoothStep(0, 1, (age - .08f) / .32f));
        Paint(new Rect(x - 41, y + 2, trail, 5), new Color(1f,.8f,.45f), fade);
        if (fill > 0) Paint(new Rect(x - 41, y + 2, fill, 5), HealthColor(fraction), fade);

        label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        label.normal.textColor = Color.white;
        foreach (var hit in popups)
        {
            float t = (Time.time - hit.time) / .85f;
            if (t >= 1f || hit.text == null) continue;
            float alpha = Mathf.Clamp01((1 - t) * 3);
            label.fontSize = Mathf.RoundToInt(19 + 8 * Mathf.Clamp01(1 - t * 5));
            Rect rect = new Rect(x - 30 + hit.drift * t, y - 40 - 46 * t, 60, 38);
            GUI.color = new Color(0, 0, 0, .9f * alpha);
            GUI.Label(new Rect(rect.x + 1, rect.y + 2, rect.width, rect.height), hit.text, label);
            GUI.color = new Color(1f, .9f, .64f, alpha);
            GUI.Label(rect, hit.text, label);
        }
        GUI.color = old;
    }

    void OnDestroy()
    {
        if (chipMaterial) Destroy(chipMaterial);
    }
}
