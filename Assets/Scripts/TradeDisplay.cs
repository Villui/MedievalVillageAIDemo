using UnityEngine;
using System.Collections.Generic;

// One display per shop. Meshes and materials for tools are shared with the held models.
public sealed partial class PlayerEquipment
{
    readonly GameObject[] display = new GameObject[stock.Length];
    readonly bool[] sold = new bool[stock.Length];
    Mesh folded;

    internal void StockTable(Transform table)
    {
        var counter = Resources.Load<Mesh>("Roadside/TradeCounter");
        if (!counter || !axe || !pickaxe) return;
        table.GetComponent<MeshFilter>().sharedMesh = counter;
        if (table.TryGetComponent<MeshCollider>(out var collider)) collider.sharedMesh = counter;
        var atlas = axe.GetComponent<MeshRenderer>().sharedMaterial;
        folded = FoldedCloth();
        for (int i=0; i<stock.Length; ++i)
        {
            var item = stock[i].item;
            if (sold[i]) continue;
            var model = display[i] = new GameObject(Names[(int)item]);
            var t = model.transform;
            t.SetParent(table,false);
            var mesh = item == Gear.Axe ? axe.GetComponent<MeshFilter>().sharedMesh :
                       item == Gear.Pickaxe ? pickaxeMesh : folded;
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = atlas;
            if (Tool(item))
            {
                t.localRotation = Quaternion.Euler(0,item == Gear.Axe ? 78 : -90,0);
                t.localScale = Vector3.one * (item == Gear.Axe ? 1.12f : .91f);
                var center = new Vector3(item == Gear.Axe ? .45f : -.47f,.971f,-.004f);
                t.localPosition = center - t.localRotation * Vector3.Scale(
                    new Vector3(mesh.bounds.center.x,mesh.bounds.min.y,mesh.bounds.center.z),t.localScale);
            }
            else
            {
                t.localPosition = new Vector3((i-3)*.65f,.67f,.511f);
                t.localRotation = Quaternion.Euler(0,(i-3)*4,0);
                t.localScale = new Vector3(1-.07f*(i-2),i==3 ? .85f : i==4 ? 1.13f : 1,1);
            }
        }
    }

    // Two layers of folded fabric with bevelled edges and contrasting hems.
    static Mesh FoldedCloth()
    {
        var verts=new List<Vector3>();
        var tex=new List<Vector2>();
        var indices=new List<int>();
        Vector2[] outline={new(-.8f,-1),new(-1,-.72f),new(-1,.72f),new(-.8f,1),
            new(.8f,1),new(1,.72f),new(1,-.72f),new(.8f,-1)};
        for(int layer=0;layer<2;layer++)
        {
            Vector3 Point(int i,int ring)
            {
                var p=outline[i%8];
                float s=(ring==0||ring==3 ? .87f : 1f)*(1-.08f*layer);
                return new Vector3(p.x*.219f*s+.012f*layer,layer*.078f+ring*.026f,p.y*.134f*s);
            }
            void Tri(Vector3 a,Vector3 b,Vector3 c,bool dark)
            {
                int n=verts.Count;
                verts.Add(a);verts.Add(b);verts.Add(c);
                Vector2 uv = new Vector2(784,dark ? 304 : 464)/1024;
                for(int j=0;j<3;j++){indices.Add(n+j);tex.Add(uv);}
            }
            for(int i=0;i<8;i++)
            {
                for(int r=0;r<3;r++)
                {
                    var a=Point(i,r);var b=Point(i+1,r);var c=Point(i+1,r+1);var d=Point(i,r+1);
                    Tri(a,b,c,r==0);Tri(a,c,d,r==0);
                }
                Tri(new Vector3(.012f*layer,(layer+1)*.078f,0),Point(i,3),Point(i+1,3),false);
            }
        }
        var cloth=new Mesh{name="Folded cloth"};
        cloth.SetVertices(verts);cloth.SetUVs(0,tex);cloth.SetTriangles(indices,0);cloth.RecalculateNormals();
        cloth.UploadMeshData(true);
        return cloth;
    }
}
