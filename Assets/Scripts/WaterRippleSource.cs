using UnityEngine;

// Optional for transform-driven props. Put the origin at the contact point,
// or adjust localPoint to the bottom of the object.
public sealed class WaterRippleSource : MonoBehaviour
{
    public Vector3 localPoint;
    [Min(.02f)] public float radius = .22f;
    internal static readonly System.Collections.Generic.HashSet<WaterRippleSource> Active = new();
    void OnEnable() => Active.Add(this);
    void OnDisable() => Active.Remove(this);
}
