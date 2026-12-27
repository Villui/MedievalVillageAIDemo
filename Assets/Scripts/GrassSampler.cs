using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Reads the painted colour of the ground under a raycast hit and says whether it is grass.
// Ground meshes and textures need "Read/Write" ticked in their import settings.
public static class GrassSampler
{
    public static bool TryGetGrassColor(RaycastHit hit, out Color color)
    {
        color = default;
        if (!hit.collider || !hit.collider.TryGetComponent<MeshRenderer>(out var renderer) ||
            !hit.collider.TryGetComponent<MeshFilter>(out var filter)) return false;
        var material = renderer.sharedMaterial;
        if (!material || !material.HasProperty("_BaseMap")) return false;
        var mesh = filter.sharedMesh;
        if (!mesh ||
            material.GetTexture("_BaseMap") is not Texture2D { isReadable: true } texture) return false;

        // Some ground pieces collide with a different mesh from the one drawn,
        // so look up the texture position on the drawn mesh.
        RaycastHit drawn = hit;
        if (hit.collider is not MeshCollider ground || ground.sharedMesh != mesh || ground.convex)
        {
            if (!mesh.isReadable) return false;
            var toLocal = renderer.worldToLocalMatrix;
            Vector3 down = toLocal.MultiplyVector(Vector3.down);
            var ray = new Ray(toLocal.MultiplyPoint3x4(hit.point + Vector3.up * .5f), down);
            if (!Probe(mesh).Raycast(ray, out drawn, down.magnitude)) return false;
        }

        var uv = Vector2.Scale(drawn.textureCoord, material.GetTextureScale("_BaseMap"))
                 + material.GetTextureOffset("_BaseMap");
        color = texture.GetPixelBilinear(uv.x, uv.y);
        if (material.HasProperty("_BaseColor")) color *= material.GetColor("_BaseColor");

        // Grass is clearly more green than red or blue. Dirt paths and mud are not.
        return color.g > color.r * 1.1f && color.g > color.b * 1.3f;
    }

    // Colliders of the drawn meshes, kept in their own physics scene so nothing else touches them.
    static readonly Dictionary<Mesh, MeshCollider> probes = new();
    static Scene queryScene;

    static MeshCollider Probe(Mesh mesh)
    {
        if (probes.TryGetValue(mesh, out var probe) && probe) return probe;
        if (!queryScene.IsValid() || !queryScene.isLoaded)
            queryScene = SceneManager.CreateScene("Grass queries",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        var holder = new GameObject(mesh.name + " (grass lookup)");
        SceneManager.MoveGameObjectToScene(holder, queryScene);
        probe = holder.AddComponent<MeshCollider>();
        probe.sharedMesh = mesh;
        return probes[mesh] = probe;
    }
}
