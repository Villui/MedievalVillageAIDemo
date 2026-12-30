using UnityEngine;

[DisallowMultipleComponent]
public sealed partial class IslandHuntress : MonoBehaviour
{
    // Where the dead deer lies, at the edge of the shallows.
    internal static readonly Vector3 AnimalSite = new(-1.1f, -.99f, 176.35f);
    static readonly int Blood = Shader.PropertyToID("_VillageShoreBlood");
    VillageSpeaker speaker;
    Transform spine, head;
    Quaternion facing, headLevel;
    float lean = 1;
    GameObject carcass;

    void Awake()
    {
        speaker = GetComponent<VillageSpeaker>();
        var animator = GetComponent<Animator>();
        spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head) headLevel = LevelHead();
        Vector3 bank = new(-1.45f, -.9f, 177.25f);
        float nearest = 20;
        var ray = new Ray(bank + Vector3.up*10, Vector3.down);
        foreach (var floor in GameObject.Find("Landscape").GetComponentsInChildren<MeshCollider>())
            if (floor.name.StartsWith("Plane_") && floor.Raycast(ray, out var hit, nearest))
            {
                bank = hit.point;
                nearest = hit.distance;
            }
        facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(AnimalSite-bank, Vector3.up));
        transform.SetPositionAndRotation(bank, facing);
        LayCarcass();
    }

    // Head and shoulders up the bank towards her, hindquarters out in the water.
    void LayCarcass()
    {
        var prefab = Resources.Load<GameObject>("Quest/DeadDeer");
        if (!prefab) { Debug.LogWarning("Quest/DeadDeer prefab missing.", this); return; }
        // The posed model's spine runs 21 degrees left of its own forward axis.
        Quaternion turn = Quaternion.Euler(0, 36 + 21.5f, 0);
        Vector3 along = Quaternion.Euler(0, 36, 0) * Vector3.forward;
        turn = Quaternion.AngleAxis(-15, Vector3.Cross(Vector3.up, along)) * turn;
        // Settled into the soft bed, so the lake covers its hindquarters.
        carcass = Instantiate(prefab, AnimalSite + new Vector3(0, -.17f, -.05f), turn);
        carcass.name = "Dead deer";
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(carcass, gameObject.scene);
    }

    void OnDestroy()
    {
        if (veinMaterial) Destroy(veinMaterial);
        if (carcass) Destroy(carcass);
        ClearReveal();
        DropCarcassCopy();
    }

    void OnEnable() => Shader.SetGlobalVector(Blood, new Vector4(AnimalSite.x, AnimalSite.z-.38f, 0, 1));
    void OnDisable() => Shader.SetGlobalVector(Blood, Vector4.zero);

    void LateUpdate()
    {
        if (Time.deltaTime <= 0) return;
        if (Revealing)
        {
            lean = Mathf.MoveTowards(lean, 0, 3*Time.deltaTime);
            if (spine) spine.Rotate(transform.right, 25*lean, Space.World);
            if (head) head.Rotate(transform.right, 22*lean, Space.World);
            PlayReveal(Time.deltaTime);
            return;
        }
        if (!speaker.Listener)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, 180*Time.deltaTime);
        lean = Mathf.MoveTowards(lean, speaker.Listener ? 0 : 1, 3*Time.deltaTime);
        // Layer the inspection pose on the animated idle.
        if (spine) spine.Rotate(transform.right, 25*lean, Space.World);
        if (head) head.Rotate(transform.right, 22*lean, Space.World);
    }
}