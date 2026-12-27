using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Render the placement prefab without spawning gameplay components or dirtying the scene.
[InitializeOnLoad]
static class VergeSceneView
{
    static VillageVerge layout;
    static MeshRenderer[] trees;

    static VergeSceneView()
    {
        RenderPipelineManager.beginCameraRendering+=Render;
        EditorApplication.projectChanged+=Invalidate;
        EditorApplication.delayCall+=SceneView.RepaintAll;
    }

    static void Invalidate()
    {
        layout=null;
        trees=null;
    }

    static void Render(ScriptableRenderContext context,Camera camera)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode ||
           (camera.cameraType!=CameraType.SceneView && camera.cameraType!=CameraType.Game) ||
           SceneManager.GetActiveScene().name!="VikingVillage" ||
           PrefabStageUtility.GetCurrentPrefabStage()!=null) return;
        if(!layout)
        {
            var prefab=Resources.Load<GameObject>("Roadside/VillageVerge");
            if(!prefab) return;
            layout=prefab.GetComponent<VillageVerge>();
            trees=prefab.GetComponentsInChildren<MeshRenderer>();
        }
        layout.Draw(camera,true);
        foreach(var part in trees)
        {
            if(!part || !part.enabled || part.name.Contains("LOD1")) continue;
            var filter=part.GetComponent<MeshFilter>();
            if(!filter || !filter.sharedMesh || !part.sharedMaterial) continue;
            var rp=new RenderParams(part.sharedMaterial){camera=camera,receiveShadows=true,
                shadowCastingMode=ShadowCastingMode.On};
            Graphics.RenderMesh(rp,filter.sharedMesh,0,part.transform.localToWorldMatrix);
        }
    }
}
