using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Cache shared Lit variants once, including scenery without colliders.
// A hit on any part activates one cutaway for its entire placed object.
internal sealed class VillageVisibility
{
    sealed class Item
    {
        public MeshRenderer renderer;
        public Material[] normal, clipped;
        public bool stationary, hadBlock;
        public Bounds cached;
        public Mesh mesh;
        public MeshCollider surface;
        public float roofProgress;
    }

    sealed class ObjectGroup
    {
        public readonly List<Item> parts = new();
        float progress;
        bool hasRoof;

        // Keep the full detection cone while the visual radius eases in or out.
        public void Animate(bool blocked, MeshRenderer roof, float height, float dt, MaterialPropertyBlock block)
        {
            float before = progress;
            progress = Mathf.MoveTowards(progress, blocked ? 1f : 0f, dt / (blocked ? .22f : .28f));
            if (progress == before && !hasRoof && !roof) return;
            hasRoof = false;
            foreach (var part in parts)
            {
                var r = part.renderer;
                if (!r) continue;
                bool revealRoof = blocked && r == roof;
                float previous = part.roofProgress;
                part.roofProgress = Mathf.Min(progress, Mathf.MoveTowards(previous,
                    revealRoof ? 1f : 0f, dt / (revealRoof ? .22f : .28f)));
                hasRoof |= part.roofProgress > 0;
                if (before == progress && previous == part.roofProgress) continue;
                if (before == 0 && progress > 0)
                {
                    part.hadBlock = r.HasPropertyBlock();
                    r.sharedMaterials = part.clipped;
                }
                r.GetPropertyBlock(block);
                if (revealRoof)
                {
                    Vector4 plane = r.transform.worldToLocalMatrix.GetRow(1);
                    plane.w -= height;
                    block.SetVector(Roof, plane);
                }
                else if (part.roofProgress == 0 && previous > 0)
                    block.SetVector(Roof, Vector4.zero);
                block.SetVector(Transition, new Vector4(Mathf.SmoothStep(0,1,progress),
                    Mathf.SmoothStep(0,1,part.roofProgress),0,0));
                r.SetPropertyBlock(progress == 0 && !part.hadBlock ? null : block);
                if (progress == 0) r.sharedMaterials = part.normal;
            }
        }
    }
    // Each top-level folder contains independent placed instances. Keep nested
    // parts (doors, handles, shutters and glass) with their instance in builds too.
    static Transform Owner(Transform part)
    {
        Transform root = part.root;
        if (root == part) return root;
        switch (root.name)
        {
            case "Props": case "Village": case "Houses": case "Fence":
            case "Plants and rocks": case "Mountains": case "Trees": case "Landscape":
                while (part.parent != root) part = part.parent;
                return part;
            default:
                return root;
        }
    }

    readonly List<ObjectGroup> groups = new();
    readonly Dictionary<Material, Material> variants = new();
    readonly MaterialPropertyBlock block = new();
    static readonly int Roof = Shader.PropertyToID("_VillageRoofPlane");
    static readonly int Focus = Shader.PropertyToID("_VillageFocus");
    static readonly int Eye = Shader.PropertyToID("_VillageEye");
    static readonly int Transition = Shader.PropertyToID("_VillageTransition");

    internal VillageVisibility(Transform actor)
    {
        var shader = Resources.Load<Shader>("HouseCutaway");
        if (!shader || !shader.isSupported) return;
        var grass = Resources.Load<Material>("Roadside/MeadowGrass");
        var owners = new Dictionary<Transform, ObjectGroup>();
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
        {
            if (r.gameObject.scene != actor.gameObject.scene || r.transform.IsChildOf(actor)) continue;
            if (r.name.StartsWith("Grass_0",System.StringComparison.Ordinal))
            {
                VillageVerge.BindPlacedGrass(r,grass);
                continue;
            }
            // Keep every villager intact, including rigid hair and clothing accessories.
            if (r.GetComponentInParent<VillagerAppearance>(true)) continue;
            var animator = r.GetComponentInParent<Animator>(true);
            if (animator && animator.isHuman) continue;
            var target = r.GetComponentInParent<IVillageMeleeTarget>(true);
            if (target is HarvestTree tree ? tree.CanHit : target != null) continue;
            if (r.GetComponentInParent<Rowboat>(true) || r.GetComponentInParent<VillageWagon>(true)) continue;
            // Saddle, bridle and reins stay solid, like the horse wearing them.
            if (r.GetComponentInParent<VillageHorse>(true)) continue;
            string name = r.name;
            if (name.StartsWith("Plane_") || name.StartsWith("Water") ||
                name.StartsWith("Board_") || name.StartsWith("ModularWood_") ||
                name.StartsWith("Tile") || name == "Island plank floor") continue;
            var original = r.sharedMaterials;
            Material[] clipped = null;
            for (int i = 0; i < original.Length; i++)
            {
                var m = original[i];
                bool stone = m && m.shader.name == "Village/Weathered Stone";
                if (!m || (!stone && m.shader.name != "Universal Render Pipeline/Lit") ||
                    m.name == "TownTrails") continue;
                if (!variants.TryGetValue(m, out var copy))
                {
                    copy = stone ? new Material(m) : new Material(shader);
                    if (stone) copy.EnableKeyword("STONE_CUTAWAY");
                    else copy.CopyPropertiesFromMaterial(m);
                    copy.name = m.name + " (sight line)";
                    variants.Add(m, copy);
                }
                clipped ??= (Material[])original.Clone();
                clipped[i] = copy;
            }
            if (clipped == null || !r.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
            Transform owner = Owner(r.transform);
            if (!owners.TryGetValue(owner, out var group))
            {
                group = new ObjectGroup();
                owners.Add(owner, group);
                groups.Add(group);
            }
            group.parts.Add(new Item {
                mesh = filter.sharedMesh, surface = r.GetComponent<MeshCollider>(),
                renderer = r, normal = original, clipped = clipped,
                stationary = r.isPartOfStaticBatch, cached = r.bounds
            });
        }
    }

    // Objects such as foliage have no gameplay colliders. Share a query-only
    // copy per mesh in an isolated physics scene and test in mesh coordinates.
    readonly Dictionary<Mesh, MeshCollider> probes = new();
    Scene queryScene;

    MeshCollider Probe(Mesh mesh)
    {
        if (probes.TryGetValue(mesh, out var collider)) return collider;
        if (!queryScene.IsValid())
            queryScene = SceneManager.CreateScene("Village sight queries",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        var go = new GameObject(mesh.name + " (sight test)");
        SceneManager.MoveGameObjectToScene(go, queryScene);
        collider = go.AddComponent<MeshCollider>();
        collider.sharedMesh = mesh;
        probes.Add(mesh, collider);
        return collider;
    }

    bool Blocks(Item item, Bounds bounds, Vector3 eye, Vector3 target, float minHeight)
    {
        Vector3 delta = target - eye;
        float distance = delta.magnitude;
        Ray ray = new Ray(eye, delta);
        if (!bounds.IntersectRay(ray, out float near) || near >= distance) return false;

        MeshCollider c = item.surface;
        if (c && c.enabled && !c.convex && c.sharedMesh == item.mesh)
            return c.Raycast(ray, out var hit, distance * .998f) && hit.point.y > minHeight;

        Matrix4x4 inverse = item.renderer.worldToLocalMatrix;
        Vector3 origin = inverse.MultiplyPoint3x4(eye);
        Vector3 local = inverse.MultiplyVector(delta);
        return Probe(item.mesh).Raycast(new Ray(origin, local), out _, local.magnitude * .998f);
    }


    // Sample a cone with its tip at the player. Keep casts facing the player
    // so the visible side of a one-sided wall is tested, even off axis.
    readonly Vector3[] coneStarts = new Vector3[12];
    const float ConeHalfAngle = 10f;

    void BuildCone(Vector3 eye, Vector3 focus, float radius, ref Bounds corridor)
    {
        Vector3 axis = eye - focus;
        Vector3 right = Vector3.Cross(Vector3.up, axis);
        if (right.sqrMagnitude < .0001f) right = Vector3.right;
        right.Normalize();
        Vector3 up = Vector3.Cross(axis.normalized, right);
        float spread = axis.magnitude * Mathf.Tan(ConeHalfAngle * Mathf.Deg2Rad);
        for (int i = 0; i < coneStarts.Length; i++)
        {
            bool outer = i < 8;
            float angle = (outer ? i * 45f : (i - 8) * 90f + 22.5f) * Mathf.Deg2Rad;
            float offset = spread * (outer ? 1f : .5f);
            Vector3 rim = eye + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * offset;
            // Stop at the projected cutaway boundary. Beyond it a hit would
            // activate the shader on an object outside the visible opening.
            coneStarts[i] = Vector3.Lerp(focus, rim, radius / (radius + offset));
            corridor.Encapsulate(coneStarts[i]);
        }
    }

    bool BlocksCone(Item item, Bounds bounds, Vector3 focus, float minHeight)
    {
        foreach (var start in coneStarts)
            if (Blocks(item, bounds, start, focus, minHeight)) return true;
        return false;
    }


    internal void Update(Transform actor, Camera camera, TowerLadder occupied, bool seated)
    {
        var shell = HouseInterior.RoofAt(actor, out float height);
        if (occupied && occupied.HasDeck && occupied.Local(actor.position).y > 2.85f)
        {
            shell = occupied.GetComponent<MeshRenderer>();
            height = 5.34f;
        }
        float dt = Time.deltaTime;
        Vector3 eye = camera.transform.position;
        Vector3 focus = actor.position + Vector3.up * (seated ? .37f : .73f);
        // The visible opening stays independent of the detection angle.
        float radius = seated ? 2.4f : 2.96f;
        Shader.SetGlobalVector(Focus, new Vector4(focus.x, focus.y, focus.z, radius));
        Shader.SetGlobalVector(Eye, new Vector4(eye.x, eye.y, eye.z, actor.position.y + .08f));
        float minHeight = actor.position.y + .08f;
        Vector3 head = focus + Vector3.up * (seated ? .39f : .53f);
        Vector3 hips = focus - Vector3.up * (seated ? .16f : .29f);
        Bounds corridor = new Bounds(eye, Vector3.zero);
        corridor.Encapsulate(head);
        corridor.Encapsulate(hips);
        BuildCone(eye, focus, radius, ref corridor);
        foreach (var group in groups)
        {
            MeshRenderer blockedRoof = null;
            bool blocked = false;
            foreach (var item in group.parts)
            {
                var r = item.renderer;
                if (!r || (blocked && r != shell)) continue;
                Bounds bounds = item.stationary ? item.cached : r.bounds;
                bool candidate = bounds.max.y > minHeight && corridor.Intersects(bounds)
                    && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy
                    && (camera.cullingMask & (1 << r.gameObject.layer)) != 0;
                bool needed = candidate
                    && (Blocks(item, bounds, eye, focus, minHeight)
                        || Blocks(item, bounds, eye, head, minHeight)
                        || Blocks(item, bounds, eye, hips, minHeight));
                if (needed && r == shell) blockedRoof = r;
                if (!blocked && candidate && !needed) needed = BlocksCone(item, bounds, focus, minHeight);
                blocked |= needed;
            }
            group.Animate(blocked, blockedRoof, height, dt, block);
        }

    }

    internal void Clear()
    {

        foreach (var group in groups) group.Animate(false, null, 0, 1f, block);
    }

    internal void Dispose()
    {
        Clear();
        if (queryScene.IsValid() && queryScene.isLoaded) SceneManager.UnloadSceneAsync(queryScene);
        foreach (var copy in variants.Values) Object.Destroy(copy);
    }
}


