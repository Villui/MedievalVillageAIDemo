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

    void OnEnable()
    {
        projection = GetComponent<UniversalAdditionalLightData>();
        origin = projection.lightCookieOffset;
        drift = Vector2.zero;
        RenderPipelineManager.beginCameraRendering += ClearCookieFlags;
    }

    void Update()
    {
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
    }
}
