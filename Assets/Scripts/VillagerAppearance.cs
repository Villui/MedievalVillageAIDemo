using UnityEngine;

/// <summary>Randomizes a villager on spawn and when returned from a pool.</summary>
[DisallowMultipleComponent]
public sealed class VillagerAppearance : MonoBehaviour
{
    [Header("Starter outfit and body")]
    [SerializeField] Renderer[] skin, hair, shirts, pants, boots;
    [Header("One hairstyle per spawn")]
    [SerializeField] GameObject[] hairstyles;
    [SerializeField, Range(0, 1)] float baldChance;

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly System.Random Rng = new System.Random();
    static readonly Color32[] SkinTones = {
        new(238,195,158,255), new(220,166,125,255), new(190,133,95,255),
        new(145,94,65,255), new(105,68,51,255), new(81,50,37,255)
    };
    static readonly Color32[] HairTones = {
        new(48,34,27,255), new(88,55,37,255), new(145,94,48,255), new(190,145,83,255),
        new(120,115,105,255), new(143,57,39,255), new(219,180,118,255)
    };
    // These multiply the starter gear's existing dyed cloth and leather texture.
    static readonly (Color32 shirt, Color32 pants, Color32 boots)[] Outfits = {
        (new(204,107,94,255), new(139,121,119,255), new(133,94,70,255)),
        (new(103,192,159,255), new(149,133,99,255), new(129,89,60,255)),
        (new(103,162,234,255), new(127,135,163,255), new(105,90,79,255)),
        (new(240,185,94,255), new(152,118,93,255), new(146,93,68,255)),
        (new(171,129,195,255), new(139,127,162,255), new(108,86,92,255)),
        (new(236,226,194,255), new(111,139,145,255), new(149,104,75,255)),
        (new(165,186,101,255), new(156,122,107,255), new(112,91,65,255))
    };
    MaterialPropertyBlock block;

    bool coachman;
    Mesh scarf;
    Material wool;

    internal void DressCoachman()
    {
        coachman=true;
        Tint(skin,SkinTones[1]);
        Tint(hair,new Color32(164,151,131,255));
        Tint(shirts,new Color32(202,92,55,255));
        Tint(pants,new Color32(94,117,127,255));
        Tint(boots,new Color32(140,90,54,255));
        for(int i=0;i<hairstyles.Length;i++) hairstyles[i].SetActive(i==1);
        if (scarf) return;

        // A folded wool neckerchief with a pointed front, fitted in the bind pose.
        var bones=GetComponentsInChildren<Transform>(true);
        var neck=System.Array.Find(bones,b=>b.name=="Neck_M");
        var chest=System.Array.Find(bones,b=>b.name=="Chest_M");
        if (!neck || !chest) return;
        var cloth=new GameObject("Coachman's neckerchief");
        cloth.transform.SetPositionAndRotation(neck.position,transform.rotation);
        cloth.transform.SetParent(chest,true);
        const int count=12;
        var vertices=new Vector3[count*4];
        var faces=new int[count*18];
        for(int i=0;i<count;i++)
        {
            float a=i*2*Mathf.PI/count;
            float x=Mathf.Sin(a), z=Mathf.Cos(a), tip=Mathf.Pow(Mathf.Max(0,z),8);
            vertices[i]=new Vector3(.076f*x,.045f,.076f*z);
            vertices[i+count]=new Vector3(.123f*x,.023f-.022f*tip,.128f*z);
            vertices[i+2*count]=new Vector3(.154f*x,-.025f-.095f*tip,.174f*z+.024f*tip);
            vertices[i+3*count]=new Vector3(.075f*x,-.055f-.102f*tip,.089f*z);
            for(int j=0;j<3;j++)
            {
                int k=j*count+i, m=j*count+(i+1)%count, f=k*6;
                faces[f]=k;faces[f+1]=k+count;faces[f+2]=m;
                faces[f+3]=m;faces[f+4]=k+count;faces[f+5]=m+count;
            }
        }
        scarf=new Mesh {name="Folded wool",vertices=vertices,triangles=faces};
        scarf.RecalculateNormals();
        wool=new Material(Resources.Load<Material>("PracticeWood")) {mainTexture=null,color=new Color(.09f,.48f,.47f)};
        cloth.AddComponent<MeshFilter>().sharedMesh=scarf;
        cloth.AddComponent<MeshRenderer>().sharedMaterial=wool;
    }

    void OnDestroy()
    {
        if(scarf) Destroy(scarf);
        if(wool) Destroy(wool);
    }

    void OnEnable()
    {
        if (Application.isPlaying) Randomize();
    }

    public void Randomize()
    {
        if(coachman) return;
        var palette = Outfits[Rng.Next(Outfits.Length)];
        Tint(skin, SkinTones[Rng.Next(SkinTones.Length)]);
        Tint(hair, HairTones[Rng.Next(HairTones.Length)]);
        Tint(shirts, palette.shirt);
        Tint(pants, palette.pants);
        Tint(boots, palette.boots);
        if (hairstyles == null || hairstyles.Length == 0) return;
        int choice = Rng.NextDouble() < baldChance ? -1 : Rng.Next(hairstyles.Length);
        for (int i = 0; i < hairstyles.Length; i++)
            if (hairstyles[i]) hairstyles[i].SetActive(i == choice);
    }

    void Tint(Renderer[] parts, Color color)
    {
        if (parts == null) return;
        block ??= new MaterialPropertyBlock();
        foreach (var part in parts)
        {
            if (!part) continue;
            part.GetPropertyBlock(block);
            block.SetColor(BaseColor, color);
            part.SetPropertyBlock(block);
        }
    }
}
