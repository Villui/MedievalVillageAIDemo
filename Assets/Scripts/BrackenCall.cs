using System.Collections.Generic;
using UnityEngine;

// Only the watchman's horse receives a call. Plan on demand, splitting terrain
// and clearance queries over frames so a long call cannot stall a single frame.
public sealed partial class VillageHorse
{
    readonly AudioClip[] whistles = new AudioClip[3];
    AudioSource reply;
    float replyStart, replyDuration;
    internal bool Responding { get; private set; }
    float NeighLift
    {
        get
        {
            if (!reply || replyDuration<=0) return 0;
            float t=(Time.time-replyStart)/replyDuration;
            return Mathf.SmoothStep(0,1,t/.17f)*Mathf.SmoothStep(0,1,(1-t)/.41f);
        }
    }
    AudioSource caller;
    Transform summon;
    readonly List<Vector3> waypoints = new();
    int nextPoint, retries;
    bool planning, callAfterArrival;
    Vector3 destination;
    float nextCall;

    internal float Whistle(Transform player)
    {
        if (Time.time < nextCall || Responding || !isActiveAndEnabled || hitched) return 0;
        if (!caller)
        {
            var sounds = Resources.Load<HoofSounds>("HoofSounds");
            caller = player.gameObject.AddComponent<AudioSource>();
            reply = gameObject.AddComponent<AudioSource>();
            caller.playOnAwake = reply.playOnAwake = false;
            if (sounds) caller.outputAudioMixerGroup = reply.outputAudioMixerGroup = sounds.output;
            caller.volume = .32f;
            reply.clip = Resources.Load<AudioClip>("BrackenNeigh");
            reply.volume = .72f;
            reply.spatialBlend = .68f;
            reply.minDistance = 7;
            reply.maxDistance = 55;
        }
        int variant = Random.Range(0,whistles.Length);
        if (!whistles[variant]) whistles[variant] = CreateWhistle(.56f+.14f*variant);
        caller.clip = whistles[variant];
        caller.pitch = Random.Range(.91f,1.10f);
        float duration = caller.clip.length/caller.pitch;
        Responding = true;
        nextCall = Time.time + 1.8f;
        StartCoroutine(CallAndReply(player,duration));
        return duration;
    }

    System.Collections.IEnumerator CallAndReply(Transform player,float duration)
    {
        yield return new WaitForSeconds(.32f);
        if (caller) caller.Play();
        yield return new WaitForSeconds(duration+.12f);
        reply.pitch = Random.Range(.94f,1.04f);
        replyStart = Time.time;
        replyDuration = reply.clip ? reply.clip.length/reply.pitch : .9f;
        reply.Play();
        yield return new WaitForSeconds(replyDuration);
        Responding = false;
        if (!player) yield break;
        if (Arriving)
        {
            if (!summon) callAfterArrival = true;
            yield break;
        }
        BeginCall(player);
    }
    void BeginCall(Transform player)
    {
        if (FlatDistance(player.position,transform.position) <= 1.65f) return;
        summon = player;
        retries = 0;
        Arriving = true;
        PlanCall();
    }

    static AudioClip CreateWhistle(float duration)
    {
        const int rate = 24000;
        float[] samples = new float[Mathf.RoundToInt(rate*duration)];
        double phase = 0;
        for (int i=0; i<samples.Length; i++)
        {
            float t = .7f*i/samples.Length;
            float pitch = 1180 + 530*Mathf.SmoothStep(0,1,t/.16f)
                - 470*Mathf.SmoothStep(0,1,(t-.26f)/.42f) + 10*Mathf.Sin(42*t);
            phase += 2*System.Math.PI*pitch/rate;
            float breath = Mathf.SmoothStep(0,1,t/.06f)*Mathf.SmoothStep(0,1,(.7f-t)/.16f);
            samples[i] = breath*(float)(.73*System.Math.Sin(phase)+.045*System.Math.Sin(2*phase));
        }
        var clip = AudioClip.Create("Call Bracken",samples.Length,1,rate,false);
        clip.SetData(samples,0);
        return clip;
    }

    static float FlatDistance(Vector3 a,Vector3 b)
    {
        a.y=b.y=0;
        return Vector3.Distance(a,b);
    }

    static Vector3 MeetingPoint(Vector3 p)
    {
        if (MarketSide.Contains(p) || HouseSide.Contains(p)) p.z = WestRoad;
        return p;
    }

    void PlanCall()
    {
        destination = MeetingPoint(summon.position);
        blockedTime = 0;
        waypoints.Clear();
        nextPoint = 0;
        planning = true;
        StartCoroutine(FindRoute());
    }

    struct Node
    {
        public Vector3 point;
        public int parent;
        public float cost;
    }

    // The horse can step over short scenery, but not walls, water or trees.
    bool Accessible(Vector3 from,ref Vector3 p)
    {
        if (MarketSide.Contains(p) || HouseSide.Contains(p) || !Floor(p,out var hit,true)) return false;
        p.y = hit.point.y;
        if (Mathf.Abs(p.y-from.y) > RideStep) return false;
        int n = Physics.OverlapCapsuleNonAlloc(p+Vector3.up*.83f,p+Vector3.up*1.52f,
            .44f,contacts,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for (int i=0;i<n;i++)
        {
            var c=contacts[i];
            if (c!=body && c!=water && c!=hit.collider && !c.transform.IsChildOf(summon)) return false;
        }
        return n<contacts.Length;
    }

    readonly List<Node> nodes = new();
    readonly HashSet<Vector2Int> visited = new();
    readonly SortedSet<(float score,int index)> frontier = new();

    System.Collections.IEnumerator FindRoute()
    {
        const float spacing = .8f;
        Vector3 start = transform.position;
        nodes.Clear();
        visited.Clear();
        frontier.Clear();
        nodes.Add(new Node{point=start,parent=-1});
        frontier.Add((0,0));
        visited.Add(Vector2Int.zero);
        int nearest=0;
        float best=FlatDistance(start,destination);
        int budget=0;
        while (frontier.Count>0 && nodes.Count<6000 && best>1.15f)
        {
            if (++budget>16)
            {
                budget=0;
                yield return null;
                if (!summon) { planning=false; yield break; }
            }
            var head=frontier.Min;
            frontier.Remove(head);
            var current=nodes[head.index];
            float distance=FlatDistance(current.point,destination);
            if (distance<best) { best=distance; nearest=head.index; }
            if (best<=1.15f) break;
            for(int x=-1;x<=1;x++)
            for(int z=-1;z<=1;z++)
            {
                if(x==0 && z==0) continue;
                var point=current.point+new Vector3(x*spacing,0,z*spacing);
                var key=new Vector2Int(Mathf.RoundToInt((point.x-start.x)/spacing),Mathf.RoundToInt((point.z-start.z)/spacing));
                if(!visited.Add(key) || !Accessible(current.point,ref point)) continue;
                float cost=current.cost+spacing*(x*z==0 ? 1f : 1.4142f);
                frontier.Add((cost+1.35f*FlatDistance(point,destination),nodes.Count));
                nodes.Add(new Node{point=point,parent=head.index,cost=cost});
            }
        }
        for(int i=nearest;i>0;i=nodes[i].parent) waypoints.Add(nodes[i].point);
        waypoints.Reverse();
        planning=false;
    }

    void AnswerCall(float dt)
    {
        if (planning) return;
        Vector3 p=transform.position;
        while (nextPoint<waypoints.Count && FlatDistance(p,waypoints[nextPoint])<.43f) nextPoint++;
        float gap=FlatDistance(p,destination);
        bool finished=!summon || nextPoint==waypoints.Count || gap<1.6f;
        if (summon && (finished || blockedTime>.85f) && retries<2 &&
            (blockedTime>.85f || FlatDistance(destination,MeetingPoint(summon.position))>2f))
        {
            retries++;
            Speed=0;
            AnimateGait(0,1.5f,6f,dt);
            PlanCall();
            return;
        }
        if (finished || blockedTime>.85f || FlatDistance(p,summon.position)<1.55f)
        {
            Speed=0;
            AnimateGait(0,1.5f,6f,dt);
            summon=null;
            Arriving=false;
            return;
        }
        Vector3 forward=waypoints[nextPoint]-p;
        forward.y=0;
        float angle=Vector3.SignedAngle(transform.forward,forward,Vector3.up);
        float steering=Mathf.Clamp(angle/Mathf.Max(1f,dt*92f),-1f,1f);
        // Ease down to the normal walking gait before the final approach.
        // The player can move closer while the route still ends at the whistle point.
        float distance=Mathf.Min(gap,FlatDistance(p,summon.position));
        float speed=Mathf.SmoothStep(1.5f,6f,Mathf.InverseLerp(5f,12f,distance));
        speed=Mathf.Min(speed,Mathf.Max(0f,(distance-1.42f)*2f));
        if (nextPoint+1<waypoints.Count)
        {
            Vector3 following=waypoints[nextPoint+1]-waypoints[nextPoint];
            following.y=0;
            if (Vector3.Angle(forward,following)>30) speed=Mathf.Min(speed,1.5f);
        }
        if (Mathf.Abs(angle)>45) speed=0;
        else if(Mathf.Abs(angle)>15) speed=Mathf.Min(speed,1.5f);
        Step(steering,speed,1.5f,6f,dt);
        if(speed>0 && FlatDistance(transform.position,p)<.08f*dt) blockedTime+=dt;
        else blockedTime=0;
    }
}
