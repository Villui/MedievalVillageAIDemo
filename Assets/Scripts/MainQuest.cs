using UnityEngine;
using static VillagePanel;

// One journal per player. Each step uses the normal alternating dialogue controls.
internal sealed partial class MainQuest
{
    enum Stage { Cart, Watch, Herbalist, Gather, Return, Market, Report, Logging, Deliver, Forge, Mining, IronDelivery, Crossing, Island, Done }
    Stage stage;
    static readonly string[] watch = {
        "I just came in with Halvor. Any work going in town?",
        "See that woodshed? Last week the logs came up to the rafters.",
        "Where did it all go?",
        "Cold nights. We're running out of firewood. Could you help us fell a few trees?",
        "I can swing an axe, but I don't own one. And my purse is empty.",
        "Find Freya, our herbalist. She pays good coin for anyone willing to gather plants."
    };
    static readonly string[] herbs = {
        "Eirik says you need a hand gathering plants.",
        "I do. Go out the east gate and turn right. Look in the grass beside the road.",
        "What am I looking for?",
        "Two red mushrooms with white spots. Pick only the biggest, most mature ones.",
        "And the flowers?",
        "Two bunches in full bloom. Take the biggest ones and leave the little ones to grow.",
        "Eirik needs woodcutters. Will that earn me enough for an axe?",
        "Aye. Bring me all four and I'll pay you ten coins. That's the price of an axe at the market."
    };
    static readonly string[] noRoomForCoins = {
        "I have the four plants you asked for.",
        "Good. Make a little room in your pack first, so you have somewhere to put your coins."
    };
    const int Payment = 10;
    static readonly string[] reminder = {
        "Where did you say to look?",
        "Turn right outside the east gate. Look for the largest spotted red caps and the biggest flowers."
    };
    static readonly string[] payment = {
        "Two spotted mushrooms and two bunches of flowers. How did I do?",
        "Just right. Here's your ten coins. Look for the trader on the west side of the market.",
        "Thank you, Freya. I'll get to work on that firewood.",
        "Good. My hearth's down to the last log."
    };

    const int RequiredWood = 20;
    const int VillageShare = 15;
    const int ForgeShare = RequiredWood - VillageShare;
    internal const int RequiredIron = 15;
    int previousIron = -1;
    string ironText;
    PlayerEquipment equipment;
    internal VillageHorse Bracken { get; private set; }
    int previousWood = -1;
    string woodText;
    static readonly string[] assignment = {
        "I've got my axe, Eirik. How much wood do you need?",
        "Twenty logs. That'll keep the village hearths going for a few more days.",
        "Where should I start?",
        "Past the west gate. Fell a tree, then chop the fallen trunk into logs. Bring them back to me.",
        "Twenty logs is a long haul on foot.",
        "Then take Bracken. That chestnut coming through the west gate is yours to keep.",
        "How do I call him back?",
        "Just whistle. He knows his way back to you."
    };
    static readonly string[] shortfall = {
        "How many logs did you need again?",
        "Twenty in all. Chop the fallen trunks outside the walls and bring the logs here."
    };
    static readonly string[] delivery = {
        "Twenty logs, just as you asked. Where do you want them?",
        "Leave fifteen here. That'll keep the hearths going for a few days.",
        "What about the other five?",
        "Take them to Torsten, our blacksmith. His forge went cold this morning."
    };
    static readonly string[] forge = {
        "Eirik sent me with five logs for your forge.",
        "Thank you! I was down to burning the legs off my stool.",
        "That would make for a long day on your feet.",
        "It would. And since you're here, could you do me one more kindness?",
        "What do you need?",
        "Fifteen pieces of iron. Follow the road west to the signpost, then take the path up the hill.",
        "How will I spot the ore in the dark?",
        "Look for pale veins in the big rock. Take my pickaxe and this lantern. It clips to your belt in the utility slot.",
        "And when I'm on Bracken?",
        "Hang it by the saddle. Now, bring me that iron and I can get back to work."
    };
    static readonly string[] makeRoom = {
        "I've brought your firewood.",
        "Make a little room in your pack first. I've a pickaxe and a lantern for you."
    };
    static readonly string[] mineReminder = {
        "Which way to the iron again?",
        "West past the gate, then uphill at the signpost. Strike the pale veins with the pickaxe."
    };
    static readonly string[] ironDelivery = {
        "Fifteen pieces of iron from the western hill. Will that do?",
        "Aye, that's the lot! Now I can mend the ploughs before the frost sets in.",
        "Shall I leave the pickaxe and lantern here?",
        "Keep them. Listen, I heard someone cry out for help on the island. Then it went quiet.",
        "Is there a way across?",
        "Take the boat by the docks. Row over and see who needs help. Hurry!"
    };
    static readonly string[] islandMeeting = {
        "Astrid! Torsten heard a cry for help. Are you hurt?",
        "I'm all right. I called out when I found this animal at the water's edge.",
        "There's blood in the shallows. Did you see what killed it?",
        "No. By the time I got here it was already dead. Watch your step. I want a closer look at these tracks."
    };
    static readonly string[] shoreReminder = {
        "Have you found any more tracks?",
        "Just these. The water's already washing them away."
    };
    // Ordered along the grassy shoulder outside the east gate. Pick in any order.
    static readonly Vector3[] sites = {
        new(26.63f,1f,118.51f), new(28.95f,.98f,117.22f),
        new(30.71f,.99f,118.48f), new(32.66f,.97f,117f),
        new(27.96f,.96f,116.28f), new(31.91f,.96f,116.53f), new(33.31f,.98f,117.81f)
    };
    readonly System.Collections.Generic.List<Forage> plants = new();
    readonly struct Forage
    {
        internal readonly Vector3 position;
        internal readonly bool mushroom;
        internal readonly GameObject model;
        internal readonly VillageVerge verge;
        internal readonly int patch, item;

        internal Forage(Vector3 point, bool cap, GameObject plant = null,
            VillageVerge owner = null, int cell = 0, int slot = 0)
        {
            position = point;
            mushroom = cap;
            model = plant;
            verge = owner;
            patch = cell;
            item = slot;
        }
    }
    int mushrooms, flowers;
    string gatherText;
    Transform seller;
    float completedUntil;
    VillageSpeaker target, islandContact;
    bool IsObjective(VillageSpeaker npc) =>
        stage is Stage.Crossing or Stage.Island ? npc == islandContact : npc.Name == Speaker;
    Mesh pillar;
    Material light;
    GUIStyle text;
    readonly GUIContent label = new();

    internal void Arrive(Transform trader, PlayerEquipment gear)
    {
        if (stage != Stage.Cart) return;
        equipment = gear;
        seller = trader;
        stage = Stage.Watch;
    }

    string Speaker => stage switch {
        Stage.Watch or Stage.Report or Stage.Logging or Stage.Deliver => "Eirik",
        Stage.Herbalist or Stage.Gather or Stage.Return => "Freya",
        Stage.Forge or Stage.Mining or Stage.IronDelivery => "Torsten",
        _ => null
    };

    internal string[] Conversation(VillageSpeaker npc)
    {
        if (npc == islandContact && stage == Stage.Done) return shoreReminder;
        if (!IsObjective(npc)) return npc.Lines;
        return stage switch {
            Stage.Report => assignment, Stage.Logging => shortfall, Stage.Deliver => delivery,
            Stage.Forge => equipment.CanAcceptForgeTools(ForgeShare) ? forge : makeRoom,
            Stage.Mining => mineReminder, Stage.IronDelivery => ironDelivery, Stage.Crossing => shoreReminder, Stage.Island => islandMeeting,
            Stage.Watch => watch, Stage.Herbalist => herbs,
            Stage.Gather => reminder,
            Stage.Return => equipment.CanReceiveCoins(Payment) ? payment : noRoomForCoins, _ => npc.Lines
        };
    }

    internal void Finish(VillageSpeaker npc, string[] conversation)
    {
        if (!IsObjective(npc) || conversation != Conversation(npc)) return;
        target = null;
        switch (stage)
        {
            case Stage.Report:
                stage = Stage.Logging;
                RefreshResources();
                Bracken = VillageHorse.SendBracken(equipment.transform);
                break;
            case Stage.Deliver:
                if (!equipment.TryHandInWood(VillageShare)) { RefreshResources(); break; }
                stage = Stage.Forge;
                break;
            case Stage.Forge:
                if (conversation != forge || !equipment.ExchangeForgeWood(ForgeShare)) break;
                stage = Stage.Mining;
                RefreshResources();
                break;
            case Stage.IronDelivery:
                if (equipment.IronCount < RequiredIron) { RefreshResources(); break; }
                islandContact = VillageSpeaker.FindNamed("Astrid");
                if (!islandContact) { Debug.LogError("Astrid is missing from the village."); break; }
                if (!equipment.TryHandInIron(RequiredIron)) { RefreshResources(); break; }
                islandContact.gameObject.AddComponent<IslandHuntress>();
                stage = Stage.Crossing;
                break;

            case Stage.Island:
                stage = Stage.Done;
                completedUntil = Time.time + 4f;
                Dispose();
                break;
            case Stage.Watch: stage = Stage.Herbalist; break;
            case Stage.Herbalist:
                PrepareForaging();
                stage = Stage.Gather;
                break;
            case Stage.Return:
                if (conversation != payment || !equipment.TryReceiveCoins(Payment)) break;
                stage = Stage.Market;
                break;
        }
    }

    internal void RefreshResources()
    {
        if (stage == Stage.Mining || stage == Stage.IronDelivery)
        {
            int ore = equipment.IronCount;
            if (ore == previousIron) return;
            previousIron = ore;
            stage = ore >= RequiredIron ? Stage.IronDelivery : Stage.Mining;
            ironText = $"Mine iron    {ore} / {RequiredIron}";
            return;
        }
        if (stage != Stage.Logging && stage != Stage.Deliver) return;
        int count = equipment.WoodCount;
        if (count == previousWood) return;
        previousWood = count;
        stage = count >= RequiredWood ? Stage.Deliver : Stage.Logging;
        woodText = $"Gather firewood    {count} / {RequiredWood}";
    }

    // The placed quest plants, so they can be cleared away again.
    readonly System.Collections.Generic.List<GameObject> questPlants = new();

    void PrepareForaging()
    {
        var mushroom = Resources.Load<GameObject>("Roadside/QuestMushroom_01");
        var flower = Resources.Load<GameObject>("Roadside/QuestFlower_01");
        for (int i = 0; i < sites.Length; i++)
        {
            bool cap = i%2 == 0;
            var plant = Object.Instantiate(cap ? mushroom : flower,sites[i],Quaternion.Euler(0,73*i,0));
            plant.transform.localScale *= 1.12f;
            plant.name = cap ? "Mushroom_01" : "Flower_01";
            questPlants.Add(plant);
            foreach (var c in plant.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }

        IndexPlants(Object.FindObjectsByType<LODGroup>(), Object.FindObjectsByType<VillageVerge>());
    }

    void IndexPlants(LODGroup[] groups, VillageVerge[] verges)
    {
        // Register each plant root once, regardless of how many LOD meshes it has.
        foreach (var group in groups)
        {
            if (group.transform.lossyScale.y < 1.08f) continue;
            string name = group.name;
            bool cap = name.StartsWith("Mushroom_01",System.StringComparison.Ordinal) ||
                       name.StartsWith("Mushroom_02",System.StringComparison.Ordinal);
            if (cap || name.StartsWith("Flower_0",System.StringComparison.Ordinal))
                plants.Add(new Forage(group.transform.position,cap,group.gameObject));
        }

        // Roadside flowers are drawn in batches, with no individual GameObjects.
        foreach (var verge in verges)
        {
            for (int k = 0; k < verge.patches.Length; k++)
            {
                var patch = verge.patches[k];
                for (int j = 0; j < patch.types.Length; j++)
                {
                    int id = patch.types[j];
                    if (id < 9 || id > 11 || patch.poses[j].GetColumn(1).magnitude < 1.08f) continue;
                    var point = patch.poses[j].MultiplyPoint3x4(verge.meshes[id].bounds.center);
                    plants.Add(new Forage(point,false,null,verge,k,j));
                }
            }
        }
        UpdateCount();
    }

    void UpdateCount() => gatherText = $"Mushrooms {mushrooms}/2    Flowers {flowers}/2";

    // The plant being reached for. It is only taken once the hand gets there.
    int pending = -1;
    internal Vector3 PickPoint { get; private set; }

    internal void Collect()
    {
        if (pending < 0 || pending >= plants.Count) return;
        var chosen = plants[pending];
        if (chosen.verge) chosen.verge.PickFlower(chosen.patch,chosen.item);
        else if (chosen.model) chosen.model.SetActive(false);
        plants.RemoveAt(pending);
        pending = -1;
        if (chosen.mushroom) mushrooms++; else flowers++;
        UpdateCount();
        if (mushrooms == 2 && flowers == 2)
        {
            stage = Stage.Return;
            plants.Clear();
        }
    }

    internal string Interact(Vector3 p, float yaw, bool pressed)
    {
        if (stage != Stage.Gather) return null;
        int best = -1;
        float limit = 1.9f * 1.9f;
        for (int i = 0; i < plants.Count; i++)
        {
            var plant = plants[i];
            if ((plant.mushroom ? mushrooms : flowers) >= 2) continue;
            float d = (plant.position-p).sqrMagnitude;
            if (d >= limit || !PlayerController.Faces(p,yaw,plant.position)) continue;
            if (!plant.verge && (!plant.model || !plant.model.activeInHierarchy)) continue;
            best = i;
            limit = d;
        }
        if (best < 0) return null;
        var chosen = plants[best];
        if (!pressed)
        {
            if (chosen.verge)
            {
                var patch = chosen.verge.patches[chosen.patch];
                equipment.HighlightPlant(chosen.verge.meshes[patch.types[chosen.item]],patch.poses[chosen.item]);
            }
            else equipment.HighlightPlant(chosen.model);
        }
        if (pressed)
        {
            pending = best;
            // The hand goes for the foot of the stem, just above the ground.
            Vector3 foot = chosen.position;
            if (chosen.verge)
            {
                var patch = chosen.verge.patches[chosen.patch];
                var bounds = chosen.verge.meshes[patch.types[chosen.item]].bounds;
                foot = patch.poses[chosen.item].MultiplyPoint3x4(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z));
            }
            PickPoint = foot + Vector3.up * .06f;
        }
        return chosen.mushroom ? "E   ·   Pick mushroom" : "E   ·   Gather flowers";
    }
    internal int Coins => equipment ? equipment.CoinCount : 0;

    internal bool Purchase(int price, bool axe)
    {
        if (price <= 0 || !equipment.TryPayCoins(price)) return false;
        if (axe && stage == Stage.Market) stage = Stage.Report;
        return true;
    }
    Vector3 Market => seller ? seller.position : new Vector3(-5.94f,.49f,126.809f);

    internal void LandedByBoat(Vector3 point)
    {
        if (stage != Stage.Crossing) return;
        var offset = new Vector2(point.x + 4, point.z - 187);
        if (offset.sqrMagnitude <= 14*14) stage = Stage.Island;
    }

    string Objective => stage switch {
        Stage.Watch => "Talk to Eirik the Watchman",
        Stage.Herbalist => "Talk to Freya the Herbalist",
        Stage.Gather => gatherText,
        Stage.Return => "Bring the plants to Freya",
        Stage.Report => "Show Eirik your new axe",
        Stage.Logging => woodText,
        Stage.Deliver => "Bring 20 logs to Eirik",
        Stage.Forge => "Bring 5 logs to Torsten the smith",
        Stage.Mining => ironText,
        Stage.IronDelivery => "Bring 15 iron to Torsten",
        Stage.Crossing => "Take a boat to the island",
        Stage.Island => "Investigate the cry near the shore",
        Stage.Market => "Buy a market axe",
        _ => "Quest complete"
    };

    internal void Draw()
    {
        if (Event.current.type != EventType.Repaint || stage == Stage.Cart ||
            (stage == Stage.Done && Time.time >= completedUntil)) return;
        text ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, font = GameFont.Regular };
        var old = GUI.matrix;
        float scale = Mathf.Min(Screen.width / 1152f, Screen.height / 680f, 1.65f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
        DrawLabel(text,label,new Rect(43,23,277,30),stage >= Stage.Crossing ? "A Cry for Help" : stage >= Stage.Forge ? "Fuel for the Forge" : "An Axe for Winter",21,Gold);
        DrawLabel(text,label,new Rect(43,52,350,34),Objective,19,Paper);
        if (stage == Stage.Gather)
            DrawLabel(text,label,new Rect(43,82,350,34),"Mature plants by the east gate",17,Paper);
        if (stage == Stage.Crossing)
            DrawLabel(text,label,new Rect(43,82,350,34),"Investigate the cry for help",17,Paper);
        if (stage == Stage.Mining)
            DrawLabel(text,label,new Rect(43,82,350,34),"Western hill   ·   Equip the pickaxe",17,Paper);
        if (stage == Stage.Logging && Bracken)
            DrawLabel(text,label,new Rect(43,82,350,34),"Z   ·   Whistle for Bracken",17,Paper);
        GUI.matrix = old;
    }

    internal void Mark(Camera camera)
    {
        if (!camera || stage == Stage.Cart || stage == Stage.Gather || stage == Stage.Logging || stage == Stage.Mining || stage == Stage.Done) return;
        Vector3 position;
        if (stage == Stage.Market) position = Market + Vector3.up*2.35f;
        else
        {
            if (!target || !target.isActiveAndEnabled) target = stage is Stage.Crossing or Stage.Island ? islandContact : VillageSpeaker.FindNamed(Speaker);
            if (!target) return;
            position = target.transform.position + Vector3.up*2.12f;
        }
        if (!pillar) BuildPillar();
        if (!light) return;
        Vector3 p = position + Vector3.up * (.055f * Mathf.Sin(Time.time * 2.6f));
        var draw = new RenderParams(light) { camera = camera, receiveShadows = false,
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
        Graphics.RenderMesh(draw, pillar, 0, Matrix4x4.TRS(p, Quaternion.Euler(0,Time.time * 40,0), Vector3.one));
    }

    // Faceted amber point with a translucent shaft. One camera-only draw, no colliders.
    void BuildPillar()
    {
        const int sides = 6;
        float[] heights = { 0, .29f, .43f, .49f, 1.48f };
        float[] widths = { 0, .155f, 0, .077f, .12f };
        var vertices = new Vector3[sides * heights.Length];
        var colors = new Color[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[sides * 4 * 3];
        int t = 0;
        for (int ring = 0; ring < heights.Length; ring++)
        for (int j = 0; j < sides; j++)
        {
            int a = ring * sides + j, b = ring * sides + (j+1)%sides;
            vertices[a] = Vector3.up * heights[ring] + Quaternion.Euler(0,j*60,0) * Vector3.forward * widths[ring];
            uv[a] = new Vector2(0,.5f);
            colors[a] = ring >= 3 ? new Color(1,.72f,.24f,ring == 3 ? .55f : 0) :
                ring == 1 && j%2 == 0 ? new Color(1,.49f,.07f) : new Color(1,.92f,.56f);
            if (ring == 0 || ring == 3)
            {
                triangles[t++] = a; triangles[t++] = a+sides; triangles[t++] = b+sides;
            }
            if (ring == 1 || ring == 3)
            {
                triangles[t++] = a; triangles[t++] = b+sides; triangles[t++] = b;
            }
        }
        pillar = new Mesh { name = "Quest beacon", vertices = vertices, colors = colors, uv = uv, triangles = triangles };
        pillar.UploadMeshData(true);
        var shader = Resources.Load<Shader>("GallopTrail");
        if (shader) light = new Material(shader);
    }

    internal void Dispose()
    {
        plants.Clear();
        if (pillar) Object.Destroy(pillar);
        if (light) Object.Destroy(light);
    }
}


