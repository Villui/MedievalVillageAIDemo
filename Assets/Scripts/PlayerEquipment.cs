using static VillagePanel;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Implement on a target or one of its parents to receive a single strike.
public interface IVillageMeleeTarget
{
    bool CanHit { get; }
    void ReceiveHit(GameObject attacker, int damage, Vector3 contact, Vector3 direction);
}

[DisallowMultipleComponent]
public sealed class PlayerEquipment : MonoBehaviour
{
    enum Gear { Empty, Axe, Lantern, Shirt, Pants, Boots, Helmet, Shoulders, Cuirass, Gloves, Greaves, Sabatons, Log, Pickaxe, Iron }
    const int Right = 0, Left = 1, Head = 2, Shoulders = 3, Chest = 4, Hands = 5, Legs = 6, Feet = 7, Bag = 8;
    const int Capacity = 12;
    static readonly string[] Slots = { "Right hand", "Left hand", "Head", "Shoulders", "Chest", "Hands", "Legs", "Feet" };
    static readonly string[] Names = { "Empty", "Wood axe", "Lantern", "Starter shirt", "Starter pants", "Starter boots",
        "Helm", "Pauldrons", "Cuirass", "Gauntlets", "Plate legs", "Plate boots", "Logs", "Pickaxe", "Iron" };
    static readonly string[] Meshes = { null, null, null, "Starter_Chest", "Starter_Pants", "Starter_Boots",
        "PlateSet1_Helmet", "PlateSet1_Shoulders", "PlateSet1_Chest", "PlateSet1_Gloves", "PlateSet1_Pants", "PlateSet1_Boots" };
    static readonly int[] Fits = { -1, Right, Left, Chest, Legs, Feet, Head, Shoulders, Chest, Hands, Legs, Feet, -1, Right, -1 };
    readonly Gear[] items = new Gear[Bag + Capacity];
    readonly Dictionary<string, GameObject> rig = new();
    readonly RaycastHit[] hits = new RaycastHit[32];
    Transform axe, lamp, pickaxe;
    Mesh pickaxeMesh;
    int selected = -1;
    Animator animator;
    RuntimeAnimatorController originalController, combatController;
    static readonly int RightSwing = Animator.StringToHash("Axe.Right");
    static readonly int LeftSwing = Animator.StringToHash("Axe.Left");
    int axeLayer = -1;
    internal float AttackWeight { get; private set; }

    void SetupAttackLayer()
    {
        animator = GetComponentInChildren<Animator>();
        combatController = Resources.Load<RuntimeAnimatorController>("VillageCombat");
        if (!animator || !combatController)
        {
            Debug.LogError("Missing humanoid Animator or VillageCombat controller.", this);
            return;
        }
        originalController = animator.runtimeAnimatorController;
        animator.runtimeAnimatorController = combatController;
        animator.applyRootMotion = false;
        axeLayer = animator.GetLayerIndex("Axe");
    }

    // One normalized clock drives both the authored stroke and its contact frame.
    // The masked states have zero speed so playback cannot drift from the hit test.
    void SampleAttack(float phase)
    {
        if (axeLayer < 0) return;
        AttackWeight = Mathf.SmoothStep(0, 1, phase / .13f) *
                       Mathf.SmoothStep(0, 1, (1f - phase) / .24f);
        animator.Play(Mirrored ? LeftSwing : RightSwing, axeLayer, phase);
        animator.SetLayerWeight(axeLayer, AttackWeight);
    }


    [Header("Attack profiles")]
    [SerializeField] WeaponDefinition axeAttack;
    [SerializeField] WeaponDefinition pickaxeAttack;
    WeaponDefinition EquippedAttack => HasPickaxe ? pickaxeAttack : HasAxe ? axeAttack : unarmedAttack;
    [SerializeField] WeaponDefinition unarmedAttack;
    [SerializeField] WoodResource wood;
    [Header("Recovery after each swing (seconds)")]
    [SerializeField, Min(0)] float lightCooldown = .1f;
    [SerializeField, Min(0)] float mediumCooldown = .25f;
    [SerializeField, Min(0)] float heavyCooldown = .45f;

    [Header("Axe wood impacts")]
    [SerializeField] AudioClip[] woodChops;
    [SerializeField] UnityEngine.Audio.AudioMixerGroup chopOutput;
    AudioSource chopSource;
    AudioClip lastChop;

    internal void PlayWoodChop()
    {
        if (!Attacking || currentAttack != axeAttack || woodChops == null) return;

        // Sample uniformly among assigned clips except the last hit, across all targets.
        AudioClip next = null;
        int choices = 0;
        foreach (var clip in woodChops)
        {
            if (!clip || clip == lastChop) continue;
            if (Random.Range(0, ++choices) == 0) next = clip;
        }
        if (!next) return;
        if (!chopSource)
        {
            chopSource = gameObject.AddComponent<AudioSource>();
            chopSource.playOnAwake = false;
            chopSource.outputAudioMixerGroup = chopOutput;
        }
        chopSource.pitch = Random.Range(.94f, 1.06f);
        chopSource.PlayOneShot(next, Random.Range(.82f, .98f));
        lastChop = next;
    }

    WeaponDefinition currentAttack;
    float Cooldown(WeaponDefinition.Weight type) => type switch
    {
        WeaponDefinition.Weight.Light => lightCooldown,
        WeaponDefinition.Weight.Medium => mediumCooldown,
        WeaponDefinition.Weight.Heavy => heavyCooldown,
        _ => throw new System.ArgumentOutOfRangeException(nameof(type))
    };
    float nextAttackTime;
    float elapsed, duration, swingYaw, grip;
    bool struck, stowed, swingTool, lowChop;
    string notice;
    public bool Open { get; private set; }
    public bool Focused { get; private set; }
    public bool Attacking => duration > 0;
    internal bool Guard => Focused || Attacking;
    internal float Facing(float yaw) => Attacking ? swingYaw : yaw;
    static bool Tool(Gear g) => g == Gear.Axe || g == Gear.Pickaxe;
    static bool Stack(Gear g) => g == Gear.Log || g == Gear.Iron;
    string StackName(Gear g) => g == Gear.Log ? wood.displayName : Names[(int)g];
    public bool HasPickaxe => items[Left] == Gear.Pickaxe || items[Right] == Gear.Pickaxe;
    bool HasTool => HasAxe || HasPickaxe;
    bool Mirrored => Tool(items[Left]) || items[Right] == Gear.Lantern;
    internal bool HasAxe => items[Right] == Gear.Axe || items[Left] == Gear.Axe;
    bool HasLamp => items[Left] == Gear.Lantern || items[Right] == Gear.Lantern;

    void Awake()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true)) rig.TryAdd(t.name, t.gameObject);
        CacheFist(false);
        CacheFist(true);
        SetupAttackLayer();
        axe = Held("HeldAxe", "jointItemR");
        lamp = Held("HeldLantern", "jointItemL");
        if (axe)
        {
            pickaxe = Instantiate(axe, axe.parent, false);
            pickaxe.name = "HeldPickaxe";
            pickaxeMesh = BuildPickaxe();
            pickaxe.GetComponent<MeshFilter>().sharedMesh = pickaxeMesh;
        }
        items[Bag + 6] = Gear.Pickaxe;
        items[Right] = Gear.Axe;
        items[Left] = Gear.Lantern;
        items[Chest] = Gear.Shirt;
        items[Legs] = Gear.Pants;
        items[Feet] = Gear.Boots;
        for (int i = 0; i < 6; i++) items[Bag + i] = (Gear)((int)Gear.Helmet + i);
        Apply();
    }

    Transform Held(string resource, string socket)
    {
        var prefab = Resources.Load<GameObject>(resource);
        if (!prefab || !rig.TryGetValue(socket, out var joint))
        {
            Debug.LogError("Missing equipment or socket: " + resource + " / " + socket, this);
            return null;
        }
        var model = Instantiate(prefab, joint.transform, false).transform;
        model.localScale = Vector3.one * (.95f / Mathf.Max(.001f, joint.transform.lossyScale.x));
        return model;
    }

    // The existing one-handed animation grips the shaft at (-.021, -.002, .25).
    // Extrude octagonal sections using the village atlas for wood, leather and steel.
    static Mesh BuildPickaxe()
    {
        var points = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        Vector2 woodUV = new(784,464), leather = new(784,304), steel = new(48,880), edge = new(112,880);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 color)
        {
            int k = points.Count;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            for (int i = 0; i < 4; i++) uvs.Add(color / 1024);
            triangles.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }
        void Section(bool shaft, Vector2 uv, float start, float end, float r0, float r1, float bend0 = 0, float bend1 = 0)
        {
            Vector3 center = new(-.021f,-.002f,-.19f);
            Vector3 axis = shaft ? Vector3.forward : Vector3.right;
            Vector3 across = shaft ? Vector3.right : Vector3.down;
            Vector3 up = shaft ? Vector3.up : Vector3.back;
            Vector3 a = center + axis*start + Vector3.forward*bend0;
            Vector3 b = center + axis*end + Vector3.forward*bend1;
            Vector3 Ring(int i) => across*Mathf.Cos(i*Mathf.PI/4) + up*Mathf.Sin(i*Mathf.PI/4);
            for (int i = 0; i < 8; ++i)
            {
                var v = Ring(i); var w = Ring(i+1);
                Quad(a+r0*v,a+r0*w,b+r1*w,b+r1*v,uv);
                if (i%2 == 0)
                {
                    Quad(a,a+r0*Ring(i+2),a+r0*w,a+r0*v,uv);
                    Quad(b,b+r1*v,b+r1*w,b+r1*Ring(i+2),uv);
                }
            }
        }
        Section(true,woodUV,-.064f,.61f,.026f,.022f);
        Section(true,leather,.35f,.57f,.026f,.026f);
        Section(true,steel,.58f,.612f,.027f,.027f);
        Section(true,steel,.045f,.095f,.037f,.031f);
        Section(false,steel,-.06f,.06f,.056f,.056f);
        foreach (float side in new[]{-1f,1f})
        {
            void Arm(Vector2 color, float a, float b, float ra, float rb, float za, float zb)
            {
                if (side > 0) Section(false,color,a,b,ra,rb,za,zb);
                else Section(false,color,-b,-a,rb,ra,zb,za);
            }
            Arm(steel,.055f,.17f,.042f,.032f,0,.019f);
            Arm(steel,.17f,.27f,.032f,.018f,.019f,.062f);
            Arm(edge,.27f,.333f,.018f,.002f,.062f,.116f);
        }
        var mesh = new Mesh { name = "Iron pickaxe" };
        mesh.SetVertices(points);
        mesh.SetUVs(0,uvs);
        mesh.SetTriangles(triangles,0);
        mesh.RecalculateNormals();
        mesh.UploadMeshData(true);
        return mesh;
    }

    void Show(string part, bool active)
    {
        if (rig.TryGetValue(part, out var obj)) obj.SetActive(active);
    }

    void Apply()
    {
        for (int i = 3; i < Meshes.Length; i++) Show(Meshes[i], items[Fits[i]] == (Gear)i);
        Show("Chest", items[Chest] == Gear.Empty);
        Show("Arms", items[Chest] == Gear.Empty);
        Show("Hands", items[Hands] == Gear.Empty);
        Show("Legs", items[Legs] == Gear.Empty);
        Show("Underwear", items[Legs] == Gear.Empty);
        Show("Feet", items[Feet] == Gear.Empty);
        Show("Hair7", items[Head] == Gear.Empty);
        if (axe && rig.ContainsKey(Mirrored ? "jointItemL" : "jointItemR")) axe.SetParent(rig[Mirrored ? "jointItemL" : "jointItemR"].transform, false);
        if (pickaxe && axe)
        {
            pickaxe.SetParent(axe.parent, false);
            pickaxe.gameObject.SetActive(!stowed && HasPickaxe);
        }
        if (lamp && rig.ContainsKey(Mirrored ? "jointItemR" : "jointItemL")) lamp.SetParent(rig[Mirrored ? "jointItemR" : "jointItemL"].transform, false);
        if (axe) axe.gameObject.SetActive(!stowed && HasAxe);
        if (lamp) lamp.gameObject.SetActive(!stowed && HasLamp);
    }

    static bool Accept(int slot, Gear item) => item == Gear.Empty || slot >= Bag ||
        (!Stack(item) && Fits[(int)item] == slot) || (slot <= Left && (Tool(item) || item == Gear.Lantern));


    void Swap(int a, int b)
    {
        if (a == b) { selected = -1; return; }
        if (!Accept(a, items[b]) || !Accept(b, items[a]))
        {
            notice = "Choose a matching slot or a backpack space.";
            return;
        }
        Gear After(int slot) => slot == a ? items[b] : slot == b ? items[a] : items[slot];
        int pickHand = After(Right) == Gear.Pickaxe ? Right : After(Left) == Gear.Pickaxe ? Left : -1;
        if (pickHand >= 0 && After(1 - pickHand) != Gear.Empty)
        {
            if (HasPickaxe)
            {
                notice = "Both hands are needed. Stow the pickaxe first.";
                return;
            }
            // Plan the entire exchange before changing either hand.
            int free = Bag;
            while (free < items.Length && After(free) != Gear.Empty) free++;
            if (free == items.Length)
            {
                notice = "Free a backpack slot for the other hand first.";
                return;
            }
            int source = pickHand == a ? b : a;
            items[source] = items[pickHand];
            items[free] = items[1 - pickHand];
            items[1 - pickHand] = Gear.Empty;
            items[pickHand] = Gear.Pickaxe;
            selected = -1;
            notice = null;
            Apply();
            return;
        }
        if (Tool(After(Right)) && Tool(After(Left)))
        {
            notice = "Equip one tool at a time.";
            return;
        }
        if (Stack(items[a]) && items[a] == items[b])
        {
            int moved = System.Math.Min(stackCounts[a], StackLimit - stackCounts[b]);
            stackCounts[b] += moved;
            stackCounts[a] -= moved;
            if (stackCounts[a] == 0) items[a] = Gear.Empty;
            selected = -1;
            notice = moved == 0 ? "That stack is full." : null;
            return;
        }
        (stackCounts[a], stackCounts[b]) = (stackCounts[b], stackCounts[a]);
        (items[a], items[b]) = (items[b], items[a]);
        selected = -1;
        notice = null;
        Apply();
    }

    void Quick(int index)
    {
        selected = -1;
        if (items[index] == Gear.Empty) return;
        if (Stack(items[index]))
        {
            notice = $"{StackName(items[index])}   {stackCounts[index]} / {StackLimit}    ·    Click to move or combine stacks";
            return;
        }
        if (index >= Bag)
        {
            int destination = Fits[(int)items[index]];
            if (Tool(items[index]) && HasTool) destination = Tool(items[Left]) ? Left : Right;
            else if (destination <= Left && items[destination] != Gear.Empty && items[1-destination] == Gear.Empty)
                destination = 1-destination;
            Swap(index, destination);
            return;
        }
        for (int i = Bag; i < items.Length; i++)
            if (items[i] == Gear.Empty) { Swap(index, i); return; }
        notice = "Backpack full";
    }

    internal void Stow(bool busy)
    {
        if (stowed == busy) return;
        stowed = busy;
        if (busy) { if (AttackWeight > 0) SampleAttack(1); Focused = Open = false; duration = grip = 0; }
        Apply();
    }

    internal bool Menu(Keyboard keys)
    {
        if (keys != null && !Attacking && (keys.iKey.wasPressedThisFrame || keys.tabKey.wasPressedThisFrame ||
            (Open && keys.escapeKey.wasPressedThisFrame)))
        {
            Open = !Open;
            Focused = false;
            selected = -1;
            notice = null;
            return true;
        }
        if (!Open) return false;
        var mouse = Mouse.current;
        if (mouse == null) return true;
        bool left = mouse.leftButton.wasPressedThisFrame, right = mouse.rightButton.wasPressedThisFrame;
        if (!left && !right) return true;
        Vector2 p = Pointer();
        if (CloseBox.Contains(p)) { Open = false; selected = -1; return true; }
        notice = null;
        int cell = Hover(p);
        if (cell < 0) selected = -1;
        else if (right) Quick(cell);
        else if (selected >= 0) Swap(selected, cell);
        else if (items[cell] != Gear.Empty) selected = cell;
        return true;
    }


    void OnDisable()
    {
        Focused = false;
    }

    internal void Combat(float yaw)
    {
        var m = Mouse.current;
        Focused = m != null && m.rightButton.isPressed;

        var forward = Quaternion.Euler(0, Attacking ? swingYaw : yaw, 0) * Vector3.forward;
        RaycastHit contact = default;
        var candidate = (Focused || (Attacking && !struck)) ? FindTarget(forward, out contact) : null;
        if (!Attacking && Focused && m.leftButton.isPressed && Time.time >= nextAttackTime)
        {
            swingTool = HasTool;
            lowChop = swingTool && candidate is HarvestTree tree && tree.IsLog;
            currentAttack = EquippedAttack;
            swingYaw = yaw;
            duration = currentAttack.swingSeconds;
            elapsed = 0;
            struck = false;
        }

        if (Focused && candidate) Preview(candidate);

        grip = Mathf.MoveTowards(grip, Guard ? 1f : 0f, Time.deltaTime * 6f);
        if (!Attacking) return;
        elapsed += Time.deltaTime;
        if (swingTool) SampleAttack(Mathf.Clamp01(elapsed / duration));
        if (!struck && elapsed >= duration * currentAttack.impactTime)
        {
            struck = true;
            if (candidate)
            {
                if (contact.rigidbody && !contact.rigidbody.isKinematic)
                    contact.rigidbody.AddForceAtPosition(forward * currentAttack.impulse, contact.point, ForceMode.Impulse);
                int damage = currentAttack.RollDamage();
                ((IVillageMeleeTarget)candidate).ReceiveHit(gameObject, damage, contact.point, forward);
            }
        }
        if (elapsed >= duration)
        {
            duration = 0;
            nextAttackTime = Time.time + Cooldown(currentAttack.weight);
        }
    }


    const int StackLimit = 100;
    readonly int[] stackCounts = new int[Bag + Capacity];
    public int WoodCount
    {
        get
        {
            int total = 0;
            for (int i = Bag; i < items.Length; i++) if (items[i] == Gear.Log) total += stackCounts[i];
            return total;
        }
    }

    bool StoreResource(Gear resource)
    {
        int empty = -1;
        for (int i = Bag; i < items.Length; i++)
        {
            if (items[i] == resource && stackCounts[i] < StackLimit)
            {
                stackCounts[i]++;
                return true;
            }
            if (empty < 0 && items[i] == Gear.Empty) empty = i;
        }
        if (empty < 0) return false;
        items[empty] = resource;
        stackCounts[empty] = 1;
        return true;
    }

    float pickupToastEnd, fullToastEnd;
    int collected;
    Gear lastPickup;
    internal bool TryCollectWood(bool notify) => Collect(Gear.Log, notify);
    internal bool TryCollectIron(bool notify) => Collect(Gear.Iron, notify);

    bool Collect(Gear resource, bool notify)
    {
        if (!StoreResource(resource))
        {
            if (notify) fullToastEnd = Time.time + 1.5f;
            return false;
        }
        if (Time.time >= pickupToastEnd || lastPickup != resource) collected = 0;
        lastPickup = resource;
        collected++;
        pickupToastEnd = Time.time + 1.65f;
        return true;
    }

    MonoBehaviour FindTarget(Vector3 forward, out RaycastHit contact)
    {
        var chest = Sweep(forward, .86f, out contact);
        if (chest || !HasAxe) return chest;
        // A fallen log can be well below the normal melee sweep. Check a
        // clear line from the player to the impact point before accepting.
        foreach (float height in logHeights)
        {
            if (Sweep(forward, height, out var low) is not HarvestTree tree || !tree.IsLog) continue;
            Vector3 start = transform.position + Vector3.up * .74f;
            Vector3 ray = low.point - start;
            int n = Physics.RaycastNonAlloc(start, ray.normalized, hits, ray.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool clear = n < hits.Length;
            for (int i = 0; i < n; i++)
            {
                var t = hits[i].collider.transform;
                if (!t.IsChildOf(transform) && !t.IsChildOf(tree.transform)) { clear = false; break; }
            }
            if (!clear) continue;
            contact = low;
            return tree;
        }
        return null;
    }

    static readonly float[] logHeights = { .51f, .23f };
    MonoBehaviour Sweep(Vector3 forward, float height, out RaycastHit contact)
    {
        contact = default;
        Vector3 origin = transform.position + Vector3.up * height;
        const float radius = .19f;
        float reach = EquippedAttack.reach;
        // Start behind the chest so the sweep still catches a target pressed against the player.
        int count = Physics.SphereCastNonAlloc(origin - forward * radius, radius, forward,
            hits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == hits.Length) return null;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.distance >= nearest || hit.collider.transform.IsChildOf(transform)) continue;
            nearest = hit.distance;
            contact = hit;
        }
        if (!contact.collider || nearest == 0 || (contact.point - origin).sqrMagnitude > reach * reach) return null;
        var target = contact.collider.GetComponentInParent<IVillageMeleeTarget>() as MonoBehaviour;
        if (target is IronDeposit && !HasPickaxe) return null;
        if (target is HarvestTree && !HasAxe) return null;
        return target && target.isActiveAndEnabled && ((IVillageMeleeTarget)target).CanHit ? target : null;
    }

    readonly List<MeshFilter> previewMeshes = new();
    MaterialPropertyBlock offsets;
    Material mask, edge;
    MonoBehaviour shown;
    Camera fightCamera;
    int previewFrame;

    void Preview(MonoBehaviour target)
    {
        if (!fightCamera) fightCamera = GetComponentInChildren<Camera>();
        if (shown != target)
        {
            shown = target;
            target.GetComponentsInChildren(false, previewMeshes);
        }
        previewFrame = Time.frameCount;
    }

    void LateUpdate()
    {
        if (!shown || !shown.isActiveAndEnabled || !((IVillageMeleeTarget)shown).CanHit || previewFrame != Time.frameCount || !fightCamera) return;
        if (!mask)
        {
            var shader = Resources.Load<Shader>("FocusOutline");
            offsets = new MaterialPropertyBlock();
            mask = new Material(shader) { renderQueue = 3010 };
            // Cover the full silhouette even when surface depth rounds differently.
            mask.SetInt("_DepthTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            edge = new Material(shader) { renderQueue = 3011 };
            edge.SetInt("_Compare", (int)UnityEngine.Rendering.CompareFunction.NotEqual);
            edge.SetInt("_Op", (int)UnityEngine.Rendering.StencilOp.Keep);
            edge.SetInt("_Channels", 15);
        }

        // Mask all parts first so only the outer silhouette gets a white edge.
        foreach (var filter in previewMeshes)
        {
            if (!filter || !filter.gameObject.activeInHierarchy || !filter.sharedMesh ||
                !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
            var mesh = filter.sharedMesh;
            var matrix = filter.transform.localToWorldMatrix;
            for (int i = -1; i < 8; i++)
            {
                float a = i * Mathf.PI / 4;
                offsets.SetVector("_Offset", i < 0 ? Vector4.zero :
                    new Vector4(Mathf.Cos(a), Mathf.Sin(a), 0, 0) * 3.5f);
                var settings = new RenderParams(i < 0 ? mask : edge)
                {
                    camera = fightCamera, layer = filter.gameObject.layer, matProps = offsets,
                    shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                    receiveShadows = false
                };
                for (int s = 0; s < mesh.subMeshCount; s++)
                    Graphics.RenderMesh(settings, mesh, s, matrix);
            }
        }
    }

    // The HumanMale rig mirrors bone translations, but uses the same local
    // rotations on both hands. Negative Y curls each joint into the palm.
    readonly List<(Transform bone, Quaternion closed, bool left)> fingers = new();

    void CacheFist(bool left)
    {
        string suffix = left ? "_L" : "_R";
        void Add(string name, Quaternion closed)
        {
            if (rig.TryGetValue(name + suffix, out var joint))
                fingers.Add((joint.transform, closed, left));
        }
        string[] names = { "Index", "Middle", "Ring", "Pinky" };
        for (int i = 0; i < names.Length; i++)
        {
            string finger = names[i] + "Finger";
            Add(finger + "1", Quaternion.Euler(0, -74 - 3*i, 1.5f - i));
            Add(finger + "2", Quaternion.Euler(0, -96, 0));
            Add(finger + "3", Quaternion.Euler(0, -63, 0));
        }

        // Fold the thumb across the outside of the index and middle fingers.
        Quaternion thumb = Quaternion.Euler(-70, -35, -22);
        Vector3[] directions = { new(-.76f,.24f,-.61f), new(-.8f,-.42f,-.43f), new(-.21f,-.96f,.18f) };
        Quaternion parent = Quaternion.identity;
        for (int i = 0; i < directions.Length; i++)
        {
            thumb = Quaternion.FromToRotation(thumb * Vector3.left, directions[i]) * thumb;
            Add("ThumbFinger" + (i + 1), Quaternion.Inverse(parent) * thumb);
            parent = thumb;
        }
    }

    void PoseFist(float phase)
    {
        if (!HasPickaxe && (HasTool || grip <= 0)) return;
        float weight = Mathf.SmoothStep(0, 1, Mathf.Max(grip, phase * 5));
        bool left = Mirrored;
        foreach (var joint in fingers)
        {
            if (!HasPickaxe && joint.left != left) continue;
            joint.bone.localRotation = Quaternion.Slerp(joint.bone.localRotation, joint.closed, HasPickaxe ? .78f : weight);
        }
    }

    internal void Pose(VillageLegs legs, float yaw)
    {
        float phase = Attacking ? Mathf.Clamp01(elapsed / duration) : 0;
        // Bend into the existing attack at contact, keeping the leg IK free.
        if (lowChop && AttackWeight > 0 && rig.TryGetValue("Spine1_M", out var spine))
        {
            float lean = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, .34f, phase))
                * (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.46f, .86f, phase)));
            Vector3 axis = Quaternion.Euler(0, swingYaw, 0) * Vector3.right;
            spine.transform.rotation = Quaternion.AngleAxis(32 * lean * AttackWeight, axis) * spine.transform.rotation;
        }
        legs.Wield(Facing(yaw), grip, phase, HasPickaxe ? pickaxe : HasAxe ? axe : null, HasLamp ? lamp : null, Mirrored, HasPickaxe);
        PoseFist(phase);
    }

    // Inventory is drawn only when opened. Manual pointer handling keeps menu
    // input on the same Input System path as combat and prevents click-through.
    const float Width = 820, Height = 492;
    static float UIScale => Mathf.Min(1.45f, Screen.width / (Width + 44), Screen.height / (Height + 44));
    static Rect CloseBox => new Rect(748, 21, 44, 36);
    static Vector2 Origin => new Vector2(Screen.width - Width * UIScale, Screen.height - Height * UIScale) * .5f;
    static Vector2 Pointer()
    {
        if (Mouse.current == null) return Vector2.negativeInfinity;
        Vector2 p = Mouse.current.position.ReadValue();
        return (new Vector2(p.x, Screen.height - p.y) - Origin) / UIScale;
    }
    static Rect Cell(int i)
    {
        if (i < Bag) return new Rect(28 + i % 2 * 179, 125 + i / 2 * 72, 170, 63);
        int n = i - Bag;
        return new Rect(424 + n % 4 * 94, 125 + n / 4 * 96, 86, 88);
    }
    int Hover(Vector2 p)
    {
        for (int i = 0; i < items.Length; i++) if (Cell(i).Contains(p)) return i;
        return -1;
    }

    GUIStyle text;
    Texture2D[] icons;
    readonly GUIContent labelContent = new();
    static readonly Color Muted = new(.78f,.69f,.56f);
    static readonly Color Slot = new(.115f,.098f,.09f);
    static readonly Color HoveredSlot = new(.205f,.162f,.122f);
    static readonly Color SelectedSlot = new(.29f,.22f,.13f);
    static readonly Color Amber = new Color32(239,191,111,255);
    static readonly Color Highlight = new Color32(243,238,222,255);
    static readonly Color Steel = new Color32(164,182,191,255);

    static void Fill(Rect area, Color tint)
    {
        GUI.color = tint;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
    void Label(Rect area, string value, int size, Color tint, bool bold = false, bool center = false)
    {

        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        text.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
        DrawLabel(text,labelContent,area,value,size,tint);
    }
    void OnGUI()
    {
        if (Time.timeScale == 0 || Event.current.type != EventType.Repaint || !enabled) return;
        GUI.skin.font = GameFont.Regular;
        if (!Open)
        {
            if (Time.time < fullToastEnd)
                GUI.Box(new Rect(Screen.width / 2f - 170, Screen.height - 122, 340, 27), "Backpack full · Items left nearby");
            if (Time.time < pickupToastEnd)
                GUI.Box(new Rect(Screen.width / 2f - 100, Screen.height - 90, 200, 27), $"+{collected} {StackName(lastPickup)}");
            if (Focused)
            {
                Vector2 c = Event.current.mousePosition;
                for (int i = -1; i <= 1; i += 2)
                {
                    Fill(new Rect(c.x + i * 13 - 3, c.y - 1, 6, 2), Amber);
                    Fill(new Rect(c.x - 1, c.y + i * 13 - 3, 2, 6), Amber);
                }
            }
            return;
        }
        text ??= new GUIStyle(GUI.skin.label) { font = GameFont.Regular, padding = new RectOffset(), wordWrap = false, clipping = TextClipping.Clip };
        if (icons == null) MakeIcons();
        Matrix4x4 old = GUI.matrix;
        Color oldTint = GUI.color;
        GUI.matrix = Matrix4x4.TRS(Origin, Quaternion.identity, Vector3.one * UIScale);
        VillagePanel.Draw(new Rect(0, 0, Width, Height));
        Label(new Rect(70, 10, Width-140, 50), "Equipment", 32, Gold, false, true);
        Vector2 p = Pointer();
        Label(CloseBox, "×", 27, CloseBox.Contains(p) ? Gold : Muted, false, true);
        Fill(new Rect(28, 72, 764, 1), Border);
        Fill(new Rect(400, 98, 1, 306), Border);
        Label(new Rect(28, 86, 200, 30), "Equipped", 22, Gold);
        Label(new Rect(424, 86, 200, 30), "Backpack", 22, Gold);
        int hover = Hover(p);
        for (int i = 0; i < items.Length; i++)
        {
            Rect r = Cell(i);
            int id = (int)items[i];
            bool worn = i < Bag;
            bool reserved = i <= Left && HasPickaxe && id == 0;
            bool match = selected >= 0 && !reserved && worn && Accept(i, items[selected]);
            VillagePanel.Fill(r, selected == i || match ? Gold : i == hover ? Paper : Border);
            float inset = selected == i || match ? 2 : 1;
            VillagePanel.Fill(new Rect(r.x + inset, r.y + inset, r.width - 2*inset, r.height - 2*inset),
                i == selected ? SelectedSlot : i == hover ? HoveredSlot : Slot);
            if (id > 0) GUI.DrawTexture(new Rect(r.x + (worn ? 8 : 19), r.y + 8, 48, 48), icons[id]);
            if (worn)
            {
                Label(new Rect(r.x+62, r.y+9, 106, 20), Slots[i], 16, Muted);
                Label(new Rect(r.x+62, r.y+28, 106, 24), reserved ? "Two-handed" : Names[id], 18, reserved ? Gold : id == 0 ? Muted : Paper);
            }
            else if (Stack(items[i]))
                Label(new Rect(r.x, r.y+58, r.width, 22), $"{StackName(items[i])} ×{stackCounts[i]}", 16, Gold, false, true);
            else if (id > 0) Label(new Rect(r.x, r.y+58, r.width, 22), Names[id], 16, Paper, false, true);
        }
        Fill(new Rect(28, 422, 764, 1), Border);
        string hint = selected < 0 ? "Click an item, then a slot    ·    Right-click to equip or stow" :
            Stack(items[selected]) ? $"{StackName(items[selected])}   {stackCounts[selected]} / {StackLimit}    ·    Choose a backpack slot to move or combine" :
            Names[(int)items[selected]] + " selected    ·    Choose a slot or click again to cancel";
        Label(new Rect(28, 435, 610, 34), notice ?? hint, 18, notice != null ? Paper : Gold);
        Label(new Rect(645, 435, 150, 34), "I   /   Esc    Close", 18, Gold, false, true);
        GUI.matrix = old;
        GUI.color = oldTint;
    }

    // Small hand-drawn silhouettes with separate leather, steel and amber palettes.
    void MakeIcons()
    {
        string[] patterns = {
            "",
            "......b..../.....bwb.../....bwssb../...bwbsssb./...wb.bsssb/..bw...bssb/..w.....bb./.wb......../bwb......../wb........./b..........",
            "....bbb..../...b...b.../...b...b.../..bbbbbbb../.bwwwwwwwb./..bgyyygb../..byyyyyb../..bgyyygb../..bgggggb../.bbbbbbbbb./..wwwwwww..",
            "..ww...ww../.wwww.wwww./wwwwwwwwwww/wwwbwwwbwww/ww.bwwwb.ww/ww.bwwwb.ww/...wwwww.../...bbgbb.../...wwwww.../...wwwww...",
            "..bbbbbgb../..wwwwwww../..wwwwwww../..www.www../..www.www../..www.www../..bwb.bwb../..www.www../..www.www../..bbb.bbb..",
            "....bb..bb./....ww..ww./....bw..bw./....ww..ww./....ww..ww./...bww.bww./..bwwwbwww./.wwwwbwww../.bbbbbbbb..",
            ".....g...../...ssgss../..shhgsss../.shssgsssb./.ssssgsssb./.ggggggggg./.sb..g..bs./.sb..g..bs./.ss..g..ss./.ss.....ss.",
            "..ssss.sss./.shhs...hss/shsss...sss/sssgg...ggs/ggsb.....bs/sbb.......b",
            ".ss.....ss./.hsssssshs./.shhssshss./.sshsgshss./..ssgggss../..sssgsss../..shsssss../..sssssss../..bbbgbbb../..sssssss..",
            "...gs...gs./..shs..shs./..sss..sss./.bggg.bggg./.shss.shss./sssss.ssss./sssss.ssss./.sss..sss..",
            "..ggggggg../..sssssss../..shssshs../..sss.sss../..shs.shs../..ggg.ggg../..shs.shs../..sss.sss../..sss.sss../..bbb.bbb..",
            "....gg..gg./....hs..hs./....ss..ss./....hs..hs./....ss..ss./...bss.bss./..shssshss./.hsss.sss../.bbbbbbbb..",
            "............/.......bbb../......bohob./.....boohob./....boobbbo./...boobbob../..boobbob.../.bbbobob..../bohobob...../bhgobb....../booob......./.bbb........",
            "..hhhss...../.....hss..../......hss.../.....bwhss../....bw..hs../...bw....hs./..bw.....hs./.bw.......s./bw........../b...........",
            "............/.....hhh..../...hhhhhss../..hhhhhssss./.hhhhhsssss./.shhhssssss./.sssss.hhhss/..ss..hhsshh/.....hsshhss/.....ssssss."
        };
        icons = new Texture2D[patterns.Length];
        for (int i = 1; i < patterns.Length; i++)
        {
            string[] rows = patterns[i].Replace(" ", "").Split('/');
            var icon = new Texture2D(12, 12, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            icon.SetPixels(new Color[144]);
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char c = rows[y][x];
                if (c == '.') continue;
                icon.SetPixel(x, 11-y, c == 'g' ? Amber : c == 's' ? Steel : c == 'h' ? Highlight :
                    c == 'y' ? new Color32(255,244,154,255) : c == 'b' ? new Color32(135,85,54,255) :
                    new Color32(203,139,83,255));
            }
            icon.Apply(false, true);
            icons[i] = icon;
        }
    }

    void OnDestroy()
    {
        if (animator && animator.runtimeAnimatorController == combatController)
            animator.runtimeAnimatorController = originalController;
        if (mask) Destroy(mask);
        if (edge) Destroy(edge);
        if (icons != null) foreach (var icon in icons) if (icon) Destroy(icon);
        if (pickaxe) Destroy(pickaxe.gameObject);
        if (pickaxeMesh) Destroy(pickaxeMesh);
        if (axe) Destroy(axe.gameObject);
        if (lamp) Destroy(lamp.gameObject);
    }
}

