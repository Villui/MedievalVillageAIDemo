using System.Collections.Generic;
using UnityEngine;

// Local +Z points toward the horse. Batch the fixed timbers and rotating wheels separately.
internal sealed class WagonBody
{
    const float Radius = .54f;
    readonly Transform axle;
    readonly Material[] finishes;
    readonly Mesh frame, wheels;
    readonly HorseReins tack;

    readonly Transform[] poles = new Transform[2];
    readonly Transform bed, collar;
    readonly Mesh breastGear;

    static Vector3 Socket(float s) => new(s*.34f,1.018f,.30f);
    static Vector3 Guide(float s) => new(s*.268f,1.375f,.30f);

    public WagonBody(Transform bed, VillageHorse horse)
    {
        this.bed=bed;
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

        for (int j=-3;j<=3;j++) Beam(1,new(j*.17f,.56f,0),new(.164f,.08f,2.38f));
        Beam(2,new(0,.5f,0),new(1.7f,.13f,.15f));
        for (int side=-1;side<=1;side+=2)
        {
            Beam(0,new(side*.46f,.45f,0),new(.12f,.15f,2.44f));
            Beam(2,new(side*.46f,.49f,1.13f),new(.16f,.18f,.18f));
            for (int i=0;i<3;i++)
                Beam(i%2,new(side*.612f,.68f+.15f*i,0),new(.065f,.14f,2.32f));
            for (int i=-1;i<=1;i++)
            {
                Beam(0,new(side*.65f,.8f,i*1.07f),new(.075f,.6f,.09f));
                Beam(2,new(side*.65f,1.04f,i*1.07f),new(.088f,.1f,.106f));
            }
            Beam(0,new(0,.73f,side*.54f),new(1.1f,.32f,.11f));
            Beam(1,new(0,.91f,side*.54f),new(1.16f,.08f,.42f));
            Beam(0,new(0,.48f,side*1.16f),new(1.29f,.1f,.11f));
        }
        // Rein rest at the front of the cart.
        Beam(0,new(0,1.02f,1.065f),new(1.34f,.068f,.075f));
        frame=Batch(bed);
        axle=new GameObject("Iron-rimmed wheels").transform;
        axle.SetParent(bed,false);
        axle.localPosition=Vector3.up*Radius;
        for(int side=-1;side<=1;side+=2)
        {
            float x=side*.79f;
            for(int i=0;i<16;i++)
            {
                float a=i*22.5f;
                Vector3 spoke=Quaternion.Euler(a,0,0)*Vector3.up;
                Beam(2,Vector3.right*x+spoke*.515f,new(.125f,.05f,.207f),a);
                Beam(0,Vector3.right*x+spoke*.46f,new(.115f,.07f,.188f),a);
                if (i%2==0) Beam(1,Vector3.right*x+spoke*.245f,new(.064f,.46f,.056f),a);
            }
            Beam(0,new(x,0,0),new(.245f,.2f,.2f));
            Beam(2,new(x+side*.125f,0,0),new(.04f,.135f,.135f));
        }
        wheels=Batch(axle);
        // Build in the horse's bind frame, then parent to the moving rig.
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
        Transform Segment(string name,Material material)
        {
            var part=new GameObject(name);
            part.transform.SetParent(bed,false);
            part.AddComponent<MeshFilter>().sharedMesh=block;
            part.AddComponent<MeshRenderer>().sharedMaterial=material;
            return part.transform;
        }
        collar=Gear("Breast collar",horse.chest);
        tack=horse.Tack;
        for(int i=0;i<2;i++) poles[i]=Segment("Ash shaft",finishes[0]);

        Loop(new(0,1.055f,.30f),Vector3.right*.283f,Vector3.up*.361f,0,.056f);
        for(int i=0;i<2;i++)
        {
            float s=i==0?-1:1;
            var joint=Socket(s);
            var breast=new Vector3(s*.254f,1.01f,.56f);
            Strap(0,joint,breast,.069f,.1f);
            Strap(0,breast,new(0,1.01f,.746f),.07f,.1f);
            Strap(0,breast,new(.12f*s,1.39f,.46f),.048f,.047f);
            Strap(0,joint,new(.238f*s,1.286f,.3f),.058f,.058f);
            Strap(0,joint,new(.27f*s,1.02f,.30f),.07f,.09f);
            Beam(2,joint,new(.12f,.135f,.14f));
            Beam(1,joint+Vector3.right*(s*.064f),new(.023f,.067f,.08f));
            Loop(Guide(s),Vector3.right*.042f,Vector3.up*.046f,1,.018f);
            Strap(2,Guide(s),new Vector3(.218f*s,1.28f,.3f),.028f,.03f);
        }
        Beam(1,new(0,1.01f,.756f),new(.09f,.105f,.034f));
        breastGear=Batch(collar);

    }

    public void Roll(float distance) => axle.localRotation=Quaternion.Euler(distance/Radius*Mathf.Rad2Deg,0,0);

    static void Connect(Transform part,Vector3 start,Vector3 end,float thickness)
    {
        var delta=end-start;
        part.SetPositionAndRotation((start+end)*.5f,Quaternion.LookRotation(delta));
        part.localScale=new Vector3(thickness,thickness,delta.magnitude+.016f);
    }

    public void Harness(Vector3[] hands)
    {
        for(int i=0;i<2;i++)
        {
            float s=i==0?-1:1;
            var guide=collar.TransformPoint(Guide(s));
            Connect(poles[i],bed.TransformPoint(.46f*s,.49f,1.13f),collar.TransformPoint(Socket(s)),.082f);
            tack.Draw(i,hands[i],guide);

        }
    }

    static void Release(Object item)
    {
        if (Application.isPlaying) Object.Destroy(item);
        else Object.DestroyImmediate(item);
    }

    public void Dispose()
    {
        Release(frame);
        Release(wheels);

        Release(breastGear);
        foreach (var finish in finishes) Release(finish);
    }
}
