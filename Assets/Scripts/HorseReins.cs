using UnityEngine;
using System.Collections.Generic;

// One bridle and one two-strand dynamic mesh per horse. The wagon routes
// the same reins through its collar rings before they reach the driver's hands.
internal sealed class HorseReins
{
    readonly VillageHorse horse;
    readonly Transform bridle;
    readonly Mesh headGear, rope;
    readonly Material[] finishes;
    const int Steps=16, Sides=5, Strand=(Steps+1)*Sides;
    readonly Vector3[] vertices=new Vector3[2*Strand];
    readonly Vector3[] normals=new Vector3[2*Strand];
    float beat, pace;
    int ridden=-2;
    static Vector3 Bit(float s) => new(s*.114f,1.412f,1.288f);

    internal HorseReins(VillageHorse horse)
    {
        this.horse=horse;
        var source = Resources.Load<Material>("PracticeWood");
        Color[] colors = { new(.37f,.19f,.095f), new(.63f,.38f,.19f), new(.2f,.19f,.18f) };
        finishes = new Material[colors.Length];
        for (int i=0;i<colors.Length;i++)
            finishes[i] = new Material(source) { mainTexture = null, color = colors[i] };

        var block = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var pieces = new List<CombineInstance>[] { new(), new(), new() };
        void Beam(int finish,Vector3 position,Vector3 size,float roll=0)
        {
            pieces[finish].Add(new CombineInstance { mesh=block,
                transform=Matrix4x4.TRS(position,Quaternion.Euler(roll,0,0),size) });
        }

        Mesh Batch(Transform parent)
        {
            var groups = new CombineInstance[pieces.Length];
            for(int i=0;i<groups.Length;i++)
            {
                var chunk = new Mesh();
                chunk.CombineMeshes(pieces[i].ToArray());
                groups[i].mesh = chunk;
                pieces[i].Clear();
            }
            var mesh = new Mesh { name = parent.name };
            mesh.CombineMeshes(groups,false,false);
            foreach(var group in groups) Release(group.mesh);
            parent.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            parent.gameObject.AddComponent<MeshRenderer>().sharedMaterials=finishes;
            return mesh;
        }

        Transform Gear(string name,Transform bone)
        {
            var root=new GameObject(name).transform;
            root.SetParent(horse.transform,false);
            root.SetParent(bone,true);
            return root;
        }
        void Strap(int finish,Vector3 a,Vector3 b,float width,float depth)
        {
            Vector3 axis=b-a;
            Vector3 up=Mathf.Abs(axis.normalized.y)>.96f ? Vector3.forward : Vector3.up;
            pieces[finish].Add(new CombineInstance { mesh=block,
                transform=Matrix4x4.TRS((a+b)*.5f,Quaternion.LookRotation(axis,up),
                    new Vector3(width,depth,axis.magnitude+.01f)) });
        }
        void Loop(Vector3 center,Vector3 horizontal,Vector3 vertical,int finish,float size)
        {
            Vector3 previous=center+horizontal;
            for(int j=1;j<=16;j++)
            {
                float angle=j*Mathf.PI/8;
                var point=center+horizontal*Mathf.Cos(angle)+vertical*Mathf.Sin(angle);
                Strap(finish,previous,point,size,size);
                previous=point;
            }
        }
        Transform head=System.Array.Find(horse.GetComponentsInChildren<Transform>(),t=>t.name=="Head");
        bridle=Gear("Bridle",head ? head : horse.chest);

        Loop(new(0,1.473f,1.307f),Vector3.right*.101f,new(0,.134f,.044f),0,.031f);
        for(int i=0;i<2;i++)
        {
            float s=i==0?-1:1;
            var cheek=new Vector3(.136f*s,1.485f,1.04f);
            Strap(0,Bit(s),cheek,.031f,.034f);
            Strap(0,cheek,new Vector3(.083f*s,1.718f,.967f),.03f,.032f);
            Strap(0,cheek,new Vector3(.06f*s,1.336f,1.063f),.025f,.03f);
            Loop(Bit(s),Vector3.forward*.047f,Vector3.up*.047f,1,.015f);
            Beam(2,cheek,new(.045f,.055f,.05f));
        }
        Beam(0,new(0,1.718f,.967f),new(.174f,.035f,.04f));
        Beam(0,new(0,1.336f,1.063f),new(.135f,.026f,.03f));
        headGear=Batch(bridle);

        var root=new GameObject("Leather reins");
        root.transform.SetParent(horse.transform,false);
        rope=new Mesh {name="Reins"};
        rope.MarkDynamic();
        var triangles=new int[2*Steps*Sides*6];
        int k=0;
        for(int i=0;i<2;i++)
        for(int j=0;j<Steps;j++)
        for(int a=0;a<Sides;a++)
        {
            int b=i*Strand+j*Sides;
            int x=b+a,y=b+(a+1)%Sides;
            triangles[k++]=x; triangles[k++]=y; triangles[k++]=x+Sides;
            triangles[k++]=y; triangles[k++]=y+Sides; triangles[k++]=x+Sides;
        }
        rope.vertices=vertices;
        rope.triangles=triangles;
        root.AddComponent<MeshFilter>().sharedMesh=rope;
        root.AddComponent<MeshRenderer>().sharedMaterial=finishes[0];
        Rest();
    }

    internal void Motion(float stride,float speed)
    {
        beat=stride;
        pace=speed;
    }

    internal float InsidePull(float side) => Mathf.Max(0,side*horse.Steering);

    internal Vector3 Sway(int i)
    {
        float side=i==0?-1:1;
        float nod=beat*(.015f+.021f*pace)+.003f*Mathf.Sin(Time.time*2.1f+side*.4f);
        return (Vector3.up+horse.transform.forward*.64f)*nod
            +horse.transform.right*(side*.005f*beat);
    }

    internal void Rest()
    {
        if(ridden==Time.frameCount-1) return;
        Ride(null,0);
    }

    internal void Ride(VillageLegs rider,float grip)
    {
        if(rider!=null) ridden=Time.frameCount;
        Vector3 Grip(int i)
        {
            float side=i==0?-1:1;
            var rest=horse.Seat+horse.transform.right*(side*.22f)+horse.transform.forward*.14f;
            return rider==null ? rest : Vector3.Lerp(rest,rider.ReinGrip(i),grip);
        }
        var left=Grip(0);
        var right=Grip(1);
        // Continuous return across the palms, resting over the saddle when released.
        var middle=(left+right)*.5f-horse.transform.forward*Mathf.Lerp(.02f,.046f,grip)
            +Vector3.up*Mathf.Lerp(.07f,-.036f-.005f*beat,grip);
        Draw(0,left,null,middle,grip);
        Draw(1,right,null,middle,grip);
    }

    internal void Draw(int i,Vector3 hand,Vector3? ring,Vector3 middle=default,float tension=0)
    {
        float side=i==0?-1:1;
        var root=horse.transform;
        var bit=bridle.TransformPoint(Bit(side));
        const int gripStep=Steps-4;
        Vector3 Point(int j)
        {
            if(!ring.HasValue)
            {
                if(j>gripStep)
                {
                    float u=(j-gripStep)/(float)(Steps-gripStep);
                    var center=(hand+middle)*.5f;
                    center.y=middle.y;
                    return Vector3.Lerp(Vector3.Lerp(hand,center,u),Vector3.Lerp(center,middle,u),u);
                }
                float f=j/(float)gripStep;
                float slack=Mathf.Lerp(.05f+.015f*beat,(.012f+.004f*beat)*(1-.6f*InsidePull(side)),tension);
                float clearance=Mathf.Lerp(.105f,.049f,tension);
                return Vector3.Lerp(bit,hand,f)+4*f*(1-f)*(root.right*side*clearance-Vector3.up*slack);
            }
            bool first=j<=Steps/2;
            float t=first ? j*2f/Steps : j*2f/Steps-1;
            float sag=(first ? .05f : .093f)+.015f*beat;
            return Vector3.Lerp(first ? bit : ring.Value,first ? ring.Value : hand,t)
                +4*t*(1-t)*(root.right*side*.035f-Vector3.up*sag);
        }
        var previous=bit;
        var current=bit;
        for(int j=0;j<=Steps;j++)
        {
            var next=j==Steps ? current : Point(j+1);
            var axis=(next-previous).normalized;
            if(!ring.HasValue && j==Steps) axis=-side*root.right;
            var across=Vector3.Cross(axis,Vector3.up).normalized;
            var up=Vector3.Cross(axis,across);
            for(int a=0;a<Sides;a++)
            {
                float angle=a*2*Mathf.PI/Sides;
                int index=i*Strand+j*Sides+a;
                var normal=across*Mathf.Cos(angle)+up*Mathf.Sin(angle);
                vertices[index]=root.InverseTransformPoint(current+normal*.012f);
                normals[index]=root.InverseTransformDirection(normal);
            }
            previous=current;
            current=next;
        }
        if(i==0) return;
        rope.vertices=vertices;
        rope.normals=normals;
        rope.RecalculateBounds();
    }

    static void Release(Object item)
    {
        if(Application.isPlaying) Object.Destroy(item);
        else Object.DestroyImmediate(item);
    }

    internal void Dispose()
    {
        Release(headGear);
        Release(rope);
        foreach(var mat in finishes) Release(mat);
    }
}