using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Lives on VillagePlayer so the scene can keep its existing prefab link.
[DisallowMultipleComponent]
public sealed class VillagePopulation : MonoBehaviour
{
    [SerializeField] GameObject female, male;
    [SerializeField, Range(0, 6)] int count = 6;
    [SerializeField, Range(.9f, 1.5f)] float walkingSpeed = 1.22f;
    [SerializeField] Vector2 walkSeconds = new(10, 23);
    [SerializeField] Vector2 idleSeconds = new(2, 6);

    [SerializeField, Range(0,1)] float conversationChance = .2f;

    [SerializeField, Range(0,1)] float shoppingChance = .48f;
    [SerializeField] Vector2 browsingSeconds = new(5, 11);

    // World XZ samples from the village dirt paths. Identical points are junctions.
    // The west market lane bends east around the parked cart.
    static readonly Vector2[][] Roads = {
        new Vector2[] { new(-25.1f, 121.25f), new(-17.5f, 121.4f), new(-14f, 121.6f), new(-8.7f, 121.3f), new(-2.2f, 121.4f), new(5f, 121.8f), new(7.8f, 121.75f), new(11f, 121.6f), new(16.55f, 121.2f) },
        new Vector2[] { new(-8.7f, 121.3f), new(-8.9f, 124.4f), new(-8.85f, 127.2f), new(-8.8f, 128.6f), new(-8.45f, 133.7f), new(-8.25f, 135.2f), new(-8.25f, 136.45f), new(-9.2f, 138f), new(-9f, 142.8f), new(-9.3f, 146f), new(-11f, 148f), new(-13.4f, 149.1f) },
        new Vector2[] { new(-8.45f, 133.7f), new(-6.5f, 134.3f), new(-4.8f, 134.5f), new(-2.4f, 133.9f) },
        new Vector2[] { new(-2.2f, 121.4f), new(-2f, 124.6f), new(-2.05f, 126.6f), new(-2.1f, 129.4f), new(-2.4f, 133.9f), new(-2.2f, 135.6f), new(-2.8f, 138.6f), new(-3.4f, 141.9f), new(-3.3f, 145f), new(-4.5f, 146.8f) },
        new Vector2[] { new(-9.3f, 146f), new(-8.2f, 146.4f), new(-6.3f, 147.5f), new(-4.5f, 146.8f), new(-1.2f, 147.45f), new(2.5f, 147.1f), new(5.6f, 147.9f), new(9.2f, 147f) },
    };
    static readonly (int road, int index, int direction)[] Starts = {
        (1, 8, 1), (4, 5, -1), (3, 1, 1), (1, 3, -1), (0, 6, -1), (0, 1, 1)
    };

    sealed class Walker
    {
        public Transform actor;
        public VillageLegs gait;
        public Animator animator;
        public int layer, armLayer;
        public float blend, phase, sideWalk;
        public Vector2 from, to;
        public Vector3 velocity;
        public float speed, pace, timer, blocked, glance, look;
        public bool resting;
        public Walker partner;
        public float chat, shopCooldown;
        public Stall stall;
        public bool browsing;
    }

    sealed class Stall
    {
        public Transform trader;
        public Vector2 counter, junction;
        public Walker visitor;
        public Quaternion home;
        public float glanceTimer, glance;
    }

    readonly List<Stall> stalls = new();
    internal Transform AxeTrader { get; private set; }
    internal VillageSpeaker Merchant { get; private set; }

    internal bool FacingTrader(Vector3 player, float yaw)
    {
        if (!AxeTrader) return false;
        Vector3 trader = AxeTrader.position;
        // Approach from the west lane, not through the stalls on the east.
        return player.x < trader.x - .45f && Mathf.Abs(player.z - trader.z) < 1.65f &&
            (trader-player).sqrMagnitude <= 3.55f*3.55f && PlayerController.Faces(player,yaw,trader);
    }

    PlayerController player;
    RuntimeAnimatorController walkingController;

    Transform Resident(GameObject prefab, Vector3 position, Vector2 heading, bool walker = false)
    {
        var actor = Instantiate(prefab, position, Quaternion.LookRotation(World(heading)), group.transform).transform;
        var animator = actor.GetComponent<Animator>();
        if (walker && walkingController) animator.runtimeAnimatorController = walkingController;
        animator.applyRootMotion = false;
        animator.speed = Range(.93f, 1.06f);
        animator.Play("Base Layer.Idle", 0, Range(0, 1));
        return actor;
    }

    void AddStall(Vector2 junction, float traderX, float shopperX, GameObject prefab, Transform shopTable = null)
    {
        float z = shopTable ? shopTable.position.z : junction.y;
        Vector2 behind = new(traderX, z);
        Vector2 counter = new(shopperX, z);
        if (!Project(behind, out var floor)) return;
        var trader = Resident(prefab, floor, counter-behind);
        trader.name = "Market trader " + (stalls.Count + 1);
        if (shopTable)
        {
            AxeTrader = trader;
            Merchant = trader.gameObject.AddComponent<VillageSpeaker>();
            Merchant.MeetTrader();
            GetComponent<PlayerEquipment>().StockTable(shopTable);
        }
        stalls.Add(new Stall { trader = trader, home = trader.rotation, counter = counter, junction = junction });
    }

    void Tend(Stall stall, float dt)
    {
        if (!stall.trader) return;
        if (stall.trader == AxeTrader && Merchant.Listener) return;
        var customer = stall.visitor;
        if (customer != null && !customer.actor) stall.visitor = customer = null;
        if ((stall.glanceTimer -= dt) <= 0)
        {
            stall.glanceTimer = Range(2, 5);
            stall.glance = Range(-18, 18);
        }
        Quaternion facing = customer != null
            ? Quaternion.LookRotation(World(Flat(customer.actor.position)-Flat(stall.trader.position)))
            : stall.home * Quaternion.Euler(0, stall.glance, 0);
        stall.trader.rotation = Quaternion.RotateTowards(stall.trader.rotation, facing, 95 * dt);
    }

    void Visit(Walker w, Stall stall)
    {
        if (!stall.trader || stall.visitor != null || !Open(stall.counter,.29f)) return;
        w.stall = stall;
        stall.visitor = w;
        w.timer = 5; // Release the counter if the approach is blocked.
        w.blocked = 0;
    }

    void LeaveMarket(Walker w)
    {
        w.stall.visitor = null;
        w.stall = null;
        w.browsing = false;
        w.glance = w.blocked = 0;
        w.timer = Duration(walkSeconds);
        w.shopCooldown = Range(22, 42);
    }

    bool Browse(Walker w, Vector2 p, float dt)
    {
        if (w.timer <= 0 || !w.stall.trader)
        {
            LeaveMarket(w);
            return false;
        }
        if (!w.browsing)
        {
            if ((w.stall.counter-p).sqrMagnitude > .0256f) return false;
            w.browsing = true;
            w.timer = Duration(browsingSeconds);
            w.speed = 0;
            w.velocity = Vector3.zero;
            w.glance = Range(-24,24);
        }
        Vector2 face = Flat(w.stall.trader.position)-p;
        w.actor.rotation = Quaternion.RotateTowards(w.actor.rotation, Quaternion.LookRotation(World(face)), 200*dt);
        // Look along the display and then back to the seller.
        w.look = Mathf.MoveTowards(w.look, w.timer > 2 ? w.glance * Mathf.Sin(w.timer*1.6f) : 0, 55*dt);
        return true;
    }

    readonly Dictionary<Vector2, List<Vector2>> links = new();
    readonly List<Walker> walkers = new();
    readonly System.Random random = new();
    GameObject group;
    Collider ground;

    float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
    float Duration(Vector2 seconds) => Mathf.Max(.5f, Range(seconds.x, seconds.y));
    static Vector2 Flat(Vector3 p) => new(p.x, p.z);
    static Vector3 World(Vector2 p) => new(p.x, 0, p.y);
    static Vector2 Right(Vector2 v) => new(v.y, -v.x);

    void Link(Vector2 a, Vector2 b)
    {
        if (!links.TryGetValue(a, out var destinations)) links.Add(a, destinations = new());
        destinations.Add(b);
    }

    internal GameObject CoachDriver => male;

    void Start()
    {
        if (gameObject.scene.name != "VikingVillage" || !female || !male || count == 0) return;
        ground = GameObject.Find("Landscape/Plane_05")?.GetComponent<MeshCollider>();
        if (!ground)
        {
            Debug.LogWarning("Village walkers need the village ground collider.", this);
            return;
        }
        group = new GameObject("Village residents");
        SceneManager.MoveGameObjectToScene(group, gameObject.scene);
        player = GetComponent<PlayerController>();
        walkingController = Resources.Load<RuntimeAnimatorController>("VillageCombat");
        Populate();
    }

    bool Project(Vector2 p, out Vector3 position)
    {
        bool hit = ground.Raycast(new Ray(World(p) + Vector3.up * 5, Vector3.down), out var surface, 8);
        position = surface.point;
        return hit;
    }

    void Populate()
    {
        foreach (var road in Roads)
            for (int j = 1; j < road.Length; ++j)
            {
                Link(road[j-1], road[j]);
                Link(road[j], road[j-1]);
            }

        // Two covered stalls face east. The opposing west counter shares their narrow back aisle.
        bool swap = random.Next(2) == 0;
        AddStall(Roads[3][2], -5.46f, -3.08f, swap ? male : female);
        AddStall(Roads[3][3], -5.44f, -3.08f, swap ? female : male);
        // Market_Table_03 (2), facing the west lane.
        var table = GameObject.Find("Market_Table_03 (2)");
        Vector3 center = table ? table.transform.position : new Vector3(-6.825f,.494f,126.809f);
        AddStall(Roads[1][2], center.x+.885f, center.x-1.335f, random.Next(2) == 0 ? male : female, table ? table.transform : null);

        for (int i = 0; i < Mathf.Min(count, Starts.Length); ++i)
        {
            var (road, index, direction) = Starts[i];
            Vector2 a = Roads[road][index], b = Roads[road][index + direction];
            Vector2 heading = (b-a).normalized;
            if (!Project(a + Right(heading) * .28f, out var position)) continue;
            var actor = Resident(i % 2 == 0 ? female : male, position, heading, true);
            var animator = actor.GetComponent<Animator>();
            walkers.Add(new Walker {
                animator = animator, layer = animator.GetLayerIndex("Walk"), armLayer = animator.GetLayerIndex("Walk Arms"),
                actor = actor, gait = new VillageLegs(actor, null), from = a, to = b,
                pace = Range(.91f, 1.09f), timer = i % 3 == 1 ? Duration(idleSeconds) : Range(4, 15), resting = i % 3 == 1
            });
        }
    }

    void Pause(Walker w)
    {
        w.resting = true;
        w.timer = Duration(idleSeconds);
        w.glance = Range(-32, 32);
    }

    void Next(Walker w)
    {
        var options = links[w.to];
        Vector2 dest;
        if (options.Count == 1)
        {
            dest = w.from;
            Pause(w);
        }
        else
        {
            int pick = random.Next(options.Count - 1);
            dest = options[pick] == w.from ? options[options.Count - 1] : options[pick];
        }
        w.from = w.to;
        w.to = dest;
        if (w.shopCooldown > 0) return;
        foreach (var stall in stalls)
            if (stall.junction == w.from && random.NextDouble() < shoppingChance)
                Visit(w,stall);
    }

    const float Spacing = .62f;
    readonly Collider[] obstacles = new Collider[16];
    readonly bool[,] met = new bool[Starts.Length, Starts.Length];

    bool Open(Vector2 p, float radius)
    {
        if (!Project(p, out var floor)) return false;
        int n = Physics.OverlapCapsuleNonAlloc(floor + Vector3.up * (radius + .09f),
            floor + Vector3.up * 1.28f, radius, obstacles, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (n == obstacles.Length) return false;
        for (int i = 0; i < n; ++i)
            if (obstacles[i] != ground) return false;
        return true;
    }

    bool RoomToTalk(Walker a, Walker b, Vector2 center, Vector2 lane)
    {
        if ((Flat(transform.position)-center).sqrMagnitude < 4) return false;
        foreach (var other in walkers)
            if (other != a && other != b && other.actor &&
                (Flat(other.actor.position)-center).sqrMagnitude < 5.76f) return false;

        // Reserve a continuous bypass on both sides, including the approaches.
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 edge = center + Right(lane) * (side * 1.07f);
            for (int i = -2; i <= 2; ++i)
                if (!Open(edge + lane * (i * .68f), .38f)) return false;
        }
        return Open(center, .36f);
    }

    void Encounters()
    {
        for (int i = 0; i < walkers.Count; ++i)
        for (int j = i + 1; j < walkers.Count; ++j)
        {
            Walker a = walkers[i], b = walkers[j];
            if (!a.actor || !b.actor) continue;
            Vector2 p = Flat(a.actor.position), q = Flat(b.actor.position);
            Vector2 delta = q - p;
            if (delta.sqrMagnitude > 9) met[i,j] = false;
            if (a.stall != null || b.stall != null || met[i,j] || a.partner != null || b.partner != null || a.resting || b.resting ||
                a.speed < .4f || b.speed < .4f || delta.sqrMagnitude > 1.55f * 1.55f ||
                delta.sqrMagnitude < 1 || Vector2.Dot(Flat(a.actor.forward), delta) < .45f ||
                Vector2.Dot(Flat(b.actor.forward), -delta) < .45f) continue;
            met[i,j] = true;
            Vector2 lane = (a.to-a.from).normalized;
            if (!RoomToTalk(a,b,(p+q)*.5f,lane) || random.NextDouble() >= conversationChance) continue;
            a.partner = b;
            b.partner = a;
            a.chat = b.chat = Range(5,10);
            a.blocked = b.blocked = a.look = b.look = a.speed = b.speed = 0;
            a.velocity = b.velocity = Vector3.zero;
        }
    }

    Vector2 Steer(Walker w, Vector2 p, Vector2 dir)
    {
        Vector2 right = Right(dir);
        float shift = 0;
        foreach (var other in walkers)
        {
            if (other == w || !other.actor) continue;
            Vector2 d = Flat(other.actor.position)-p;
            float ahead = Vector2.Dot(d,dir), side = Vector2.Dot(d,right);
            if (ahead <= 0 || ahead > 2.2f || Mathf.Abs(side) > .84f) continue;
            // Keep the side already taken. Head-on ties resolve to each walker's right.
            float sign = side > .08f ? -1 : 1;
            float offset = sign * (.84f - Mathf.Abs(side)) / Mathf.Max(.48f, ahead - .35f);
            if (Mathf.Abs(offset) > Mathf.Abs(shift)) shift = offset;
        }
        if (shift == 0) return dir;
        Vector2 steer = (dir + right * shift).normalized;
        return Open(p + steer * .52f, .29f) ? steer : dir;
    }

    bool CanStep(Walker w, Vector2 p, Vector2 next)
    {
        foreach (var other in walkers)
        {
            if (other == w || !other.actor) continue;
            Vector2 q = Flat(other.actor.position);
            if ((next-q).sqrMagnitude < Spacing*Spacing && (next-q).sqrMagnitude < (p-q).sqrMagnitude)
                return false;
        }
        return Open(next, .26f);
    }

    // Slow down behind pedestrians and the player. Keep to the right for passing.
    static float Clearance(Vector2 delta, Vector2 heading, float radius)
    {
        float ahead = Vector2.Dot(delta, heading);
        if (ahead <= 0 || Mathf.Abs(Vector2.Dot(delta, Right(heading))) > radius) return 1;
        return Mathf.InverseLerp(radius, radius + .55f, ahead);
    }

    internal VillageWagon Arrival { get; set; }

    bool MakeWay(Walker w, Vector2 p, float dt)
    {
        if (!Arrival || !Arrival.Passing(w.actor.position,out float lane)) return false;
        if (w.partner != null) w.partner.chat = w.chat = 0;
        w.velocity=Vector3.zero;
        w.speed=0;
        // Prefer the closer verge. The market side stays clear beside the fenced yards.
        float side = p.y < lane && Open(new Vector2(p.x,lane-1.42f),.28f) ? -1 : 1;
        if ((p.y-lane)*side < 1.38f)
        {
            Vector2 next=p+Vector2.up*(side*dt*1.6f);
            if (CanStep(w,p,next) && Project(next,out var spot))
            {
                w.velocity=Vector3.forward*(side*1.6f);
                w.actor.position=spot;
            }
        }
        var facing=w.velocity == Vector3.zero ? Vector3.back*side : w.velocity;
        w.actor.rotation=Quaternion.RotateTowards(w.actor.rotation,Quaternion.LookRotation(facing),240*dt);
        return true;
    }

    void Advance(Walker w, float dt)
    {
        var actor = w.actor;
        Vector2 p = Flat(actor.position);
        if (MakeWay(w,p,dt)) return;
        if (w.partner != null)
        {
            w.chat -= dt;
            if (w.partner.actor && w.chat > 0)
            {
                Vector2 face = Flat(w.partner.actor.position)-p;
                actor.rotation = Quaternion.RotateTowards(actor.rotation, Quaternion.LookRotation(World(face)), 210 * dt);
                return;
            }
            w.partner = null;
            w.timer = Duration(walkSeconds);
        }
        w.timer -= dt;
        w.shopCooldown -= dt;
        if (w.stall != null && Browse(w,p,dt)) return;
        if (w.timer <= 0)
        {
            if (w.resting) { w.resting = false; w.timer = Duration(walkSeconds); }
            else Pause(w);
        }
        w.look = Mathf.MoveTowards(w.look, w.resting && w.timer > .45f ? w.glance : 0, 68 * dt);
        Vector2 lane = (w.to-w.from).normalized;
        Vector2 target = w.stall?.counter ?? w.to + Right(lane) * .28f;
        Vector2 delta = target - p;
        if (w.stall == null && delta.magnitude < .36f && !w.resting)
        {
            Next(w);
            lane = (w.to-w.from).normalized;
            delta = (w.stall?.counter ?? w.to + Right(lane) * .28f) - p;
        }
        Vector2 dir = Steer(w, p, delta.normalized);
        float free = Clearance(Flat(transform.position)-p, dir, .62f);
        foreach (var other in walkers)
            if (other != w && other.actor)
                free = Mathf.Min(free, Clearance(Flat(other.actor.position)-p, dir, Spacing));

        w.blocked = !w.resting && (free < .12f || (w.speed > 0 && w.velocity == Vector3.zero)) ? w.blocked + dt : 0;
        if (w.blocked > 2.4f * w.pace)
        {
            if (w.stall != null) LeaveMarket(w);
            else (w.from, w.to) = (w.to, w.from);
            w.velocity = Vector3.zero;
            w.speed = w.blocked = 0;
            return;
        }
        float turn = Vector2.Dot(Flat(actor.forward), dir);
        float speed = w.resting ? 0 : walkingSpeed * w.pace * free * Mathf.Clamp01(turn * 1.3f);
        if (w.stall != null) speed = Mathf.Min(speed, delta.magnitude * 3);
        w.speed = Mathf.MoveTowards(w.speed, speed, dt * (speed < w.speed ? 4.4f : 2.45f));
        if (!w.resting && dir.sqrMagnitude > .5f)
            actor.rotation = Quaternion.RotateTowards(actor.rotation, Quaternion.LookRotation(World(dir)), 195 * dt);

        var velocity = actor.forward * w.speed;
        Vector2 next = p + Flat(velocity)*dt;
        if (w.speed > 0 && CanStep(w,p,next) && Project(next, out var position))
        {
            actor.position = position;
            w.velocity = velocity;
        }
        else w.velocity = Vector3.zero;
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, .0667f);
        if (dt <= 0) return;
        foreach (var stall in stalls) Tend(stall, dt);
        Encounters();
        foreach (var w in walkers)
        {
            if (!w.actor) continue;
            Advance(w, dt);
            if (w.layer < 0 || !player) continue;
            float moving = Mathf.Clamp01(w.velocity.magnitude / (.8f * walkingSpeed));
            w.blend = Mathf.MoveTowards(w.blend, moving, dt / .22f);
            float lateral = Mathf.Abs(Vector3.Dot(w.velocity, Quaternion.Euler(0,w.gait.Facing,0) * Vector3.right));
            w.sideWalk = Mathf.Lerp(w.sideWalk, Mathf.Clamp01(lateral / walkingSpeed), 1f - Mathf.Exp(-10f * dt));
            float weight = Mathf.SmoothStep(0, 1, w.blend) * (1f - .65f * w.sideWalk);
            w.animator.SetLayerWeight(w.layer, weight);
            if (w.armLayer >= 0) w.animator.SetLayerWeight(w.armLayer, weight);
        }
    }

    void LateUpdate()
    {
        // The same idle clip and planted-foot walking pose used by the player.
        foreach (var w in walkers)
        {
            if (!w.actor) continue;
            float aim = w.actor.eulerAngles.y + w.look;
            if (!player) w.gait.Pose(aim, 45, true, w.velocity, 1.5f, 3f, 0, 0, freeLook: true);
            else
            {
                player.PoseVillager(w.gait, aim, w.velocity, Mathf.SmoothStep(0, 1, w.blend));
                if (w.layer >= 0) w.gait.SyncWalk(w.animator, ref w.phase, w.blend, w.sideWalk);
            }
        }
    }

    void OnDestroy()
    {
        if (group) Destroy(group);
    }
}


