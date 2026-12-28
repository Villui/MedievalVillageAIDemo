using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(CharacterController))]
public sealed partial class VillageHorse : MonoBehaviour
{
    public AnimationClip idle, walk, run, turnLeft, turnRight, backward;
    public Transform chest, back;
    public static readonly List<VillageHorse> Active = new();
    public bool Turning => pivot != 0 || turnRemaining != 0;
    internal HorseReins Tack { get; private set; }
    public float Speed { get; private set; }
    public Vector3 Seat => Vector3.Lerp(chest.position, back.position, .76f) + Vector3.up*.16f;
    CharacterController body;
    PlayableGraph graph;
    AnimationMixerPlayable mix;
    AnimationClipPlayable[] tracks;
    float walkRate, runRate, reverseRate, pivot, bank;
    Collider water;
    Transform motionRoot, head, upperNeck;
    Quaternion animatedHead, animatedNeck;
    bool turned;
    int lastRideFrame=-1;
    internal float Steering => Mathf.SmoothStep(0,1,Mathf.Abs(bank))*Mathf.Sign(bank);

    // Remove only our additive turn before the next animation evaluation.
    internal bool Arriving { get; private set; }
    Transform recipient;
    float blockedTime;
    const float WestRoad = 121.3f;

    internal static VillageHorse SendBracken(Transform rider)
    {
        var ground = GameObject.Find("Landscape/Plane_05")?.GetComponent<MeshCollider>();
        var prefab = Resources.Load<VillageHorse>("Mounts/Chestnut");
        if (!ground || !prefab ||
            !ground.Raycast(new Ray(new Vector3(-33f,6f,WestRoad),Vector3.down),out var hit,12f))
        {
            Debug.LogError("Missing Bracken or the west approach to the village.");
            return null;
        }
        var horse = Instantiate(prefab,hit.point,Quaternion.Euler(0,90,0),
            new InstantiateParameters { scene = rider.gameObject.scene });
        horse.name = "Bracken";
        horse.recipient = rider;
        horse.Arriving = true;
        horse.Align(hit.normal);
        return horse;
    }

    void Update()
    {
        RestoreHead();
        if (!Arriving || Time.deltaTime <= 0) return;
        if (summon) AnswerCall(Time.deltaTime);
        else WalkFromGate(Time.deltaTime);
    }

    // Follow the cart lane through the gate, then approach the watchman's side of the road.
    void WalkFromGate(float dt)
    {
        Vector3 p = transform.position;
        Vector3 player = recipient ? recipient.position : new Vector3(-9,0,119.35f);
        float endX = Mathf.Clamp(player.x-1.25f,-12f,-9.6f);
        float endZ = Mathf.Clamp(player.z,120.45f,122f);
        Vector3 goal = p.x < -16f ? new Vector3(-14,p.y,WestRoad) : new Vector3(endX,p.y,endZ);
        Vector3 gap = goal-p;
        float clearance = Vector3.ProjectOnPlane(player-p,Vector3.up).magnitude-1.7f;
        float remaining = Mathf.Min(endX-p.x,clearance);
        float pace = Mathf.Clamp(remaining*2.7f,0,1.65f);
        float steer = Mathf.Clamp(Vector3.SignedAngle(transform.forward,gap,Vector3.up)/25f,-1,1);
        if (remaining < .12f || blockedTime > 1f) { pace=0; steer=0; }
        Step(steer,pace,1.65f,6f,dt);
        if (pace>0 && transform.position.x-p.x < dt*.06f) blockedTime+=dt;
        else if (pace>0) blockedTime=0;
        if (pace==0 && Speed==0)
        {
            Arriving=false;
            if (callAfterArrival && recipient) BeginCall(recipient);
            callAfterArrival=false;
            recipient=null;
        }
    }

    void RestoreHead()
    {
        if(!turned) return;
        if(head) head.localRotation=animatedHead;
        if(upperNeck) upperNeck.localRotation=animatedNeck;
        turned=false;
    }

    void TurnHead()
    {
        float lift=NeighLift;
        if(hitched || !head || (bank==0 && lift==0)) return;
        animatedHead=head.localRotation;
        float angle=Steering*11f;
        if(upperNeck)
        {
            animatedNeck=upperNeck.localRotation;
            upperNeck.rotation=Quaternion.AngleAxis(angle*.4f,transform.up)*upperNeck.rotation;
            upperNeck.rotation=Quaternion.AngleAxis(-9f*lift,transform.right)*upperNeck.rotation;
            angle*=.6f;
        }
        head.rotation=Quaternion.AngleAxis(-7f*lift,transform.right)*Quaternion.AngleAxis(angle,transform.up)*head.rotation;
        turned=true;
    }

    readonly Transform[] hooves = new Transform[4];
    readonly bool[] lifted = new bool[4];
    ParticleSystem dust;
    Material dustMaterial;
    float gallop;

    void CacheHooves()
    {
        string[] names = { "Rear_Hoof.L", "Rear_Hoof.R", "Front_Hoof.L", "Front_Hoof.R" };
        foreach (var bone in GetComponentsInChildren<Transform>())
            for (int i=0; i<4; i++)
                if (bone.name == names[i]) hooves[i] = bone;
    }

    void Footfalls()
    {
        if (Mathf.Abs(Speed) < .15f) { System.Array.Clear(lifted,0,4); return; }
        for (int i=0; i<4; i++)
        {
            if (!hooves[i]) continue;
            var p = hooves[i].position;
            // Relative to the tilted model, so slopes don't change contact timing.
            float height = Vector3.Dot(p-transform.position, transform.GetChild(0).up);
            if (height > .123f) lifted[i] = true;
            if (!lifted[i] || height > (i<2 ? .094f : .103f)) continue;
            lifted[i] = false;
            if (!Floor(p,out var hit) || hit.distance > .85f) continue;
            if (water && water.bounds.Contains(new Vector3(p.x,water.bounds.center.y,p.z))
                && hit.point.y < water.bounds.center.y) continue;
            Puff(hit);
            HoofSound();
        }
    }

    static HoofSounds hoofSounds;
    AudioSource hoofSource;
    int stride = -1, hoofInStride;

    // Steps through one recorded stride a hoof at a time, then picks a different one.
    void HoofSound()
    {
        if (!hoofSounds) hoofSounds = Resources.Load<HoofSounds>("HoofSounds");
        if (!hoofSounds || hoofSounds.strides.Length == 0) return;
        if (!hoofSource)
        {
            hoofSource = gameObject.AddComponent<AudioSource>();
            hoofSource.playOnAwake = false;
            hoofSource.outputAudioMixerGroup = hoofSounds.output;
            if (hitched)
            {
                hoofSource.spatialBlend = 1;
                hoofSource.minDistance = 8;
                hoofSource.maxDistance = 26;
                hoofSource.rolloffMode = AudioRolloffMode.Linear;
                hoofSource.dopplerLevel = 0;
            }
        }
        int count = hoofSounds.strides.Length;
        if (stride < 0 || stride >= count || hoofInStride >= hoofSounds.strides[stride].hooves.Length)
        {
            // Any set but the one just played.
            stride = stride < 0 || count == 1 ? Random.Range(0, count) : (stride + Random.Range(1, count)) % count;
            hoofInStride = 0;
        }
        var clip = hoofSounds.strides[stride].hooves[hoofInStride++];
        if (!clip) return;
        hoofSource.pitch = Random.Range(.94f, 1.06f);
        float volume = Mathf.Lerp(hoofSounds.walkVolume, hoofSounds.runVolume, gallop);
        hoofSource.PlayOneShot(clip, volume * Random.Range(.82f, .98f));
    }

    void Puff(RaycastHit ground)
    {
        if (!dust)
        {
            var obj = new GameObject("Hoof dust");
            obj.transform.SetParent(transform,false);
            dust = obj.AddComponent<ParticleSystem>();
            dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dust.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 48;
            main.playOnAwake = false;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            var emission = dust.emission; emission.enabled = false;
            var shape = dust.shape; shape.enabled = false;
            var size = dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,.35f,1,1));
            var color = dust.colorOverLifetime;
            var gradient = new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(.72f,0),new GradientAlphaKey(1,.1f),new GradientAlphaKey(0,1)});
            color.enabled = true; color.color = gradient;
            dustMaterial = new Material(Resources.Load<Shader>("HoofDust"));
            var renderer = dust.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = dustMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dust.Play();
        }
        Vector3 point = ground.point, normal = ground.normal;
        // Green on grass, matched to the ground colour there; brown dust everywhere else.
        var tint = GrassSampler.TryGetGrassColor(ground, out var grass) ? grass : new Color(.86f,.69f,.48f);
        tint.a = .57f+.13f*gallop;
        for (int j=0; j<3+Mathf.RoundToInt(gallop*4); j++)
        {
            var drift = -Mathf.Sign(Speed)*transform.forward*Random.Range(.2f,.64f)+transform.right*Random.Range(-.34f,.34f);
            var puff = new ParticleSystem.EmitParams {
                position = point+normal*.075f+Random.insideUnitSphere*.032f,
                velocity = normal*Random.Range(.14f,.31f)+drift*(.42f+gallop),
                startLifetime = Random.Range(.42f,.62f)+gallop*.19f,
                startSize = Random.Range(.31f,.46f)*(1+gallop*.65f),
                startColor = tint,
                rotation = Random.Range(0,360)
            };
            dust.Emit(puff,1);
        }
    }

    ParticleSystem wind;
    Material windMaterial;
    float windBudget;
    int flank = 1;

    void Wake(float dt)
    {
        if (gallop <= .05f) { windBudget = 0; return; }
        windBudget += 30f * gallop * gallop * Mathf.Min(.1f,dt);
        if (windBudget < 1) return;
        if (!wind)
        {
            var obj = new GameObject("Gallop trails");
            obj.transform.SetParent(transform,false);
            wind = obj.AddComponent<ParticleSystem>();
            wind.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = wind.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;
            main.playOnAwake = false;
            var emission = wind.emission; emission.enabled = false;
            var shape = wind.shape; shape.enabled = false;
            var trails = wind.trails;
            trails.enabled = true;
            trails.worldSpace = true;
            trails.lifetime = .88f;
            trails.minVertexDistance = .025f;
            trails.dieWithParticles = true;
            trails.sizeAffectsWidth = true;
            trails.sizeAffectsLifetime = false;
            trails.inheritParticleColor = true;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0,0),new Keyframe(.36f,1),new Keyframe(1,0)));
            var fade = new Gradient();
            fade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.24f),new GradientAlphaKey(0,1)});
            var colors = wind.colorOverLifetime;
            colors.enabled = true;
            colors.color = fade;
            var renderer = wind.GetComponent<ParticleSystemRenderer>();
            windMaterial = new Material(Resources.Load<Shader>("GallopTrail"));
            renderer.sharedMaterial = renderer.trailMaterial = windMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            wind.Play();
        }
        // Each streak keeps its original heading and leaves a short ribbon in world space.
        var model = transform.GetChild(0);
        while (windBudget >= 1)
        {
            windBudget--;
            flank = -flank;
            // Longer wisps on the outside of a bend, short accents between them.
            float outer = Mathf.Clamp01(-bank * flank);
            float length = Random.value < .34f ? .68f : 1f;
            float drift = flank*Random.Range(.28f,.61f) - bank*.67f;
            var puff = new ParticleSystem.EmitParams {
                position = transform.position + model.forward * Random.Range(.32f,.92f)
                    + model.right * (flank * (Random.Range(.45f,.77f)+outer*.13f))
                    + model.up * Random.Range(.36f,1.52f),
                velocity = -model.forward * Random.Range(3.3f,4.9f) * (.8f+.2f*gallop) + model.right * drift + model.up * Random.Range(-.15f,.23f),
                startSize = Random.Range(.018f,.035f)*length,
                startLifetime = Random.Range(.26f,.37f)*length*(1+.18f*outer),
                startColor = new Color(.79f,.89f,1f,Random.Range(.30f,.50f)*gallop)
            };
            wind.Emit(puff,1);
        }
    }

    void OnDestroy()
    {
        if (caller) Destroy(caller);
        foreach (var clip in whistles) if (clip) Destroy(clip);
        Tack?.Dispose();
        if (windMaterial) Destroy(windMaterial);
        if (dustMaterial) Destroy(dustMaterial);
    }

    // Keep collision and water checks on the controller. Only the rig and camera
    // ease over discontinuities such as stumps and the edges of low stones.
    float visualY, cameraY, liftVelocity, cameraVelocity;
    bool trackingHeight;
    internal Vector3 CameraBase => trackingHeight
        ? new Vector3(transform.position.x,cameraY,transform.position.z) : transform.position;

    void SmoothStepHeight(float dt)
    {
        if(!trackingHeight || dt<=0) return;
        float target=transform.position.y;
        float speed=Mathf.Abs(Speed);
        if(speed>.05f)
        {
            // Start lifting just before the front of the controller reaches a ledge.
            float reach=body.radius+Mathf.Min(.60f,speed*.105f);
            var ahead=transform.position+transform.forward*(Mathf.Sign(Speed)*reach);
            if(Floor(ahead,out var support,true))
            {
                float rise=support.point.y-target;
                if(rise>.055f && rise<=RideStep && !support.collider.name.StartsWith("Plane_"))
                    target+=rise*.75f;
            }
        }
        visualY=Mathf.SmoothDamp(visualY,target,ref liftVelocity,
            target > visualY ? .105f : .16f,5f,dt);
        cameraY=Mathf.SmoothDamp(cameraY,visualY,ref cameraVelocity,.19f,3.8f,dt);
        if(speed==0 && Mathf.Abs(cameraY-target)<.001f && Mathf.Abs(visualY-target)<.001f)
            trackingHeight=false;
    }

    void LateUpdate()
    {
        // The imported walk also translates an internal bone. Strip travel
        // before SaddleBind and the rider follow the animated skeleton.
        if(!motionRoot) return;
        SmoothStepHeight(Time.deltaTime);
        motionRoot.localPosition=trackingHeight
            ? motionRoot.parent.InverseTransformVector(Vector3.up*(visualY-transform.position.y))
            : Vector3.zero;
        // The pack's stationary turns also key yaw on this bone. Keep its idle
        // orientation so the controller owns the heading across loop boundaries.
        if (pivot != 0) motionRoot.localRotation=new Quaternion(0,0,1,0);
        if(lastRideFrame!=Time.frameCount) bank=Mathf.MoveTowards(bank,0,Time.deltaTime*4);
        TurnHead();
        if(graph.IsValid())
        {
            float Beat(int index, AnimationClip clip, int beats) =>
                Mathf.Sin((float)(tracks[index].GetTime()/clip.length%1)*Mathf.PI*2*beats)*mix.GetInputWeight(index);
            float stride=Beat(1,walk,2)+Beat(2,run,1)+Beat(5,backward,2);
            Tack.Motion(stride,Mathf.Clamp01(Mathf.Abs(Speed)/6));
            if(!hitched) Tack.Rest();
        }
        Footfalls();
        Wake(Time.deltaTime);
    }
    readonly RaycastHit[] hits = new RaycastHit[20];

    void OnEnable()
    {
        if (!hitched) Active.Add(this);
        var bones=GetComponentsInChildren<Transform>();
        head=System.Array.Find(bones,b=>b.name=="Head");
        upperNeck=System.Array.Find(bones,b=>b.name=="Neck_Upper");
        if(!head || !upperNeck || !head.IsChildOf(upperNeck)) upperNeck=null;
        bank=0;
        Tack ??= new HorseReins(this);
        CacheHooves();
        pivot=turnRemaining=0;
        warningUntil = 0;
        villageRoad=gameObject.scene.name=="VikingVillage";
        body=GetComponent<CharacterController>();
        body.stepOffset=RideStep;
        water=GameObject.Find("Landscape/Water")?.GetComponent<Collider>();
        if(water && water.gameObject.scene.GetPhysicsScene()==gameObject.scene.GetPhysicsScene())
            Physics.IgnoreCollision(body,water,true);
        var anim=GetComponentInChildren<Animator>();
        motionRoot=anim.transform.Find("Rig/Root_Motion");
        anim.applyRootMotion=false;
        anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        graph=PlayableGraph.Create(name);
        var clips=new[]{idle,walk,run,turnLeft,turnRight,backward};
        mix=AnimationMixerPlayable.Create(graph,clips.Length);
        AnimationPlayableOutput.Create(graph,"Horse",anim).SetSourcePlayable(mix);
        tracks=new AnimationClipPlayable[clips.Length];

        for(int i=0;i<clips.Length;i++){
            tracks[i]=AnimationClipPlayable.Create(graph,clips[i]);
            graph.Connect(tracks[i],0,mix,i);
        }
        walkRate=Mathf.Max(.1f,walk.averageSpeed.magnitude*anim.transform.lossyScale.y);
        reverseRate=Mathf.Max(.1f,backward.averageSpeed.magnitude*anim.transform.lossyScale.y);
        runRate=Mathf.Max(.1f,run.averageSpeed.magnitude*anim.transform.lossyScale.y);
        tracks[0].SetTime(Random.value*idle.length);
        mix.SetInputWeight(0,1);
        graph.Play();
    }

    void OnDisable()
    {
        RestoreHead();
        trackingHeight=false;
        if(motionRoot) motionRoot.localPosition=Vector3.zero;
        TurnLean=0;
        transform.GetChild(0).localRotation=groundTilt;
        if(Draft==this) Draft=null;
        Active.Remove(this);
        if(graph.IsValid())graph.Destroy();
    }

    Quaternion groundTilt=Quaternion.identity;
    internal float TurnLean { get; private set; }

    void LeanIntoTurn(float running)
    {
        // Roll the artwork around its local forward axis, leaving the motor upright.
        float pace=Mathf.Clamp01(Mathf.Abs(Speed)/Mathf.Max(.01f,running));
        TurnLean=-6.5f*Steering*pace;
        transform.GetChild(0).localRotation=groundTilt*Quaternion.AngleAxis(TurnLean,Vector3.forward);
    }

    void Align(Vector3 normal)
    {
        var model=transform.GetChild(0);
        groundTilt=Quaternion.RotateTowards(Quaternion.identity,
            Quaternion.FromToRotation(Vector3.up,transform.InverseTransformDirection(normal)),18);
        model.localRotation=groundTilt;
    }

    // The tallest scenery stump is 0.73 metres high.
    const float RideStep=.76f;
    bool Floor(Vector3 point,out RaycastHit floor,bool riding=false)
    {
        floor=default;
        // The riding probe must see the top and the far side of a step.
        // Keep the shorter probe for hoof effects and dismount checks.
        float lift=riding ? RideStep+.1f : .48f;
        int n=gameObject.scene.GetPhysicsScene().Raycast(point+Vector3.up*lift,Vector3.down,hits,lift+(riding ? .86f : .66f),
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for(int i=0;i<n;i++){
            var hit=hits[i];
            if(hit.collider==body || hit.collider==water || hit.normal.y<.72f ||
               hit.collider.GetComponentInParent<Rowboat>() || hit.collider.GetComponentInParent<VillageHorse>())continue;
            if(!floor.collider || hit.distance<floor.distance)floor=hit;
        }
        return floor.collider && (!water || !water.bounds.Contains(new Vector3(point.x,water.bounds.center.y,point.z))
            || floor.point.y>water.bounds.center.y-.12f);
    }

    // Distance from the horse's centre line to a rider standing at the saddle.
    const float MountReach=.5f;

    internal Vector3 OnGround(Vector3 point)
    {
        if(Floor(point,out var hit)) point.y=hit.point.y;
        return point;
    }

    bool ClearFor(Transform rider,Vector3 spot)
    {
        int n=Physics.OverlapCapsuleNonAlloc(spot+Vector3.up*.35f,spot+Vector3.up*1.2f,.2f,contacts,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for(int i=0;i<n;i++)
            if(contacts[i]!=water && !contacts[i].transform.IsChildOf(transform) && !contacts[i].transform.IsChildOf(rider)) return false;
        return n<contacts.Length;
    }
    readonly Collider[] contacts=new Collider[16];

    // Pick the nearest free side (-1 left, 1 right) and a path to the saddle that goes around the horse.
    internal float MountingSide(Transform rider,Queue<Vector3> path)
    {
        Vector3 At(float x,float z) => OnGround(transform.position+transform.right*x+transform.forward*z);
        Vector3 from=transform.InverseTransformPoint(rider.position);
        float saddle=transform.InverseTransformPoint(Seat).z;
        float side=from.x<0?-1:1;
        if(!ClearFor(rider,At(side*MountReach,saddle)) && ClearFor(rider,At(-side*MountReach,saddle))) side=-side;
        path.Clear();
        float outside=from.x*side;
        if(outside<MountReach*.8f)
        {
            float end=from.z<saddle?-1.45f:1.75f;
            if(outside<-.2f && Mathf.Abs(from.z)<1.2f) path.Enqueue(At(-side*.75f,end));
            if(Mathf.Abs(from.z)>.6f || outside<-.2f) path.Enqueue(At(side*.72f,outside<-.2f ? end : from.z));
        }
        path.Enqueue(At(side*MountReach,saddle));
        return side;
    }

    // Right side first, so the left leg is the one that comes over.
    static readonly float[] ExitAngles={90,120,60,145,-90,-120,-60,-145};
    public bool Exit(out Vector3 spot,out float side)
    {
        side=0;
        foreach(float angle in ExitAngles){
            side=Mathf.Sign(angle);
            Vector3 p=transform.position+Quaternion.Euler(0,angle,0)*transform.forward*1.14f;
            if(Floor(p,out var hit) && !Physics.CheckCapsule(hit.point+Vector3.up*.28f,hit.point+Vector3.up*1.45f,.23f,
               Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)){
                spot=hit.point;return true;
            }
        }
        spot=default;return false;
    }

    public void Ride(float steer,float target,float walking,float running)
    {
        lastRideFrame=Time.frameCount;
        Step(steer,target,walking,running,Time.deltaTime);
    }

    // These are the two pedestrian blocks inside the walls, in village world coordinates.
    // Leave the east-west road and the wider hitching strip at Pointer_02 open.
    static readonly Bounds MarketSide = VillageBlock(123.35f, 151f);
    static readonly Bounds HouseSide = VillageBlock(106f, 118.35f);

    static Bounds VillageBlock(float south, float north)
    {
        var block = new Bounds();
        block.SetMinMax(new Vector3(-28, -10, south), new Vector3(19.5f, 10, north));
        return block;
    }

    const float BrakeRate = 18f;
    float turnRemaining;
    bool villageRoad;
    float warningUntil;
    internal bool ShowRoadWarning => Time.time < warningUntil;

    static bool Blocked(Vector3 position, Vector3 direction, float distance)
    {
        var path = new Ray(position, direction);
        return (MarketSide.IntersectRay(path, out float north) && north <= distance) ||
               (HouseSide.IntersectRay(path, out float south) && south <= distance);
    }

    // Decelerate first, then pivot in place using the existing left/right turn clips.
    void GuideOnRoad(ref float steer, ref float target, ref float rate, ref float braking, float dt)
    {
        if (turnRemaining == 0)
        {
            float motion = Speed != 0 ? Speed : target;
            if (motion == 0) return;
            Vector3 direction = transform.forward * Mathf.Sign(motion);
            float stoppingDistance = Speed * Speed / (2 * BrakeRate);
            if (!Blocked(transform.position, direction, .22f + stoppingDistance + Mathf.Abs(Speed)*dt)) return;
            braking = BrakeRate;
            warningUntil = Time.time + 2.5f;
            if (motion < 0)
            {
                target = 0;
                return;
            }
            turnRemaining = steer < 0 ? -180f : 180f;
        }

        braking = BrakeRate;
        target = 0;
        steer = 0;
        if (Speed != 0 || dt <= 0) return;
        steer = Mathf.Sign(turnRemaining);
        float angle = Mathf.Min(Mathf.Abs(turnRemaining), 175f * dt);
        rate = angle / dt;
        turnRemaining -= steer * angle;
    }


    Vector3 PlanTravel(ref float steer,float target,float walking,float running,float dt)
    {
        // Turn in place or steer along the current heading. Ease off at a gallop.
        float rate=Mathf.Lerp(92f,65f,Mathf.InverseLerp(walking,running,Speed));
        float braking = 5f;
        if (villageRoad && !summon) GuideOnRoad(ref steer, ref target, ref rate, ref braking, dt);
        transform.Rotate(0,steer*rate*dt,0);
        bank=Mathf.MoveTowards(bank,steer,dt*4);
        // Brake through idle before taking a step in the opposite direction.
        if (Speed*target<0) target=0;
        Speed=Mathf.MoveTowards(Speed,target,(Mathf.Abs(target)>Mathf.Abs(Speed)?3.6f:braking)*dt);
        Vector3 travel=transform.forward*(Speed*dt);
        // Recheck the actual step after steering, including low frame rates and reverse.
        if (villageRoad && travel.sqrMagnitude > 0 && Blocked(transform.position, travel, travel.magnitude))
        {
            warningUntil = Time.time + 2.5f;
            Speed = 0;
            travel = Vector3.zero;
        }
        return travel;
    }

    void Step(float steer,float target,float walking,float running,float dt)
    {
        Vector3 travel = PlanTravel(ref steer, target, walking, running, dt);
        if(!Floor(transform.position+travel,out var ground,true) ||
           (Speed!=0 && !Floor(transform.position+travel+transform.forward*(Mathf.Sign(Speed)*.38f),out _,true))){
            Speed=0;travel=Vector3.zero;
        }
        if(ground.collider && Speed!=0){
            var start=transform.position;
            if(!trackingHeight)
            {
                trackingHeight=true;
                visualY=cameraY=start.y;
                liftVelocity=cameraVelocity=0;
            }
            body.Move(travel + Vector3.up*(ground.point.y-transform.position.y-.035f));
            // A stone under one hoof should not tip the entire horse.
            if(ground.collider.name.StartsWith("Plane_")) Align(ground.normal);
            if(dt>0 && Vector3.Dot(transform.position-start,travel)<travel.sqrMagnitude*.75f)
                Speed=Mathf.Sign(Speed)*Mathf.Min(Mathf.Abs(Speed),Vector3.ProjectOnPlane(transform.position-start,Vector3.up).magnitude/dt);
        }
        LeanIntoTurn(running);
        AnimateGait(steer,walking,running,dt);
    }

    internal static VillageHorse Draft { get; private set; }
    bool hitched;
    internal void Harness()
    {
        Active.Remove(this);
        Draft=this;
        hitched=true;
        body.enabled=false;
        var obstacle=gameObject.AddComponent<CapsuleCollider>();
        obstacle.direction=2;
        obstacle.center=Vector3.up*.92f;
        obstacle.radius=.39f;
        obstacle.height=2.15f;
    }

    internal void Pull(Vector3 position, Vector3 heading, float speed)
    {
        Speed=speed;
        transform.SetPositionAndRotation(position,Quaternion.LookRotation(Vector3.ProjectOnPlane(heading,Vector3.up)));
        Align(Vector3.Cross(heading,transform.right).normalized);
        AnimateGait(0,1.5f,6f,Time.deltaTime);
    }

    void AnimateGait(float steer,float walking,float running,float dt)
    {
        gallop=Mathf.InverseLerp(walking,running,Speed);
        float moving=Mathf.SmoothStep(0,1,Mathf.Abs(Speed)/(walking*.75f));
        float fast=Mathf.SmoothStep(0,1,Mathf.InverseLerp(walking,running*.74f,Speed));
        float desired=steer*(1-moving);
        pivot=Mathf.MoveTowards(pivot,desired,dt*7f);
        float turning=Mathf.Abs(pivot)*(1-moving);
        mix.SetInputWeight(3,pivot<0?turning:0);
        mix.SetInputWeight(4,pivot>0?turning:0);
        tracks[3].SetSpeed(pivot<0?1.35f:0);
        tracks[4].SetSpeed(pivot>0?1.35f:0);
        mix.SetInputWeight(0,1-moving-turning);
        mix.SetInputWeight(5,Speed<0?moving:0);
        tracks[5].SetSpeed(Speed<0?Mathf.Clamp(-Speed/reverseRate,.35f,3f):0);
        mix.SetInputWeight(1,Speed<0?0:moving*(1-fast));
        mix.SetInputWeight(2,moving*fast);
        tracks[1].SetSpeed(Mathf.Clamp(Speed/walkRate,.35f,2.8f));
        tracks[2].SetSpeed(Mathf.Clamp(Speed/runRate,.55f,1.7f));
    }
}

