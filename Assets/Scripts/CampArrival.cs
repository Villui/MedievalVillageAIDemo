using UnityEngine;

// The front of the parked cart faces south. Walk down its east side,
// around the horse's nose, then sit on the south log facing the campfire.
internal sealed class CampArrival
{
    readonly Transform actor;
    readonly VillageLegs pose;
    readonly Vector3 seatStart;
    readonly Quaternion initial;
    readonly Vector3[] path = {
        new(-60.33f,0,76.32f), new(-60.42f,0,74.55f),
        new(-60.9f,0,73.05f), new(-61.76f,0,72.26f),
        new(-63.13f,0,72.68f), new(-64.33f,0,72.68f)
    };
    readonly MeshCollider terrain;
    readonly Vector3 logSeat;
    Vector3 velocity;
    float clock, settle;
    int next;
    VillageSpeaker speaker;
    float glance;
    const float HopStart=.55f, TurnTime=.62f;
    float Elapsed => clock-HopStart;
    // Hold the standing pose while pivoting, then resume the shared jump.
    float Motion => Elapsed-Mathf.Clamp(Elapsed-1.1f,0,TurnTime);
    float Turn => VillageWagon.Phase(Elapsed,1.1f,1.1f+TurnTime);
    internal float Release => Mathf.SmoothStep(0,1,clock/.5f);

    internal CampArrival(Transform driver, VillageLegs legs)
    {
        actor=driver;
        pose=legs;
        seatStart=actor.position;
        initial=actor.rotation;
        terrain=GameObject.Find("Landscape/Plane_01")?.GetComponent<MeshCollider>();
        for(int i=0;i<path.Length;i++) path[i]=OnGround(path[i]);
        logSeat=new Vector3(-64.33f,1.62f,72.07f);
    }

    Vector3 OnGround(Vector3 p)
    {
        p.y=1.3f;
        if(terrain && terrain.Raycast(new Ray(p+Vector3.up*3,Vector3.down),out var hit,6))
            p.y=hit.point.y;
        return p;
    }

    internal void Advance(float dt)
    {
        if(settle>=1)
        {
            float target=0;
            if(speaker && speaker.Listener)
            {
                Vector3 local=actor.InverseTransformPoint(speaker.Listener.position);
                target=Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-62,62);
            }
            glance=Mathf.MoveTowards(glance,target,160*dt);
            return;
        }
        clock+=dt;
        if(clock<=HopStart) return;
        if(next==0)
        {
            Vector3 deck=seatStart+initial*new Vector3(0,-.35f,.31f);
            var heading=Quaternion.LookRotation(Vector3.ProjectOnPlane(path[0]-deck,Vector3.up));
            actor.rotation=Quaternion.Slerp(initial,heading,Turn);
            Vector3 start=Vector3.Lerp(seatStart,deck,VillageWagon.Phase(Motion,.28f,1.08f));
            float air=Mathf.Clamp01((Motion-1.54f)/.56f);
            // Extra lift clears the solid side rail, unlike the open passenger exit.
            actor.position=Vector3.Lerp(start,path[0],air)+Vector3.up*(3.25f*air*(1-air));
            if(Motion>=2.4f) next++;
            return;
        }
        if(next<path.Length)
        {
            var toward=Vector3.ProjectOnPlane(path[next]-actor.position,Vector3.up);
            var facing=Quaternion.LookRotation(toward);
            actor.rotation=Quaternion.RotateTowards(actor.rotation,facing,230*dt);
            float step=1.28f*dt*Mathf.Clamp01(Vector3.Dot(actor.forward,toward.normalized)*1.3f);
            var previous=actor.position;
            actor.position=OnGround(Vector3.MoveTowards(previous,path[next],step));
            velocity=(actor.position-previous)/dt;
            if(Vector3.Distance(actor.position,path[next])<.075f) next++;
            return;
        }
        velocity=Vector3.zero;
        actor.rotation=Quaternion.RotateTowards(actor.rotation,Quaternion.identity,180*dt);
        if(Quaternion.Angle(actor.rotation,Quaternion.identity)>1) return;
        settle=Mathf.Min(1,settle+dt/.82f);
        actor.position=Vector3.Lerp(path[path.Length-1],logSeat,Mathf.SmoothStep(0,1,settle));
        if(settle>=1)
        {
            speaker=actor.gameObject.AddComponent<VillageSpeaker>();
            speaker.MeetCoachman();
        }
    }

    internal void Animate(Transform bed, Vector3[] hands)
    {
        if (next==0)
        {
            if (Elapsed<=0) pose.Sit(bed,hands,.25f,1,true,true);
            else pose.LeaveCart(bed,hands,Motion,true,Turn);
        }
        else if(settle>0) pose.SitByFire(Mathf.SmoothStep(0,1,settle),glance);
        else pose.Pose(actor.eulerAngles.y,20,true,velocity,1.5f,3,0,0);
    }
}
