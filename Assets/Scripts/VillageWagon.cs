using UnityEngine;

// The cart keeps travelling independently once the passenger has stepped down.
[DefaultExecutionOrder(-30)]
public sealed class VillageWagon : MonoBehaviour
{
    const float Drawbar = 2.85f;
    const float Cruise = 3.8f;
    internal const float FadeSeconds=3f, QuietRideSeconds=2f;
    internal const float OpeningSeconds=FadeSeconds+QuietRideSeconds;
    const float AddedRoad=Cruise*OpeningSeconds;
    const float StepDownTime = 2.4f;
    float ExitTime => Mathf.Max(0,stopped-.35f);
    internal static float Phase(float time,float a,float b) => Mathf.SmoothStep(0,1,(time-a)/(b-a));
    internal float PassengerLook, DriverLook;
    readonly WagonRoute route = new();
    readonly Vector3[] reins = new Vector3[2], passengerHands = new Vector3[2];
    VillageHorse horse;
    Transform bed, driver;
    internal Transform Driver => driver;
    VillageLegs driverPose;
    WagonBody body;
    CampArrival camp;
    readonly Vector3[] reinEnds = new Vector3[2];
    float distance, speed, stopped;
    Vector3 landing;
    bool delivered;
    Transform player;

    internal bool Riding => !delivered;
    internal float Blend => 1-Mathf.SmoothStep(0,1,Mathf.Clamp01((stopped-.35f)/StepDownTime));
    internal Vector3 Passenger
    {
        get
        {
            Vector3 seat=bed.TransformPoint(0,.95f,-.54f);
            if (ExitTime<=0) return seat;
            Vector3 deck=bed.TransformPoint(0,.6f,-.94f);
            Vector3 start=Vector3.Lerp(seat,deck,Phase(ExitTime,.28f,1.08f));
            float air=Mathf.Clamp01((ExitTime-1.54f)/.56f);
            Vector3 p=Vector3.Lerp(start,landing,air);
            // Ballistic arc from the deck, with a short lift above the tailboard.
            p.y+=1.55f*air*(1-air);
            return p;
        }
    }
    internal Vector3 CameraLead => Vector3.ProjectOnPlane(bed.forward,Vector3.up)*1.6f*Blend;
    internal float PassengerYaw => bed.eulerAngles.y + 180f;

    internal bool Begin(Transform passenger, GameObject villager)
    {
        var mount = Resources.Load<GameObject>("Mounts/Chestnut")?.GetComponent<VillageHorse>();
        if (!mount || !villager || !route.Build()) return false;
        player = passenger;
        distance = 6;
        speed = Cruise;
        horse = Instantiate(mount,route.At(distance),Quaternion.LookRotation(route.Forward(distance)),transform);
        horse.name="Carriage horse";
        horse.Harness();
        bed = new GameObject("Village cart").transform;
        bed.SetParent(transform,false);
        body = new WagonBody(bed,horse);
        var bounds=bed.gameObject.AddComponent<BoxCollider>();
        bounds.center=Vector3.up*.6f;
        bounds.size=new Vector3(1.7f,1.08f,2.38f);
        var lamp=Instantiate(Resources.Load<GameObject>("HeldLantern"),bed);
        lamp.name="Coach lamp";
        lamp.transform.localPosition=new Vector3(-.64f,1.1f,0);
        driver = Instantiate(villager,transform).transform;
        driver.name=VillageSpeaker.CoachName;
        driver.GetComponent<VillagerAppearance>().DressCoachman();
        var animator=driver.GetComponent<Animator>();
        animator.applyRootMotion=false;
        animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        animator.Play("Base Layer.Idle",0,Random.value);
        Place();
        driverPose = new VillageLegs(driver,null);
        return true;
    }

    void Place()
    {
        var front=route.At(distance);
        var axle=route.At(distance-Drawbar);
        var heading=route.Forward(distance);
        // Share the bend between the horse and the shafts on tight corners.
        var direction=Vector3.Slerp(heading,(front-axle).normalized,.26f);
        horse.Pull(front,direction,speed);
        bed.SetPositionAndRotation(axle,Quaternion.LookRotation(front-axle));
        body.Roll(distance);
        driver.SetPositionAndRotation(bed.TransformPoint(0,.95f,.54f),
            Quaternion.Euler(0,bed.eulerAngles.y,0));
        for (int i=0;i<2;i++)
        {
            float side=i==0?-1:1;

            passengerHands[i]=bed.TransformPoint(-.29f*side,.95f,-.465f);
        }

    }

    Vector3 DropPoint()
    {
        // Step off the open tail toward the market, clear of the wheels and shafts.
        Vector3 p=bed.TransformPoint(.75f,0,-1.92f);
        var ground=GameObject.Find("Landscape/Plane_05")?.GetComponent<MeshCollider>();
        if (ground && ground.Raycast(new Ray(p+Vector3.up*3,Vector3.down),out var hit,6))
            p=hit.point;
        return p+Vector3.up*.04f;
    }

    // The village is crossed east to west. Let pedestrians clear the full length of the cart.
    internal bool Passing(Vector3 p, out float lane)
    {
        lane = horse.transform.position.z;
        float ahead = horse.transform.position.x-p.x;
        return ahead > -5.3f && ahead < 7.5f && Mathf.Abs(lane-p.z)<1.55f;
    }

    internal float RideDelta { get; private set; }

    void Update()
    {
        // Limit one-frame jumps during loading. Keep dialogue and travel on the same clock.
        RideDelta = Mathf.Min(Time.deltaTime, Mathf.Max(1f/30f, 1.35f*Time.smoothDeltaTime));
        Advance(delivered ? Time.deltaTime : RideDelta);
    }

    void Advance(float dt)
    {
        if (dt<=0 || !horse) return;
        if (distance>=route.End)
        {
            camp ??= new CampArrival(driver,driverPose);
            camp.Advance(dt);
            return;
        }
        if (distance>=route.Stop && stopped<.35f+StepDownTime+.65f)
        {
            stopped+=dt;
            delivered=stopped>=.35f+StepDownTime;
            return;
        }
        float goal=delivered ? route.End : route.Stop;
        float remaining=goal-distance;
        float desired=Mathf.Min(Cruise,Mathf.Sqrt(2*3.4f*remaining));
        // Slow for the signpost bend and the campsite clearing.
        if ((distance>111+AddedRoad && distance<124+AddedRoad) || (remaining<9 && delivered)) desired=Mathf.Min(1.75f,desired);
        if (delivered)
        {
            Vector3 gap=player.position-horse.transform.position;
            float ahead=Vector3.Dot(gap,horse.transform.forward);
            if (ahead>0 && Mathf.Abs(Vector3.Dot(gap,horse.transform.right))<1.12f)
                desired=Mathf.Min(desired,Mathf.Max(0,(ahead-1.6f)*1.6f));
        }
        speed=Mathf.MoveTowards(speed,desired,dt*(desired<speed?4.8f:2.4f));
        distance=Mathf.Min(goal,distance+speed*dt);
        if (distance>=goal) speed=0;
        Place();
        if (!delivered && distance>=route.Stop) landing=DropPoint();
    }

    internal void SeatPassenger(VillageLegs legs)
    {
        if (ExitTime>0) legs.LeaveCart(bed,passengerHands,ExitTime);
        else legs.Sit(bed,passengerHands,.5f,1,true,false,PassengerLook);
    }

    void LateUpdate()
    {
        if (!driver || Time.deltaTime<=0) return;
        PoseDriver();
    }

    void PoseDriver()
    {
        float release=camp?.Release ?? 0;
        if (camp==null)
        {
            for(int i=0;i<2;i++)
                reins[i]=bed.TransformPoint(i==0?-.19f:.19f,1.32f,.955f)+horse.Tack.Sway(i);
            driverPose.Sit(bed,reins,.25f,1,true,true,delivered ? 0 : DriverLook);
            driverPose.HoldReins(1);
        }
        else
        {
            camp.Animate(bed,reins);
            driverPose.HoldReins(1-release);
        }
        // After animation, connect to the actual hand, collar and bridle positions.
        for(int i=0;i<2;i++)
        {
            Vector3 rest=bed.TransformPoint(i==0?-.19f:.19f,1.04f,1.065f);
            reinEnds[i]=Vector3.Lerp(driverPose.ReinGrip(i),rest,release);
        }
        body.Harness(reinEnds);
    }

    void OnDestroy() => body?.Dispose();
}
