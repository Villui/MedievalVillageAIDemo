using System.Collections.Generic;
using UnityEngine;

// Shared door and roof behavior for the village and island houses.
[DisallowMultipleComponent]
public sealed class HouseInterior : MonoBehaviour
{
    [SerializeField] Transform door;
    [SerializeField, Min(.5f)] float interactionRange = 1.65f;
    [SerializeField, Min(1)] float degreesPerSecond = 185f;
    [SerializeField] float roofStart = 2.32f;
    static readonly HashSet<HouseInterior> Active = new();
    [SerializeField] bool sideRoom;
    MeshRenderer shell;
    Quaternion closed;
    float angle, target;
    bool revealing;
    CharacterController visitor;
    Collider[] panel;
    bool passable;


    void Awake()
    {
        if (!door) door = transform.Find("DoorPart_01");
        if (!door) { enabled = false; return; }
        closed = door.localRotation;
        panel = door.GetComponentsInChildren<Collider>(true);
        shell = GetComponent<MeshRenderer>();
    }

    void OnEnable() { if (door) Active.Add(this); }
    void OnDisable()
    {
        SetPassable(false);
        Active.Remove(this);
        revealing = false;
    }
    internal static HouseInterior FindDoor(CharacterController player, float yaw)
    {
        HouseInterior nearest = null;
        float best = float.PositiveInfinity;
        foreach (var house in Active)
        {
            if (house.gameObject.scene != player.gameObject.scene) continue;
            Vector3 center = house.door.position + house.transform.TransformVector(new Vector3(.55f, .85f, 0));
            float distance = Vector3.Distance(center, player.bounds.center);
            if (distance > house.interactionRange || distance >= best) continue;
            Vector3 panelCenter = house.door.position + house.transform.TransformVector(
                house.door.localRotation * new Vector3(.55f, .85f, 0));
            if (!PlayerController.Faces(player.transform.position, yaw, panelCenter)) continue;
            nearest = house;
            best = distance;
        }
        return nearest;
    }

    internal string DoorPrompt => target == 0 ? "E   ·   Open door" : "E   ·   Close door";

    internal void ToggleDoor(CharacterController player)
    {
        visitor = player;
        float side = transform.InverseTransformPoint(player.transform.position).z;
        target = target != 0 ? 0 : (side >= door.localPosition.z ? 100f : -100f);
    }

    static float PanelDistanceSquared(Vector3 point)
    {
        float dx = point.x - Mathf.Clamp(point.x, 0, 1.10f);
        return dx * dx + point.z * point.z;
    }

    public static void RefreshDoorContacts(CharacterController player)
    {
        foreach (var house in Active)
            if (house.visitor == player && house.passable) house.SetPassable(true, true);
    }

    void SetPassable(bool open, bool refresh = false)
    {
        if ((!refresh && passable == open) || !visitor || !visitor.enabled) return;
        // Only bypass the moving panel and handles for this visitor. Keep walls solid.
        foreach (var piece in panel)
            if (piece && piece.enabled) Physics.IgnoreCollision(visitor, piece, open);
        passable = open;
    }

    void Update()
    {
        SetPassable(Mathf.Abs(angle) >= 65f);
        if (angle == target) return;
        float step = Mathf.MoveTowards(angle, target, degreesPerSecond * Time.deltaTime);
        Quaternion rotation = closed * Quaternion.Euler(0, step, 0);
        // Pause the swing if the player is still in the opening.
        if (visitor && visitor.enabled)
        {
            Vector3 relative = transform.InverseTransformPoint(visitor.bounds.center) - door.localPosition;
            Vector3 p = Quaternion.Inverse(rotation) * relative;
            float clearance = visitor.bounds.extents.x / transform.lossyScale.x + .075f;
            // A player pressed against the door must still be able to open it away from them.
            float next = PanelDistanceSquared(p);
            float current = PanelDistanceSquared(Quaternion.Inverse(door.localRotation) * relative);
            if (p.y > 0 && p.y < 2 && next < clearance * clearance && next < current) return;
        }
        angle = step;
        SetPassable(Mathf.Abs(step) >= 65f);
        door.localRotation = rotation;
        Physics.SyncTransforms();
    }

    // Redirect only deliberate movement across the doorway. Never advance on idle input.
    public static Vector3 Guide(Transform actor, Vector3 intent, Vector3 travel)
    {
        if (intent.sqrMagnitude < .01f || travel.sqrMagnitude < .00000001f) return travel;
        foreach (var house in Active)
        {
            if (house.gameObject.scene != actor.gameObject.scene) continue;
            Vector3 local = house.transform.InverseTransformPoint(actor.position);
            if (local.y < -.6f || local.y > 1f) continue;
            Vector3 entry = house.door.localPosition + new Vector3(.55f, 0, -.09f);
            if (house.target != 0f && GuideOpening(house.transform, actor.position, entry,
                house.transform.forward, intent, travel, house.passable, out var guided))
                return guided;
            if (house.sideRoom && GuideOpening(house.transform, actor.position, new Vector3(2.37f, 0, 0),
                house.transform.right, intent, travel, true, out var inner))
                return inner;
        }
        return travel;
    }

    static bool GuideOpening(Transform house, Vector3 position, Vector3 opening, Vector3 normal,
        Vector3 intent, Vector3 travel, bool clear, out Vector3 result)
    {
        result = travel;
        normal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
        Vector3 across = Vector3.Cross(Vector3.up, normal);
        Vector3 delta = position - house.TransformPoint(opening);
        float depth = Vector3.Dot(delta, normal);
        float offset = Vector3.Dot(delta, across);
        float push = Vector3.Dot(intent, normal);
        float distance = Mathf.Abs(depth);
        if (distance > 1.18f || Mathf.Abs(offset) > .84f || Mathf.Abs(push) < .52f) return false;
        // Release control once clear on the far side, or when steering away.
        if (depth * push > 0 && distance > .43f) return false;
        if (Mathf.Abs(offset) > .42f && offset * Vector3.Dot(intent, across) > .16f) return false;
        if (Vector3.Dot(travel, intent) <= 0f) return false;

        float length = travel.magnitude;
        float remaining = Mathf.Max(.06f, distance - .40f);
        float lateral = Mathf.Clamp(-offset * length / remaining, -length * .92f, length * .92f);
        lateral = Mathf.Clamp(lateral, -Mathf.Abs(offset), Mathf.Abs(offset));
        float advance = Mathf.Sqrt(Mathf.Max(0, length * length - lateral * lateral));
        // Slide along the frame first if already pressed against a jamb.
        if (depth * push <= 0 && (!clear || Mathf.Abs(offset + lateral) > .16f))
            advance = Mathf.Min(advance, Mathf.Max(0, distance - (clear ? .39f : .52f)));
        result = across * lateral + normal * (Mathf.Sign(push) * advance);
        return true;
    }

    // The island's internal lintel is 1.80 above the model origin.
    // The raised terrain below it leaves less clearance than a standing capsule.
    public static bool UnderLowDoor(Transform actor, Vector3 position)
    {
        foreach (var house in Active)
        {
            if (house.gameObject.scene != actor.gameObject.scene) continue;
            Vector3 p = house.transform.InverseTransformPoint(position);
            Vector3 front = p - house.door.localPosition;
            if ((house.target != 0f || house.passable) && Mathf.Abs(front.x - .55f) < .88f &&
                Mathf.Abs(front.z + .09f) < .78f && Mathf.Abs(front.y) < .95f) return true;
            if (house.sideRoom && Mathf.Abs(p.x - 2.37f) < .76f && Mathf.Abs(p.z) < .86f &&
                p.y > -.4f && p.y < .95f) return true;
        }
        return false;
    }

    bool Contains(Vector3 position)
    {
        Vector3 p = transform.InverseTransformPoint(position);
        if (p.y < -.85f || p.y > 1.8f) return false;
        // Begin at the entrance only, never along the rest of the exterior walls.
        Vector3 doorway = door.localPosition + Vector3.right * .55f;
        float reach = revealing ? 1.45f : 1.25f;
        bool approaching = p.z >= 2.80f && p.z <= doorway.z + reach &&
            Mathf.Abs(p.x - doorway.x) < .92f && Mathf.Abs(p.y - doorway.y) < .85f;
        bool main = Mathf.Abs(p.x) < 2.32f && Mathf.Abs(p.z) < 2.82f;
        bool annex = sideRoom && p.x >= 2.20f && p.x < 5.53f && Mathf.Abs(p.z) < 1.75f;
        return main || annex || approaching;
    }

    internal static MeshRenderer RoofAt(Transform actor, out float height)
    {
        height = 0;
        MeshRenderer result = null;
        foreach (var house in Active)
        {
            house.revealing = house.gameObject.scene == actor.gameObject.scene && house.Contains(actor.position);
            if (!house.revealing) continue;
            height = house.roofStart;
            result = house.shell;
        }
        return result;
    }
}
