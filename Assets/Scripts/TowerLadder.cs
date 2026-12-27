using System.Collections.Generic;
using UnityEngine;

// Local dimensions measured on the village Tower mesh, including its inclined ladder.
[DisallowMultipleComponent]
public sealed class TowerLadder : MonoBehaviour
{
    internal static readonly List<TowerLadder> Active = new();
    internal const float Deck = 3.845f, Center = .018f;
    [SerializeField] bool leaning;
    internal bool HasDeck => !leaning;
    internal Vector3 Outward => leaning ? Vector3.ProjectOnPlane(transform.up, Vector3.up).normalized : transform.forward;
    internal Vector3 Across => Vector3.Cross(Vector3.up, Outward);
    internal float Pitch => leaning ? .309f * Vector3.Dot(-transform.forward, Vector3.up) * transform.lossyScale.z : .3483f;
    internal float Height(float rung) => (leaning ? .1f : .215f) + Pitch * rung;
    internal float Depth(float rung) => leaning
        ? -.309f * Vector3.Dot(transform.forward, Outward) * transform.lossyScale.z * rung
        : 1.963f - .0466f * rung;
    Vector3 Origin => transform.TransformPoint(0, .095f, 1.55f) - Vector3.up * .1f;
    internal Vector3 World(float x, float y, float z) => leaning
        ? Origin + Across * (x - Center) + Vector3.up * y + Outward * z
        : transform.TransformPoint(x, y, z);
    internal Vector3 Local(Vector3 p)
    {
        if (!leaning) return transform.InverseTransformPoint(p);
        Vector3 delta = p - Origin;
        return new Vector3(Vector3.Dot(delta, Across) + Center, delta.y, Vector3.Dot(delta, Outward));
    }
    internal Vector3 Landing => World(Center, Deck + .015f, .61f);

    void OnEnable()
    {
        if (!Active.Contains(this)) Active.Add(this);
    }

    void OnDisable() => Active.Remove(this);
}
