using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

// Photograph only the equipped meshes once per conversation. No live portrait cameras.
internal static class VillagePortrait
{
    static void Release(Object item)
    {
        if (Application.isPlaying) Object.Destroy(item);
        else Object.DestroyImmediate(item);
    }

    internal static RenderTexture Capture(Transform actor, float angle)
    {
        var skins = actor.GetComponentsInChildren<SkinnedMeshRenderer>();
        var meshes = new List<Mesh>();
        var material = new Material(Resources.Load<Shader>("VillagePortrait"));
        var image = RenderTexture.GetTemporary(256,256,24,RenderTextureFormat.ARGB32);
        using var cmd = new CommandBuffer { name = "Dialogue portrait" };
        try
        {
            cmd.SetRenderTarget(image);
            cmd.ClearRenderTarget(true,true,new Color(.026f,.021f,.02f,1));
            Vector3 center = actor.position + Vector3.up * 1.65f;
            float extent = .31f;
            foreach (var bone in actor.GetComponentsInChildren<Transform>())
                if (bone.name == "Head_M") center = bone.position + Vector3.up * .07f;

            // Baked vertices already include the scale inherited from the rig root.
            Matrix4x4 Frame(Renderer r) => r is SkinnedMeshRenderer ?
                Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one) : r.transform.localToWorldMatrix;
            foreach (var skin in skins)
            {
                if (!skin.enabled || !skin.sharedMesh) continue;
                var mesh = new Mesh();
                meshes.Add(mesh);
                skin.BakeMesh(mesh);
                mesh.RecalculateBounds();
                if (skin.name != "Head") continue;
                center = Frame(skin).MultiplyPoint3x4(mesh.bounds.center);
                extent = Mathf.Clamp(mesh.bounds.extents.magnitude * 1.02f,.21f,.31f);
            }
            center += Vector3.up * .016f;
            Vector3 front = Quaternion.AngleAxis(angle,Vector3.up) * actor.forward;
            var camera = Quaternion.LookRotation(-front,Vector3.up);
            var view = Matrix4x4.TRS(center + front, camera, new Vector3(1,1,-1)).inverse;
            var projection = Matrix4x4.Ortho(-extent,extent,-extent,extent,.05f,2);
            material.SetMatrix("_PortraitVP",GL.GetGPUProjectionMatrix(projection,true)*view);
            material.SetVector("_KeyDirection",(front + Vector3.up*.7f - camera*Vector3.right*.45f).normalized);
            var props = new MaterialPropertyBlock();
            var overrides = new MaterialPropertyBlock();
            int baseColor = Shader.PropertyToID("_BaseColor");
            void Draw(Renderer skin, Mesh mesh)
            {
                skin.GetPropertyBlock(overrides);
                var mats = skin.sharedMaterials;
                for (int i=0;i<mesh.subMeshCount && i<mats.Length;i++)
                {
                    var mat = mats[i];
                    if (!mat) continue;
                    props.Clear();
                    if (mat.mainTexture) props.SetTexture("_MainTex",mat.mainTexture);
                    props.SetColor("_Tint",overrides.HasColor(baseColor) ? overrides.GetColor(baseColor) : mat.color);
                    cmd.DrawMesh(mesh,Frame(skin),material,i,0,props);
                }
            }
            int index = 0;
            foreach (var skin in skins)
                if (skin.enabled && skin.sharedMesh) Draw(skin,meshes[index++]);

            // Hair, braids and collars can be rigid accessories parented to bones.
            foreach (var part in actor.GetComponentsInChildren<MeshRenderer>())
                if (part.enabled && part.bounds.SqrDistance(center) < extent * extent &&
                    part.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                    Draw(part,filter.sharedMesh);
            Graphics.ExecuteCommandBuffer(cmd);
            return image;
        }
        catch
        {
            RenderTexture.ReleaseTemporary(image);
            throw;
        }
        finally
        {
            foreach (var mesh in meshes) Release(mesh);
            Release(material);
        }
    }
}



