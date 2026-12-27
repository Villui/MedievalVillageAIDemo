using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class PracticeTarget : MonoBehaviour, IVillageMeleeTarget
{
    const int MaxHealth = 60;
    int health = MaxHealth;
    float lastHit = -10;
    WoodImpacts effects;
    Transform post;
    Mesh model;
    Material[] finishes;


    public bool CanHit => health > 0;

    void Awake()
    {
        var box = GetComponent<BoxCollider>();
        box.center = new Vector3(0, .79f, 0);
        box.size = new Vector3(.82f, 1.58f, .43f);
        post = new GameObject("Oak practice bullseye").transform;
        post.SetParent(transform, false);

        var wood = Resources.Load<Material>("PracticeWood");
        finishes = new Material[5];
        Color[] colors = { new(.34f,.17f,.08f), new(.63f,.38f,.17f), new(.88f,.76f,.51f),
                           new(.78f,.11f,.055f), new(.17f,.19f,.2f) };
        var parts = new List<CombineInstance>();
        var surfaces = new List<Material>();
        for (int i = 0; i < finishes.Length; i++)
        {
            finishes[i] = new Material(wood) { color = colors[i], mainTexture = null };
            finishes[i].SetFloat("_Smoothness", i == 4 ? .45f : .12f);
        }

        // Reuse the built-in meshes, then combine the pieces once per finish.
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cube.SetActive(false);
        cylinder.SetActive(false);
        void Piece(int finish, Vector3 center, Vector3 size, float roll = 0, bool disc = false)
        {
            var primitive = disc ? cylinder : cube;
            parts.Add(new CombineInstance {
                mesh = primitive.GetComponent<MeshFilter>().sharedMesh,
                transform = Matrix4x4.TRS(center, Quaternion.Euler(disc ? 90 : 0, 0, roll), size)
            });
            surfaces.Add(finishes[finish]);
        }
        Piece(0, new(0,.66f,-.08f), new(.18f,1.56f,.18f));
        Piece(0, new(0,.06f,0), new(.86f,.16f,.4f));
        foreach (int side in new[] {-1,1})
            Piece(1, new(side*.18f,.31f,-.08f), new(.105f,.56f,.14f), side*36);
        for (int i = 0; i < 3; i++)
            Piece(2, new(0,.55f+.045f*i,-.08f), new(.21f,.035f,.21f));
        void Ring(int finish, float diameter, float z, float depth) =>
            Piece(finish, new(0,1.12f,z), new(diameter,depth*.5f,diameter), 0, true);
        Ring(0,.92f,.045f,.115f);
        Ring(4,.93f,.11f,.04f);
        Ring(1,.86f,.135f,.024f);
        Ring(2,.76f,.15f,.018f);
        Ring(3,.58f,.163f,.016f);
        Ring(2,.4f,.174f,.014f);
        Ring(3,.21f,.185f,.014f);

        Destroy(cube);
        Destroy(cylinder);
        var groups = new CombineInstance[finishes.Length];
        var batch = new List<CombineInstance>();
        for (int i = 0; i < finishes.Length; i++)
        {
            batch.Clear();
            for (int j = 0; j < parts.Count; j++)
                if (surfaces[j] == finishes[i]) batch.Add(parts[j]);
            groups[i].mesh = new Mesh();
            groups[i].mesh.CombineMeshes(batch.ToArray());
        }
        model = new Mesh { name = "Training post" };
        model.CombineMeshes(groups, false, false);
        foreach (var group in groups) Destroy(group.mesh);
        post.gameObject.AddComponent<MeshFilter>().sharedMesh = model;
        post.gameObject.AddComponent<MeshRenderer>().sharedMaterials = finishes;
    }

    public void ReceiveHit(GameObject attacker, int damage, Vector3 contact, Vector3 direction)
    {
        if (health <= 0 || damage <= 0 || !attacker) return;
        int before = health;
        health = Mathf.Max(0, health - damage);
        lastHit = Time.time;
        if (!effects) effects = WoodImpacts.Create(transform);
        effects.Hit(attacker, damage, before, health, MaxHealth,
            transform.position + Vector3.up * 1.75f, contact, direction);
        if (health > 0) return;
        respawnBlocker = attacker.GetComponent<CharacterController>();
        post.gameObject.SetActive(false);
        GetComponent<BoxCollider>().enabled = false;
        effects.DummyBurst(post);
        Invoke(nameof(ResetHealth), 2f);
    }

    CharacterController respawnBlocker;

    void ResetHealth()
    {
        var box = GetComponent<BoxCollider>();
        // Wait for the player to clear the respawn space.
        if (respawnBlocker && respawnBlocker.enabled &&
            new Bounds(transform.TransformPoint(box.center), new Vector3(1f, 1.58f, 1f))
                .Intersects(respawnBlocker.bounds))
        {
            Invoke(nameof(ResetHealth), .25f);
            return;
        }
        health = MaxHealth;
        post.localRotation = Quaternion.identity;
        post.gameObject.SetActive(true);
        box.enabled = true;
    }

    // Set the final pose before PlayerEquipment submits the outline in LateUpdate.
    void Update()
    {
        float t = Time.time - lastHit;
        if (t < .45f)
            post.localRotation = Quaternion.Euler(-6 * Mathf.Sin(22*t) * Mathf.Exp(-10*t), 0, 0);
        else post.localRotation = Quaternion.identity;
    }

    void OnDestroy()
    {
        if (model) Destroy(model);
        if (finishes != null) foreach (var finish in finishes) Destroy(finish);
    }
}