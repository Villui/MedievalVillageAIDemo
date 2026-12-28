using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using System.IO;

// Ground cover shares the same meshes in the editor and in the game.
[DefaultExecutionOrder(100)]
public sealed class VillageVerge : MonoBehaviour
{
    [System.Serializable]
    public struct Patch
    {
        public Bounds bounds;
        public int[] types;
        public Matrix4x4[] poses;
    }

    public Mesh[] meshes;
    public Material[] materials;
    public Patch[] patches;
    readonly Plane[] planes=new Plane[6];
    [System.NonSerialized] Matrix4x4[][] visible;
    [System.NonSerialized] int[] counts;
    [System.NonSerialized] Patch[] cover;
    PlayerController player;
    [System.NonSerialized] Material grass;
    [System.NonSerialized] MaterialPropertyBlock[] grassBlocks;
    static readonly int PlayerId=Shader.PropertyToID("_MeadowPlayer");
    static readonly int MountId=Shader.PropertyToID("_MeadowHorse0");
    static readonly int DraftId=Shader.PropertyToID("_MeadowHorse1");

    static MaterialPropertyBlock GrassBounds(Mesh mesh)
    {
        var b=mesh.bounds;
        var block=new MaterialPropertyBlock();
        block.SetVector("_MeadowBounds",new Vector4(b.center.x,b.min.y,b.center.z,1f/Mathf.Max(.001f,b.size.y)));
        return block;
    }

    internal static void BindPlacedGrass(MeshRenderer renderer,Material material)
    {
        if(!material || renderer.isPartOfStaticBatch || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
        renderer.sharedMaterial=material;
        renderer.SetPropertyBlock(GrassBounds(filter.sharedMesh));
    }

    void Start() => player=FindAnyObjectByType<PlayerController>();
    static Vector4 Source(Component actor,float radius)
    {
        if(!actor) return Vector4.zero;
        var p=actor.transform.position;
        return new Vector4(p.x,p.y,p.z,radius);
    }

    void OnDisable()
    {
        Shader.SetGlobalVector(PlayerId,Vector4.zero);
        Shader.SetGlobalVector(MountId,Vector4.zero);
        Shader.SetGlobalVector(DraftId,Vector4.zero);
    }


    [System.NonSerialized] Camera view;
    const int BatchLimit=500;

    void Awake() => Prepare();

    void Prepare()
    {
        if(grassBlocks!=null && cover!=null && visible!=null && counts!=null) return;
        grass=Resources.Load<Material>("Roadside/MeadowGrass");
        // The first six entries in the verge palette are grasses.
        grassBlocks=new MaterialPropertyBlock[6];
        for(int i=0;i<grassBlocks.Length;i++) grassBlocks[i]=GrassBounds(meshes[i]);
        var all=new List<Patch>(patches);
        var data=Resources.Load<TextAsset>("Roadside/Meadow");
        if(data)
        {
            using var input=new BinaryReader(new MemoryStream(data.bytes));
            int cells=input.ReadInt32();
            for(int i=0;i<cells;i++)
            {
                int n=input.ReadInt32();
                var patch=new Patch{types=new int[n],poses=new Matrix4x4[n]};
                for(int j=0;j<n;j++)
                {
                    int id=input.ReadByte();
                    var p=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                    float x=input.ReadSByte()/127f,z=input.ReadSByte()/127f;
                    var normal=new Vector3(x,Mathf.Sqrt(Mathf.Max(0,1-x*x-z*z)),z);
                    var rot=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,input.ReadByte()*360f/256,0);
                    var b=meshes[id].bounds;
                    float h=.19f+input.ReadByte()*(.27f/255);
                    float scale=Mathf.Min(h/b.size.y,.85f/Mathf.Max(b.size.x,b.size.z));
                    var tuft=new Vector3(1.34f,1,1.34f)*scale;
                    Vector3 origin=p-normal*.018f-rot*Vector3.Scale(new Vector3(b.center.x,b.min.y,b.center.z),tuft);
                    patch.types[j]=id;
                    patch.poses[j]=Matrix4x4.TRS(origin,rot,tuft);
                    if(j==0) patch.bounds=new Bounds(p,Vector3.zero);
                    else patch.bounds.Encapsulate(p);
                }
                patch.bounds.Expand(2.1f);
                all.Add(patch);
            }
        }
        cover=all.ToArray();
        counts=new int[meshes.Length];
        visible=new Matrix4x4[meshes.Length][];
        for(int i=0;i<meshes.Length;i++) visible[i]=new Matrix4x4[BatchLimit];
    }

    // The runtime prefab instance owns these arrays. The cover cache shares them.
    internal void PickFlower(int patch, int item)
    {
        patches[patch].types[item] = -1;
    }

    void LateUpdate()
    {
        Shader.SetGlobalVector(PlayerId,Source(player,.9f));
        Shader.SetGlobalVector(MountId,Source(player ? player.MountForGrass : null,1.35f));
        Shader.SetGlobalVector(DraftId,Source(VillageHorse.Draft,1.35f));
        if(!view || !view.isActiveAndEnabled) view=Camera.main;
        if(view) Draw(view,false);
    }

    public void Draw(Camera camera,bool editing)
    {
        Prepare();
        GeometryUtility.CalculateFrustumPlanes(camera,planes);
        System.Array.Clear(counts,0,counts.Length);
        for(int k=0;k<cover.Length;k++)
        {
            ref var patch=ref cover[k];
            if(!GeometryUtility.TestPlanesAABB(planes,patch.bounds)) continue;
            float distance=patch.bounds.SqrDistance(camera.transform.position);
            if(!editing && distance>55*55) continue;
            // Keep the entire field visible in the editor with fewer distant blades.
            int stride=k<patches.Length ? 1 : distance>95*95 ? 8 : distance>55*55 ? 4 : distance>32*32 ? 2 : 1;
            for(int j=0;j<patch.types.Length;j+=stride)
            {
                int id=patch.types[j];
                if(id<0) continue;
                visible[id][counts[id]++]=patch.poses[j];
                if(counts[id]==BatchLimit) Submit(camera,id);
            }
        }
        for(int i=0;i<counts.Length;i++) if(counts[i]>0) Submit(camera,i);
    }

    void Submit(Camera camera,int i)
    {
        bool animate=grass && i<grassBlocks.Length;
        var material=animate ? grass : materials[i];
        var rp=new RenderParams(material){
            matProps=animate ? grassBlocks[i] : null,
            camera=camera, receiveShadows=true,
            shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off,
            motionVectorMode=MotionVectorGenerationMode.ForceNoMotion
        };
        if(SystemInfo.supportsInstancing && material.enableInstancing)
            Graphics.RenderMeshInstanced(rp,meshes[i],0,visible[i],counts[i]);
        else
            for(int j=0;j<counts[i];j++) Graphics.RenderMesh(rp,meshes[i],0,visible[i][j]);
        counts[i]=0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= Populate;
        SceneManager.sceneLoaded += Populate;
    }

    static void Populate(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "VikingVillage") return;
        var prefab = Resources.Load<GameObject>("Roadside/VillageVerge");
        if (!prefab) return;
        var verge = Object.Instantiate(prefab);
        verge.name = "Woodland verges";
        if (verge.scene != scene) SceneManager.MoveGameObjectToScene(verge, scene);
    }
}
