using UnityEngine;
using System.Collections.Generic;

[DisallowMultipleComponent]
public sealed class VillageSpeaker : MonoBehaviour
{
    [SerializeField] string displayName;
    [Tooltip("Alternating lines, starting with the player.")]
    [SerializeField, TextArea] string[] lines;
    internal string Name => displayName;
    internal string[] Lines => lines;
    internal string Prompt { get; private set; }
    static readonly List<VillageSpeaker> speakers = new();

    internal const string CoachName="Halvor";
    internal bool Seated {get; private set;}
    internal Transform Listener {get; set;}

    internal void MeetCoachman()
    {
        Seated=true;
        displayName=CoachName;
        Prompt="E   ·   Talk to "+displayName;
        lines=new[]{
            "You did say I could share your fire. Is that offer still good?",
            "Of course! Take a seat. Easier on the bones than the back of my cart.",
            "I felt every rut from the gate to the market.",
            "So did I! Next time you can drive and I'll try that bench."
        };
    }

    void OnEnable()
    {
        Prompt = "E   ·   Talk to " + displayName;
        speakers.Add(this);
    }

    void OnDisable() => speakers.Remove(this);

    internal static VillageSpeaker Nearby(Transform player, float yaw)
    {
        VillageSpeaker best = null;
        float limit = 2.5f * 2.5f;
        foreach (var npc in speakers)
        {
            if (!npc || npc.lines == null || npc.lines.Length == 0) continue;
            Vector3 delta = npc.transform.position - player.position;
            float distance = delta.sqrMagnitude;
            if (distance > limit || Mathf.Abs(delta.y) > 1.1f) continue;
            if (!PlayerController.Faces(player.position, yaw, npc.transform.position)) continue;
            Vector3 start = player.position + Vector3.up * 1.25f;
            if (Physics.Raycast(start, delta, out var hit, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(npc.transform)) continue;
            best = npc;
            limit = distance;
        }
        return best;
    }
}
