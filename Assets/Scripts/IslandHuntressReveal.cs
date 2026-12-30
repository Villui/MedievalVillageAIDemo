using UnityEngine;

// After the first talk on the island: the deer's wound glows, the body jerks, and
// Astrid kneels and puts her knife through its heart.
public sealed partial class IslandHuntress
{
    // Times in seconds from the start of the scene, in the order things happen.
    const float GlowStart = .6f, TwitchStart = 1.2f,
        HeadTurn = 2.4f, BodyTurn = 3.7f, StepUp = 4.3f,
        KneelStart = 5.6f, KneelTime = 1.5f,
        ReachBelt = 6.55f, Grab = 7.38f, Draw = 7.69f, ClearBelt = 8.15f, ForwardSwing = 8.82f, Overhead = 9.65f,
        Push = Overhead + .09f, Strike = Push + .18f, Deepest = Strike + .09f,
        Pull = Strike + .72f, Seat = Pull + 1.8f,
        Withdraw = Pull + .78f, RiseTime = 1.4f, Length = Seat + .78f;
    // Where the glowing wound and the heart are, from the deer's resting place.
    static readonly Vector3 Wound = AnimalSite + new Vector3(.16f, .2f, .22f);
    static readonly Color Green = new(.3f, 1f, .35f);

    float clock = -1;
    internal bool Revealing => clock >= 0 && clock < Length;

    Vector3 standFrom, standTo;
    Quaternion turnFrom, turnTo;
    Transform neck, chest;
    VillageLegs pose;
    Material veinMaterial;
    static readonly int ScarExtent = Shader.PropertyToID("_ScarExtent");
    static readonly int EyeGlow = Shader.PropertyToID("_EyeGlow");
    static readonly int BlackExtent = Shader.PropertyToID("_BlackExtent");
    float infectedRadius;
    static readonly int VeinState = Shader.PropertyToID("_VeinState");
    Transform knife, belt;

    internal void BeginReveal()
    {
        clock = 0;
        Vector3 away = Vector3.ProjectOnPlane(transform.position - Wound, Vector3.up).normalized;
        turnFrom = transform.rotation;
        turnTo = Quaternion.LookRotation(-away);
        Vector3 herRight = turnTo * Vector3.right;
        standFrom = transform.position;
        standTo = new Vector3(Wound.x, standFrom.y, Wound.z) + away * .64f - herRight * .14f;
        var animator = GetComponent<Animator>();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        // Built while she still faces the player, so her feet step round with her.
        pose = new VillageLegs(transform, null);
        pose.BothKnees = false;
        ReadyCarcass();
        BuildGlow();
        belt = EquipKnife(transform);
        if (belt) knife = belt.GetChild(0);
    }
    static float Ease(float from, float to, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));

    void PlayReveal(float dt)
    {
        clock += dt;
        Twitch();
        Glow();

        // First only her head goes to the deer, then the rest of her follows.
        Vector3 before = transform.position;
        transform.SetPositionAndRotation(
            Vector3.Lerp(standFrom, standTo, Ease(StepUp, StepUp + 1.1f, clock)),
            Quaternion.Slerp(turnFrom, turnTo, Ease(BodyTurn, BodyTurn + 1.3f, clock)));
        pose.Pose(transform.eulerAngles.y, 20, true, (transform.position - before) / dt, 1.5f, 3, 0, 0);
        LookAtDeer(Ease(HeadTurn, HeadTurn + .9f, clock) * (1 - Ease(KneelStart, KneelStart + KneelTime, clock)));

        // Down on the right knee, holding there for the blow, then up again.
        float down = VillageLegs.GraspTime * Mathf.InverseLerp(KneelStart, KneelStart + KneelTime, clock);
        if (clock > Withdraw)
            down = Mathf.Lerp(VillageLegs.GraspTime, VillageLegs.GatherTime, Mathf.InverseLerp(Withdraw, Withdraw + RiseTime, clock));
        // Bending towards a point short of the wound keeps her head and chest back from it.
        Vector3 bendTo = Vector3.Lerp(Wound, transform.position + transform.forward * .3f + Vector3.up * .3f, .12f);
        pose.KneelByDeer(bendTo, down);
        // Lead the draw with the shoulder, then put her weight behind the strike.
        if (spine)
        {
            float open = Ease(ReachBelt - .3f, Grab, clock) - Ease(Draw, Overhead, clock)
                + .65f * (Ease(Pull, Withdraw + .5f, clock) - Ease(Seat, Length, clock));
            float extract = Ease(Draw - .09f, ClearBelt, clock) - Ease(ClearBelt, ForwardSwing, clock);
            float wind = Ease(ClearBelt, Overhead, clock) - Ease(Push - .065f, Strike, clock);
            float drive = Ease(Push - .06f, Deepest, clock) - Ease(Deepest, Pull, clock);
            float press = Ease(Push, Strike + .12f, clock) - Ease(Deepest, Withdraw, clock);
            float kneeling = Ease(KneelStart, ReachBelt, clock) - Ease(Withdraw, Seat, clock);
            // Open the shoulder to clear the hip, then let the chest lead the hand down.
            Quaternion shift = Quaternion.AngleAxis(24 * open + 2 * extract + 11 * wind - 7 * press, Vector3.up)
                * Quaternion.AngleAxis(-(23 * open + 29 * wind + 12) * kneeling - 5 * press, transform.right)
                * Quaternion.AngleAxis(1.5f * extract + 4 * wind - 4 * drive, transform.forward);
            spine.rotation = shift * spine.rotation;
            if (chest)
            {
                float recoil = Ease(Deepest, Deepest + .16f, clock) - Ease(Deepest + .16f, Pull, clock);
                chest.rotation = Quaternion.AngleAxis(-7 * drive + 3 * recoil, Vector3.up)
                    * Quaternion.AngleAxis(6 * drive - 3 * recoil - 1.5f * extract, transform.right) * chest.rotation;
            }
            if (head)
            {
                Vector3 gaze = Wound - head.position;
                head.rotation = Quaternion.Slerp(head.rotation, Quaternion.LookRotation(gaze) * headLevel, kneeling * .85f);
            }
        }

        // Her left hand settles on the deer's neck and holds it down.
        if (body)
        {
            float laid = Ease(KneelStart + .2f, KneelStart + 1.2f, clock) * (1 - Ease(Withdraw, Withdraw + .7f, clock));
            Vector3 neckAt = body.transform.TransformPoint(neckNow);
            pose.Rest(neckAt, Vector3.ProjectOnPlane(neckAt - transform.position, Vector3.up).normalized, laid);
        }
        Knife();
        if (clock >= Length) EndReveal();
    }

    // Run something, such as a portrait photograph, with her head held level.
    internal void WithHeadRaised(System.Action action)
    {
        if (!head) { action(); return; }
        Quaternion spineWas = spine ? spine.rotation : Quaternion.identity, headWas = head.rotation;
        if (spine) spine.Rotate(transform.right, -25 * lean, Space.World);
        head.rotation = transform.rotation * headLevel;
        try { action(); }
        finally
        {
            if (spine) spine.rotation = spineWas;
            head.rotation = headWas;
        }
    }

    // How the head sits on an upright body, taken from the pose the model was built in.
    Quaternion LevelHead()
    {
        foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            int index = System.Array.IndexOf(skin.bones, head);
            if (index < 0) continue;
            return Quaternion.Inverse(transform.rotation) * skin.transform.rotation
                * skin.sharedMesh.bindposes[index].inverse.rotation;
        }
        return Quaternion.Inverse(transform.rotation) * head.rotation;
    }

    void Knife()
    {
        if (!knife || clock < KneelStart) return;
        Vector3 forward = transform.forward, right = transform.right, up = Vector3.up;
        Vector3 waiting = pose.RightShoulder + right * .16f - up * .38f + forward * .06f;
        float reach = Ease(ReachBelt, Grab, clock) - Ease(Seat + .16f, Length, clock);
        Vector3 handle = Vector3.Lerp(waiting, belt.position, reach);
        // Clear the belt by a few centimetres, then swing from the shoulder in a
        // vertical plane. The elbow, rather than the hand, travels out to her side.
        float draw = Ease(Draw, ClearBelt, clock);
        float arc = Ease(ClearBelt - .12f, Overhead, clock);
        float back = Ease(Withdraw, Seat, clock);
        Vector3 start = handle;
        handle += (-belt.forward * .054f + right * .032f) * draw;
        if (arc > 0)
        {
            Vector3 shoulder = pose.RightShoulder;
            Vector3 delta = handle - shoulder;
            float x = Vector3.Dot(delta, forward);
            float y = delta.y;
            float pitch = Mathf.Lerp(Mathf.Atan2(y, x), 32f * Mathf.Deg2Rad, arc);
            float radius = Mathf.Lerp(Mathf.Sqrt(x*x + y*y), .435f, arc);
            float side = Mathf.Lerp(Vector3.Dot(delta, right), .105f, arc);
            // Shorten the downward part of the arc so the blade clears her knee.
            float rise = Mathf.Lerp(y, radius * Mathf.Sin(pitch), arc * arc);
            handle = shoulder + right * side + forward * (radius * Mathf.Cos(pitch)) + up * rise;
        }
        Vector3 axis = (right * .34f + up - forward * .24f).normalized;
        float fall = Mathf.InverseLerp(Push, Strike, clock);
        float depth = .29f - .12f * Ease(Strike, Deepest, clock) + .21f * Ease(Pull, Withdraw, clock);
        handle = Vector3.Lerp(handle, Wound + axis * depth, fall * fall * (2 - fall));
        handle = Vector3.Lerp(handle, start, back)
            + (right * .24f + up * .19f) * Mathf.Sin(Mathf.PI * back);
        float aim = Ease(ClearBelt - .06f, Overhead, clock) - Ease(Withdraw, Seat - .25f, clock);
        Quaternion rotation = Quaternion.Slerp(belt.rotation, Quaternion.LookRotation(-axis, right), aim);
        float held = Ease(KneelStart, KneelStart + .7f, clock) - Ease(Seat + .22f, Length, clock);
        float closed = Ease(Grab, Draw - .055f, clock) - Ease(Seat, Seat + .22f, clock);
        pose.GripKnife(handle, rotation, held, closed, draw * (1 - Ease(Push, Strike, clock)));
        float carried = Ease(Grab, Draw, clock) - Ease(Seat, Seat + .15f, clock);
        knife.SetPositionAndRotation(Vector3.Lerp(belt.position, pose.RightGrip, carried), rotation);
    }

    // Her chest comes part of the way round, and neck and head do the rest, nearly level.
    void LookAtDeer(float weight)
    {
        if (weight <= 0 || !head) return;
        Vector3 to = Wound - head.position, flat = Vector3.ProjectOnPlane(to, Vector3.up);
        float turn = Mathf.Clamp(Vector3.SignedAngle(transform.forward, flat, Vector3.up), -100, 100) * weight;
        float nod = Mathf.Clamp(Mathf.Atan2(-to.y, flat.magnitude) * Mathf.Rad2Deg, 0, 14) * weight;
        if (spine) spine.rotation = Quaternion.AngleAxis(turn * .2f, Vector3.up) * spine.rotation;
        if (chest) chest.rotation = Quaternion.AngleAxis(turn * .18f, Vector3.up) * chest.rotation;
        Quaternion half = Quaternion.AngleAxis(turn * .28f, Vector3.up);
        Vector3 across = Quaternion.AngleAxis(turn * .66f, Vector3.up) * transform.right;
        foreach (var joint in new[] { neck, head })
        {
            if (!joint) continue;
            joint.rotation = Quaternion.AngleAxis(nod * .5f, across) * half * joint.rotation;
        }
    }
    void Glow()
    {
        // Swells and throbs, flares as the knife goes in, then dies away.
        // Pull back sharply at impact, then ease the last stretch into the wound.
        float timeLeft = 1f - Mathf.InverseLerp(Strike, Seat, clock);
        float remaining = timeLeft * (.32f + .68f * timeLeft);
        float visibility = Ease(GlowStart, GlowStart + 1.3f, clock);
        float power = visibility * remaining;
        float pulse = clock < Strike ? twitchPower : 0f;
        float flare = Ease(Strike - .04f, Strike + .02f, clock) * (1 - Ease(Strike + .02f, Strike + .5f, clock));
        float build = Ease(TwitchStart, Strike, clock);
        float flicker = (Mathf.PerlinNoise(clock * 16f, 4.7f) - .5f) * (.18f + .25f * pulse) * remaining;
        float throb = .9f + .34f * build + .64f * pulse + flicker;
        float extent = (.12f + .79f * build + .028f * pulse) * remaining;
        Shine(extent, power * throb + flare, remaining);
        if (!veinMaterial || !moving) return;
        // The coat remembers the furthest spread. Only the glow retracts all the way.
        if (clock < Strike) infectedRadius = Mathf.Max(infectedRadius, extent);
        else veinMaterial.SetFloat(ScarExtent, infectedRadius);
        float blackRadius = infectedRadius * 1.13f + .18f * Ease(.65f, .93f, infectedRadius)
            - .03f * (1f - remaining);
        veinMaterial.SetFloat(BlackExtent, blackRadius);
        float eyes = Ease(BodyTurn, KneelStart, clock) * (1f - Ease(Strike, Strike + .95f, clock));
        veinMaterial.SetFloat(EyeGlow, eyes);
        veinMaterial.SetVector(VeinState, new Vector4(extent, visibility, pulse, flare));
    }

    void BuildGlow()
    {
        var veins = Resources.Load<Shader>("Quest/DeerVeins");
        if (veins && moving)
        {
            veinMaterial = new Material(veins);
            // Store wound-relative coordinates on the animated copy only.
            var skin = new Vector3[restPoints.Length];
            Quaternion frame = Quaternion.Euler(0, -36, 0);
            for (int i = 0; i < skin.Length; i++)
                skin[i] = frame * (body.transform.TransformPoint(restPoints[i]) - Wound);
            moving.SetUVs(5, skin);
            // The head is folded close to the wound. Delay the infection along the neck
            // and mark the eye surfaces on the animated copy, leaving the prefab intact.
            var anatomy = new Vector2[skin.Length];
            for (int i = 0; i < skin.Length; i++)
                anatomy[i].y = .075f * skull[i].x + .235f * skull[i].y;
            var surfaces = body.GetComponent<MeshRenderer>().sharedMaterials;
            for (int i = 0; i < surfaces.Length && i < moving.subMeshCount; i++)
            {
                // Deer_Eye_Lighter is the surrounding fur. Only light the eyeball and its highlight.
                if (!surfaces[i]) continue;
                string surface = surfaces[i].name;
                if (surface != "Deer_Eye_Black" && surface != "Deer_Eye_White") continue;
                foreach (int vertex in moving.GetTriangles(i)) anatomy[vertex].x = 1f;
            }
            moving.SetUVs(6, anatomy);
            // Share the animated mesh so the residual marks stay on the carcass after the reveal.
            var overlay = new GameObject("Veins and scars");
            overlay.transform.SetParent(body.transform, false);
            overlay.AddComponent<MeshFilter>().sharedMesh = moving;
            var renderer = overlay.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var layers = new Material[moving.subMeshCount];
            System.Array.Fill(layers, veinMaterial);
            renderer.sharedMaterials = layers;
            infectedRadius = 0;
            veinMaterial.SetFloat(ScarExtent, 0);
            veinMaterial.SetFloat(BlackExtent, 0);
            BuildRays(skin);
        }
    }

    // Each ray is pinned to one triangle so a twitch carries its light along.
    struct VeinAnchor
    {
        public int a, b, c;
        public Vector3 weights;
        public float radius, seed;
        public Vector3 Sample(Vector3[] vertices) =>
            vertices[a] * weights.x + vertices[b] * weights.y + vertices[c] * weights.z;
    }

    readonly Light[] spills = new Light[3];
    VeinAnchor[] anchors;
    Mesh rays;
    Vector3[] rayVertices;
    Color[] rayColours;
    Material rayMaterial;

    void BuildRays(Vector3[] skin)
    {
        // Points along the centre lines in DeerVeins.shader, before its small bends.
        Vector2[] sites = {
            new(0,0), new(.031f,-.34f), new(-.03f,-.69f), new(-.055f,-.15f),
            new(-.123f,.094f), new(.123f,.047f), new(-.062f,-.49f), new(-.14f,-.21f),
            new(.116f,-.456f), new(-.218f,.29f), new(-.046f,-.59f),
            new(-.012f,-.245f), new(.16f,-.046f), new(-.04f,-.084f),
            new(.024f,-.79f), new(-.169f,.188f)
        };
        anchors = new VeinAnchor[sites.Length];
        var random = new System.Random();
        int[] triangles = moving.triangles;
        rayVertices = new Vector3[sites.Length * 4];
        rayColours = new Color[rayVertices.Length];
        var uv = new Vector2[rayVertices.Length];
        var indices = new int[sites.Length * 6];
        for (int i = 0; i < sites.Length; i++)
        {
            anchors[i] = Pin(sites[i], skin, triangles);
            anchors[i].seed = i * 19f + (float)random.NextDouble() * 12f;
            int k = i * 4, j = i * 6;
            uv[k] = new(-1,0); uv[k+1] = new(1,0);
            uv[k+2] = new(-1,1); uv[k+3] = new(1,1);
            indices[j] = k; indices[j+1] = k+1; indices[j+2] = k+2;
            indices[j+3] = k+2; indices[j+4] = k+1; indices[j+5] = k+3;
        }
        var shader = Resources.Load<Shader>("Quest/VeinRays");
        if (shader) rayMaterial = new Material(shader);
        rays = new Mesh { name = "Vein rays", vertices = rayVertices, uv = uv, triangles = indices };
        rays.MarkDynamic();
        for (int i = 0; i < spills.Length; i++)
        {
            var light = spills[i] = new GameObject("Vein spill").AddComponent<Light>();
            light.transform.SetParent(carcass.transform, false);
            light.type = LightType.Point;
            light.color = Green;
            light.shadows = LightShadows.None;
            light.enabled = false;
        }
    }

    static VeinAnchor Pin(Vector2 site, Vector3[] skin, int[] triangles)
    {
        Vector2 p = site;
        for (int i = 0; i < 6; i++)
            p = site - new Vector2(.012f * Mathf.Sin(p.y*32) + .005f * Mathf.Sin(p.y*67),
                                    .012f * Mathf.Sin(p.x*26) + .005f * Mathf.Sin(p.x*67));
        float top = float.NegativeInfinity;
        VeinAnchor anchor = new() { radius = float.PositiveInfinity };
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
            Vector3 u = skin[b] - skin[a], v = skin[c] - skin[a];
            float det = u.x*v.z - u.z*v.x;
            if (Mathf.Abs(det) < .0000001f) continue;
            float x = p.x - skin[a].x, z = p.y - skin[a].z;
            float s = (x*v.z - z*v.x)/det, t = (z*u.x - x*u.z)/det;
            if (s < 0 || t < 0 || s+t > 1) continue;
            float y = skin[a].y + u.y*s + v.y*t;
            if (y <= top) continue;
            top = y;
            anchor = new VeinAnchor { a=a, b=b, c=c, weights=new(1-s-t,s,t),
                radius = new Vector3(p.x, y*.48f, p.y).magnitude };
        }
        return anchor;
    }

    void Shine(float extent, float energy, float remaining)
    {
        if (!rays) return;
        var vertices = settled || clock < TwitchStart ? restPoints : points;
        for (int i = 0; i < anchors.Length; i++)
        {
            var anchor = anchors[i];
            float strength = energy * Ease(anchor.radius - .025f, anchor.radius + .095f, extent);
            Vector3 root = body.transform.TransformPoint(anchor.Sample(vertices));
            if (i < spills.Length)
            {
                Light light = spills[i];
                light.enabled = strength > .001f;
                light.transform.position = root + Vector3.up * (.115f * remaining);
                light.range = Mathf.Max(.01f, .58f * remaining);
                light.intensity = .072f * strength;
            }
            // Slow changes in reach, faster flicker, sampled independently for each branch.
            float seed = anchor.seed;
            float tempo = .95f + .28f * Mathf.Sin(seed);
            float phase = clock * tempo;
            float sway = Mathf.Sin(seed + phase * 3f);
            float stretch = Mathf.PerlinNoise(seed, phase * 3.8f);
            float shimmer = Mathf.PerlinNoise(seed + 6.7f, phase * 10f);
            float height = (.14f + .19f * stretch + .05f * Mathf.Sin(seed * 4f)) * remaining;
            float brightness = Mathf.Lerp(.38f, 1.42f, Mathf.InverseLerp(.16f, .84f, shimmer));
            Vector3 direction = Vector3.up + new Vector3(.34f * Mathf.Cos(i * 4), 0, .34f * Mathf.Sin(i * 4)) + body.transform.right * (.1f * sway);
            int k = i * 4;
            rayVertices[k] = rayVertices[k+1] = root;
            rayVertices[k+2] = rayVertices[k+3] = root + direction * height;
            Color colour = new(.28f, 1f, .37f, strength * brightness);
            for (int j = k; j < k+4; j++) rayColours[j] = colour;
        }
        if (!rayMaterial || energy <= 0) return;
        rays.vertices = rayVertices;
        rays.colors = rayColours;
        rays.RecalculateBounds();
        Graphics.RenderMesh(new RenderParams(rayMaterial) { receiveShadows = false,
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off }, rays, 0, Matrix4x4.identity);
    }

    // Quaternius' dagger (CC0), sized and turned so the blade runs along +Z from the grip.
    internal static Transform EquipKnife(Transform actor)
    {
        var animator = actor.GetComponent<Animator>();
        if (!animator || !animator.isHuman) return null;
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform loop = hips.Find("Knife loop");
        if (loop) return loop;
        var model = Resources.Load<GameObject>("Quest/HunterDagger");
        if (!model) { Debug.LogWarning("Quest/HunterDagger is missing.", actor); return null; }
        loop = new GameObject("Knife loop").transform;
        loop.SetPositionAndRotation(hips.position + actor.right * .16f + Vector3.up * .085f + actor.forward * .015f,
            Quaternion.LookRotation(Vector3.down - actor.forward * .35f + actor.right * .1f, actor.right));
        loop.SetParent(hips, true);
        var handle = new GameObject("Hunting knife").transform;
        handle.SetParent(loop, false);
        Instantiate(model, handle, false);
        return loop;
    }

    void EndReveal()
    {
        clock = Length;
        ResetCarcass();
        ClearReveal();
        // She stays where she rose, watching the deer until the player talks.
        facing = transform.rotation;
        lean = 0;
    }
    void ClearReveal()
    {
        foreach (var light in spills) if (light) Destroy(light.gameObject);
        if (knife) knife.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        if (rays) Destroy(rays);
        if (rayMaterial) Destroy(rayMaterial);
    }
}
