using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(UniversalAdditionalLightData))]
public sealed class MoonClouds : MonoBehaviour
{
    [Tooltip("Cloud drift in metres per second across the light projection.")]
    [SerializeField] Vector2 velocity = new Vector2(0.42f, 0.16f);
    UniversalAdditionalLightData projection;
    Vector2 origin, drift;

    // URP can leave an old "has a cookie" flag set after a script reload. The cloud
    // pattern then also dims whichever lamp is first in line from the camera, so the
    // lanterns seem to steal light from each other. URP sets the real flags after this.
    static readonly int CookieFlags = Shader.PropertyToID("_AdditionalLightsCookieEnableBits");
    static readonly float[] NoCookies = new float[8];    // One bit for each of 256 lights.
    static void ClearCookieFlags(ScriptableRenderContext context, Camera camera) =>
        Shader.SetGlobalFloatArray(CookieFlags, NoCookies);

    // Each point light needs six atlas tiles. Leave space for the carried lantern.
    const int ShadowBudget = 6;
    readonly System.Collections.Generic.List<Light> lamps = new();
    readonly float[] distances = new float[ShadowBudget + 1];
    Transform observer;

    void Start()
    {
        var player = FindAnyObjectByType<PlayerController>();
        if (!player) return;
        observer = player.transform;
        foreach (var lamp in FindObjectsByType<Light>())
            if (lamp.name == "Amber lantern" && lamp.type == LightType.Point &&
                lamp.lightmapBakeType == LightmapBakeType.Mixed)
                lamps.Add(lamp);
    }

    void UpdateLanterns()
    {
        if (!observer || lamps.Count == 0) return;
        // Use the seventh closest light as a continuous fade boundary. Equal-distance
        // lamps cross the cutoff at zero strength instead of popping between frames.
        Vector3 center = observer.position;
        for (int i = 0; i < distances.Length; i++) distances[i] = 17f;
        foreach (var lamp in lamps)
        {
            if (!lamp || !lamp.isActiveAndEnabled) continue;
            float d = Vector3.Distance(center, lamp.transform.position);
            for (int i = ShadowBudget; i >= 0 && d < distances[i]; --i)
            {
                if (i < ShadowBudget) distances[i+1] = distances[i];
                distances[i] = d;
            }
        }
        float edge = distances[ShadowBudget];
        foreach (var lamp in lamps)
        {
            if (!lamp) continue;
            float distance = Vector3.Distance(center, lamp.transform.position);
            float strength = .72f * Mathf.SmoothStep(0, 1, (edge - distance) / 3f);
            var mode = strength > .001f ? LightShadows.Soft : LightShadows.None;
            if (lamp.shadows != mode) lamp.shadows = mode;
            if (Mathf.Abs(lamp.shadowStrength - strength) > .001f) lamp.shadowStrength = strength;
        }
    }

    void OnEnable()
    {
        projection = GetComponent<UniversalAdditionalLightData>();
        origin = projection.lightCookieOffset;
        drift = Vector2.zero;
        RenderPipelineManager.beginCameraRendering += ClearCookieFlags;
    }

    void Update()
    {
        UpdateLanterns();
        Vector2 size = projection.lightCookieSize;
        if (size.x <= 0 || size.y <= 0) return;
        drift += velocity * Time.deltaTime;
        drift.x = Mathf.Repeat(drift.x, size.x);
        drift.y = Mathf.Repeat(drift.y, size.y);
        projection.lightCookieOffset = origin + drift;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= ClearCookieFlags;
        if (projection) projection.lightCookieOffset = origin;
        foreach (var lamp in lamps)
            if (lamp) { lamp.shadows = LightShadows.None; lamp.shadowStrength = .72f; }
    }
}
