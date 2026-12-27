using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;


[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Camera))]
public sealed class ComicView : MonoBehaviour
{
    [SerializeField] Shader shader;
    [SerializeField, Range(.25f, 3f)] float lineWidth = 1.15f;
    [SerializeField, Range(0, 1)] float inkStrength = .88f;
    [SerializeField, Range(4, 24)] int shadeBands = 12;
    [SerializeField, Range(0, 1)] float celShading = .68f;
    [SerializeField, Range(.5f, 1.5f)] float saturation = 1.12f;

    Camera view;
    PlayerController rider;
    Material material;
    ComicPass pass;

    void OnEnable()
    {
        view = GetComponent<Camera>();
        rider = GetComponentInParent<PlayerController>();
        RenderPipelineManager.beginCameraRendering += Queue;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Queue;
        CoreUtils.Destroy(material);
        material = null;
        pass = null;
    }

    void Queue(ScriptableRenderContext context, Camera camera)
    {
        if (camera != view || camera.cameraType != CameraType.Game || !shader ||
            !camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)) return;
        if (!material || material.shader != shader)
        {
            CoreUtils.Destroy(material);
            material = CoreUtils.CreateEngineMaterial(shader);
            pass = new ComicPass(material);
        }
        material.SetVector("_InkSettings", new Vector4(lineWidth, inkStrength, shadeBands, celShading));
        material.SetFloat("_Saturation", saturation);
        Vector3 motion = rider ? rider.RideMotion : Vector3.zero;
        Vector3 local = camera.transform.InverseTransformDirection(motion);
        Vector2 heading = new Vector2(local.x,local.y).normalized;
        material.SetVector("_RideMotion",new Vector4(heading.x,heading.y,motion.magnitude,0));
        data.scriptableRenderer.EnqueuePass(pass);
    }

    sealed class ComicPass : ScriptableRenderPass
    {
        readonly Material material;
        public ComicPass(Material material)
        {
            this.material = material;
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        sealed class PassData
        {
            public TextureHandle source;
            public Material material;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            var input = resources.activeColorTexture;
            var desc = graph.GetTextureDesc(input);
            desc.name = "Comic player view";
            desc.clearBuffer = false;
            var output = graph.CreateTexture(desc);
            using (var builder = graph.AddRasterRenderPass<PassData>(desc.name, out var pass))
            {
                pass.source = input;
                pass.material = material;
                builder.UseTexture(input);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(output, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (PassData data, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, data.source, new Vector4(1,1,0,0), data.material, 0));
            }
            resources.cameraColor = output;
        }
    }
}
