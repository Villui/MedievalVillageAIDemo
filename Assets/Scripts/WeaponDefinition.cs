using UnityEngine;

[CreateAssetMenu(menuName = "Village/Weapon", fileName = "Weapon")]
public sealed class WeaponDefinition : ScriptableObject
{
    public enum Weight { Light, Medium, Heavy }
    public Weight weight = Weight.Medium;
    [Min(1)] public int minDamage = 5;
    [Min(1)] public int maxDamage = 7;
    [Min(.2f)] public float reach = 1.22f;
    [Min(.05f)] public float swingSeconds = .84f;
    [Range(0, 1), Tooltip("Fraction of the attack animation at which damage is applied.")]
    public float impactTime = 18f / 52f;
    [Min(0)] public float impulse = 3f;

    void OnValidate() => maxDamage = Mathf.Max(minDamage, maxDamage);
    public int RollDamage() => Random.Range(minDamage, maxDamage + 1);
}

