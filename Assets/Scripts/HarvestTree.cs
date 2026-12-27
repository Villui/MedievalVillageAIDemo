using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class HarvestTree : MonoBehaviour, IVillageMeleeTarget
{
    [Header("Standing tree")]
    [Tooltip("Trees inside the village walls or on the house island remain protected.")]
    [SerializeField] bool choppable = true;
    [SerializeField, Min(1)] int treeHealth = 30;
    [Tooltip("Maximum angular speed in radians per second while falling.")]
    [SerializeField, Min(.1f)] float fallSpeed = 1.18f;
    [SerializeField, Range(0f, 2f)] float hitShakeDegrees = .8f;
    [Header("Fallen log")]
    [SerializeField, Min(1)] int logHits = 3;
    [Tooltip("Zero uses the length of the log, yielding 3 to 10 wood.")]
    [SerializeField, Range(0, 100)] int woodYield;
    [Header("References")]
    [SerializeField] CapsuleCollider trunkCollider;
    [SerializeField] GameObject stumpPrefab;
    [SerializeField] HarvestTree fallingPrefab;
    [SerializeField] WoodResource wood;
    enum Phase { Standing, Falling, Down, Spent }
    Phase phase;
    int health;
    float radius, length;
    WoodImpacts effects;
    MeshFilter shape;
    Mesh cutMesh;
    float hingeOffset;

    void OnDestroy()
    {
        if (cutMesh) Destroy(cutMesh);
    }
    public bool CanHit => phase == Phase.Down || (phase == Phase.Standing && choppable && !protectedArea && shape);
    bool protectedArea;
    public bool IsLog => phase == Phase.Down;

    // World-space boundaries from the palisades and the detached house island.
    internal static bool Protected(Vector3 p) =>
        (p.x >= -29 && p.x <= 20.6f && p.z >= 105.8f && p.z <= 159) ||
        (p.x >= -24 && p.x <= 18 && p.z >= 160 && p.z <= 210);

    void Awake()
    {
        // The separate physics prefab receives its dimensions from the cut tree.
        if (!trunkCollider) return;
        protectedArea = gameObject.scene.name == "VikingVillage" && Protected(transform.position);
        health = treeHealth;
        shape = trunkCollider.GetComponent<MeshFilter>();
        var scale = trunkCollider.transform.lossyScale;
        radius = Mathf.Clamp(trunkCollider.radius * Mathf.Max(scale.x, scale.z), .065f, .52f);
        length = Mathf.Clamp(shape.sharedMesh.bounds.size.y * scale.y * .72f, 1.05f, 7f);
    }

    public void ReceiveHit(GameObject attacker, int damage, Vector3 contact, Vector3 direction)
    {
        if (!CanHit || damage <= 0 || !attacker || !attacker.TryGetComponent<PlayerEquipment>(out var player)
            || !player.HasAxe) return;
        int previous = health;
        health = Mathf.Max(0, health - (IsLog ? 1 : damage));
        if (!effects) effects = WoodImpacts.Create(transform);
        effects.Hit(attacker, damage, previous, health, IsLog ? logHits : treeHealth,
            contact + Vector3.up * (IsLog ? .72f : 1.05f), contact, direction);
        if (!IsLog)
        {
            ResetShake();
            if (health > 0 && hitShakeDegrees > 0)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, direction).normalized;
                if (axis != Vector3.zero)
                {
                    restRotation = transform.localRotation;
                    shake = StartCoroutine(Shake(axis));
                }
            }
        }
        if (health > 0) return;
        if (IsLog) Split(player);
        else Fell(player, direction);
    }

    Coroutine shake;
    Quaternion restRotation;

    // Move both LODs together around the base. Only struck trees run this routine.
    IEnumerator Shake(Vector3 axis)
    {
        Quaternion start = transform.rotation;
        const float duration = .42f;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            float fade = 1f - t / duration;
            float angle = hitShakeDegrees * Mathf.Sin(30f * t) * fade * fade;
            transform.rotation = Quaternion.AngleAxis(angle, axis) * start;
            yield return null;
        }
        transform.localRotation = restRotation;
        shake = null;
    }

    void OnDisable() => ResetShake();

    void ResetShake()
    {
        if (shake == null) return;
        StopCoroutine(shake);
        shake = null;
        transform.localRotation = restRotation;
    }

    void Fell(PlayerEquipment player, Vector3 aim)
    {
        phase = Phase.Spent;
        Vector3 root = transform.position;
        // The imported trees are sunk into overlapping landscape meshes.
        // Place the hinge above the highest bank at this trunk, not below the ground.
        float ground = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(root + Vector3.up * 1.5f, Vector3.down, 3f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.normal.y > .3f && hit.collider.name.StartsWith("Plane_"))
                ground = Mathf.Max(ground, hit.point.y);
        }
        if (!float.IsNegativeInfinity(ground)) root.y = ground;
        Vector3 away = Vector3.ProjectOnPlane(root - player.transform.position, Vector3.up).normalized;
        if (away.sqrMagnitude < .01f) away = aim;
        float cut = Mathf.Clamp(radius * 1.25f, .17f, .36f);
        Vector3 pivot = root + Vector3.up * cut;
        effects.Burst(pivot, pivot + Vector3.up * .12f, 26);

        var stump = Instantiate(stumpPrefab, root, transform.rotation);
        stump.transform.localScale = new Vector3(radius * 4, cut / .43f, radius * 4);
        // Match the actual top of the scaled stump, including uneven bark.
        float top = stump.GetComponent<Renderer>().bounds.max.y;
        pivot.y = Mathf.Max(pivot.y, top) + .008f;
        // A wide capsule grows taller as the trunk radius increases. Keep the
        // contact surface level with the cut so controllers can step across it.
        var baseCollider = stump.AddComponent<BoxCollider>();
        baseCollider.center = Vector3.up * .19f;
        baseCollider.size = new Vector3(.37f,.45f,.37f);

        var fallen = Instantiate(fallingPrefab, pivot, Quaternion.LookRotation(away));
        var obj = fallen.gameObject;
        fallen.phase = Phase.Falling;
        fallen.logHits = logHits;
        fallen.woodYield = woodYield;
        fallen.fallSpeed = fallSpeed;
        fallen.wood = wood;
        fallen.radius = radius;
        fallen.length = length;
        fallen.health = logHits;

        // The original LOD stays untouched. Only the falling copy moves.
        var crown = new GameObject("Falling crown");

        crown.transform.SetParent(obj.transform, false);
        fallen.cutMesh = TreeCut.Slice(shape.sharedMesh,
            obj.transform.worldToLocalMatrix * shape.transform.localToWorldMatrix, out fallen.hingeOffset);
        if (!fallen.cutMesh)
        {
            // Support custom models that have no geometry crossing this cut.
            crown.transform.SetPositionAndRotation(shape.transform.position, shape.transform.rotation);
            crown.transform.localScale = shape.transform.lossyScale;
        }
        crown.AddComponent<MeshFilter>().sharedMesh = fallen.cutMesh ? fallen.cutMesh : shape.sharedMesh;
        crown.AddComponent<MeshRenderer>().sharedMaterials = shape.GetComponent<MeshRenderer>().sharedMaterials;
        gameObject.SetActive(false);
        fallen.StartCoroutine(fallen.Fall(crown, baseCollider));
    }

    IEnumerator Fall(GameObject crown, Collider stump)
    {
        var trunk = gameObject.AddComponent<CapsuleCollider>();
        trunk.radius = radius;
        trunk.height = length;
        trunk.center = Vector3.up * (length * .5f);
        Physics.IgnoreCollision(trunk, stump);
        var water = GameObject.Find("Landscape/Water");
        if (water && water.TryGetComponent<Collider>(out var surface)) Physics.IgnoreCollision(trunk, surface);
        var body = gameObject.AddComponent<Rigidbody>();
        body.mass = Mathf.Clamp(length * radius * 60, 12, 180);
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.angularDamping = .85f;
        body.maxAngularVelocity = fallSpeed;
        var hinge = gameObject.AddComponent<HingeJoint>();
        // Pivot on the downhill edge so the cut face lifts clear of the stump.
        hinge.anchor = Vector3.forward * hingeOffset;
        hinge.axis = Vector3.right;
        // A small nudge away from the cutter starts the gravity-driven rotation.
        body.angularVelocity = transform.right * .33f;
        body.linearVelocity = Vector3.Cross(body.angularVelocity, body.worldCenterOfMass - transform.TransformPoint(hinge.anchor));
        float start = Time.time;
        var step = new WaitForFixedUpdate();
        while (transform.up.y > .38f && Time.time - start < 2.8f * Mathf.Max(1f, 1.18f / fallSpeed))
        {
            // Counter the extra restoring torque of the offset hinge at lift-off.
            if (transform.up.y > .95f)
                body.AddTorque(transform.right * .42f, ForceMode.Acceleration);
            if (transform.up.y > .38f)
                body.AddTorque(transform.right * (-Physics.gravity.y * body.mass * hingeOffset * transform.up.y), ForceMode.Force);
            yield return step;
        }
        Destroy(hinge);
        body.angularDamping = 1.6f;
        body.linearDamping = .45f;
        yield return step;
        Physics.IgnoreCollision(trunk, stump, false);
        float released = Time.time;
        while (Time.time - released < 1.8f && !body.IsSleeping())
        {
            if (Time.time - released > .25f && body.linearVelocity.sqrMagnitude < .08f &&
                body.angularVelocity.sqrMagnitude < .09f) break;
            yield return step;
        }

        // Replace the crown with a cut log at its actual physics pose.
        Destroy(crown);
        if (cutMesh) Destroy(cutMesh);
        cutMesh = null;
        var timber = TimberModel(transform, length, radius);
        timber.transform.localPosition += Vector3.up * (length * .5f);
        gameObject.name = "Fallen trunk";
        phase = Phase.Down;
        var dust = WoodImpacts.Create(transform);
        dust.Burst(transform.position, transform.position + transform.up * length, 18);
        // Keep rolling until supported, then leave a stable target on the slope.
        while (phase == Phase.Down && !body.IsSleeping() && body.linearVelocity.sqrMagnitude > .025f)
            yield return step;
        if (phase != Phase.Down) yield break;
        body.isKinematic = true;
    }

    // Log_01 runs along local Z and has its origin at the base of its bark.
    GameObject TimberModel(Transform parent, float size, float width)
    {
        var model = Instantiate(wood.logModel, parent, false);
        var bounds = model.GetComponent<MeshFilter>().sharedMesh.bounds;
        var scale = new Vector3(2 * width / bounds.size.x, 2 * width / bounds.size.y, size / bounds.size.z);
        var t = model.transform;
        t.localRotation = Quaternion.Euler(-90, 0, 0);
        t.localScale = scale;
        t.localPosition = -(t.localRotation * Vector3.Scale(bounds.center, scale));
        return model;
    }

    void Split(PlayerEquipment player)
    {
        phase = Phase.Spent;
        GetComponent<Collider>().enabled = false;
        int amount = woodYield > 0 ? woodYield : Mathf.Clamp(Mathf.RoundToInt(length * 1.65f), 3, 10);
        effects.Burst(transform.position, transform.position + transform.up * length, 40);
        for (int i = 0; i < amount; ++i)
        {
            var piece = new GameObject("Wood");
            SceneManager.MoveGameObjectToScene(piece, gameObject.scene);
            piece.transform.SetPositionAndRotation(transform.position + transform.up *
                (length * (i + .5f) / amount) + Vector3.up * .16f, transform.rotation);
            TimberModel(piece.transform, Mathf.Min(.39f, length / amount * .83f), .076f);
            player.StartCoroutine(ResourcePickup.Collect(piece.transform, player, i, player.TryCollectWood,
                wood.pickupDelay, wood.flightSeconds, wood.staggerSeconds, wood.arcHeight));
        }
        Destroy(gameObject);
    }
}
