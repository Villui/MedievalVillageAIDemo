using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class IronDeposit : MonoBehaviour, IVillageMeleeTarget
{
    static Mesh nugget;
    static Material iron;
    Mesh veins;
    const int Harvests = 10;
    readonly List<CombineInstance> parts = new();
    int hits, remaining, produced;
    public bool CanHit => remaining > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= Bind;
        SceneManager.sceneLoaded += Bind;
    }

    static void Bind(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "VikingVillage") return;
        var rock = GameObject.Find("BigRock_03 (6)");
        if (rock && rock.scene == scene && !rock.GetComponent<IronDeposit>())
            rock.AddComponent<IronDeposit>();
    }

    void Awake()
    {
        var rock = GetComponent<MeshCollider>();
        if (!rock || !rock.enabled) { enabled = false; return; }
        Build(rock, parts, out nugget, out iron, out veins);
        remaining = Mathf.Min(Harvests, parts.Count);
        if (CanHit) Attach(transform,veins);
    }

    static void Build(MeshCollider rock, List<CombineInstance> parts, out Mesh nugget, out Material iron, out Mesh veins)
    {
        var terrain = GameObject.Find("Landscape/Plane_05")?.GetComponent<MeshCollider>();
        iron = new Material(rock.GetComponent<MeshRenderer>().sharedMaterial) { name = "Pale iron" };
        iron.SetTexture("_BaseMap", Texture2D.whiteTexture);
        iron.SetColor("_BaseColor", new Color(.76f,.81f,.86f));
        iron.SetFloat("_Metallic", .29f);
        iron.SetFloat("_Smoothness", .32f);

        // Split faces keep the broken edges crisp. The off-centre ridge sits
        // just above the host facet while most of the shard is inside it.
        var verts = new List<Vector3>();
        var indices = new List<int>();
        Vector3[] rim = {
            new(-.074f,0,-.008f), new(-.032f,0,.041f), new(.043f,0,.033f),
            new(.073f,0,.006f), new(.019f,0,-.048f), new(-.041f,0,-.035f)
        };
        Vector3 a = new(-.035f,.038f,.007f), b = new(.028f,.05f,-.006f);
        Vector3 basePoint = new(0,-.046f,0);
        void Face(Vector3 x, Vector3 y, Vector3 z)
        {
            verts.Add(x); verts.Add(y); verts.Add(z);
        }
        for (int i=0;i<rim.Length;i++)
        {
            Vector3 p=rim[i], q=rim[(i+1)%rim.Length];
            Face(p,q,i==0 || i>=4 ? a : b);
            Face(q,p,basePoint);
        }
        Face(a,rim[1],b);
        Face(b,rim[4],a);
        for (int i=0;i<verts.Count;i++) indices.Add(i);
        nugget = new Mesh { name = "Iron piece" };
        nugget.SetVertices(verts);
        nugget.SetTriangles(indices,0);
        nugget.RecalculateNormals();

        // Raycast directly against the tilted boulder so embedded clusters follow the facets.
        var random = new System.Random(312);
        float Between(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
        var bounds = rock.bounds;
        float reach = bounds.extents.magnitude + 1;
        const int pieceLimit = 68;
        // Trace staggered seams around the boulder, then fork at the middle.
        // Radial rays let each seam wrap across changes in the rock's slope.
        for (int i=0; i<32 && parts.Count<pieceLimit; i++)
        {
            float azimuth = i * 137.508f;
            float elevation = i % 4 == 3 ? 57f : Between(12,32);
            Vector3 axis = Quaternion.Euler(-elevation,azimuth,0)*Vector3.forward;
            Vector3 across = Vector3.Cross(Vector3.up,axis).normalized;
            Vector3 rise = Vector3.Cross(axis,across);
            float slope = (i%2==0 ? 1 : -1)*Between(24,62);
            Vector3 run = Quaternion.AngleAxis(slope,axis)*across;
            Vector3 fork = Quaternion.AngleAxis(i%2==0 ? -52 : 52,axis)*run;
            int span = i%2==0 ? 7 : 6;
            for (int j=0;j<span+2 && parts.Count<pieceLimit;j++)
            {
                bool branch = j>=span;
                int step = branch ? j-span+1 : j-3;
                Vector3 tangent = branch ? fork : run;
                Vector3 radial = (axis + tangent*(step*.104f) +
                    rise*(.024f*Mathf.Sin(step*1.6f+i)+Between(-.009f,.009f))).normalized;
                var origin = bounds.center + radial*reach;
                if (!rock.Raycast(new Ray(origin,-radial),out var hit,reach*2)) continue;
                float size = branch ? Between(1.7f,2.4f) : Between(2.35f,3.35f);
                Vector3 normal = Vector3.Cross(tangent,hit.normal);
                if (normal.sqrMagnitude < .001f) continue;
                var rotation = Quaternion.LookRotation(normal,hit.normal)*Quaternion.Euler(0,Between(-9,9),0);
                var pose = Matrix4x4.TRS(hit.point - hit.normal*(size*.012f),rotation,new Vector3(size*2.15f,size*.85f,size*.84f));
                // Reject entire nodules below grade, including the downhill edge.
                if (terrain)
                {
                    bool clear = true;
                    foreach (var vertex in verts)
                    {
                        Vector3 p = pose.MultiplyPoint3x4(vertex);
                        if (terrain.Raycast(new Ray(p + Vector3.up*15,Vector3.down),out var floor,30)
                            && p.y < floor.point.y + .055f) { clear=false; break; }
                    }
                    if (!clear) continue;
                }
                parts.Add(new CombineInstance { mesh=nugget, transform=rock.transform.worldToLocalMatrix*pose });
            }
        }
        veins = new Mesh { name="Embedded iron" };
        if (parts.Count > 0) veins.CombineMeshes(parts.ToArray());
    }

    static void Attach(Transform parent, Mesh mesh)
    {
        var part = new GameObject(mesh.name);
        part.transform.SetParent(parent,false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.AddComponent<MeshRenderer>().sharedMaterial = iron;
    }

    internal static void AddChunk(Transform parent) => Attach(parent,nugget);

    public void ReceiveHit(GameObject attacker,int damage,Vector3 contact,Vector3 direction)
    {
        if (!CanHit || damage <= 0 || !attacker || !attacker.TryGetComponent<PlayerEquipment>(out var equipment) || !equipment.HasPickaxe) return;
        MiningImpact.Play(contact, -direction.normalized);
        if (!Strike(contact)) return;
        // Reserve enough ore in the remaining harvests to finish the smith's order.
        int minimum = Mathf.Clamp(MainQuest.RequiredIron - produced - remaining*3, 1, 3);
        int count = Random.Range(minimum,4);
        produced += count;
        IronPickup.Drop(contact,attacker.transform,count);
    }

    bool Strike(Vector3 contact)
    {
        if (!CanHit || ++hits < 3) return false;
        hits = 0;

        int amount = Mathf.CeilToInt((float)parts.Count / remaining);
        for (int n = 0; n < amount; n++)
        {
            int closest = 0;
            float best = float.PositiveInfinity;
            for (int i = 0; i < parts.Count; i++)
            {
                Vector3 center = transform.TransformPoint(parts[i].transform.GetColumn(3));
                float distance = (contact - center).sqrMagnitude;
                if (distance < best) { best = distance; closest = i; }
            }
            parts.RemoveAt(closest);
        }
        remaining--;
        veins.Clear();
        if (CanHit) veins.CombineMeshes(parts.ToArray());
        return true;
    }

#if UNITY_EDITOR
    // Preview the unmined rock without writing generated geometry into the scene.
    static GameObject preview;
    static Mesh previewOre, previewPiece;
    static Material previewMaterial;

    [UnityEditor.InitializeOnLoadMethod]
    static void RegisterPreview()
    {
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ClearPreview;
        UnityEditor.EditorApplication.playModeStateChanged += state =>
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingEditMode) ClearPreview();
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode) ShowPreview();
        };
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += (_,__) => ShowPreview();
        UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += (_,__) => ClearPreview();
        UnityEditor.EditorApplication.delayCall += ShowPreview;
    }

    static void ClearPreview()
    {
        if (preview) DestroyImmediate(preview);
        if (previewOre) DestroyImmediate(previewOre);
        if (previewPiece) DestroyImmediate(previewPiece);
        if (previewMaterial) DestroyImmediate(previewMaterial);
    }

    static void ShowPreview()
    {
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || preview) return;
        var rock = GameObject.Find("BigRock_03 (6)")?.GetComponent<MeshCollider>();
        if (!rock || rock.gameObject.scene.name != "VikingVillage") return;
        Build(rock,new List<CombineInstance>(),out previewPiece,out previewMaterial,out previewOre);
        preview = UnityEditor.EditorUtility.CreateGameObjectWithHideFlags("Iron preview",
            HideFlags.HideAndDontSave,typeof(MeshFilter),typeof(MeshRenderer));
        preview.transform.SetPositionAndRotation(rock.transform.position,rock.transform.rotation);
        preview.transform.localScale = rock.transform.lossyScale;
        preview.GetComponent<MeshFilter>().sharedMesh = previewOre;
        preview.GetComponent<MeshRenderer>().sharedMaterial = previewMaterial;
        UnityEditor.SceneView.RepaintAll();
    }
#endif

    void OnDestroy()
    {
        if (veins) Destroy(veins);
        if (iron) Destroy(iron);
        if (nugget) Destroy(nugget);
    }
}

