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

    internal bool Trader { get; private set; }
    internal bool Introduced { get; set; }
    internal void MeetTrader()
    {
        Trader = true;
        displayName = "Market trader";
        lines = new[] {
            "Is that axe for felling trees?",
            "Aye. I put a fresh edge on it this morning. Ten coins, and it's yours.",
            "And the pickaxe?",
            "Thirty. If you're headed for the woods, save your coins. The wood axe is all you need.",
            "I'll have a look, then.",
            "Go ahead. I've got dry clothes too, if the rain catches you."
        };
    }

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

    void Start()
    {
        if (displayName == "Astrid") IslandHuntress.EquipKnife(transform);
    }

    void OnEnable()
    {
        Prompt = "E   ·   Talk to " + displayName;
        speakers.Add(this);
    }

    void OnDisable() => speakers.Remove(this);

    internal static VillageSpeaker FindNamed(string name)
    {
        foreach (var npc in speakers)
            if (npc && npc.displayName == name) return npc;
        return null;
    }

    internal static VillageSpeaker Nearby(Transform player, float yaw)
    {
        VillageSpeaker best = null;
        float limit = 2.5f * 2.5f;
        foreach (var npc in speakers)
        {
            if (!npc || npc.Trader || npc.lines == null || npc.lines.Length == 0) continue;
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
