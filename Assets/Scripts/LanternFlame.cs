using UnityEngine;

// Run after the equipment script positions the carried light on its current mount.
[DefaultExecutionOrder(500), RequireComponent(typeof(Light)), DisallowMultipleComponent]
public sealed class LanternFlame : MonoBehaviour
{
    [SerializeField, Range(0, .1f)] float flicker = .047f;
    [SerializeField, Range(0, .04f)] float drift = .015f;

    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    static int sequence;
    Light source;
    MeshRenderer housing;
    MaterialPropertyBlock properties;
    Color amber;
    float intensity, seed;
    Vector3 center, lastPosition;

    void Awake()
    {
        source = GetComponent<Light>();
        intensity = source.intensity;
        seed = Mathf.Repeat(++sequence * 17.381f, 997f);
        housing = transform.parent.GetComponent<MeshRenderer>();
        if (housing && housing.sharedMaterial && housing.sharedMaterial.HasProperty(Emission))
        {
            amber = housing.sharedMaterial.GetColor(Emission);
            properties = new MaterialPropertyBlock();
        }
    }

    void OnEnable() => center = lastPosition = transform.localPosition;

    float Noise(float time, float channel) => Mathf.PerlinNoise(seed + channel, time) * 2f - 1f;

    void LateUpdate()
    {
        if (Time.deltaTime <= 0f) return;
        float t = Time.time * (1.7f + Mathf.Repeat(seed, 1f) * .65f);
        float heat = .68f * Noise(t, 0) + .32f * Noise(t * 2.8f, 6);
        float brightness = 1f + flicker * Mathf.Clamp(heat, -1f, 1f);
        source.intensity = intensity * brightness;

        // A belt, saddle or boat can supply a new center every frame. Never integrate drift.
        if (transform.localPosition != lastPosition) center = transform.localPosition;
        Vector3 offset = new Vector3(Noise(t * .81f, 11), heat * .6f, Noise(t * .74f, 24));
        transform.localPosition = lastPosition = center + offset * drift;
        SetGlass(amber * brightness);
    }

    void SetGlass(Color color)
    {
        if (properties == null || !housing) return;
        housing.GetPropertyBlock(properties);
        properties.SetColor(Emission, color);
        housing.SetPropertyBlock(properties);
    }

    void OnDisable()
    {
        if (source) source.intensity = intensity;
        if (transform.localPosition == lastPosition) transform.localPosition = center;
        SetGlass(amber);
    }
}
