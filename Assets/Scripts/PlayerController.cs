using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(CharacterController), typeof(Rigidbody))]
[RequireComponent(typeof(PlayerEquipment))]
[DisallowMultipleComponent]
public partial class PlayerController : MonoBehaviour
{
    public enum MovementState { Walking, Running }
    public MovementState State { get; private set; }
    [Header("Locomotion")]
    [SerializeField, Min(0.1f)] private float walkSpeed = 1.5f;
    [SerializeField, Min(0.1f)] private float runSpeed = 3f;
    [SerializeField, Range(.08f, .5f)] private float runTransitionSeconds = .22f;
    [SerializeField, Range(0.25f, 0.65f)] private float waistFraction = 0.50f;
    [SerializeField, Range(.1f, 1f)] private float focusSpeedMultiplier = .56f;
    [SerializeField, Min(1)] private float aimDegreesPerSecond = 720f;
    private MeshCollider water;
    private float immersion;
    [SerializeField, Range(0, 12)] float runLeanDegrees = 7f;
    [Tooltip("How far the run clip's forward lean is straightened. 0 leaves it as animated.")]
    [SerializeField, Range(0, 35)] float runUprightDegrees = 33f;
    [Tooltip("How far the feet reach in front and behind, compared with the run clip.")]
    [SerializeField, Range(.6f, 1f)] float runStrideScale = .8f;
    [Tooltip("How far the hands swing while running, compared with the run clip.")]
    [SerializeField, Range(.5f, 1f)] float runArmSwing = .75f;
    [Tooltip("How much of the running elbow bend is opened out. 0 keeps the clip's bend.")]
    [SerializeField, Range(0, .8f)] float runArmOpen = .18f;
    [Tooltip("Extra degrees the arms are drawn in while running, on top of Elbow Tuck.")]
    [SerializeField, Range(0, 12)] float runArmTuck = 5f;
    [Tooltip("How far the elbows are drawn in towards the body on foot, in degrees.")]
    [SerializeField, Range(0, 15)] float elbowTuck = 6f;
    [Tooltip("How much higher the hips ride while running, which straightens the legs.")]
    [SerializeField, Range(0, .15f)] float runHipRaise = .09f;
    [Tooltip("How far the trailing and swinging leg is opened out at the knee.")]
    [SerializeField, Range(0, .3f)] float runKneeOpen = .16f;
    [Tooltip("Shoulder twist while running, in degrees. Sway and nod scale with it.")]
    [SerializeField, Range(0, 18)] float runBodySwing = 3f;
    [Tooltip("How much of the run clip's own shoulder twist is taken out.")]
    [SerializeField, Range(0, 1)] float runTwistCalm = .65f;
    [Tooltip("Degrees the neck is drawn back while running, bringing the head over the shoulders.")]
    [SerializeField, Range(0, 30)] float runHeadBack = 14f;
    [Tooltip("Brings the swinging foot forward sooner, leaving longer to set it down.")]
    [SerializeField, Range(0, .48f)] float runSwingLead = .46f;
    [Tooltip("Gets each foot out in front sooner and lowers it more slowly from there.")]
    [SerializeField, Range(0, .3f)] float runFootHang = .26f;
    [Tooltip("Slows the run cycle while a leg swings forward. 1 gives the swing the clip's own speed, more is slower.")]
    [SerializeField, Range(0, 2.5f)] float runSwingTime = 1.3f;
    [Tooltip("Applies the run posture, arm and leg settings on top of the run clip. They were tuned for the old Sprint clip.")]
    [SerializeField] bool runClipAdjustments = false;
    [SerializeField, Range(0, .4f)] float sharpTurnSlowdown = .24f;
    [Tooltip("Seconds to ease from walking into the sprint clip and full running speed.")]
    [SerializeField, Range(.15f, .8f)] float sprintWindupSeconds = .4f;
    [Tooltip("Seconds to ease back to walking speed and walking IK after releasing Shift.")]
    [SerializeField, Range(.15f, .8f)] float sprintWindDownSeconds = .4f;
    [Tooltip("Time for the two settling steps when movement keys are released at a run.")]
    [SerializeField, Range(.32f, .65f)] float runStopSeconds = .46f;
    float stopElapsed;
    Vector3 stopVelocity;
    bool stoppingRun;
    float NextWalkBlend => Mathf.MoveTowards(runBlend, 0f, Time.deltaTime / sprintWindDownSeconds);
    float NextSprintBlend => Mathf.MoveTowards(runBlend, 1f, Time.deltaTime / sprintWindupSeconds);
    Animator runAnimator;
    int sprintLayer;
    int walkLayer = -1, walkArmLayer = -1;
    float walkBlend, walkWeight, walkPhase, shoulderYaw;
    [Tooltip("How much of the Walking clip's upper body shows while walking. The legs stay procedural.")]
    [SerializeField, Range(0, 1)] float walkUpperBody = 1f;
    [Tooltip("Forward and backward walking swing. Diagonals use 45% of this and sideways steps use 10%.")]
    [SerializeField, Range(0f, 1f)] float baseWalkArmSwing = .92f;
    float swingDirection = 1f, swingRate, walkBlendRate;
    [SerializeField, Range(.05f, .3f)] float armBlendTime = .14f;
    [Tooltip("Point in the Walking clip where the left foot strikes, to time the arms to the steps.")]
    [SerializeField, Range(0, 1)] float walkStrikePhase = .26f;
    [Tooltip("Slightly longer, narrower steps with a straighter standing leg.")]
    [SerializeField] bool walkRefinements = true;
    [Tooltip("How much of the shoulders' twist and side lean is taken out while walking.")]
    [SerializeField, Range(0, 1)] float walkTorsoCalm = .75f;
    [Tooltip("How far the hips shift from side to side while walking. 1 is the old amount.")]
    [SerializeField, Range(0, 1)] float walkHipSway = .35f;
    [Tooltip("How still the head is held side to side while walking. 1 is completely still.")]
    [SerializeField, Range(0, 1)] float walkHeadSteady = .9f;
    [Tooltip("Degrees the upper body tips forward while walking.")]
    [SerializeField, Range(0, 15)] float walkSpineLean = 10f;
    float runBlend, runBank, turnPenalty;
    bool runningOnFoot;
    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private Vector3 planarVelocity, walkAcceleration;
    [SerializeField, Range(.025f, .14f)] float walkResponse = .068f;
    [SerializeField, Range(.25f, .5f)] private float playerRadius = .34f;
    private CharacterController motor;
    private float standingHeight, standingRadius, duck;
    private Vector3 standingCenter;
    private bool lowered;
    private Camera view;
    [Header("Camera and facing")]
    [SerializeField, Min(0f)] private float maxCameraOffset = 1.2f;
    [SerializeField, Min(0f)] private float focusCameraOffset = 3f;
    [SerializeField, Min(0f)] private float maxZoomOut = 3f;
    [SerializeField, Min(.01f)] private float zoomStep = .375f;
    [Tooltip("Camera distance on horseback, compared with on foot.")]
    [SerializeField, Range(1f, 3f)] private float horseZoom = 1.75f;
    [Tooltip("Extra distance at full gallop, compared with a standing horse.")]
    [SerializeField, Range(1f, 1.5f)] private float gallopZoom = 1.12f;
    private float zoomTarget, wheelZoom;
    private Vector3 cameraHome, cameraOffset;
    private float rideZoom, mountZoom;
    private float lookAhead;
    private float verticalSpeed;
    private VillageLegs legs;
    private PlayerEquipment equipment;
    private PauseMenu pauseMenu;
    private VillageVisibility visibility;
    private float aimYaw, mouseYaw, turnVelocity;
    private bool easingRunTurn;
    [SerializeField, Range(.06f, .2f)] private float runTurnSmoothing = .105f;
    [SerializeField, Range(15, 75)] private float turnThreshold = 45f;

    private void Awake()
    {
        var body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        if (TryGetComponent<CapsuleCollider>(out var duplicate))
            duplicate.enabled = false;

        motor = GetComponent<CharacterController>();
        motor.radius = playerRadius;
        motor.skinWidth = Mathf.Min(motor.skinWidth, playerRadius * .15f);
        motor.enabled = true;
        standingHeight = motor.height;
        standingRadius = motor.radius;
        standingCenter = motor.center;
        view = GetComponentInChildren<Camera>();
        cameraHome = view.transform.localPosition;
        mouseYaw = aimYaw = transform.eulerAngles.y;
        var surface = GameObject.Find("Landscape/Water");
        if (surface != null) water = surface.GetComponent<MeshCollider>();
        if (water != null) Physics.IgnoreCollision(motor, water, true);
        else Debug.LogWarning("Landscape/Water mesh collider missing; wading disabled.", this);
        legs = new VillageLegs(transform, water);
        if (TryGetComponent<PlayerFootsteps>(out var footsteps)) legs.Landed = footsteps.Step;
        equipment = GetComponent<PlayerEquipment>();
        pauseMenu = Instantiate(Resources.Load<PauseMenu>("PauseMenu"), transform);
        if (water)
        {
            var fx = new GameObject("Village water contacts");
            SceneManager.MoveGameObjectToScene(fx, gameObject.scene);
            effects = fx.AddComponent<WaterContactEffects>();
            effects.Initialize(water, motor);
        }
    }

    private WaterContactEffects effects;

    [Header("Opening ride")]
    [SerializeField] bool startInCart = true;
    VillagePopulation population;
    VillageWagon wagon;
    bool passenger;
    float arrivalZoom;

    void Start()
    {
        runAnimator = GetComponentInChildren<Animator>();
        sprintLayer = runAnimator ? runAnimator.GetLayerIndex("Sprint") : -1;
        walkLayer = runAnimator ? runAnimator.GetLayerIndex("Walk") : -1;
        walkArmLayer = runAnimator ? runAnimator.GetLayerIndex("Walk Arms") : -1;
        population = GetComponent<VillagePopulation>();
        if (!startInCart || gameObject.scene.name != "VikingVillage" ||
            !population) return;
        var village = population;
        var convoy = new GameObject("Campsite carriage");
        SceneManager.MoveGameObjectToScene(convoy,gameObject.scene);
        wagon = convoy.AddComponent<VillageWagon>();
        if (!wagon.Begin(transform,village.CoachDriver))
        {
            Destroy(convoy);
            return;
        }
        motor.enabled=false;
        equipment.Stow(true);

        village.Arrival = wagon;
        passenger=true;
        arrivalZoom=1.35f;
        cameraOffset=wagon.CameraLead;
        transform.position=wagon.Passenger;
        aimYaw=wagon.PassengerYaw;
    }

    void FollowCart()
    {
        if (wagon)
        {
            transform.position=wagon.Passenger;
            aimYaw=wagon.PassengerYaw;
            if (wagon.Riding)
            {
                if (wagon.Blend >= 1) dialogue.Ride(transform, wagon.Driver, aimYaw, wagon.RideDelta);
                else if (dialogue.Active) dialogue.Close();
                dialogue.RideGlances(out wagon.PassengerLook,out wagon.DriverLook);
                return;
            }
        }
        dialogue.Close();
        passenger=false;
        dialogue.Quest.Arrive(population.AxeTrader,equipment);
        motor.enabled=true;
        if (water) Physics.IgnoreCollision(motor,water,true);
        HouseInterior.RefreshDoorContacts(motor);
        verticalSpeed=-2;
        motor.Move(Vector3.down*.07f);
        equipment.Stow(false);
    }

    private void OnDisable()
    {
        if (climbing && tower) LeaveLadder(tower.HasDeck && climbStep >= RailEnd);
        if (pauseMenu) pauseMenu.Resume();
        dialogue.Close();
        visibility?.Clear();
    }

    private void OnDestroy()
    {
        if (wagon) Destroy(wagon.gameObject);
        dialogue.Quest.Dispose();
        visibility?.Dispose();
        if (effects) Destroy(effects.gameObject);
        rideZoom=mountZoom=0;
        if (view != null) view.transform.localPosition = cameraHome;
        if (water != null && motor != null) Physics.IgnoreCollision(motor, water, false);
    }

    // Sample the water mesh itself, including its world transform and shoreline.
    private bool WaterAt(Vector3 position, out float level)
    {
        level = 0;
        if (water == null) return false;
        Bounds bounds = water.bounds;
        position.y = bounds.max.y + 1f;
        if (!water.Raycast(new Ray(position, Vector3.down), out var hit, bounds.size.y + 2f))
            return false;
        level = hit.point.y;
        return true;
    }

    private float WaistDepth => standingHeight * transform.lossyScale.y * waistFraction;

    private bool WalkableSurface(Vector3 point, float bottom, out float height)
    {
        height = float.NegativeInfinity;
        float start = point.y + motor.stepOffset * transform.lossyScale.y + 0.15f;
        if (start <= bottom) return false;
        point.y = start;
        int count = Physics.RaycastNonAlloc(point, Vector3.down, groundHits, start - bottom,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float minNormal = Mathf.Cos(motor.slopeLimit * Mathf.Deg2Rad);
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider == water || hit.transform.IsChildOf(transform) || BoatPart(hit.transform)) continue;
            if (hit.normal.y >= minNormal) height = Mathf.Max(height, hit.point.y);
        }
        return height >= bottom;
    }

    private bool SpansSeam(Vector3 point, Vector3 offset, float bottom)
    {
        // Require two nearby surfaces at step height. A lone bank cannot support a step.
        return WalkableSurface(point - offset, bottom, out float a)
            && WalkableSurface(point + offset, bottom, out float b)
            && Mathf.Abs(a - b) <= motor.stepOffset * transform.lossyScale.y;
    }

    private bool CanWade(Vector3 point, Vector3 direction)
    {
        if (!WaterAt(point, out float level)) return true;
        if (WalkableSurface(point, level - WaistDepth, out _)) return true;

        // A ray between planks can miss while the capsule still rests on the deck.
        // Look only above the water and within one step of the player's soles.
        float bottom = Mathf.Max(level, point.y - (motor.stepOffset + motor.skinWidth) * transform.lossyScale.y);
        // Dock seam tolerance is independent of the player's collision radius.
        float radius = .31f * transform.lossyScale.x;
        Vector3 side = Vector3.Cross(Vector3.up, direction);
        return SpansSeam(point, direction * radius, bottom)
            || SpansSeam(point, side * radius, bottom)
            || SpansSeam(point, (direction + side) * (radius * 0.7071f), bottom)
            || SpansSeam(point, (direction - side) * (radius * 0.7071f), bottom);
    }

    private bool SupportedPath(Vector3 travel)
    {
        float distance = travel.magnitude;
        if (distance < 0.00001f) return false;
        Vector3 direction = travel / distance;
        float margin = .225f * transform.lossyScale.x;
        int samples = Mathf.CeilToInt((distance + margin) / 0.08f);
        for (int i = 1; i <= samples; i++)
        {
            float ahead = (distance + margin) * i / samples;
            if (!CanWade(transform.position + direction * ahead, direction)) return false;
        }
        return true;
    }

    private Vector3 SafeTravel(Vector3 travel)
    {
        if (water == null || travel.sqrMagnitude < 0.00000001f || SupportedPath(travel))
            return travel;

        // Preserve the safe part of diagonal input along a bank.
        Vector3 x = new Vector3(travel.x, 0, 0);
        Vector3 z = new Vector3(0, 0, travel.z);
        bool preferX = Mathf.Abs(x.x) > Mathf.Abs(z.z);
        Vector3 first = preferX ? x : z;
        Vector3 second = preferX ? z : x;
        Vector3 safe = SupportedPath(first) ? first :
            SupportedPath(second) ? second : Vector3.zero;
        planarVelocity = safe / Time.deltaTime;
        return safe;
    }

    readonly Collider[] obstacles = new Collider[48];
    VillageHorse horse;
    internal VillageHorse MountForGrass => horse;
    internal Vector3 RideMotion => horse && isActiveAndEnabled
        ? horse.transform.forward * Mathf.InverseLerp(walkSpeed,2*runSpeed,horse.Speed)
        : Vector3.zero;
    // Walk to the horse's side, climb on, ride, climb off.
    enum Saddle { Approach, Mounting, Riding, Dismounting }
    Saddle saddle;
    float vaultTime, vaultSide, approachTime;
    Vector3 footPosition, approachVelocity;
    readonly System.Collections.Generic.Queue<Vector3> approach = new();
    bool stopping;

    // 0 with the feet on the ground, 1 in the saddle.
    float SaddleWeight => saddle switch
    {
        Saddle.Approach => 0,
        Saddle.Mounting => Mathf.SmoothStep(0, 1, (vaultTime - .5f) / 1.05f),
        Saddle.Dismounting => 1 - Mathf.SmoothStep(0, 1, (vaultTime - .5f) / 1.05f),
        _ => 1
    };

    // The camera root stays fixed. All E targets use the visible rig aim on the ground plane.
    static readonly float InteractionDot = Mathf.Cos(35f * Mathf.Deg2Rad);
    internal static bool Faces(Vector3 origin, float yaw, Vector3 point)
    {
        Vector3 delta = point - origin;
        delta.y = 0;
        Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        return Vector3.Dot(forward, delta.normalized) >= InteractionDot;
    }

    bool Faces(Vector3 point) => Faces(transform.position, aimYaw, point);

    bool Mount(bool pressed)
    {
        if (!motor.isGrounded) return false;
        VillageHorse nearest = null;
        float best=1.85f;
        foreach(var h in VillageHorse.Active)
        {
            if(!h || h.Arriving || h.Responding || h.gameObject.scene!=gameObject.scene) continue;
            float distance=Vector3.Distance(h.transform.position,transform.position);
            if(distance>=best || !Faces(h.transform.position))continue;
            Vector3 from=transform.position+Vector3.up*.92f;
            if(Physics.Linecast(from,h.transform.position+Vector3.up*.92f,out var hit,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.transform!=h.transform)continue;
            best=distance;
            nearest=h;
        }
        if(!nearest)return false;
        if (!pressed) { dialogue.Prompt = "E   ·   Mount horse"; return true; }
        horse = nearest;
        vaultSide=horse.MountingSide(transform,approach);
        saddle=Saddle.Approach;
        approachVelocity=planarVelocity;
        motor.enabled=false;
        equipment.Stow(true);
        planarVelocity=Vector3.zero;
        verticalSpeed=immersion=lookAhead=duck=vaultTime=approachTime=0;
        stopping=false;
        State=MovementState.Walking;
        return true;
    }

    // Step up to the saddle, then turn to face the horse's flank.
    void WalkToSaddle(float dt)
    {
        approachTime+=dt;
        float flank=horse.transform.eulerAngles.y-vaultSide*90;
        Vector3 delta=Vector3.zero;
        while(approach.Count>0)
        {
            delta=Vector3.ProjectOnPlane(approach.Peek()-transform.position,Vector3.up);
            if(delta.magnitude>.03f) break;
            approach.Dequeue();
            delta=Vector3.zero;
        }
        // Slow into the last point only.
        float pace=approach.Count>1 ? 1.9f : Mathf.Clamp(delta.magnitude*6,.35f,1.9f);
        approachVelocity=Vector3.MoveTowards(approachVelocity,delta.normalized*pace,16*dt);
        Vector3 step=approach.Count==0 ? Vector3.zero : Vector3.ClampMagnitude(delta.normalized*(pace*dt),delta.magnitude);
        if(approach.Count==0) approachVelocity=Vector3.zero;
        transform.position=horse.OnGround(transform.position+step);
        bool distant=approach.Count>1 || delta.magnitude>.45f;
        float look=distant ? Quaternion.LookRotation(delta).eulerAngles.y : flank;
        aimYaw=Mathf.MoveTowardsAngle(aimYaw,look,460*dt);
        bool ready=approach.Count==0 && !legs.Stepping && Mathf.Abs(Mathf.DeltaAngle(legs.Facing,flank))<3;
        if(!ready && approachTime<4) return;
        footPosition=transform.position;
        saddle=Saddle.Mounting;
        vaultTime=0;
    }

    void Vault(float dt)
    {
        vaultTime+=dt;
        if(saddle==Saddle.Mounting)
        {
            aimYaw=legs.Facing;
            if(vaultTime<VillageLegs.MountTime) return;
            saddle=Saddle.Riding;
            aimYaw=horse.transform.eulerAngles.y;
            return;
        }
        aimYaw=legs.Facing;
        if(vaultTime<VillageLegs.DismountTime) return;
        transform.position=footPosition;
        horse=null;
        motor.enabled=true;
        if(water) Physics.IgnoreCollision(motor,water,true);
        HouseInterior.RefreshDoorContacts(motor);
        verticalSpeed=-2;
        motor.Move(Vector3.down*.05f);
    }

    void PoseOnHorse()
    {
        if(saddle==Saddle.Approach)
        {
            legs.AttackWeight=0;
            legs.Pose(aimYaw,2,true,approachVelocity,walkSpeed,runSpeed,0,0);
            return;
        }
        transform.position=Vector3.Lerp(footPosition,horse.Seat,SaddleWeight);
        if(saddle==Saddle.Riding)
            legs.Ride(horse,1,Mathf.Max(0,horse.Speed)/(2*runSpeed));
        else legs.Vault(horse,vaultSide,vaultTime,footPosition,saddle==Saddle.Dismounting);
    }

    void Ride(Keyboard keys)
    {
        float dt=Time.deltaTime;
        if(saddle==Saddle.Approach) { WalkToSaddle(dt); return; }
        if(saddle!=Saddle.Riding) { Vault(dt); return; }
        aimYaw=horse.transform.eulerAngles.y;
        if(keys!=null && keys.eKey.wasPressedThisFrame) stopping=true;
        float steer=0;
        float target=0;
        float top=2*runSpeed;
        if(keys!=null && !stopping)
        {
            steer=keys.dKey.ReadValue()-keys.aKey.ReadValue();
            if(keys.wKey.isPressed != keys.sKey.isPressed)
                target=keys.sKey.isPressed ? -walkSpeed :
                    (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed ? top : walkSpeed);
        }
        horse.Ride(steer,target,walkSpeed,top);
        aimYaw=horse.transform.eulerAngles.y;
        State=horse.Speed>walkSpeed+.05f?MovementState.Running:MovementState.Walking;
        lookAhead=Mathf.MoveTowards(lookAhead,horse.Speed/top,dt*2);
        if (!stopping && horse.Speed == 0 && !horse.Turning)
            dialogue.Prompt = "E   ·   Dismount";
        if(stopping && Mathf.Abs(horse.Speed)<=.01f && !horse.Turning)
        {
            stopping=false;
            if(horse.Exit(out footPosition,out vaultSide))
            {
                saddle=Saddle.Dismounting;
                vaultTime=0;
            }
        }
    }

    Rowboat aboard;
    Vector3 hopStart, hopEnd;
    float hop;
    bool leaving;

    bool Board(bool pressed)
    {
        Rowboat nearest = null;
        if (!motor.isGrounded) return false;
        float best = float.PositiveInfinity;
        foreach (var boat in Rowboat.Active)
        {
            if (boat.gameObject.scene != gameObject.scene) continue;
            Vector3 local = boat.hull.InverseTransformPoint(transform.position);
            Vector3 edge = boat.hull.TransformPoint(Mathf.Clamp(local.x, -.55f, .55f), .38f,
                Mathf.Clamp(local.z, -1.2f, 1.35f));
            float distance = Vector3.Distance(edge, transform.position);
            if (distance > boat.BoardingRange || distance >= best ||
                (!Faces(edge) && !Faces(boat.hull.position)) || !WaterAt(boat.Seat, out _)) continue;
            best = distance;
            nearest = boat;
        }
        if (!nearest) return false;
        if (!pressed) { dialogue.Prompt = "E   ·   Board boat"; return true; }
        aboard = nearest;
        nextExitCheck = 0;
        motor.enabled = false;
        planarVelocity = Vector3.zero;
        verticalSpeed = immersion = lookAhead = 0;
        aboard.Rest();
        hopStart = transform.position;
        hopEnd = aboard.Seat;
        hop = 0;
        leaving = false;
        return true;
    }

    bool BoatPart(Transform part)
    {
        return part.GetComponentInParent<Rowboat>() != null;
    }

    float nextExitCheck;
    bool canLeave;

    bool FindLanding(bool preview, out Vector3 landing)
    {
        landing = default;
        // Prefer a dock or beach over shallow water. Check the whole standing capsule.
        float best = float.PositiveInfinity;
        float radius = motor.radius * transform.lossyScale.x;
        float height = motor.height * transform.lossyScale.y;
        for (int i = 0; i < 24; i++)
        for (float distance = 1.1f; distance <= 2.31f; distance += .2f)
        {
            Vector3 dir = Quaternion.Euler(0, 15f * i, 0) * aboard.hull.right;
            Vector3 p = aboard.Seat + dir * distance;
            int found = Physics.RaycastNonAlloc(p + Vector3.up * 1.55f, Vector3.down,
                groundHits, 3.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float top = float.NegativeInfinity;
            for (int j = 0; j < found; j++)
            {
                var hit = groundHits[j];
                if (hit.collider == water || BoatPart(hit.transform) || hit.normal.y < .72f) continue;
                top = Mathf.Max(top, hit.point.y);
            }
            if (float.IsNegativeInfinity(top)) continue;
            p.y = top;
            if (p.y > aboard.Seat.y + 1.35f) continue;
            float depth = WaterAt(p, out float surface) ? Mathf.Max(0, surface - p.y) : 0;
            if (depth > WaistDepth * .85f) continue;
            int overlaps = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * (radius + .04f),
                p + Vector3.up * (height - radius), radius, obstacles, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = overlaps == obstacles.Length;
            for (int k = 0; k < overlaps; k++)
                if (obstacles[k] != water) blocked = true;
            if (blocked) continue;
            if (preview) return true;
            float score = distance + .1f * Mathf.Abs(p.y - aboard.Seat.y) + (depth > .01f ? 3f : 0);
            if (score >= best) continue;
            best = score;
            landing = p + Vector3.up * .03f;
        }
        return !float.IsInfinity(best);
    }

    void TryLeave()
    {
        if (!FindLanding(false, out hopEnd)) { canLeave = false; return; }
        hopStart = transform.position;
        hop = 0;
        leaving = true;
        aboard.Rest();
    }

    void Row(Keyboard keys)
    {
        float dt = Time.deltaTime;
        if (hop < 1f)
        {
            hop = Mathf.Min(1, hop + dt / .42f);
            transform.position = Vector3.Lerp(hopStart, hopEnd, Mathf.SmoothStep(0, 1, hop))
                + Vector3.up * (.44f * 4f * hop * (1f - hop));
            if (hop >= 1 && leaving)
            {
                dialogue.Quest.LandedByBoat(hopEnd);
                aboard = null;
                motor.enabled = true;
                Physics.IgnoreCollision(motor, water, true);
            }
            return;
        }
        if (keys != null && keys.eKey.wasPressedThisFrame) { TryLeave(); return; }
        // The full dock search is expensive. Preview periodically and recheck on E.
        if (Time.time >= nextExitCheck)
        {
            canLeave = FindLanding(true, out _);
            nextExitCheck = Time.time + .2f;
        }
        if (canLeave) dialogue.Prompt = "E   ·   Leave boat";
        float thrust = keys == null ? 0 : keys.wKey.ReadValue() - keys.sKey.ReadValue();
        float steer = keys == null ? 0 : keys.dKey.ReadValue() - keys.aKey.ReadValue();
        aboard.Row(thrust, steer);
        aimYaw = aboard.Facing;
    }

    private void FitDoorway(Vector3 travel)
    {
        bool needed = HouseInterior.UnderLowDoor(transform, transform.position) ||
                      HouseInterior.UnderLowDoor(transform, transform.position + travel);
        if (needed != lowered)
        {
            lowered = needed;
            float reduction = lowered ? .30f : 0f;
            // Keep the soles at the same elevation and clear the narrow frame.
            motor.radius = lowered ? standingRadius * .86f : standingRadius;
            motor.height = standingHeight - reduction;
            motor.center = standingCenter - Vector3.up * (.5f * reduction);
            HouseInterior.RefreshDoorContacts(motor);
            if (water) Physics.IgnoreCollision(motor, water, true);
        }
        duck = Mathf.MoveTowards(duck, lowered ? 1f : 0f, Time.deltaTime * 9f);
    }

    private TowerLadder tower;
    private bool climbing;
    private Vector3 mountOrigin, ladderBase;
    private float mountTime, climbStep, firstStep, mountYaw;
    private const float RailEnd = 8f, TopStep = 10.8f;
    private readonly Collider[] clearance = new Collider[16];

    // Find a supported exit outside the rails. Keep the same exit for the return trip.
    bool FindLadderBase(TowerLadder candidate, out Vector3 point)
    {
        point = default;
        for (int i = 0; i < 6; i++)
        {
            var p = candidate.World(TowerLadder.Center, .78f, candidate.Depth(0) + .49f + .13f * i);
            if (!WalkableSurface(p, p.y - 1.55f, out float floor) || floor > p.y) continue;
            p.y = floor + .04f;
            float radius = motor.radius * transform.lossyScale.x;
            float height = motor.height * transform.lossyScale.y;
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * radius,
                p + Vector3.up * (height - radius), radius * .94f, clearance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool blocked = n == clearance.Length;
            for (int j = 0; j < n; j++)
                if (clearance[j] != water && !clearance[j].transform.IsChildOf(transform)) blocked = true;
            if (blocked) continue;
            point = p;
            return true;
        }
        return false;
    }

    bool TryLadder(bool pressed)
    {
        if (!motor.isGrounded) return false;
        bool descending = tower != null;
        if (descending)
        {
            Vector3 local = tower.Local(transform.position);
            if (local.z < -.14f || Mathf.Abs(local.x) > .84f) return false;
            if (!Faces(tower.World(TowerLadder.Center, TowerLadder.Deck, tower.Depth(TopStep)))) return false;
        }
        else
        {
            foreach (var candidate in TowerLadder.Active)
            {
                if (!candidate || candidate.gameObject.scene != gameObject.scene) continue;
                Vector3 p = candidate.Local(transform.position);
                if (Mathf.Abs(p.y) > .85f || p.z < candidate.Depth(0) - .24f ||
                    new Vector2(p.x - TowerLadder.Center, p.z - candidate.Depth(0)).sqrMagnitude > 1.55f * 1.55f) continue;
                if (!Faces(candidate.World(TowerLadder.Center, 0, candidate.Depth(0)))) continue;
                if (!FindLadderBase(candidate, out var bottom)) continue;
                if (!pressed) { dialogue.Prompt = "E   ·   Climb ladder"; return true; }
                ladderBase = bottom;
                tower = candidate;
                break;
            }
            if (!tower) return false;
        }

        if (!pressed) { dialogue.Prompt = "E   ·   Climb down"; return true; }
        float ground = tower.Local(ladderBase).y;
        firstStep = Mathf.Clamp(Mathf.Ceil((ground - tower.Height(0)) / tower.Pitch), 0, 2);
        ladderPhase = descending ? LadderPhase.FromDeck : LadderPhase.Manual;
        climbStep = descending ? TopStep : firstStep;
        climbing = true;
        mountTime = 0;
        mountOrigin = transform.position;
        mountYaw = aimYaw;
        motor.enabled = false;
        planarVelocity = Vector3.zero;
        verticalSpeed = immersion = lookAhead = duck = 0f;
        State = MovementState.Walking;
        return true;
    }

    float BottomStep => firstStep - .85f;
    float BottomBlend => Mathf.InverseLerp(BottomStep, firstStep, climbStep);
    float TopBlend => Mathf.InverseLerp(RailEnd, TopStep, climbStep);
    float GripWeight => Mathf.SmoothStep(0, 1, mountTime) * Mathf.SmoothStep(0, 1, BottomBlend) *
        (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.36f, 1f, TopBlend)));

    // Only the middle of the ladder needs continuous input.
    enum LadderPhase { Manual, FromDeck, ToDeck, ToGround }
    LadderPhase ladderPhase;

    void AdvanceClimb(float input, bool cancel, float dt, bool hasDeck)
    {
        float distance = dt * 2.25f;
        if (ladderPhase == LadderPhase.FromDeck)
        {
            climbStep = Mathf.MoveTowards(climbStep, RailEnd, distance);
            if (climbStep <= RailEnd) ladderPhase = LadderPhase.Manual;
            return;
        }

        if (ladderPhase == LadderPhase.Manual)
        {
            if (cancel && climbStep <= firstStep) ladderPhase = LadderPhase.ToGround;
            else if (cancel && hasDeck && climbStep >= RailEnd) ladderPhase = LadderPhase.ToDeck;
            else
            {
                climbStep = Mathf.Clamp(climbStep + input * distance, firstStep, hasDeck ? RailEnd : 7f);
                if (hasDeck && input > 0 && climbStep >= RailEnd)
                    ladderPhase = LadderPhase.ToDeck;
                else if (input < 0 && climbStep <= firstStep + .45f)
                    ladderPhase = LadderPhase.ToGround;
                return;
            }
        }

        float end = ladderPhase == LadderPhase.ToDeck ? TopStep : BottomStep;
        climbStep = Mathf.MoveTowards(climbStep, end, distance);
    }


    void MoveOnLadder(Keyboard keys)
    {
        float dt = Time.deltaTime;
        mountTime = Mathf.Min(1, mountTime + dt / .32f);
        float input = keys == null ? 0f : keys.wKey.ReadValue() - keys.sKey.ReadValue();
        bool cancel = keys != null && keys.eKey.wasPressedThisFrame;
        if (mountTime >= 1) AdvanceClimb(input, cancel, dt, tower.HasDeck);
        if (mountTime >= 1 && ladderPhase == LadderPhase.Manual)
        {
            if (climbStep <= firstStep) dialogue.Prompt = "E   ·   Step off ladder";
            else if (tower.HasDeck && climbStep >= RailEnd) dialogue.Prompt = "E   ·   Step onto tower";
        }

        float align = Mathf.SmoothStep(0, 1, mountTime);
        aimYaw = Mathf.LerpAngle(mountYaw, Quaternion.LookRotation(-tower.Outward).eulerAngles.y, align);
        float rung = Mathf.Clamp(climbStep, firstStep, RailEnd);
        float top = TopBlend;
        // Lift the hips over the sill before moving inward. Mounting from the deck runs this arc backwards.
        float lift = Mathf.SmoothStep(0, 1, Mathf.Clamp01(top / .72f));
        float inward = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, 1f, top));
        float y = Mathf.Lerp(tower.Height(rung), TowerLadder.Deck + .015f, lift);
        float z = Mathf.Lerp(tower.Depth(rung) + .32f, .61f, inward);
        Vector3 target = tower.World(TowerLadder.Center, y, z);
        if (climbStep < firstStep)
            target = Vector3.Lerp(ladderBase, target, Mathf.SmoothStep(0, 1, BottomBlend));
        transform.position = Vector3.Lerp(mountOrigin, target, align);

        if (ladderPhase == LadderPhase.ToDeck && climbStep >= TopStep) LeaveLadder(true);
        if (ladderPhase == LadderPhase.ToGround && climbStep <= BottomStep) LeaveLadder(false);
    }

    void LeaveLadder(bool onDeck)
    {
        transform.position = onDeck ? tower.Landing : ladderBase;
        climbing = false;
        if (!onDeck)
        {
            tower = null;
        }
        motor.enabled = true;
        if (water) Physics.IgnoreCollision(motor, water, true);
        HouseInterior.RefreshDoorContacts(motor);
        verticalSpeed = -2f;
        motor.Move(Vector3.down * .06f);
    }

    Vector3 DeckTravel(Vector3 travel)
    {
        Vector3 p = tower.Local(transform.position + travel);
        // Keep the capsule inside the railing even at the open ladder gap.
        p.x = Mathf.Clamp(p.x, -.78f, .78f);
        p.z = Mathf.Clamp(p.z, -.83f, .78f);
        return Vector3.ProjectOnPlane(tower.transform.TransformPoint(p) - transform.position, Vector3.up);
    }


    float whistleStart, whistleEnd;
    bool Whistling => Time.time < whistleEnd;
    private readonly VillageDialogue dialogue = new();
    private void OnGUI()
    {
        if (passenger) dialogue.DrawOpeningFade();
#if DEBUG
        DrawShortcutNote();
#endif
        if (!pauseMenu || !pauseMenu.BlocksInput)
            dialogue.Draw(horse && horse.ShowRoadWarning ? "Horses are not allowed in this area" : null);
    }

    // Picking a plant: step up to it, then one second down on a knee and up again.
    bool gathering, kneeling, taken;
    float gatherClock;
    Vector3 gatherPoint;

    void StartGather(Vector3 point)
    {
        gathering = true;
        kneeling = taken = false;
        gatherClock = 0;
        gatherPoint = point;
        planarVelocity = Vector3.zero;
        lookAhead = 0;
        State = MovementState.Walking;
    }

    void Gather()
    {
        float dt = Time.deltaTime;
        gatherClock += dt;
        Vector3 to = Vector3.ProjectOnPlane(gatherPoint - transform.position, Vector3.up);
        float distance = to.magnitude;
        if (distance > .05f)
            // Turned a little past it, so the plant lies in front of the reaching hand.
            aimYaw = Mathf.MoveTowardsAngle(aimYaw, Quaternion.LookRotation(to).eulerAngles.y
                + (equipment.GatherLeft ? 14 : -14), 540 * dt);
        Vector3 travel = Vector3.zero;
        if (!kneeling)
        {
            // Close enough to reach. Give up walking after a moment if something is in the way.
            if (distance > .52f && gatherClock < 1.2f)
                travel = to / distance * Mathf.Min(walkSpeed * dt, distance - .5f);
            else if (Mathf.Abs(Mathf.DeltaAngle(legs.Facing, aimYaw)) < 8 || gatherClock > 1.2f)
            {
                kneeling = true;
                gatherClock = 0;
            }
        }
        else
        {
            if (!taken && gatherClock >= VillageLegs.GraspTime)
            {
                dialogue.Quest.Collect();
                taken = true;
            }
            if (gatherClock >= VillageLegs.GatherTime) gathering = false;
        }
        if (water) travel = SafeTravel(travel);
        verticalSpeed = motor.isGrounded ? -2f : verticalSpeed + Physics.gravity.y * dt;
        motor.Move(travel + Vector3.up * (verticalSpeed * dt));
    }

    void PoseGather()
    {
        if (kneeling) equipment.GatherPose(legs, gatherPoint, gatherClock);
    }

    // Preview and activation share the same priority, range and facing checks.
    bool Interact(bool pressed)
    {
        if (TryLadder(pressed)) return true;
        if (tower) return false;
        if (motor.isGrounded && !equipment.Guard && immersion < .05f)
        {
            if (population && population.FacingTrader(transform.position,aimYaw))
            {
                var trader = population.Merchant;
                if (!pressed) dialogue.Prompt = trader.Introduced ? "E   ·   Trade" : "E   ·   Talk to market trader";
                else if (trader.Introduced) equipment.OpenShop(dialogue.Quest);
                else dialogue.StartConversation(transform,trader,aimYaw);
                return true;
            }
            var prompt = dialogue.Quest.Interact(transform.position, aimYaw, pressed);
            if (prompt != null)
            {
                if (!pressed) dialogue.Prompt = prompt;
                else StartGather(dialogue.Quest.PickPoint);
                return true;
            }
        }
        if (Mount(pressed)) return true;
        var door = HouseInterior.FindDoor(motor, aimYaw);
        if (!door) return Board(pressed);
        if (pressed) door.ToggleDoor(motor);
        else dialogue.Prompt = door.DoorPrompt;
        return true;
    }

    private void Update()
    {
        runningOnFoot = false;
        UpdatePlayer();
        if (Time.deltaTime <= 0 || !runAnimator || sprintLayer < 0) return;
        float speed = motor.enabled ? Vector3.ProjectOnPlane(motor.velocity, Vector3.up).magnitude : 0;
        bool onFoot = !passenger && !horse && !aboard && !climbing && !gathering;
        bool animate = runningOnFoot && motor.isGrounded && speed > walkSpeed * .85f && duck < .15f;
        if (!onFoot) runBlend = 0;
        else if (animate) runBlend = NextSprintBlend;
        else if (stoppingRun) runBlend = Mathf.MoveTowards(runBlend, 0, Time.deltaTime / (runStopSeconds * .65f));
        else runBlend = !equipment.Guard && speed > .1f ? NextWalkBlend :
            Mathf.MoveTowards(runBlend, 0f, Time.deltaTime / .2f);
        runAnimator.SetLayerWeight(sprintLayer, Mathf.SmoothStep(0, 1, runBlend));
        if (walkLayer >= 0)
        {
            float walking = onFoot && motor.isGrounded ? Mathf.Clamp01(speed / (walkSpeed * .8f)) : 0;
            // Brief speed dips on a reversal should not switch the upper body to idle.
            if (onFoot)
                walkBlend = Mathf.SmoothDamp(walkBlend, walking, ref walkBlendRate, .095f);
            else walkBlend = walkBlendRate = 0f;
            walkWeight = walkUpperBody * Mathf.SmoothStep(0, 1, walkBlend) *
                (1 - Mathf.SmoothStep(0, 1, runBlend)) * (1 - equipment.AttackWeight);
            runAnimator.SetLayerWeight(walkLayer, walkWeight);
            // Fold both travel axes so forward and reverse share the same 0–90 degree curve.
            float facing = walkWeight > .01f ? shoulderYaw : aimYaw;
            Vector3 localTravel = onFoot && motor.enabled
                ? Quaternion.Euler(0, -facing, 0) * motor.velocity : Vector3.zero;
            if (localTravel.x * localTravel.x + localTravel.z * localTravel.z > .01f)
            {
                float angle = Mathf.Atan2(Mathf.Abs(localTravel.x), Mathf.Abs(localTravel.z));
                float degrees = angle * Mathf.Rad2Deg;
                float targetSwing = degrees <= 45f
                    ? Mathf.Lerp(1f, .45f, degrees / 45f)
                    : Mathf.Lerp(.45f, .10f, (degrees - 45f) / 45f);
                // Keep the blend velocity continuous when a second turn interrupts the first.
                if (walkWeight < .01f)
                {
                    swingDirection = targetSwing;
                    swingRate = 0f;
                }
                else swingDirection = Mathf.SmoothDamp(swingDirection, targetSwing, ref swingRate, armBlendTime);
            }
            // Blend the whole arm and hand pose toward idle, independently of torso and foot IK.
            if (walkArmLayer >= 0) runAnimator.SetLayerWeight(walkArmLayer, walkWeight * swingDirection);
        }
        runAnimator.speed = runBlend > 0 && legs != null ? legs.ClipSpeed : 1;

        float bank = animate ? Mathf.Clamp(turnVelocity / 600f, -1, 1) * Mathf.Clamp01(speed/runSpeed) : 0;
        runBank = Mathf.Lerp(runBank, bank * runLeanDegrees, 1 - Mathf.Exp(-15 * Time.deltaTime));
    }

    private void UpdatePlayer()
    {
        var keys = Keyboard.current;
        dialogue.Prompt = null;
        // Inventory and conversations already use Escape to close their own panels.
        bool pauseKey = !equipment.Open && (passenger || !dialogue.Active) && keys != null && keys.escapeKey.wasPressedThisFrame;
        if (pauseMenu.HandleInput(pauseKey) || Time.deltaTime <= 0) return;
#if DEBUG
        if (TestShortcut(keys)) return;
#endif
        if (passenger || horse || aboard || climbing || gathering) stoppingRun = false;
        if (passenger) { FollowCart(); return; }
        dialogue.Quest.RefreshResources();
        if (horse) { Ride(keys); return; }
        if (aboard != null) { Row(keys); return; }
        if (climbing) { MoveOnLadder(keys); return; }
        if (gathering) { Gather(); return; }
        equipment.Stow(Whistling && equipment.HasPickaxe);
        Vector2 input = Vector2.zero;
        if (keys != null)
        {
            input.x = keys.dKey.ReadValue() - keys.aKey.ReadValue();
            input.y = keys.wKey.ReadValue() - keys.sKey.ReadValue();
        }

        // The camera is a child, so keep the player root's orientation fixed.
        Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        bool shift = keys != null && (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed);
        Vector3 direction = (forward * input.y + right * input.x).normalized;
        bool sprint = shift && direction != Vector3.zero && !equipment.Attacking
            && Mouse.current?.rightButton.isPressed != true;
        float travelYaw = sprint ? Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg : aimYaw;
        bool freeToStop = direction == Vector3.zero && motor.isGrounded && !equipment.Guard &&
            Mouse.current?.rightButton.isPressed != true && !dialogue.Active && !equipment.Open;
        if (stoppingRun && direction != Vector3.zero)
            planarVelocity = direction * Mathf.Max(0, Vector3.Dot(planarVelocity, direction));
        if (!freeToStop || stopElapsed >= runStopSeconds) stoppingRun = false;
        if (freeToStop && State == MovementState.Running && !stoppingRun)
        {
            // Use real motion so running against a wall cannot build up momentum.
            stopVelocity = Vector3.ProjectOnPlane(motor.velocity, Vector3.up);
            stopVelocity = Vector3.ClampMagnitude(stopVelocity, planarVelocity.magnitude);
            stoppingRun = stopVelocity.magnitude > walkSpeed;
            stopElapsed = 0;
            if (stoppingRun) turnVelocity = 0;
        }
        if (!dialogue.Active)
        {
            var speaks = dialogue.Quest.TakeCutsceneTalk();
            if (speaks) dialogue.StartConversation(transform, speaks, aimYaw);
        }
        bool inputCaptured = dialogue.Active || dialogue.Quest.CutsceneRunning;
        if (dialogue.Active) dialogue.Advance(keys, transform);
        else if (dialogue.Quest.CutsceneRunning) { }
        else if (Whistling || !equipment.Menu(keys))
        {
            if (stoppingRun) ReadMouseAim();
            else UpdateAim(sprint, travelYaw);
            inputCaptured = !Whistling && !tower && motor.isGrounded && immersion < .05f && !sprint &&
                State == MovementState.Walking && !equipment.Guard && Mouse.current?.rightButton.isPressed != true &&
                dialogue.TryStart(transform, keys, aimYaw);
        }
        else inputCaptured = true;
        if (inputCaptured)
        {
            if (dialogue.Active)
            {
                aimYaw = dialogue.FaceEachOther(transform, aimYaw);
                lookAhead = 0;
            }
            stoppingRun = false;
            State = MovementState.Walking;
            planarVelocity = Vector3.zero;
            if (!motor.isGrounded) verticalSpeed += Physics.gravity.y * Time.deltaTime;
            else verticalSpeed = -2f;
            motor.Move(Vector3.up * (verticalSpeed * Time.deltaTime));
            return;
        }
        if (keys != null && keys.zKey.wasPressedThisFrame && dialogue.Quest.Bracken &&
            !equipment.Guard && !tower && motor.isGrounded)
        {
            float duration = dialogue.Quest.Bracken.Whistle(transform);
            if (duration > 0)
            {
                whistleStart = Time.time;
                whistleEnd = whistleStart + .32f + duration + .31f;
            }
        }

        if (!Whistling && !equipment.Attacking && dialogue.Prompt == null)
        {
            bool pressed = keys != null && keys.eKey.wasPressedThisFrame;
            if (Interact(pressed) && pressed) return;
        }
        if (!Whistling) equipment.Combat(aimYaw);
        State = sprint ? MovementState.Running : MovementState.Walking;
        // Hold walking pace through the first part of a large turn.
        float error = Mathf.Abs(Mathf.DeltaAngle(aimYaw, travelYaw));
        runningOnFoot = sprint;
        float speed = sprint ? Mathf.Lerp(walkSpeed, runSpeed, Mathf.InverseLerp(75f, 10f, error)) : walkSpeed;
        bool cornering = sprint && planarVelocity.magnitude > walkSpeed + .04f;
        // Steer the existing momentum through the turn rather than cancelling opposing vectors.
        if (cornering)
        {
            float angle = Vector3.Angle(planarVelocity, direction);
            float severity = Mathf.InverseLerp(10f, 165f, angle);
            turnPenalty = Mathf.MoveTowards(turnPenalty, severity, Time.deltaTime * (severity > turnPenalty ? 10f : 3f));
            speed = runSpeed * (1f - sharpTurnSlowdown * turnPenalty);
        }
        else turnPenalty = 0;
        // Match the speed ramp to the pose blend, without delaying input or braking on a quick re-press.
        if (sprint && runBlend < 1f)
        {
            float ramp = Mathf.SmoothStep(walkSpeed, runSpeed, NextSprintBlend);
            speed = Mathf.Min(speed, Mathf.Max(planarVelocity.magnitude, ramp));
        }
        else if (!sprint && runBlend > 0 && !equipment.Guard && direction != Vector3.zero)
        {
            // Follow the animation back to walking without speeding up after a corner.
            float ramp = Mathf.SmoothStep(walkSpeed, runSpeed, NextWalkBlend);
            speed = Mathf.Max(walkSpeed, Mathf.Min(planarVelocity.magnitude, ramp));
        }
        float depth = WaterAt(transform.position, out float level)
            ? Mathf.Clamp01((level - transform.position.y) / WaistDepth) : 0f;
        immersion = Mathf.MoveTowards(immersion, depth, 4f * Time.deltaTime);
        float drag = Mathf.SmoothStep(0f, 1f, immersion);
        speed = Mathf.Lerp(speed, walkSpeed * 0.48f, drag);
        if (equipment.Focused && !equipment.Attacking) speed *= focusSpeedMultiplier;
        // Ease the speed change without slowing down steering or braking to a stop.
        float currentSpeed = planarVelocity.magnitude;
        if (direction != Vector3.zero && !equipment.Guard && (speed > walkSpeed || currentSpeed > walkSpeed))
        {
            float rate = Mathf.Abs(runSpeed - walkSpeed) / Mathf.Max(.01f, runTransitionSeconds);
            speed = Mathf.MoveTowards(Mathf.Max(currentSpeed, walkSpeed), speed, rate * Time.deltaTime);
        }
        bool steerWalk = !stoppingRun && !sprint && !equipment.Guard && !equipment.Attacking &&
            currentSpeed <= walkSpeed + .01f && motor.isGrounded;
        if (!steerWalk || currentSpeed < .001f) walkAcceleration = Vector3.zero;
        if (stoppingRun)
        {
            stopElapsed = Mathf.Min(runStopSeconds, stopElapsed + Time.deltaTime);
            planarVelocity = stopVelocity * (1f - stopElapsed / runStopSeconds);
            easingRunTurn = true;
        }
        else if (cornering)
        {
            // Speed is already eased above. Use the same heading for the stride and the curved path.
            planarVelocity = Quaternion.Euler(0, aimYaw, 0) * Vector3.forward * speed;
        }
        else if (steerWalk)
        {
            // Blend both input axes together so adding a diagonal key bends the path.
            bool braking = direction == Vector3.zero;
            planarVelocity = Vector3.SmoothDamp(planarVelocity, direction * speed, ref walkAcceleration,
                braking ? walkResponse * .7f : walkResponse);
            if (braking && planarVelocity.sqrMagnitude < .0036f)
                planarVelocity = walkAcceleration = Vector3.zero;
        }
        else
        {
            float acceleration = Mathf.Lerp(30f, 14f, Mathf.Clamp01(currentSpeed / walkSpeed));
            planarVelocity = Vector3.MoveTowards(planarVelocity, direction * speed,
                (direction == Vector3.zero ? 24f : acceleration) * Time.deltaTime);
        }
        if (equipment.Guard) planarVelocity = Vector3.ClampMagnitude(planarVelocity, speed);
        Vector3 guided = HouseInterior.Guide(transform, direction, planarVelocity * Time.deltaTime);
        Vector3 travel = tower ? DeckTravel(planarVelocity * Time.deltaTime) : SafeTravel(guided);
        FitDoorway(travel);
        if (motor.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        travel.y = verticalSpeed * Time.deltaTime;
        motor.Move(travel);
        // Below the minimum move distance, finish planting the trailing foot.
        if (stoppingRun && stopElapsed < runStopSeconds * .85f && Vector3.Dot(motor.velocity, stopVelocity) <= 0)
        {
            stoppingRun = false;
            planarVelocity = Vector3.zero;
        }
    }

    private void UpdateAim(bool sprint, float travelYaw)
    {
        // The camera follows the mouse even when the feet follow the keyboard.
        ReadMouseAim();
        float goal = sprint ? travelYaw : mouseYaw;
        if (sprint || State == MovementState.Running) easingRunTurn = true;
        if (easingRunTurn)
        {
            // Carry angular momentum through changes of direction and Shift release.
            aimYaw = Mathf.SmoothDampAngle(aimYaw, goal, ref turnVelocity,
                runTurnSmoothing, aimDegreesPerSecond * 1.4f, Mathf.Min(Time.deltaTime, .05f));
            if (Mathf.Abs(Mathf.DeltaAngle(aimYaw, goal)) < .5f && Mathf.Abs(turnVelocity) < 10f)
            {
                aimYaw = goal;
                turnVelocity = 0;
                easingRunTurn = false;
            }
        }
        else aimYaw = Mathf.MoveTowardsAngle(aimYaw, goal, aimDegreesPerSecond * Time.deltaTime);
    }

    private void ReadMouseAim()
    {
        lookAhead = 0f;
        var mouse = Mouse.current;
        if (mouse == null) return;
        Vector2 cursor = mouse.position.ReadValue();
        Ray ray = view.ScreenPointToRay(cursor);
        Plane floor = new Plane(Vector3.up, transform.position);
        if (!floor.Raycast(ray, out float distance)) return;
        Vector3 delta = ray.GetPoint(distance) - transform.position;
        // Measure from the unpanned player projection to avoid feeding camera motion
        // back into the cursor distance. Aim itself still uses the real floor hit.
        Vector2 origin = view.WorldToViewportPoint(transform.position + cameraOffset);
        Vector2 offset = (Vector2)view.ScreenToViewportPoint(cursor) - origin;
        float width = offset.x >= 0 ? 1f - origin.x : origin.x;
        float height = offset.y >= 0 ? 1f - origin.y : origin.y;
        float progress = Mathf.Clamp01(Mathf.Max(
            Mathf.Abs(offset.x) / Mathf.Max(width, .001f),
            Mathf.Abs(offset.y) / Mathf.Max(height, .001f)));
        // Ease out all the way to the viewport boundary, including the corners.
        lookAhead = 1f - Mathf.Pow(1f - progress, 1.5f);
        if (delta.sqrMagnitude > 0.01f)
            mouseYaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
    }

    // Villagers use the same gait tuning as the player without sharing animation state.
    internal void PoseVillager(VillageLegs gait, float aim, Vector3 velocity, float weight)
    {
        gait.ClipArms = weight;
        gait.StrikePhase = walkStrikePhase;
        gait.Refined = walkRefinements;
        gait.HipSway = walkHipSway;
        gait.Pose(aim, turnThreshold, true, velocity, walkSpeed, runSpeed, 0, 0, freeLook: true);
        float look = gait.Facing + Mathf.Clamp(Mathf.DeltaAngle(gait.Facing, aim), -turnThreshold, turnThreshold);
        gait.SteadyTorso(look, walkTorsoCalm * weight);
        gait.LeanForward(look, walkSpineLean * weight);
        gait.SteadyHead(look, walkHeadSteady * weight);
    }

    private void LateUpdate()
    {
        if (pauseMenu.BlocksInput) return;
        if (aboard && hop >= 1f && !leaving) transform.position = aboard.Seat;
        equipment.Stow(passenger || aboard != null || climbing || horse || (Whistling && equipment.HasPickaxe));
        // Apply the pose after the prefab's idle animation. Camera stays on the root.
        if (passenger) wagon.SeatPassenger(legs);
        else if (horse) PoseOnHorse();
        else if (aboard != null)
        {
            float weight = leaving ? 1f - hop : hop;
            legs.Sit(aboard.hull, aboard.grips, aboard.Stroke, Mathf.SmoothStep(0, 1, weight));
        }
        else if (climbing) legs.Climb(tower, aimYaw, Mathf.Clamp(climbStep, firstStep, RailEnd), TopBlend, GripWeight);
        else
        {
            legs.StopPhase = stoppingRun ? stopElapsed / runStopSeconds : 0;
            legs.StopLead = stoppingRun ? planarVelocity * (.5f * (runStopSeconds - stopElapsed)) : Vector3.zero;
            legs.AttackWeight = equipment.AttackWeight;
            legs.HipRaise = runHipRaise;
            legs.KneeOpen = runKneeOpen;
            legs.BodySwing = runBodySwing;
            legs.TwistCalm = runTwistCalm;
            legs.HeadBack = runHeadBack;
            legs.EarlyReach = runSwingLead;
            legs.FootHang = runFootHang;
            legs.SwingTime = runSwingTime;
            legs.RunPhase = sprintLayer < 0 ? 0 : runAnimator.GetCurrentAnimatorStateInfo(sprintLayer).normalizedTime;
            legs.ArmOpen = runArmOpen;
            legs.Reshape = runClipAdjustments;
            // Keep the procedural arm swing out of the Walking clip.
            legs.ClipArms = walkWeight;
            legs.StrikePhase = walkStrikePhase;
            legs.Refined = walkRefinements;
            legs.HipSway = walkHipSway;
            bool freeLook = !equipment.Guard && !dialogue.Active && State == MovementState.Walking && !easingRunTurn;
            legs.PlayerPose(equipment.Facing(aimYaw), equipment.Guard || dialogue.Active ? 4f : turnThreshold, motor.isGrounded,
                Vector3.ProjectOnPlane(motor.velocity, Vector3.up), walkSpeed, runSpeed, immersion, duck,
                State == MovementState.Running || easingRunTurn, Mathf.SmoothStep(0, 1, runBlend), runBank, runUprightDegrees, runStrideScale, runArmSwing, freeLook);
            // Clip stabilization must respect the same twist limit as the procedural spine.
            float walkLook = equipment.Facing(aimYaw);
            if (freeLook)
                walkLook = legs.Facing + Mathf.Clamp(Mathf.DeltaAngle(legs.Facing, walkLook), -turnThreshold, turnThreshold);
            // Let the shoulders follow a quick glance with a little delay. The head
            // still follows the cursor, and the hands follow the shoulders.
            shoulderYaw = freeLook && walkWeight > .01f
                ? Mathf.LerpAngle(shoulderYaw, walkLook, 1f - Mathf.Exp(-15f * Time.deltaTime))
                : walkLook;
            legs.SteadyTorso(shoulderYaw, walkTorsoCalm * walkWeight);
            legs.LeanForward(shoulderYaw, walkSpineLean * walkWeight);
            legs.SteadyHead(walkLook, walkHeadSteady * walkWeight);
            legs.ScaleWalkSwing(shoulderYaw, (1f - baseWalkArmSwing) * walkWeight);
            // Before the gear pose, so hands placed on a tool still land on it.
            legs.TuckElbows(aimYaw, (elbowTuck + (runClipAdjustments ? runArmTuck * runBlend : 0)) * (1 - equipment.AttackWeight) * (1 - walkWeight));
            if (walkLayer >= 0 && Time.deltaTime > 0)
            {
                // Keep Walking.fbx on the IK stride, including quicker sideways steps.
                // Bound catch-up when entering a walk midway through a planted step.
                float delta = Mathf.DeltaAngle(walkPhase * 360f, legs.WalkPhase * 360f) / 360f;
                float limit = 2.25f * Time.deltaTime;
                walkPhase = walkBlend < .1f ? legs.WalkPhase :
                    Mathf.Repeat(walkPhase + Mathf.Clamp(delta, -limit, limit), 1f);
                runAnimator.SetFloat("WalkPhase", walkPhase);
            }
            if (!Whistling || !equipment.HasPickaxe) equipment.Pose(legs, aimYaw);
            if (gathering) PoseGather();
            if (Whistling)
            {
                float weight = Mathf.SmoothStep(0,1,(Time.time-whistleStart)/.32f) *
                    Mathf.SmoothStep(0,1,(whistleEnd-Time.time)/.31f);
                equipment.WhistlePose(legs,aimYaw,weight);
            }
        }

        equipment.PositionLantern(horse, horse ? SaddleWeight : 0f, aboard,
            aboard ? Mathf.SmoothStep(0, 1, leaving ? 1f-hop : hop) : 0f);
        // Only smooth the look-ahead. The original anchor follows the player immediately.
        float cameraYaw = horse || aboard || climbing || gathering || passenger ? aimYaw : mouseYaw;
        Vector3 facing = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward;
        Transform rig = view.transform;
        rideZoom = Mathf.Lerp(rideZoom, RideMotion.magnitude, 1f-Mathf.Exp(-5f*Time.deltaTime));
        mountZoom = Mathf.Lerp(mountZoom, horse ? SaddleWeight : 0, 1f-Mathf.Exp(-5f*Time.deltaTime));
        if (!passenger && !equipment.Open && !dialogue.Active && Mouse.current != null)
        {
            // Accept both normalized wheel ticks and native Windows scroll deltas.
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) >= 120f) scroll /= 120f;
            zoomTarget = Mathf.Clamp(zoomTarget - scroll * zoomStep, 0f, maxZoomOut);
        }
        wheelZoom = Mathf.Lerp(wheelZoom, zoomTarget, 1f - Mathf.Exp(-10f * Time.deltaTime));
        arrivalZoom = Mathf.MoveTowards(arrivalZoom, passenger ? 1.35f*wagon.Blend : 0, Time.deltaTime*2);
        Vector3 home = rig.parent.TransformPoint(cameraHome);
        // Horseback zoom comes on top of the wheel, so its limit still applies on foot.
        float depth = Vector3.Dot(transform.position - home, rig.forward);
        float mounted = Mathf.Lerp(1, horseZoom, mountZoom) * Mathf.Lerp(1, gallopZoom, rideZoom);
        float pullback = Mathf.Min(maxZoomOut, wheelZoom + arrivalZoom) + depth * (mounted - 1);
        Vector3 anchor = home - rig.forward * pullback;
        float reach = maxCameraOffset;
        if (equipment.Focused)
        {
            // Exclude the pan itself so looking farther cannot amplify the next frame.
            float closest = Vector3.Distance(home, transform.position);
            float distance = Vector3.Distance(anchor, transform.position);
            reach = focusCameraOffset * (closest > .001f ? distance / closest : 1f);
        }
        Vector3 target = passenger ? wagon.CameraLead : facing * (Mathf.Clamp01(lookAhead) * reach);
        cameraOffset = Vector3.Lerp(cameraOffset, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
        rig.position = anchor + cameraOffset;
        // Follow the mount without transferring the galloping saddle bob to the camera.
        if (horse) rig.position += (horse.CameraBase + Vector3.up*1.38f - horse.Seat)
            * SaddleWeight;
        visibility ??= new VillageVisibility(transform);
        dialogue.Quest.Mark(view);
        visibility.Update(transform, view, tower, passenger || aboard != null || (horse && SaddleWeight > .5f));
    }
}

// Procedural pose for the Blink HumanMale skeleton.
internal sealed partial class VillageLegs
{
    readonly Collider waterSurface;
    readonly Transform actor, pelvis, spine, chest, head, neck, leftArm, rightArm, leftElbow, rightElbow, leftWrist, rightWrist;
    internal float AttackWeight { get; set; }
    // Called with the foot position each time a walking step touches down.
    internal System.Action<Vector3> Landed;
    readonly Transform socketL, socketR;
    readonly Quaternion headFrame;
    System.Collections.Generic.List<(Transform bone, Quaternion closed)> reinFingers;
    readonly Transform leftIndex, rightIndex, leftPinky, rightPinky;
    float armPhase, elbowPhase, motion;
    Vector3 lean;
    readonly Foot[] feet;
    readonly float scale;
    float stance, goal, drop, sway, gait;
    int swing = -1, next;
    bool planted, turning;

    sealed class Foot
    {
        public Transform hip, knee, ankle;
        public Quaternion bind, rotation, startRotation, endRotation;
        public Vector3 home, point, start, end;
        public float time, duration;
        public Transform toes;
        public Quaternion toesRest, rolled;
        public Vector3 ankleAt;
        public float pitch;    // Degrees toe-down. Negative while the heel leads.
    }

    public VillageLegs(Transform root, Collider water)
    {
        waterSurface = water;
        actor = root;
        scale = root.lossyScale.y;
        stance = goal = root.eulerAngles.y;
        var bones = root.GetComponentsInChildren<Transform>(true);
        Transform Bone(string name) => System.Array.Find(bones, t => t.name == name);
        pelvis = Bone("Root_M");
        spine = Bone("Spine1_M");
        chest = Bone("Chest_M");
        neck = Bone("Neck_M");
        head = Bone("Head_M");
        headFrame = Quaternion.Inverse(head.rotation)*root.rotation;
        leftArm = Bone("Shoulder_L");
        rightArm = Bone("Shoulder_R");
        leftElbow = Bone("Elbow_L");
        rightElbow = Bone("Elbow_R");
        leftWrist = Bone("Wrist_L");
        rightWrist = Bone("Wrist_R");
        socketL = Bone("jointItemL");
        socketR = Bone("jointItemR");
        leftIndex = Bone("IndexFinger1_L");
        rightIndex = Bone("IndexFinger1_R");
        leftPinky = Bone("PinkyFinger1_L");
        rightPinky = Bone("PinkyFinger1_R");
        feet = new Foot[2];
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "_L" : "_R";
            Transform ankle = Bone("Ankle" + side);
            Transform toes = Bone("Toes" + side);
            feet[i] = new Foot {
                toes = toes, toesRest = toes ? toes.localRotation : Quaternion.identity,
                hip = Bone("Hip" + side), knee = Bone("Knee" + side), ankle = ankle,
                bind = Quaternion.Inverse(root.rotation) * ankle.rotation,
                home = new Vector3(i == 0 ? -0.13f : 0.13f, 0.095f, -0.02f) * scale
            };
        }
    }

    static Quaternion Yaw(float angle) => Quaternion.AngleAxis(angle, Vector3.up);

    void Target(Foot f, float angle, Vector3 lead, out Vector3 point, out Quaternion rotation) =>
        Target(f, actor.position, angle, lead, out point, out rotation);

    void Target(Foot f, Vector3 origin, float angle, Vector3 lead, out Vector3 point, out Quaternion rotation)
    {
        Quaternion yaw = Yaw(angle);
        point = origin + yaw * f.home + lead;
        rotation = yaw * f.bind;
        // Ignore the player's own capsule and triggers.
        int count = Physics.RaycastNonAlloc(point + Vector3.up * (0.45f * scale),
            Vector3.down, hits, 1.05f * scale, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.collider == waterSurface || hit.transform.IsChildOf(actor) || hit.normal.y < 0.65f || hit.distance >= nearest) continue;
            nearest = hit.distance;
            point.y = hit.point.y + f.home.y;
            rotation = Quaternion.FromToRotation(Vector3.up, hit.normal) * yaw * f.bind;
        }
    }
    readonly RaycastHit[] hits = new RaycastHit[12];

    // Drive the arms from the actual step phase, including shortened steps.
    void UpperBody(float facing, Vector3 velocity, float walkSpeed, float phase, float dt)
    {
        float amount = Mathf.Clamp01(velocity.magnitude / walkSpeed);
        float blend = 1f - Mathf.Exp(-10f * dt);
        motion = Mathf.Lerp(motion, amount, blend);
        lean = Vector3.Lerp(lean, velocity.normalized * amount, blend);
        Vector3 right = Yaw(facing) * Vector3.right;
        Vector3 forward = Yaw(facing) * Vector3.forward;
        float direction = Mathf.Clamp(Vector3.Dot(velocity, forward) / walkSpeed, -1f, 1f);
        float beat = swing < 0 ? 0f : (swing == 0 ? 1f : -1f) * Mathf.Cos(phase * Mathf.PI);
        armPhase = Mathf.Lerp(armPhase, beat * direction, 1f - Mathf.Exp(-28f * dt));
        elbowPhase = Mathf.Lerp(elbowPhase, armPhase, 1f - Mathf.Exp(-16f * dt));

        if (AttackWeight >= 1f) return;
        float walking = (1f - AttackWeight) * (1f - ClipArms);
        Vector3 tiltAxis = Vector3.Cross(Vector3.up, lean);
        if (tiltAxis.sqrMagnitude > 0.00001f)
            spine.rotation = Quaternion.AngleAxis(walking * lean.magnitude * Mathf.Lerp(4f, 10f, gait),
                tiltAxis.normalized) * spine.rotation;
        chest.rotation = Yaw(walking * armPhase * Mathf.Lerp(2f, 4f, gait)) * chest.rotation;
        float swingAngle = walking * armPhase * Mathf.Lerp(14f, 26f, gait);
        float bend = walking * motion * Mathf.Lerp(7f, 35f, gait);
        float follow = walking * elbowPhase * Mathf.Lerp(4f, 9f, gait);
        leftArm.rotation = Quaternion.AngleAxis(-swingAngle, right) * leftArm.rotation;
        rightArm.rotation = Quaternion.AngleAxis(swingAngle, right) * rightArm.rotation;
        leftElbow.rotation = Quaternion.AngleAxis(-bend - follow, right) * leftElbow.rotation;
        rightElbow.rotation = Quaternion.AngleAxis(-bend + follow, right) * rightElbow.rotation;
    }

    Transform[] blendBones;
    Quaternion[] clipRotations;
    int lowFoot = -1;
    Vector3 stepVelocity, passingLane;

    internal float StopPhase;
    internal float ClipArms, StrikePhase;
    internal bool Refined;
    internal float HipSway = 1;

    // Tip the spine forward from the hips, leaving the head looking where it was.
    internal void LeanForward(float aim, float degrees)
    {
        if (degrees <= 0) return;
        Quaternion gaze = head.rotation;
        spine.rotation = Quaternion.AngleAxis(degrees, Yaw(aim) * Vector3.right) * spine.rotation;
        head.rotation = gaze;
    }

    // Hold the head over the walking line, facing ahead and level. Its nod is kept.
    internal void SteadyHead(float aim, float amount)
    {
        if (amount <= 0) return;
        Vector3 forward = Yaw(aim) * Vector3.forward, right = Yaw(aim) * Vector3.right;
        float off = Vector3.Dot(head.position - actor.position, right);
        float reach = Mathf.Max(.01f, head.position.y - spine.position.y);
        float lean = Mathf.Asin(Mathf.Clamp(off * amount / reach, -.3f, .3f)) * Mathf.Rad2Deg;
        spine.rotation = Quaternion.AngleAxis(lean, forward) * spine.rotation;
        Vector3 gaze = head.rotation * headFrame * Vector3.forward;
        float nod = Mathf.Asin(Mathf.Clamp(gaze.y, -1, 1)) * Mathf.Rad2Deg;
        Quaternion level = Yaw(aim) * Quaternion.Euler(-nod, 0, 0) * Quaternion.Inverse(headFrame);
        head.rotation = Quaternion.Slerp(head.rotation, level, amount);
    }

    // Turn the shoulders back toward the road and stand the spine up over the hips,
    // leaving the head looking where it was.
    internal void SteadyTorso(float aim, float amount)
    {
        if (amount <= 0) return;
        Quaternion gaze = head.rotation;
        Vector3 forward = Yaw(aim) * Vector3.forward, right = Yaw(aim) * Vector3.right;
        Vector3 across = Vector3.ProjectOnPlane(rightArm.position - leftArm.position, Vector3.up);
        float turn = -Vector3.SignedAngle(right, across, Vector3.up) * amount;
        spine.rotation = Yaw(turn * .5f) * spine.rotation;
        chest.rotation = Yaw(turn * .5f) * chest.rotation;
        Vector3 column = Vector3.ProjectOnPlane(neck.position - spine.position, forward);
        float lean = -Vector3.SignedAngle(Vector3.up, column, forward) * amount;
        spine.rotation = Quaternion.AngleAxis(lean, forward) * spine.rotation;
        head.rotation = gaze;
    }
    internal float WalkPhase { get; private set; }
    internal void SyncWalk(Animator animator, ref float walkPhase, float walkBlend, float sideWalk)
    {
        // Keep a relaxed arm rhythm. Only forward walking follows the footfall phase.
        float sync = Mathf.DeltaAngle(walkPhase * 360, WalkPhase * 360) / 360f;
        float cycles = Mathf.Lerp(Mathf.Clamp(1.15f + sync * 3f, .75f, 1.28f), .92f, sideWalk);
        walkPhase = Mathf.Repeat(walkPhase + cycles * walkBlend * Time.deltaTime, 1f);
        animator.SetFloat("WalkPhase", walkPhase);
    }
    internal Vector3 StopLead;
    bool secondStopStep;

    internal void PlayerPose(float aim, float threshold, bool grounded, Vector3 velocity,
        float walkSpeed, float runSpeed, float immersion, float duck, bool turningFast, float blend, float bank, float upright, float stride, float armSwing, bool freeLook)
    {
        if (blend <= 0)
        {
            lowFoot = -1;
            Pose(aim, threshold, grounded, velocity, walkSpeed, runSpeed, immersion, duck, turningFast, freeLook);
            return;
        }

        // At full weight the imported clip supplies every stride, with no foot solves or ground rays.
        if (blend >= 1)
        {
            stance = goal = aim;
            planted = turning = false;
            swing = -1;
            steadyHeight = heightRate = waistLift = waistRate = 0f;
            hipShift = shiftRate = Vector3.zero;
            dropRate = swayRate = stepRise = riseRate = 0f;
            drop = sway = 0;
            pelvis.rotation = Yaw(aim - actor.eulerAngles.y) * pelvis.rotation;
        }
        else
        {
            // Fade only the procedural corrections out of the Animator pose.
            if (!planted && lowFoot >= 0) next = 1 - lowFoot;
            if (blendBones == null)
            {
                blendBones = new[] { pelvis, spine, chest, leftArm, rightArm, leftElbow, rightElbow,
                    feet[0].hip, feet[0].knee, feet[0].ankle, feet[0].toes,
                    feet[1].hip, feet[1].knee, feet[1].ankle, feet[1].toes };
                clipRotations = new Quaternion[blendBones.Length];
            }
            Vector3 position = pelvis.position;
            Quaternion rotation = Yaw(aim - actor.eulerAngles.y) * pelvis.rotation;
            for (int i=1; i<blendBones.Length; i++)
                if (blendBones[i]) clipRotations[i] = blendBones[i].localRotation;
            Pose(aim, threshold, grounded, velocity, walkSpeed, runSpeed, immersion, duck, turningFast, freeLook);
            pelvis.position = Vector3.Lerp(pelvis.position, position, blend);
            pelvis.rotation = Quaternion.Slerp(pelvis.rotation, rotation, blend);
            for (int i=1; i<blendBones.Length; i++)
                if (blendBones[i]) blendBones[i].localRotation = Quaternion.Slerp(blendBones[i].localRotation, clipRotations[i], blend);
        }
        if (Reshape)
        {
            RetimeFeet(aim, blend);
            // Read where the clip is in its stride before the legs are reshaped.
            float step = Stride(aim);
            StandTaller(aim, upright * blend);
            ShortenStride(aim, stride, blend);
            ReachEarly(aim, stride, blend);
            StraightenLegs(blend);
            CalmTwist(aim, blend);
            SwingBody(aim, step, blend);
            DrawHeadBack(aim, blend);
            CalmArms(aim, armSwing, blend);
            OpenElbows(blend);
        }
        spine.rotation = Quaternion.AngleAxis(-bank * blend, Yaw(aim) * Vector3.forward) * spine.rotation;
        if (blend >= 1 && grounded)
        {
            int foot = feet[0].ankle.position.y < feet[1].ankle.position.y ? 0 : 1;
            Vector3 ankle = feet[foot].ankle.position;
            if (foot != lowFoot && ankle.y <= actor.position.y + .125f * scale)
            {
                if (lowFoot >= 0) Landed?.Invoke(ankle);
                lowFoot = foot;
            }
        }
        else lowFoot = -1;
    }

    // The run clip is pitched like a flat-out sprint. Share the correction between the
    // hips, waist and chest so the back stays smooth, and leave the legs as animated.
    void StandTaller(float aim, float degrees)
    {
        if (degrees <= 0) return;
        Vector3 right = Yaw(aim) * Vector3.right;
        Quaternion hips = Quaternion.AngleAxis(-degrees * .38f, right);
        pelvis.rotation = hips * pelvis.rotation;
        foreach (var foot in feet) foot.hip.rotation = Quaternion.Inverse(hips) * foot.hip.rotation;
        spine.rotation = Quaternion.AngleAxis(-degrees * .38f, right) * spine.rotation;
        chest.rotation = Quaternion.AngleAxis(-degrees * .24f, right) * chest.rotation;
        // Keep the eyes on the road rather than tipping back with the shoulders.
        if (head) head.rotation = Quaternion.AngleAxis(degrees * .25f, right) * head.rotation;
    }

    // Draw each ankle in towards its hip and tone down the back kick, bending the
    // leg to suit. The clip is a sprint, which reaches much farther than a jog.
    void ShortenStride(float aim, float stride, float blend)
    {
        if (blend <= 0 || stride >= 1) return;
        Vector3 forward = Yaw(aim) * Vector3.forward;
        float standing = actor.position.y + .095f * scale;
        foreach (var foot in feet)
        {
            Vector3 ankle = foot.ankle.position, target = ankle;
            float reach = Vector3.Dot(ankle - foot.hip.position, forward);
            target -= forward * (reach * (1 - stride) * blend);
            // Lower a raised foot by half as much, so the heel does not fly up behind.
            target.y -= Mathf.Max(0, ankle.y - standing) * (1 - stride) * .5f * blend;
            Quaternion level = foot.ankle.rotation;
            Bend(foot.hip, foot.knee, foot.ankle, target,
                foot.knee.position - (foot.hip.position + ankle) * .5f);
            foot.ankle.rotation = level;
        }
    }

    // Draw each hand in towards where it would ride on an easy jog, low by the ribs,
    // so the swing is smaller and the fists stay clear of the face.
    void CalmArms(float aim, float swing, float blend)
    {
        if (blend <= 0 || swing >= 1) return;
        Vector3 forward = Yaw(aim) * Vector3.forward;
        for (int i = 0; i < 2; i++)
        {
            Transform arm = i == 0 ? leftArm : rightArm, elbow = i == 0 ? leftElbow : rightElbow;
            Transform wrist = i == 0 ? leftWrist : rightWrist;
            Vector3 shoulder = arm.position, hand = wrist.position;
            float length = Vector3.Distance(shoulder, elbow.position) + Vector3.Distance(elbow.position, hand);
            Vector3 rest = shoulder + (Vector3.down * .62f + forward * .12f) * length;
            // Only the fore-and-aft and up-and-down travel shrinks, not the width.
            Vector3 travel = hand - rest;
            Vector3 along = forward * Vector3.Dot(travel, forward) + Vector3.up * travel.y;
            Vector3 target = hand - along * ((1 - swing) * blend);
            Quaternion held = wrist.rotation;
            Vector3 middle = (shoulder + hand) * .5f;
            Bend(arm, elbow, wrist, target, elbow.position - middle);
            wrist.rotation = held;
        }
    }

    // Scale only the forward/backward arc, preserving the clip’s elbow and wrist rotations.
    internal void ScaleWalkSwing(float facing, float reduction)
    {
        if (reduction <= 0f) return;
        Vector3 right = Yaw(facing) * Vector3.right;
        for (int i = 0; i < 2; i++)
        {
            Transform shoulder = i == 0 ? leftArm : rightArm;
            Transform wrist = i == 0 ? leftWrist : rightWrist;
            Vector3 arc = Vector3.ProjectOnPlane(wrist.position - shoulder.position, right);
            float pitch = Vector3.SignedAngle(arc, Vector3.down, right);
            shoulder.rotation = Quaternion.AngleAxis(pitch * reduction, right) * shoulder.rotation;
        }
    }

    // Tuck the elbows while leaving room between the hands and hips.
    internal void TuckElbows(float aim, float degrees)
    {
        if (degrees <= 0) return;
        Vector3 forward = Yaw(aim) * Vector3.forward;
        for (int i = 0; i < 2; i++)
        {
            float inward = i == 0 ? degrees : -degrees;
            Transform arm = i == 0 ? leftArm : rightArm, elbow = i == 0 ? leftElbow : rightElbow;
            arm.rotation = Quaternion.AngleAxis(inward, forward) * arm.rotation;
            elbow.rotation = Quaternion.AngleAxis(-inward * .7f, forward) * elbow.rotation;
        }
    }

    internal float HipRaise { get; set; }
    internal float KneeOpen { get; set; }
    internal float BodySwing { get; set; }
    float runLift;

    // -1 with the right foot fully ahead, 1 with the left.
    float Stride(float aim) => Mathf.Clamp(
        Vector3.Dot(feet[0].ankle.position - feet[1].ankle.position, Yaw(aim) * Vector3.forward) / (.6f * scale), -1, 1);

    // Carry the hips higher and open the free knee. The foot on the ground stays put,
    // and the hips only rise as far as its leg can still reach.
    void StraightenLegs(float blend)
    {
        if (blend <= 0) { runLift = 0; return; }
        float standing = actor.position.y + .095f * scale, lift = HipRaise * scale;
        foreach (var foot in feet)
        {
            Vector3 hip = foot.hip.position, ankle = foot.ankle.position;
            float length = Vector3.Distance(hip, foot.knee.position) + Vector3.Distance(foot.knee.position, ankle);
            Vector3 flat = Vector3.ProjectOnPlane(ankle - hip, Vector3.up);
            float highest = Mathf.Sqrt(Mathf.Max(0, length * length * .97f - flat.sqrMagnitude));
            float planted = 1 - Mathf.Clamp01((ankle.y - standing) / (.14f * scale));
            float room = Mathf.Max(0, highest - (hip.y - ankle.y));
            lift = Mathf.Min(lift, Mathf.Lerp(HipRaise * scale, room, planted));
        }
        runLift = Mathf.Lerp(runLift, lift, 1 - Mathf.Exp(-25 * Time.deltaTime));
        Vector3 left = feet[0].ankle.position, right = feet[1].ankle.position;
        pelvis.position += Vector3.up * (runLift * blend);
        for (int i = 0; i < 2; i++)
        {
            var foot = feet[i];
            Vector3 hip = foot.hip.position, ankle = i == 0 ? left : right, now = foot.ankle.position;
            float length = Vector3.Distance(hip, foot.knee.position) + Vector3.Distance(foot.knee.position, now);
            float raised = Mathf.Clamp01((ankle.y - standing) / (.22f * scale));
            Vector3 reach = (ankle - hip) * (1 + KneeOpen * raised * blend);
            Vector3 target = hip + Vector3.ClampMagnitude(reach, length * .985f);
            target.y = Mathf.Max(target.y, Mathf.Min(ankle.y, standing));
            Quaternion level = foot.ankle.rotation;
            Bend(foot.hip, foot.knee, foot.ankle, target, foot.knee.position - (hip + now) * .5f);
            foot.ankle.rotation = level;
        }
    }

    internal float FootHang { get; set; }
    internal float RunPhase { get; set; }
    internal float SwingTime { get; set; }
    internal bool Reshape { get; set; }
    // How fast the run clip should play just now. Below one while a leg swings forward.
    internal float ClipSpeed { get; private set; } = 1;

    // One run cycle of each foot as the clip plays it, seen from its hip. It is learnt
    // as he runs, so any clip can be retimed without sampling it ahead of time.
    const int Slices = 32;
    readonly Vector3[,] swingPath = new Vector3[2, Slices];
    readonly Quaternion[,] swingTurn = new Quaternion[2, Slices];
    readonly Vector3[,] swingKnee = new Vector3[2, Slices];
    readonly bool[,] learnt = new bool[2, Slices];
    readonly float[] landing = { -1, -1 };

    // Each leg runs on its own clock. The last stretch before a landing is uneven, so
    // the foot gets out in front early and comes down slowly, and the forward swing is
    // given extra time. The stride gets longer by that much: nothing else is hurried,
    // and a standing foot moves at the clip's own speed, so it does not skate.
    const float Window = .34f;
    const int Steps = 64;

    void RetimeFeet(float aim, float blend)
    {
        ClipSpeed = 1;
        if (blend <= 0 || FootHang <= 0) return;
        // The path is only learnt at a full run; the retiming fades in on the way there.
        bool full = blend >= .999f;
        float weight = Mathf.InverseLerp(.4f, 1, blend);
        float phase = Mathf.Repeat(RunPhase, 1);
        Quaternion facing = Yaw(aim), local = Quaternion.Inverse(facing);
        for (int i = 0; i < 2; i++)
        {
            var foot = feet[i];
            Vector3 hip = foot.hip.position, ankle = foot.ankle.position;
            if (full)
            {
                int slot = (int)(phase * Slices) % Slices;
                Vector3 seen = local * (ankle - hip);
                swingPath[i, slot] = learnt[i, slot] ? Vector3.Lerp(swingPath[i, slot], seen, .3f) : seen;
                swingTurn[i, slot] = local * foot.ankle.rotation;
                swingKnee[i, slot] = local * (foot.knee.position - (hip + ankle) * .5f);
                if (!learnt[i, slot])
                {
                    learnt[i, slot] = true;
                    landing[i] = FindLanding(i);
                }
            }
            if (landing[i] < 0) continue;

            // How long this leg's stride now takes, and how far through it the leg is.
            float total = 0;
            for (int n = 0; n < Steps; n++) total += StretchAt((n + .5f) / Steps) / Steps;
            float left = Mathf.Repeat(phase - landing[i], 1) * total, since = 0;
            for (int n = 0; n < Steps; n++)
            {
                float cost = StretchAt((n + .5f) / Steps) / Steps;
                if (left <= cost) { since += left / cost / Steps; break; }
                left -= cost; since += 1f / Steps;
            }
            ClipSpeed = Mathf.Lerp(1, 1 / total, weight);

            float until = since - 1;
            float warped = since;
            if (until > -Window) warped += FootHang * Window * Mathf.Sin(Mathf.PI * (until + Window) / Window);
            float at = Mathf.Repeat(landing[i] + warped, 1) * Slices - .5f;
            int a = (Mathf.FloorToInt(at) + Slices) % Slices, b = (a + 1) % Slices;
            float between = at - Mathf.Floor(at);
            Vector3 target = hip + facing * Vector3.Lerp(swingPath[i, a], swingPath[i, b], between);
            Vector3 bend = facing * (Vector3.Lerp(swingKnee[i, a], swingKnee[i, b], between) + Vector3.forward * .02f);
            Quaternion level = foot.ankle.rotation;
            Bend(foot.hip, foot.knee, foot.ankle, Vector3.Lerp(ankle, target, weight), bend);
            foot.ankle.rotation = Quaternion.Slerp(level, facing * Quaternion.Slerp(swingTurn[i, a], swingTurn[i, b], between), weight);
        }
    }

    // How much longer than in the clip the moment this far after a landing should last:
    // more than one only where the foot would otherwise be rushed forward.
    float StretchAt(float since)
    {
        float until = since - 1;
        if (until <= -Window) return 1;
        return 1 + SwingTime * Mathf.Max(0, FootHang * Mathf.PI * Mathf.Cos(Mathf.PI * (until + Window) / Window));
    }
    // The moment the foot first meets the ground after reaching farthest forward.
    float FindLanding(int i)
    {
        int ahead = 0;
        float lowest = float.PositiveInfinity;
        for (int s = 0; s < Slices; s++)
        {
            if (!learnt[i, s]) return -1;
            if (swingPath[i, s].z > swingPath[i, ahead].z) ahead = s;
            lowest = Mathf.Min(lowest, swingPath[i, s].y);
        }
        for (int k = 0; k < Slices; k++)
        {
            int s = (ahead + k) % Slices;
            if (swingPath[i, s].y < lowest + .05f * scale) return (s + .5f) / Slices;
        }
        return -1;
    }

    internal float EarlyReach { get; set; }
    readonly float[] footReach = new float[2], swinging = new float[2];

    // Push a foot that is on its way forward further along its path. The push is nothing
    // at either end of the stride, so where it starts and where it lands are unchanged.
    void ReachEarly(float aim, float stride, float blend)
    {
        if (blend <= 0 || EarlyReach <= 0) return;
        Vector3 forward = Yaw(aim) * Vector3.forward;
        // The clip's feet travel about twice as far behind the hip as in front of it.
        float front = .28f * scale * stride, back = -.55f * scale * stride;
        float middle = (front + back) * .5f, half = (front - back) * .5f;
        for (int i = 0; i < 2; i++)
        {
            var foot = feet[i];
            Vector3 ankle = foot.ankle.position;
            float reach = Vector3.Dot(ankle - foot.hip.position, forward);
            // Only the swing moves forward under the hip; a planted foot travels back.
            float ahead = reach > footReach[i] ? 1 : 0;
            swinging[i] = Mathf.Lerp(swinging[i], ahead, 1 - Mathf.Exp(-30 * Time.deltaTime));
            footReach[i] = reach;
            float along = Mathf.Clamp((reach - middle) / half, -1, 1);
            float push = EarlyReach * half * (1 - along * along) * swinging[i] * blend;
            if (push <= 0) continue;
            Quaternion level = foot.ankle.rotation;
            Bend(foot.hip, foot.knee, foot.ankle, ankle + forward * push,
                foot.knee.position - (foot.hip.position + ankle) * .5f);
            foot.ankle.rotation = level;
        }
    }

    internal float HeadBack { get; set; }

    // Tip the neck back and the head forward by the same amount: the head slides
    // in over the shoulders while the eyes stay where they were.
    void DrawHeadBack(float aim, float blend)
    {
        float degrees = HeadBack * blend;
        if (degrees <= 0 || !neck || !head) return;
        Vector3 right = Yaw(aim) * Vector3.right;
        Quaternion gaze = head.rotation;
        neck.rotation = Quaternion.AngleAxis(-degrees, right) * neck.rotation;
        head.rotation = gaze;
    }

    internal float TwistCalm { get; set; }

    // Turn the shoulders part of the way back to face the road, leaving the head where it was.
    void CalmTwist(float aim, float blend)
    {
        float amount = TwistCalm * blend;
        if (amount <= 0) return;
        Vector3 across = Vector3.ProjectOnPlane(rightArm.position - leftArm.position, Vector3.up);
        float back = -Vector3.SignedAngle(Yaw(aim) * Vector3.right, across, Vector3.up) * amount;
        Quaternion gaze = head ? head.rotation : Quaternion.identity;
        spine.rotation = Yaw(back * .5f) * spine.rotation;
        chest.rotation = Yaw(back * .5f) * chest.rotation;
        if (head) head.rotation = gaze;
    }

    // Shoulders wind against the legs, with a little roll over the planted foot
    // and a nod at each landing. The head stays facing the road.
    void SwingBody(float aim, float step, float blend)
    {
        float amount = BodySwing * blend;
        if (amount <= 0) return;
        Vector3 forward = Yaw(aim) * Vector3.forward, right = Yaw(aim) * Vector3.right;
        float twist = -step * amount;
        float roll = step * amount * .2f;
        float nod = (1 - Mathf.Abs(step)) * amount * .45f;
        spine.rotation = Yaw(twist * .4f) * Quaternion.AngleAxis(roll, forward)
            * Quaternion.AngleAxis(nod * .5f, right) * spine.rotation;
        chest.rotation = Yaw(twist * .8f) * Quaternion.AngleAxis(nod * .5f, right) * chest.rotation;
        if (head) head.rotation = Yaw(-twist) * Quaternion.AngleAxis(-roll, forward)
            * Quaternion.AngleAxis(-nod * .7f, right) * head.rotation;
    }

    internal float ArmOpen { get; set; }

    // Unfold each forearm part of the way towards the line of the upper arm.
    void OpenElbows(float blend)
    {
        float amount = ArmOpen * blend;
        if (amount <= 0) return;
        for (int i = 0; i < 2; i++)
        {
            Transform arm = i == 0 ? leftArm : rightArm, elbow = i == 0 ? leftElbow : rightElbow;
            Transform wrist = i == 0 ? leftWrist : rightWrist;
            Quaternion straight = Quaternion.FromToRotation(wrist.position - elbow.position, elbow.position - arm.position);
            elbow.rotation = Quaternion.Slerp(Quaternion.identity, straight, amount) * elbow.rotation;
        }
    }

    Vector3 hipShift, shiftRate;
    float steadyHeight, heightRate, waistLift, waistRate;
    float dropRate, swayRate, stepRise, riseRate;

    public void Pose(float aim, float threshold, bool grounded, Vector3 velocity, float walkSpeed, float runSpeed, float immersion, float duck, bool running = false, bool freeLook = false)
    {
        float dt = Time.deltaTime;
        float speed = velocity.magnitude;
        bool moving = speed > 0.08f;
        // Blend the gait using actual ground speed so blocked movement settles.
        gait = Mathf.Lerp(gait, Mathf.InverseLerp(walkSpeed, runSpeed, speed),
            1f - Mathf.Exp(-14f * dt));
        // Slow steps are also shorter ones, and so are sideways ones.
        float along = moving ? Mathf.Abs(Vector3.Dot(velocity / speed, Yaw(stance) * Vector3.forward)) : 1f;
        float stride = Mathf.Lerp(Mathf.Lerp(0.5f, 0.76f, speed / walkSpeed), 0.98f, gait) * Mathf.Lerp(0.62f, 1f, along) * scale;
        float refine = Refined && moving ? 1f - gait : 0f;
        stride *= 1f + (.11f - .17f * along) * refine;
        float cadence = Mathf.Clamp(stride / Mathf.Max(speed, 0.1f), 0.19f, 0.46f + 0.13f * immersion);
        // Filter contact jitter before extrapolating the next footfall.
        stepVelocity = planted && moving ? Vector3.Lerp(stepVelocity, velocity, 1f - Mathf.Exp(-22f * dt)) : velocity;
        Vector3 across = Yaw(stance) * Vector3.right;

        float sideFraction = moving ? Mathf.Abs(Vector3.Dot(velocity / speed, across)) : 0f;
        float strafe = StopPhase > 0 ? 0 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .78f, sideFraction));

        float yawError = Mathf.DeltaAngle(stance, aim);
        bool startPivot = !turning && Mathf.Abs(yawError) > threshold;
        if (startPivot) turning = true;
        // Let the player glance around mid-stride just as when standing.
        // Once a pivot begins, follow the aim until the feet catch up.
        if (turning || (moving && !freeLook)) goal = aim;
        else if (moving && freeLook && speed > .18f)
        {
            // A glance should not redirect the stride. When walking into the gaze,
            // let the feet settle onto the travel line even inside the idle dead zone.
            float travelYaw = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
            float difference = Mathf.Abs(Mathf.DeltaAngle(aim, travelYaw));
            float align = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 23f, difference));
            goal = Mathf.LerpAngle(goal, travelYaw, align * (1f - Mathf.Exp(-14f * dt)));
        }
        float pivot = Mathf.InverseLerp(8f, 55f, Mathf.Abs(Mathf.DeltaAngle(stance, goal)));
        float turnRate = running ? 720f : 280f;
        cadence = Mathf.Lerp(moving ? cadence : 0.18f, 0.145f, pivot);
        if (StopPhase <= 0) secondStopStep = false;
        if (swing < 0 && !moving && startPivot)
            next = yawError > 0f ? 1 : 0;
        stance = Mathf.MoveTowardsAngle(stance, goal, turnRate * dt);
        if (Mathf.Abs(Mathf.DeltaAngle(stance, aim)) < 1f) turning = false;
        float twist = Mathf.Clamp(Mathf.DeltaAngle(stance, aim), -threshold, threshold);
        pelvis.rotation = Yaw(stance - actor.eulerAngles.y) * pelvis.rotation;
        spine.rotation = Quaternion.AngleAxis(duck * 15f, Yaw(aim) * Vector3.right)
                       * Yaw(twist) * spine.rotation;

        if (!grounded)
        {
            planted = false;
            swing = -1;
            steadyHeight = heightRate = waistLift = waistRate = 0f;
            hipShift = shiftRate = Vector3.zero;
            dropRate = swayRate = stepRise = riseRate = 0f;
            drop = sway = armPhase = elbowPhase = motion = 0;
            lean = Vector3.zero;
            return;
        }
        if (!planted)
        {
            steadyHeight = heightRate = waistLift = waistRate = 0f;
            foreach (var f in feet)
                Target(f, stance, Vector3.zero, out f.point, out f.rotation);
            planted = true;
        }

        if (swing < 0)
        {
            for (int j = 0; j < 2; j++)
            {
                int index = (next + j) % 2;
                Foot f = feet[index];
                float landing = Mathf.MoveTowardsAngle(stance, goal, 65f);
                Target(f, landing, Vector3.zero, out var home, out var rot);
                if (StopPhase <= 0 && !moving && Vector3.Distance(home, f.point) < 0.055f * scale &&
                    Quaternion.Angle(f.rotation, rot) < 14f) continue;
                swing = index;
                next = 1 - index;
                f.start = f.point;
                f.startRotation = f.rotation;
                f.time = 0;
                f.duration = cadence;
                break;
            }
        }

        float lift = 0, stepPhase = 0;
        if (swing >= 0)
        {
            Foot f = feet[swing];
            // Keep phase continuous while accelerating or braking mid-step.
            float phase = f.time / f.duration;
            f.duration = Mathf.MoveTowards(f.duration, cadence, dt * 1.25f);
            // Finish the swing early if a turn pulls the support hip away from its foot.
            Foot support = feet[1 - swing];
            Vector3 offset = Vector3.ProjectOnPlane(support.hip.position - support.point, Vector3.up);
            float extension = Mathf.InverseLerp(Mathf.Lerp(0.39f, 0.56f, gait), Mathf.Lerp(0.51f, 0.7f, gait),
                offset.magnitude / scale);
            float tension = Mathf.InverseLerp(38f, 74f,
                Quaternion.Angle(support.rotation, Yaw(stance) * support.bind));
            float hurry = Refined && moving ? Mathf.Lerp(.45f, 1f, gait) : 1f;
            // After a reversal both feet can be trailing. Shorten just the recovery
            // step so the planted leg can lift before the knee straightens fully.
            float recovery = 0f;
            float recoveryWeight = StopPhase <= 0f && moving ? Mathf.Max(strafe, 1f - gait) : strafe;
            if (recoveryWeight > 0f)
            {
                float trailing = Vector3.Dot(offset, velocity / speed);
                float predicted = trailing + speed * f.duration * (1f - phase);
                float urgency = Mathf.InverseLerp(.45f, .77f, predicted / scale);
                recovery = recoveryWeight * Mathf.SmoothStep(0f, 1f, urgency);
            }
            f.time = phase * f.duration + dt * (1f + Mathf.Max(recovery, Mathf.Max(extension, tension) * hurry));
            float t = Mathf.Clamp01(f.time / f.duration);
            // A quick braking step followed by a shorter gathering step.
            if (StopPhase > 0)
            {
                t = secondStopStep ? Mathf.InverseLerp(.42f, 1f, StopPhase) : Mathf.Clamp01(StopPhase / .42f);
                f.time = t * f.duration;
                if (t >= 1) secondStopStep = true;
            }
            stepPhase = t;
            float blend = Mathf.SmoothStep(0, 1, t);
            float remaining = Mathf.Max(0, f.duration - f.time);
            float landing = Mathf.MoveTowardsAngle(stance, goal, remaining * turnRate);
            float leadTime = remaining / (1f + recovery);
            Vector3 lead = Vector3.ClampMagnitude(stepVelocity * (leadTime + Mathf.Lerp(0.5f, 0.24f, pivot) * cadence), stride * 1.5f);
            if (StopPhase > 0) lead = StopLead;
            else lead = Vector3.ClampMagnitude(lead, speed * remaining + (.26f + .065f * refine * along) * scale);
            Vector3 outward = Yaw(landing) * Vector3.right * Mathf.Sign(f.home.x);
            lead -= outward * (.028f * scale * refine);
            Vector3 lane = Vector3.zero;
            if (strafe > 0f)
            {
                // Keep the left foot ahead and the right behind even when reversing sideways.
                // On diagonals, separate the tracks perpendicular to the direction of travel.
                Vector3 travel = velocity / speed;
                Vector3 stagger = -Mathf.Sign(f.home.x) * (Yaw(landing) * Vector3.forward);
                Vector3 diagonal = Vector3.ProjectOnPlane(outward, travel).normalized;
                float diagonalWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, .55f, along));
                // Keep the crossing arc continuous as the diagonal switches sides.
                // Normalizing a near-cancelling blend used to whip the ankle across the body.
                lane = Vector3.Lerp(stagger, diagonal, diagonalWeight)
                    + outward * (diagonalWeight * (1f - diagonalWeight));
                // Predict from the moving body so a late footfall cannot drag the next one back.
                Vector3 track = Vector3.Lerp(outward * .10f, Vector3.zero, diagonalWeight) + lane * .13f;
                Vector3 advance = Vector3.Lerp(stepVelocity, velocity, .65f) *
                    (remaining / (1f + recovery) + Mathf.Min(.5f * cadence, .15f));
                lead = Vector3.Lerp(lead, advance + track * scale - outward * Mathf.Abs(f.home.x), strafe);
            }
            Target(f, landing, lead, out var end, out var endRotation);
            // Commit to the landing late in the swing to prevent last-frame sliding.
            float tracking = phase <= 0f ? 1f : (1f - Mathf.Exp(-32f * dt)) *
                (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, t)));
            if (strafe > 0f && Vector3.Dot(f.end - actor.position, velocity) < 0f)
            {
                float retarget = (1f - Mathf.Exp(-42f * dt)) *
                    (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.72f, 1f, t)));
                tracking = Mathf.Max(tracking, strafe * retarget);
            }
            f.end = Vector3.Lerp(f.end, end, tracking);
            f.endRotation = Quaternion.Slerp(f.endRotation, endRotation, tracking);
            // An abrupt stop or reversal can leave the predicted landing too far away.
            // Retarget only the airborne foot, leaving the planted foot fixed in world space.
            Vector3 anchor = actor.position + Yaw(landing) * f.home;
            Vector3 error = Vector3.ProjectOnPlane(f.end - anchor, Vector3.up);
            float maxLead = remaining * speed + Mathf.Lerp(Mathf.Lerp(0.36f, 0.54f, gait), 0.24f, pivot) * scale;
            if (error.magnitude > maxLead)
            {
                Target(f, landing, error.normalized * maxLead, out var closer, out var closerRotation);
                f.end = Vector3.MoveTowards(f.end, closer, dt * 3f);
                f.endRotation = Quaternion.RotateTowards(f.endRotation, closerRotation, dt * 360f);
            }
            float arc = 4f * t * (1f - t);
            lift = arc * arc;
            // The foot comes up early, tucked behind, then skims forward to the heel strike.
            float early = Mathf.Pow(t, .78f);
            float rise = 4f * early * (1f - early);
            float height = moving ? Mathf.Lerp(0.07f, 0.25f, gait) + 0.09f * immersion : 0.075f;
            // The heel kicks up behind, so the swinging knee folds as a walking one does.
            if (Refined && moving) height += .025f * (1f - gait);
            height *= 1f - .4f * strafe;
            if (StopPhase > 0) height = Mathf.Lerp(.115f, .055f, StopPhase);
            f.point = Vector3.Lerp(f.start, f.end, blend) + Vector3.up * (rise * rise * scale * height);
            Vector3 desiredLane = Vector3.Lerp(outward, lane, strafe);
            passingLane = phase <= 0f ? desiredLane : Vector3.Lerp(
                passingLane, desiredLane, 1f - Mathf.Exp(-15f * dt));
            float clearance = Vector3.Dot(f.point - support.point, passingLane);
            float extra = Mathf.Clamp(.245f * scale - clearance, 0f, .23f * scale);
            f.point += passingLane * (extra * lift);
            f.rotation = Quaternion.Slerp(f.startRotation, f.endRotation, blend);
        }
        for (int i = 0; i < 2; i++) RollFoot(feet[i], i == swing, stepPhase, stepVelocity, walkSpeed, moving, dt);

        UpperBody(stance + twist, velocity, walkSpeed, stepPhase, dt);
        // Left foot strikes at StrikePhase in the clip, the right half a cycle later.
        if (swing >= 0) WalkPhase = Mathf.Repeat(StrikePhase + (swing == 0 ? -.5f : 0f) + .5f * stepPhase, 1f);
        if (stepPhase >= 1f)
        {
            // Small shuffles while standing or turning on the spot stay quiet.
            if (moving || StopPhase > 0) Landed?.Invoke(feet[swing].point);
            swing = -1;
        }

        // Transfer weight toward the planted foot and rise through mid-stride.
        float lateral = (swing == 0 ? 1f : -1f) * lift * Mathf.Lerp(0.045f, 0.022f, gait) * (Refined ? HipSway : 1f);
        if (dt > 0f) sway = Mathf.SmoothDamp(sway, lateral, ref swayRate, .085f, Mathf.Infinity, dt);
        pelvis.position += Yaw(stance) * Vector3.right * (sway * scale);
        // Lead each step with its hip, and let that hip sink while its leg swings.
        float tilt = sway * Mathf.Lerp(85f, 150f, gait);
        Quaternion hips = Quaternion.AngleAxis(tilt, Yaw(stance) * Vector3.forward)
            * Yaw(-armPhase * Mathf.Lerp(6f, 9f, gait));
        pelvis.rotation = hips * pelvis.rotation;
        spine.rotation = Quaternion.Inverse(hips) * spine.rotation;
        // Shift weight toward an overextended foot during a change of direction.
        // Opposing pulls cancel when the feet are already balanced around the hips.
        Vector3 balance = Vector3.zero;
        float weightShift = Mathf.Max(strafe, refine * .55f);
        if (weightShift > 0f)
        {
            foreach (Foot foot in feet)
            {
                Vector3 pull = Vector3.ProjectOnPlane(foot.ankleAt - foot.hip.position, Vector3.up);
                balance += pull - Vector3.ClampMagnitude(pull, .34f * scale);
            }
            balance = Vector3.ClampMagnitude(balance, .095f * scale) * weightShift;
        }
        if (dt > 0f) hipShift = Vector3.SmoothDamp(hipShift, balance, ref shiftRate,
            .095f, .7f * scale, dt);
        pelvis.position += hipShift;
        float desired = (moving ? Mathf.Lerp(Refined ? 0.026f : 0.045f, 0.1f, gait) : 0.025f) * scale;
        foreach (Foot f in feet)
        {
            float reach = Vector3.Distance(f.hip.position, f.knee.position)
                        + Vector3.Distance(f.knee.position, f.ankle.position);
            // Reserve knee flexion so the solver never flicks through full extension.
            reach -= .022f * scale;
            Vector3 delta = f.hip.position - f.ankleAt;
            float planar = delta.x * delta.x + delta.z * delta.z;
            desired = Mathf.Max(desired, delta.y - Mathf.Sqrt(Mathf.Max(0, reach * reach - planar)));
        }
        desired = Mathf.Max(desired, duck * .27f * scale);
        // Filter the rise itself so a reversal through zero speed cannot pop the hips up.
        float bob = lift * Mathf.Lerp(.015f, .055f, gait) * scale * (1f - .5f * strafe);
        if (dt > 0f) stepRise = Mathf.SmoothDamp(stepRise, bob, ref riseRate, .065f, Mathf.Infinity, dt);
        float floorDrop = Mathf.Min(desired, (.24f + duck * .05f) * scale);
        // Ease the whole weight transfer, including the rise after toe-off.
        // Leave a small knee reserve instead of snapping to each new reach limit.
        if (dt > 0f)
            drop = Mathf.SmoothDamp(drop, floorDrop + stepRise, ref dropRate, .135f, .7f * scale, dt);
        drop = Mathf.Max(drop, floorDrop + stepRise - .032f * scale);
        pelvis.position -= Vector3.up * (drop - stepRise);
        if (dt > 0f)
        {
            // Keep the visual hips at a steady height relative to the character root.
            // A little extra knee bend absorbs the stride while foot targets stay planted.
            float height = pelvis.position.y - actor.position.y;
            if (steadyHeight == 0f) steadyHeight = height;
            float cushion = Mathf.Clamp01(speed / walkSpeed) * (1f - gait);
            float target = height - .018f * scale * cushion;
            steadyHeight = Mathf.SmoothDamp(steadyHeight, target, ref heightRate, .19f, .45f * scale, dt);
            float maxHeight = height + drop - stepRise - floorDrop + .04f * scale;
            if (steadyHeight > maxHeight)
            {
                waistLift = Mathf.Min(.032f * scale, waistLift + steadyHeight - maxHeight);
                steadyHeight = maxHeight;
                heightRate = Mathf.Min(0f, heightRate);
            }
            pelvis.position += Vector3.up * (steadyHeight - height);
            // Absorb a short reach correction at the waist instead of passing the
            // entire dip and weight shift on to the chest, hands and head.
            waistLift = Mathf.SmoothDamp(waistLift, 0f, ref waistRate, .115f, Mathf.Infinity, dt);
            spine.position += Vector3.up * waistLift - hipShift * .55f;
        }
        foreach (Foot f in feet)
        {
            Vector3 toe = (f.rotation * Quaternion.Inverse(f.bind)) * Vector3.forward;
            Vector3 kneeDirection = Vector3.Slerp(Yaw(stance) * Vector3.forward,
                Vector3.ProjectOnPlane(toe, Vector3.up).normalized, 0.35f);
            kneeDirection += across * (Mathf.Sign(f.home.x) * .09f * strafe);
            Bend(f.hip, f.knee, f.ankle, f.ankleAt, kneeDirection);
            f.ankle.rotation = f.rolled;
            if (!f.toes) continue;
            // The ball of the foot stays on the ground while the heel peels away.
            f.toes.localRotation = f.toesRest;
            float bend = Mathf.Max(0, f.pitch) * (f == Swinging ? 1f - Mathf.SmoothStep(0, 1, stepPhase * 2.5f) : 1f);
            if (bend > 0) f.toes.rotation = Quaternion.AngleAxis(-bend, Vector3.Cross(Vector3.up, toe)) * f.toes.rotation;
        }
    }

    Foot Swinging => swing >= 0 ? feet[swing] : null;

    // Heel strike, flat stance, then push off over the ball of the foot.
    // Backward steps run the same roll the other way round and sideways steps stay flat.
    void RollFoot(Foot f, bool swinging, float t, Vector3 velocity, float walkSpeed, bool moving, float dt)
    {
        Vector3 toe = f.rotation * Quaternion.Inverse(f.bind) * Vector3.forward;
        Vector3 up = f.rotation * Quaternion.Inverse(f.bind) * Vector3.up;
        float strike = Mathf.Lerp(19f, 9f, gait), push = Mathf.Lerp(Refined ? 36f : 27f, 32f, gait);
        float target = 0;
        if (moving && swing >= 0)
        {
            target = swinging
                ? t < .22f ? Mathf.Lerp(push, push * 1.15f, Mathf.SmoothStep(0, 1, t / .22f))
                    : Mathf.Lerp(push * 1.15f, -strike, Mathf.SmoothStep(0, 1, (t - .22f) / .68f))
                : Mathf.Lerp(-strike, 0, Mathf.SmoothStep(0, 1, t / .24f))
                    + push * Mathf.SmoothStep(0, 1, (t - .42f) / .58f);
            target *= Mathf.Clamp(Vector3.Dot(velocity, toe) / walkSpeed, -.55f, 1f);
        }
        f.pitch = Mathf.Lerp(f.pitch, target, 1f - Mathf.Exp(-(moving ? 45f : 16f) * dt));
        Quaternion roll = Quaternion.AngleAxis(f.pitch, Vector3.Cross(up, toe));
        // Turn around whichever end is touching the ground.
        Vector3 pivot = f.pitch > 0 ? toe * (.131f * scale) - up * (.068f * scale)
            : toe * (-.06f * scale) - up * (.093f * scale);
        f.ankleAt = f.point + pivot - roll * pivot;
        f.rolled = roll * f.rotation;
    }

    // Law of cosines with a forward knee pole and a small bend at full extension.
    // Each moving limb passes its planted partner by two rungs. The clock is
    // distance along the ladder so releasing W/S holds the exact same pose.
    static float Contact(float step, int side, out float arc)
    {
        float start = Mathf.Floor((step - side) * .5f) * 2f + side;
        float phase = Mathf.Clamp01(step - start);
        arc = Mathf.Sin(phase * Mathf.PI);
        return start + 2f * Mathf.SmoothStep(0f, 1f, phase);
    }

    public void Climb(TowerLadder ladder, float yaw, float step, float top, float weight)
    {
        planted = turning = false;
        swing = -1;
        drop = sway = gait = motion = 0;
        stance = goal = yaw;
        Vector3 forward = -ladder.Outward;
        Vector3 right = -ladder.Across;
        float shift = Mathf.Cos(step * Mathf.PI);
        pelvis.rotation = Yaw(yaw - actor.eulerAngles.y) * pelvis.rotation;
        pelvis.position += (right * (.036f * shift) - Vector3.up * (.085f + .07f * top)) * scale * weight;
        spine.rotation = Quaternion.AngleAxis((10f + 18f * top) * weight, right) * spine.rotation;
        chest.rotation = Quaternion.AngleAxis(6f * shift * weight, Vector3.up) * chest.rotation;

        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            Foot f = feet[i];
            float rung = Contact(step, i, out float arc);
            Vector3 ankle = ladder.World(TowerLadder.Center - side * .125f,
                ladder.Height(rung) + .105f + .055f * arc,
                ladder.Depth(rung) + .115f + .13f * arc);
            float plant = Mathf.InverseLerp(i == 1 ? .07f : .38f, i == 1 ? .6f : .97f, top);
            Vector3 deck = ladder.World(TowerLadder.Center - side * .135f,
                TowerLadder.Deck + .082f, i == 1 ? 1.02f : .77f);
            ankle = Vector3.Lerp(ankle, deck, Mathf.SmoothStep(0, 1, plant))
                + Vector3.up * (.19f * Mathf.Sin(Mathf.PI * plant));
            f.point = Vector3.Lerp(f.ankle.position, ankle, weight);
            f.rotation = Quaternion.Slerp(f.ankle.rotation, Yaw(yaw) * f.bind, weight);
            Solve(f, forward + right * (.42f * side));

            float grip = Contact(step, 1 - i, out float reach) + 3;
            Vector3 hand = ladder.World(TowerLadder.Center - side * .176f,
                ladder.Height(Mathf.Min(10, grip)) + .028f,
                ladder.Depth(Mathf.Min(10, grip)) + .045f + reach * .095f);
            // Above the last rung, transfer the hands to the two railing ends.
            float brace = ladder.HasDeck ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(10, 12, grip + top * 2)) : 0;
            hand = Vector3.Lerp(hand, ladder.World(TowerLadder.Center - side * .41f,
                4.55f + .17f * top, 1.18f), brace);
            Transform arm = i == 0 ? leftArm : rightArm;
            Transform elbow = i == 0 ? leftElbow : rightElbow;
            Transform wrist = i == 0 ? leftWrist : rightWrist;
            Bend(arm, elbow, wrist, Vector3.Lerp(wrist.position, hand, weight),
                -Vector3.up + side * right * .78f - forward * .55f);
        }
    }


    // The masked clip controls the weapon arm. Fade out carry IK during the swing.
    internal void WhistleHand(float yaw, bool left, float weight)
    {
        Transform wrist = left ? leftWrist : rightWrist;
        Transform index = left ? leftIndex : rightIndex;
        Transform pinky = left ? leftPinky : rightPinky;
        float side = left ? -1 : 1;
        var facing = head.rotation*headFrame;
        Vector3 forward = facing*Vector3.forward, right = facing*Vector3.right;
        head.rotation = Quaternion.AngleAxis(5*weight,right)*head.rotation;
        Vector3 mouth = head.position + (forward*.166f + (facing*Vector3.up)*.011f)*scale;
        Vector3 across = pinky.position-index.position;
        Vector3 along = (index.position+pinky.position)*.5f-wrist.position;
        Quaternion rest = wrist.rotation;
        Quaternion palm = Quaternion.Inverse(rest)*Quaternion.LookRotation(along,across);
        Vector3 reach = (Vector3.up*.55f-forward*.74f-right*(side*.46f)).normalized;
        Quaternion pose = Quaternion.LookRotation(reach,right*side)*Quaternion.Inverse(palm);
        Vector3 toTip = index.position-wrist.position+along.normalized*(.087f*scale)+across*.16f;
        Vector3 goal = mouth-pose*(Quaternion.Inverse(rest)*toTip);
        Vector3 target = Vector3.Lerp(wrist.position,goal,weight)
            + forward*(.11f*scale*Mathf.Sin(weight*Mathf.PI));
        Bend(left ? leftArm : rightArm,left ? leftElbow : rightElbow,wrist,
            target,right*(side*.58f)-Vector3.up-forward*.15f);
        wrist.rotation=Quaternion.Slerp(rest,pose,weight);
    }

    public void Wield(float yaw, float guard, float phase, Transform axe, bool mirrored, bool twoHanded)
    {
        float sign = mirrored ? -1f : 1f;
        Transform arm = mirrored ? leftArm : rightArm;
        Transform elbow = mirrored ? leftElbow : rightElbow;
        Transform wrist = mirrored ? leftWrist : rightWrist;
        Transform offArm = mirrored ? rightArm : leftArm;
        Transform offElbow = mirrored ? rightElbow : leftElbow;
        Transform offWrist = mirrored ? rightWrist : leftWrist;
        float wind = Mathf.SmoothStep(0, 1, phase / .32f);
        float cut = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, .65f, phase));
        float recover = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, 1, phase));
        float load = wind * (1f - cut);
        float follow = cut * (1f - recover);
        float punch = axe ? 0f : Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.23f, .9f, phase));
        float facing = Mathf.LerpAngle(stance, yaw, guard);
        Quaternion basis = Yaw(facing);
        Vector3 forward = basis * Vector3.forward;
        Vector3 right = basis * Vector3.right;
        float turn = axe ? 0f : 13f * load - 22f * punch;
        chest.rotation = Yaw(turn * sign) * chest.rotation;
        spine.rotation = Quaternion.AngleAxis((6f * guard + (axe ? 0f : 11f * follow)) * (1f - AttackWeight), right) * spine.rotation;

        if (twoHanded && axe)
        {
            // Drive both palm sockets from one rigid shaft, including while walking.
            float raise = Mathf.SmoothStep(0, 1, phase / .31f);
            float strike = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.31f, .56f, phase));
            float settle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.61f, 1f, phase));
            float pitch = Mathf.Lerp(43, 61, guard);
            float angle = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(pitch, 119, raise), -19, strike), pitch, settle);
            // Carry the head outboard, then bring it onto the strike line during windup.
            float tilt = Mathf.Lerp(Mathf.Lerp(.86f, .53f, guard), .16f, raise * (1f - settle));
            Vector3 head = (Quaternion.AngleAxis(-angle, right) * forward + right * (tilt * sign)).normalized;
            Vector3 center = (arm.position + offArm.position) * .5f;
            Vector3 idle = Vector3.Lerp(new Vector3(0,-.32f,.31f), new Vector3(.045f * sign,-.055f,.40f), guard);
            Vector3 offset = Vector3.Lerp(idle, new Vector3(.09f * sign,.27f,.32f), raise);
            offset = Vector3.Lerp(offset, new Vector3(0,-.25f,.46f), strike);
            Vector3 mid = center + basis * Vector3.Lerp(offset,idle,settle) * scale;
            Quaternion rot = Quaternion.LookRotation(-head, -right * sign);
            float size = axe.lossyScale.x;
            (Vector3 offset, Quaternion rotation) Grip(Transform palm, bool left, float distance)
            {
                Transform socket = left ? socketL : socketR;
                Vector3 across = left ? leftPinky.position - leftIndex.position : rightPinky.position - rightIndex.position;
                Vector3 reach = socket.position - palm.position;
                Quaternion frame = Quaternion.LookRotation(across, reach);
                Quaternion align = Quaternion.LookRotation(-head, forward + right * (left ? .8f : -.8f)) * Quaternion.Inverse(frame);
                Quaternion rotation = align * palm.rotation;
                return (head * (distance * size) - align * reach, rotation);
            }
            var main = Grip(wrist, mirrored, .116f);
            var assist = Grip(offWrist, !mirrored, -.116f);
            // Shift the rigid handle into the intersection of both arms' reach.
            void Limit(Transform upper, Transform lower, Transform palm, Vector3 delta)
            {
                float length = Vector3.Distance(upper.position, lower.position)
                    + Vector3.Distance(lower.position, palm.position) - .003f;
                Vector3 origin = upper.position - delta;
                mid = origin + Vector3.ClampMagnitude(mid - origin, length);
            }
            for (int pass = 0; pass < 2; pass++)
            {
                Limit(arm, elbow, wrist, main.offset);
                Limit(offArm, offElbow, offWrist, assist.offset);
            }
            Bend(arm, elbow, wrist, mid + main.offset, right * sign - Vector3.up);
            Bend(offArm, offElbow, offWrist, mid + assist.offset, -right * sign - Vector3.up);
            wrist.rotation = main.rotation;
            offWrist.rotation = assist.rotation;
            axe.SetPositionAndRotation(mid - rot * (new Vector3(-.021f,-.002f,.217f) * size), rot);
            return;
        }
        if (!axe && guard < .001f && phase == 0) return;
        Vector3 rest = new Vector3(.16f, -.4f, .21f - .07f * armPhase);
        Vector3 ready = new Vector3(.09f, -.04f, .37f);
        Vector3 hand = Vector3.Lerp(rest, ready, guard);
        if (!axe)
        {
            hand += new Vector3(.05f, .1f, -.18f) * load;
            hand = Vector3.Lerp(hand, new Vector3(-.08f, .04f, .68f), punch);
        }
        hand.x *= sign;
        float carry = axe ? 1f - AttackWeight : guard;
        if (carry > .0001f)
        {
            Vector3 target = arm.position + basis * (hand * scale);
            Quaternion clipArm = arm.localRotation, clipElbow = elbow.localRotation;
            Bend(arm, elbow, wrist, target, right * sign * .78f - Vector3.up - forward * .35f);
            arm.localRotation = Quaternion.Slerp(clipArm, arm.localRotation, carry);
            elbow.localRotation = Quaternion.Slerp(clipElbow, elbow.localRotation, carry);
        }
        if (!axe) return;
        // The shaft runs down local +Z and the cutting edge faces local +X.
        Quaternion restAngle = basis * Quaternion.AngleAxis(Mathf.Lerp(57f, 12f, guard), Vector3.right);
        Quaternion orientation = Quaternion.LookRotation(restAngle * Vector3.down, restAngle * Vector3.left);
        if (AttackWeight > 0)
        {
            // Derive the grip from the animated palm instead of a world-space swing arc.
            Transform index = mirrored ? leftIndex : rightIndex;
            Transform pinky = mirrored ? leftPinky : rightPinky;
            Vector3 shaft = (pinky.position - index.position).normalized;
            Vector3 edge = axe.parent.position - wrist.position;
            Vector3 normal = Vector3.Cross(shaft, edge);
            if (normal.sqrMagnitude > .000001f)
                orientation = Quaternion.Slerp(orientation, Quaternion.LookRotation(shaft, normal), AttackWeight);
        }

        Vector3 handle = new Vector3(-.021f, -.002f, .25f) * axe.lossyScale.x;
        axe.SetPositionAndRotation(axe.parent.position - orientation * handle, orientation);
    }



    public void Ride(VillageHorse horse,float weight,float pace)
    {
        var mount=horse.transform;
        var tack=horse.Tack;
        planted=false;
        swing=-1;
        drop=sway=0;
        stance=goal=mount.eulerAngles.y;
        var forward=mount.forward;
        float lean=horse.TurnLean*weight;
        var roll=Quaternion.AngleAxis(lean,forward);
        var right=roll*mount.right;
        var up=roll*Vector3.up;
        pelvis.rotation=roll*Yaw(stance-actor.eulerAngles.y)*pelvis.rotation;
        Vector3 seat=actor.position;
        pelvis.position=Vector3.Lerp(pelvis.position,seat+up*.105f,weight);
        float speed=Mathf.Clamp01(pace);
        spine.rotation=Quaternion.AngleAxis(lean*.45f,forward)
            *Quaternion.AngleAxis((9+speed*24)*weight,right)*spine.rotation;
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            var f=feet[i];
            Vector3 ankle=seat+side*.315f*right+forward*.094f-up*.48f;
            f.point=Vector3.Lerp(f.ankle.position,ankle,weight);
            f.rotation=Quaternion.Slerp(f.ankle.rotation,roll*Yaw(stance+side*12)*f.bind,weight);
            Solve(f,forward+right*side*.75f);
            Transform wrist=i==0?leftWrist:rightWrist;
            // Shorten both reins at speed, then draw only the inside hand back.
            float pull=tack.InsidePull(side);
            Vector3 reins=seat+forward*(.35f-.065f*speed-.075f*pull)
                +up*(.214f+.018f*speed+.021f*pull)
                +side*right*(.145f+.032f*pull)+tack.Sway(i);
            Bend(i==0?leftArm:rightArm,i==0?leftElbow:rightElbow,wrist,
                Vector3.Lerp(wrist.position,reins,weight),-up+side*right*.7f-forward*.45f);
        }
        float grip=Mathf.SmoothStep(0,1,(weight-.6f)/.4f);
        HoldReins(grip);
        tack.Ride(this,grip);
    }

    public void Sit(Transform hull, Vector3[] grips, float pull, float weight, bool cart=false, bool driver=false, float glance=0)
    {
        planted = false;
        swing = -1;
        drop = sway = 0;
        stance = goal = driver ? Mathf.LerpAngle(actor.eulerAngles.y,hull.eulerAngles.y,weight) : hull.eulerAngles.y+180f;
        Vector3 forward = driver ? hull.forward : -hull.forward;
        Vector3 right = driver ? hull.right : -hull.right;
        pelvis.rotation = Yaw(stance - actor.eulerAngles.y) * pelvis.rotation;
        Vector3 seat = actor.position;
        pelvis.position = Vector3.Lerp(pelvis.position, seat + Vector3.up * (.19f * scale), weight);
        if (head && glance!=0)
        {
            chest.rotation=Yaw(glance*.18f)*chest.rotation;
            if (neck) neck.rotation=Yaw(glance*.27f)*neck.rotation;
            head.rotation=Yaw(glance*(neck ? .55f : .82f))*head.rotation;
        }
        float pitch = cart && !driver ? -18f : 6f-12f*pull;
        spine.rotation = Quaternion.AngleAxis(pitch * weight, right) * spine.rotation;
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            Foot f = feet[i];
            Vector3 ankle = seat + (side * .16f * right + forward * (cart ? .59f : .44f) - Vector3.up * (cart ? .34f : .22f)) * scale;
            if (cart && weight < 1)
            {
                // Unfold the legs in sequence as the passenger clears the tailboard.
                float extend = Mathf.SmoothStep(0, 1, (1-weight)*1.5f - i*.24f);
                ankle = Vector3.Lerp(ankle, seat + (side*.16f*right + Vector3.up*.095f)*scale, extend);
            }
            f.point = Vector3.Lerp(f.ankle.position, ankle, weight);
            f.rotation = Quaternion.Slerp(f.ankle.rotation, Yaw(stance) * f.bind, weight);
            Solve(f, forward + Vector3.up * .7f + right * (.12f * side));
            Transform shoulder = i == 0 ? leftArm : rightArm;
            Transform elbow = i == 0 ? leftElbow : rightElbow;
            Transform wrist = i == 0 ? leftWrist : rightWrist;
            if (cart && !driver)
            {
                BraceHand(i, grips[i], forward, right, Mathf.SmoothStep(0,1,(weight-.7f)/.3f));
                continue;
            }
            Vector3 target = Vector3.Lerp(wrist.position, grips[i] - forward * .045f, weight);
            Bend(shoulder, elbow, wrist, target, -Vector3.up + side * right * .65f - forward * .5f);
        }
    }

    internal void LeaveCart(Transform bed, Vector3[] grips, float t, bool driver=false, float turn=0)
    {
        float Ease(float a,float b) => VillageWagon.Phase(t,a,b);
        float leanIn=Ease(0,.44f);
        float stand=Ease(.42f,1.1f);
        float load=Ease(1.22f,1.43f)-Ease(1.43f,1.56f);
        float tuck=Ease(1.54f,1.79f)-Ease(1.79f,2.08f);
        float land=Ease(2.04f,2.17f)-Ease(2.17f,2.4f);
        planted=false;
        swing=-1;
        stance=goal=driver ? actor.eulerAngles.y : bed.eulerAngles.y+180;
        Vector3 forward=Yaw(stance)*Vector3.forward, right=Yaw(stance)*Vector3.right;
        Vector3 seat=bed.TransformPoint(0,.95f,driver ? .54f : -.54f);
        pelvis.rotation=Yaw(stance-actor.eulerAngles.y)*pelvis.rotation;
        Vector3 seated=seat+Vector3.up*(.19f*scale)+forward*(.16f*leanIn);
        float crouch=.15f*load+.06f*tuck+.17f*land;
        pelvis.position=Vector3.Lerp(seated,pelvis.position,stand)-Vector3.up*crouch;
        float pitch=Mathf.Lerp(driver ? 3 : -18,32,leanIn)*(1-stand)+14*load+6*tuck+17*land;
        spine.rotation=Quaternion.AngleAxis(pitch,right)*spine.rotation;
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            var f=feet[i];
            Vector3 seatedFoot=seat+(side*.16f*right+forward*.59f-Vector3.up*.34f)*scale;
            Vector3 plantedFoot=bed.TransformPoint(-side*.14f,.6f+.095f*scale,-.92f);
            if(driver)
            {
                Vector3 deck=seat+Yaw(bed.eulerAngles.y)*new Vector3(0,-.35f,.31f);
                float pivot=VillageWagon.Phase(turn,i*.38f,.62f+i*.38f);
                Vector3 offset=Vector3.Lerp(Yaw(bed.eulerAngles.y)*Vector3.right,right,pivot);
                plantedFoot=deck+offset*(side*.115f)+Vector3.up*(.095f*scale+.07f*Mathf.Sin(pivot*Mathf.PI));
            }
            Vector3 foot=Vector3.Lerp(seatedFoot,plantedFoot,Ease(.03f+i*.08f,.42f+i*.08f));
            Vector3 airborne=actor.position+Yaw(stance)*f.home+
                tuck*(Vector3.up*(i==0?.14f:.08f)+forward*side*.11f);
            f.point=Vector3.Lerp(foot,airborne,Ease(1.5f,1.65f));
            f.rotation=Yaw(stance)*f.bind;
            Solve(f,forward+Vector3.up*.7f+right*(.12f*side));
        }
        Vector3 knee=feet[0].knee.position+Vector3.up*.078f-forward*.055f;
        float reach=Ease(.02f,.42f);
        Vector3 palm=Vector3.Lerp(grips[0],knee,reach)+Vector3.up*(.095f*Mathf.Sin(reach*Mathf.PI));
        // Sweep back in the crouch and forward on takeoff, then relax on landing.
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            var arm=i==0?leftArm:rightArm;
            var elbow=i==0?leftElbow:rightElbow;
            var wrist=i==0?leftWrist:rightWrist;
            float lift=Ease(1.43f,1.67f)-Ease(1.82f,2.24f);
            Vector3 reachPoint=arm.position+right*side*(.09f+.15f*lift+.06f*land)
                +forward*(.08f-.28f*load+.28f*lift+.15f*land)
                -Vector3.up*(.45f-.09f*load-.22f*lift-.11f*land);
            float influence=Ease(.25f,.6f)*(1-Ease(2.19f,2.4f));
            Bend(arm,elbow,wrist,Vector3.Lerp(wrist.position,reachPoint,influence),-forward+right*side*.4f);
        }
        BraceHand(0,palm,forward,right,1-Ease(.7f,1.06f));
        BraceHand(1,grips[1],forward,right,1-Ease(driver ? 0 : .32f,driver ? .46f : .78f));
    }

    // Wrist and knuckle positions give a palm frame independent of the model's bone axes.
    void BraceHand(int i, Vector3 contact, Vector3 forward, Vector3 right, float weight)
    {
        Transform wrist = i==0 ? leftWrist : rightWrist;
        Transform index = i==0 ? leftIndex : rightIndex;
        Transform pinky = i==0 ? leftPinky : rightPinky;
        float side = i==0 ? -1 : 1;
        Vector3 along = (index.position+pinky.position)*.5f-wrist.position;
        Vector3 across = pinky.position-index.position;
        Quaternion local = Quaternion.Inverse(wrist.rotation)*Quaternion.LookRotation(along,across);
        Vector3 fingers=(forward+right*(side*.27f)).normalized;
        Quaternion flat = Quaternion.LookRotation(fingers,right*side)*Quaternion.Inverse(local);
        Vector3 target = contact - fingers*(along.magnitude*.55f) + Vector3.up*.034f;
        Quaternion rest = wrist.rotation;
        Bend(i==0?leftArm:rightArm,i==0?leftElbow:rightElbow,wrist,
            Vector3.Lerp(wrist.position,target,weight),-forward+right*(side*.55f));
        wrist.rotation=Quaternion.Slerp(rest,flat,weight);
    }

    void CacheReinFingers()
    {
        reinFingers=new(30);
        var bones=actor.GetComponentsInChildren<Transform>(true);
        Transform Bone(string name) => System.Array.Find(bones, t => t.name == name);
        foreach(string suffix in new[]{"_L","_R"})
        foreach(string finger in new[]{"Index","Middle","Ring","Pinky","Thumb"})
        for(int j=1;j<=3;j++)
        {
            var bone=Bone(finger+"Finger"+j+suffix);
            if(!bone) continue;
            var closed=finger=="Thumb" && j==1 ? Quaternion.Euler(-54,-30,-16)
                : Quaternion.Euler(0,finger=="Thumb" ? -24 : j==2 ? -78 : -56,0);
            reinFingers.Add((bone,closed));
        }
    }

    internal void HoldReins(float grip)
    {
        if(grip<=0) return;
        if(reinFingers==null) CacheReinFingers();
        foreach(var finger in reinFingers)
            finger.bone.localRotation=Quaternion.Slerp(finger.bone.localRotation,finger.closed,grip);
    }

    internal Vector3 ReinGrip(int i)
    {
        Transform wrist=i==0?leftWrist:rightWrist;
        Transform finger=i==0?leftIndex:rightIndex;
        return Vector3.Lerp(wrist.position,finger.position,.85f);
    }

    internal void SitByFire(float weight,float glance)
    {
        planted=false;
        swing=-1;
        Vector3 facing=actor.forward, across=actor.right;
        pelvis.position=Vector3.Lerp(pelvis.position,actor.position+Vector3.up*(.18f*scale),weight);
        spine.rotation=Quaternion.AngleAxis((-9f+1.2f*Mathf.Sin(Time.time*1.6f))*weight,across)*spine.rotation;
        if(head) head.rotation=Yaw(glance)*head.rotation;
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            var foot=feet[i];
            Vector3 resting=actor.position+across*(side*.195f)+facing*(.49f+.035f*side);
            resting.y=1.36f+.095f*scale;
            foot.point=Vector3.Lerp(foot.ankle.position,resting,weight);
            foot.rotation=Quaternion.Slerp(foot.ankle.rotation,actor.rotation*foot.bind,weight);
            Solve(foot,facing+Vector3.up*.7f+across*(side*.22f));
            // The log crown slopes slightly down to the left of the seat.
            Vector3 palm=actor.position+across*(side*.255f)+facing*(side*.035f-.02f);
            palm.y=i==0 ? 1.61f : 1.602f;
            BraceHand(i,palm,facing,across,weight);
        }
    }


    static void Solve(Foot f, Vector3 forward)
    {
        Bend(f.hip, f.knee, f.ankle, f.point, forward);
        f.ankle.rotation = f.rotation;
    }

    static void Bend(Transform upper, Transform joint, Transform tip, Vector3 target, Vector3 forward)
    {
        Vector3 hip = upper.position;
        float a = Vector3.Distance(hip, joint.position);
        float b = Vector3.Distance(joint.position, tip.position);
        Vector3 axis = (target - hip).normalized;
        float d = Mathf.Clamp(Vector3.Distance(hip, target), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        float along = (a * a + d * d - b * b) / (2 * d);
        Vector3 pole = Vector3.ProjectOnPlane(forward, axis).normalized;
        Vector3 knee = hip + axis * along + pole * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
        upper.rotation = Quaternion.FromToRotation(joint.position - hip, knee - hip) * upper.rotation;
        joint.rotation = Quaternion.FromToRotation(tip.position - joint.position,
            hip + axis * d - joint.position) * joint.rotation;

    }
}
