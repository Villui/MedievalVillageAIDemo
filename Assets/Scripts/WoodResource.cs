using UnityEngine;

[CreateAssetMenu(menuName = "Village/Wood Resource", fileName = "Wood")]
public sealed class WoodResource : ScriptableObject
{
    public string displayName = "Wood";
    public GameObject logModel;
    [Min(0)] public float pickupDelay = .5f;
    [Min(.05f)] public float flightSeconds = .32f;
    [Min(0)] public float staggerSeconds = .026f;
    [Min(0)] public float arcHeight = .65f;
}

