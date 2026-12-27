using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class Rowboat : MonoBehaviour
{
    [SerializeField] Mesh oarMesh;
    [SerializeField] Material oarMaterial;
    [SerializeField] Vector3 seatLocal = new Vector3(0, .315f, .17f);
    [SerializeField, Min(0f)] float oarForce = 340f;
    [SerializeField, Min(0f)] float forwardDrag = .42f;
    [SerializeField, Min(0f)] float sidewaysDrag = 3.2f;
    [SerializeField, Min(0f)] float turnDrag = 2.1f;
    [SerializeField, Min(0)] float boardingRange = 1.65f;
    [SerializeField, Range(0, 3)] float sway = 1f;

    internal static readonly HashSet<Rowboat> Active = new();
    public Transform hull => transform;
    public Vector3 Seat => transform.TransformPoint(seatLocal);
    public float Facing => transform.eulerAngles.y + 180f;
    public float Stroke => stroke;
    public float BoardingRange => boardingRange;
    float Size => transform.lossyScale.x;
    readonly Vector3[] localGrips = new Vector3[2];
    internal readonly Transform[] oars = new Transform[2];
    internal readonly Vector3[] grips = new Vector3[2];
    readonly RaycastHit[] groundHits = new RaycastHit[16];
    MeshCollider water;
    Rigidbody body;
    float thrust, steer;
    bool primeStroke;
    [SerializeField, Range(1f, 4f)] float launchMultiplier = 2.6f;
    float phase, effort, cycle, stroke, leftDrive, rightDrive;
    Mesh coverMesh;
    Material coverMaterial;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        var surfaceObject = GameObject.Find("Landscape/Water");
        if (surfaceObject) water = surfaceObject.GetComponent<MeshCollider>();
        if (!water || water.gameObject.scene != gameObject.scene) { body.isKinematic = true; enabled = false; return; }
        Vector3 anchor = transform.position;
        phase = Mathf.Repeat(anchor.x * .83f + anchor.z * .37f, 6.28f);
        if (WaterAt(Seat, out float level)) anchor.y = level + .05f * Size;
        body.position = anchor;
        Physics.IgnoreCollision(GetComponent<MeshCollider>(), water, true);
        AddWaterCover();
        // A tall invisible barrier prevents auto-stepping onto the low gunwales.
        var rail = new GameObject("Board with E");
        rail.transform.SetParent(hull, false);
        rail.layer = 2; // Ignore Raycast: never use this as a floor.
        var box = rail.AddComponent<BoxCollider>();
        box.center = new Vector3(0, 1.10f, .18f);
        box.size = new Vector3(1.31f, 2.55f, 2.95f);
        Physics.IgnoreCollision(box, water, true);
        body.centerOfMass = new Vector3(0, .1f, .1f);
        // Keep the boarding barrier out of the inertia calculation.
        body.inertiaTensorRotation = Quaternion.identity;
        body.inertiaTensor = new Vector3(.65f, .72f, .16f) * (body.mass * Size * Size);
        // Hide the village's original loose props only where this hull replaces them.
        foreach (var prop in Object.FindObjectsByType<MeshFilter>())
            if (prop.gameObject.scene == gameObject.scene && prop.sharedMesh == oarMesh &&
                !prop.GetComponentInParent<Rowboat>() && Vector3.Distance(prop.transform.position, Seat) < .8f)
                prop.gameObject.SetActive(false);

        for (int i = 0; i < 2; i++)
        {
            var oar = new GameObject("Rowing oar");
            oar.transform.SetParent(transform, false);
            oar.AddComponent<MeshFilter>().sharedMesh = oarMesh;
            oar.AddComponent<MeshRenderer>().sharedMaterial = oarMaterial;
            oars[i] = oar.transform;
        }
        Rest();
    }

    void OnEnable()
    {
        if (water) Active.Add(this);
    }

    void OnDisable() => Active.Remove(this);

    void OnDestroy()
    {
        if (coverMesh) Destroy(coverMesh);
        if (coverMaterial) Destroy(coverMaterial);
    }

    internal void Rest()
    {
        thrust = steer = 0;
        primeStroke = false;
        leftDrive = rightDrive = effort = cycle = stroke = 0;
        PlaceOars(0, 0);
    }

    // Sample the water mesh itself, including its world transform and shoreline.
    private bool WaterAt(Vector3 position, out float level)
    {
        level = 0;
        if (water == null) return false;
        Bounds bounds = water.bounds;
        position.y = bounds.max.y + 1f;
        if (!water.Raycast(new Ray(position, Vector3.down), out var hit, bounds.size.y + 2f))
            return false;
        level = hit.point.y;
        return true;
    }

    void AddWaterCover()
    {
        if (!coverMaterial)
        {
            var shader = Resources.Load<Shader>("BoatInteriorDepth");
            if (!shader)
            {
                Debug.LogError("Missing BoatInteriorDepth shader.", this);
                return;
            }
            coverMaterial = new Material(shader);
            // Follow the inside lip of Boat.fbx, including its tapered bow.
            coverMesh = new Mesh { name = "Boat opening" };
            float[] z = { -1.19f, -.498f, .123f, .935f, 1.61f };
            float[] width = { .464f, .608f, .534f, .347f, .012f };
            var points = new Vector3[z.Length * 2];
            var indices = new int[(z.Length - 1) * 6];
            for (int i = 0; i < z.Length; i++)
            {
                int v = 2 * i;
                points[v] = new Vector3(-width[i], .46f, z[i]);
                points[v + 1] = new Vector3(width[i], .46f, z[i]);
                if (i == z.Length - 1) break;
                int t = i * 6;
                indices[t] = v; indices[t + 1] = v + 2; indices[t + 2] = v + 1;
                indices[t + 3] = v + 1; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
            }
            coverMesh.vertices = points;
            coverMesh.triangles = indices;
            coverMesh.RecalculateBounds();
        }
        var cover = new GameObject("Interior water cover");
        cover.transform.SetParent(hull, false);
        cover.AddComponent<MeshFilter>().sharedMesh = coverMesh;
        var renderer = cover.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = coverMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    void LateUpdate()
    {
        for (int i = 0; i < 2; i++)
            grips[i] = transform.TransformPoint(localGrips[i]);
    }

    void PlaceOars(float pull, float dip, float left = 0f, float right = 0f)
    {
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? 1f : -1f;
            float drive = i == 0 ? right : left;
            float sweep = pull * drive;
            Vector3 handle = new Vector3(side * .15f, .75f + .035f * dip, -.10f + .11f * sweep);
            localGrips[i] = handle;
            Transform oar = oars[i];
            if (!oar) continue;
            Vector3 shaft = new Vector3(side, -.33f - .23f * dip, -.34f * sweep).normalized;
            oar.localRotation = Quaternion.LookRotation(shaft, Vector3.up) *
                Quaternion.AngleAxis(75f * Mathf.Clamp01(dip + .4f), Vector3.forward);
            oar.localPosition = handle + shaft * 1.06f;
        }
    }

    // Separate forward drag from lateral drag so the keel resists sliding sideways.
    void WaterForces(Vector3 forward, Vector3 right)
    {
        Vector3 v = body.linearVelocity;
        float along = Vector3.Dot(v, forward);
        float across = Vector3.Dot(v, right);
        Vector3 drag = -forward * along * (forwardDrag + .15f * Mathf.Abs(along))
                     - right * across * sidewaysDrag;
        float t = Time.fixedTime + phase;
        float bob = .014f * Mathf.Sin(t * 1.65f) + .005f * Mathf.Sin(t * 2.37f);
        if (WaterAt(body.position, out float level))
            drag.y = 64f * (level + .05f * Size + bob * sway - body.position.y) - 13f * v.y;
        else drag.y = -10f * v.y;

        float pitch = .85f * Mathf.Sin(t * 1.43f + .7f);
        float roll = 1.55f * Mathf.Sin(t * 1.82f) + .4f * Mathf.Sin(t * 2.73f);
        Vector3 up = Quaternion.AngleAxis(pitch * sway, right)
                   * Quaternion.AngleAxis(roll * sway, forward) * Vector3.up;
        Vector3 yaw = Vector3.up * body.angularVelocity.y;
        Vector3 torque = Vector3.Cross(body.rotation * Vector3.up, up) * 55f
                       - (body.angularVelocity - yaw) * 12f - yaw * turnDrag;
        // Damp residual yaw during straight rowing, including between pulls.
        if (steer == 0f && thrust != 0f) torque -= yaw * 7f;
        body.AddTorque(torque, ForceMode.Acceleration);
        body.AddForce(drag, ForceMode.Acceleration);
    }

    bool HasWaterDepth(Vector3 p)
    {
        if (!WaterAt(p, out float level)) return false;
        p.y = level + .06f;
        int n = Physics.RaycastNonAlloc(p, Vector3.down, groundHits, .18f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++)
            if (groundHits[k].collider != water && !groundHits[k].transform.IsChildOf(hull)) return false;
        return true;
    }

    // Solid shores and docks use the convex hull. At the edge of the water mesh
    // cancel only outward motion, leaving the boat free to reverse or turn.
    void GuardWaterEdge(Vector3 forward, Vector3 right)
    {
        Vector3 predicted = body.linearVelocity + body.GetAccumulatedForce() * (Time.fixedDeltaTime / body.mass);
        Vector3 v = Vector3.ProjectOnPlane(predicted, Vector3.up);
        if (v.sqrMagnitude < .00001f) return;
        Vector3 ahead = body.position + v * (2f * Time.fixedDeltaTime);
        for (int i = -1; i <= 1; i += 2)
        {
            Vector3 end = ahead + forward * ((.16f + i * 1.34f) * Size);
            for (int j = -1; j <= 1; j += 2)
            {
                Vector3 p = end + right * (j * .33f * Size);
                // A dock alongside the stern shouldn't block travel away from it.
                if (Vector3.Dot(p - body.position, v) <= 0f || HasWaterDepth(p)) continue;
                body.AddForce(-v, ForceMode.VelocityChange);
                return;
            }
        }
    }

    // The blade tip is the same point sampled by WaterContactEffects.
    float BladePower(int index, float drive, float previousZ, float dt)
    {
        Transform oar = oars[index];
        if (!oar || Mathf.Abs(drive) < .001f) return 0f;
        Vector3 tip = oar.TransformPoint(0, 0, 1.18f);
        if (!WaterAt(tip, out float level) || tip.y >= level) return 0f;

        // A dock or bank above the water plane cannot provide a rowing stroke.
        Vector3 start = new Vector3(tip.x, level + 1.5f, tip.z);
        int count = Physics.RaycastNonAlloc(start, Vector3.down, groundHits, 1.5f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (groundHits[i].collider != water && !groundHits[i].transform.IsChildOf(hull))
                return 0f;

        // Measure the sweep in hull space so bobbing and boat travel cannot drive the boat.
        float sweep = (previousZ - hull.InverseTransformPoint(tip).z) / dt;
        float pull = Mathf.Clamp01(sweep * Mathf.Sign(drive) / 2.45f);
        float depth = Mathf.SmoothStep(0f, 1f, (level - tip.y) / (.14f * Size));
        return drive * depth * pull;
    }

    float TipZ(int index)
    {
        return oars[index] ? hull.InverseTransformPoint(oars[index].TransformPoint(0, 0, 1.18f)).z : 0f;
    }

    internal void Row(float forwardInput, float turnInput)
    {
        if (forwardInput != 0f && thrust == 0f && steer == 0f &&
            Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).sqrMagnitude < .16f)
            primeStroke = true;
        thrust = forwardInput;
        steer = turnInput;
    }

    void FixedUpdate()
    {
        if (!water || body.isKinematic) return;
        Vector3 forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
        Vector3 rightAxis = Vector3.Cross(Vector3.up, forward);
        WaterForces(forward, rightAxis);
        ApplyStroke(forward, rightAxis);
        GuardWaterEdge(forward, rightAxis);
    }

    void ApplyStroke(Vector3 forward, Vector3 rightAxis)
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;
        // Set the catch before measuring travel. Only the subsequent wet sweep pushes.
        if (primeStroke && thrust != 0f)
        {
            cycle = .67f;
            effort = 1f;
            leftDrive = Mathf.Clamp(thrust + steer, -1, 1);
            rightDrive = Mathf.Clamp(thrust - steer, -1, 1);
            PlaceOars(-Mathf.Cos(cycle), Mathf.Sin(cycle), leftDrive, rightDrive);
        }
        primeStroke = false;
        float oldRight = TipZ(0);
        float oldLeft = TipZ(1);
        float requested = Mathf.Max(Mathf.Abs(thrust), Mathf.Abs(steer));
        float speed = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude;
        float launch = Mathf.Abs(thrust) * (1f - Mathf.SmoothStep(0f, 1f, speed / 1.85f));
        // Start a fresh pull instead of waiting through a recovery when stationary.
        if (effort == 0f && launch > .9f) cycle = 0f;
        effort = Mathf.MoveTowards(effort, requested, dt * (4f + 5f * launch));
        cycle = Mathf.Repeat(cycle + dt * 4.7f * effort, 2f * Mathf.PI);
        stroke = -Mathf.Cos(cycle) * effort;
        float dip = Mathf.Sin(cycle) * effort;
        leftDrive = Mathf.MoveTowards(leftDrive, Mathf.Clamp(thrust + steer, -1f, 1f), dt * 6f);
        rightDrive = Mathf.MoveTowards(rightDrive, Mathf.Clamp(thrust - steer, -1f, 1f), dt * 6f);
        PlaceOars(stroke, dip, leftDrive, rightDrive);

        // Recovery adds no thrust. Existing linear and angular momentum remain.
        if (dip <= 0f || (thrust == 0f && steer == 0f)) return;
        float right = BladePower(0, rightDrive, oldRight, dt);
        float left = BladePower(1, leftDrive, oldLeft, dt);
        Vector3 lever = rightAxis * (.55f * Size);
        Vector3 center = body.worldCenterOfMass;
        float strokeForce = oarForce * Mathf.Lerp(1f, launchMultiplier, launch);
        if (steer == 0f)
        {
            // Different immersion or a blocked oar must not steer a straight stroke.
            float pull = Mathf.Max(0f, right * thrust) + Mathf.Max(0f, left * thrust);
            body.AddForce(forward * (thrust * pull * strokeForce));
            return;
        }
        if (right != 0f) body.AddForceAtPosition(forward * (right * strokeForce), center + lever);
        if (left != 0f) body.AddForceAtPosition(forward * (left * strokeForce), center - lever);
    }
}
