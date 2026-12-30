// Numpad 1-9 jump to quest checkpoints, for testing. Left out of release builds.
#if DEBUG
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static VillagePanel;

internal sealed partial class MainQuest
{
    static readonly string[] checkpoints = {
        "Talk to Eirik", "Gather plants", "Return to Freya", "Buy the axe", "Show Eirik the axe",
        "Deliver 20 logs", "Bring Torsten 5 logs", "Bring Torsten 15 iron", "Row to the island" };
    Vector3 huntressHome;
    Quaternion huntressFacing;

    internal bool IslandStarted => stage is Stage.Crossing or Stage.Island;
    internal static string CheckpointName(int number) => checkpoints[number - 1];

    // Works from any step, forwards or backwards.
    internal void Jump(int number, PlayerEquipment gear, Transform trader)
    {
        Arrive(trader, gear);
        Stage goal = number switch {
            1 => Stage.Watch, 2 => Stage.Gather, 3 => Stage.Return, 4 => Stage.Market, 5 => Stage.Report,
            6 => Stage.Deliver, 7 => Stage.Forge, 8 => Stage.IronDelivery, _ => Stage.Crossing };

        pending = -1;
        target = null;
        plants.Clear();
        foreach (var plant in questPlants) if (plant) Object.Destroy(plant);
        questPlants.Clear();
        mushrooms = flowers = goal == Stage.Return ? 2 : 0;
        previousWood = previousIron = -1;
        RevealOffered = false;

        // Exactly what the player would be carrying on arriving at this step.
        bool axe = goal >= Stage.Report, tools = goal >= Stage.IronDelivery;
        int logs = goal == Stage.Deliver ? RequiredWood : goal == Stage.Forge ? ForgeShare : 0;
        int iron = goal == Stage.IronDelivery ? RequiredIron : 0;
        gear.GiveForTesting(axe, tools, logs, iron, goal == Stage.Market ? Payment : 0);

        SetIsland(goal == Stage.Crossing);
        stage = goal;
        if (goal == Stage.Gather) PrepareForaging();
        if (goal >= Stage.Deliver && !Bracken) Bracken = VillageHorse.SendBracken(gear.transform);
        woodText = $"Gather firewood    {logs} / {RequiredWood}";
        ironText = $"Mine iron    {iron} / {RequiredIron}";
    }

    void SetIsland(bool active)
    {
        var huntress = islandContact ? islandContact.GetComponent<IslandHuntress>() : null;
        if (active)
        {
            islandContact = VillageSpeaker.FindNamed("Astrid");
            if (!islandContact) return;
            // A fresh one, so the deer scene can play again.
            if (huntress) Object.DestroyImmediate(huntress);
            else
            {
                huntressHome = islandContact.transform.position;
                huntressFacing = islandContact.transform.rotation;
            }
            islandContact.gameObject.AddComponent<IslandHuntress>();
        }
        else if (huntress)
        {
            Object.DestroyImmediate(huntress);
            // Put her back if a shortcut had moved her; after a real hand-in there is no record.
            if (huntressHome != Vector3.zero) islandContact.transform.SetPositionAndRotation(huntressHome, huntressFacing);
        }
    }
}

public sealed partial class PlayerEquipment
{
    // Swaps tools, wood and iron for a test loadout. Clothes and other items stay.
    internal void GiveForTesting(bool withAxe, bool withMiningKit, int logs, int iron, int coins)
    {
        for (int i = 0; i < items.Length; i++)
            if (items[i] is Gear.Axe or Gear.Pickaxe or Gear.Lantern or Gear.Log or Gear.Iron or Gear.Coin)
            {
                items[i] = Gear.Empty;
                stackCounts[i] = 0;
            }
        Open = false;
        shop = null;
        selected = -1;

        void Put(Gear item, int count, int slot)
        {
            if (slot < 0 || items[slot] != Gear.Empty) slot = System.Array.IndexOf(items, Gear.Empty, Bag);
            if (slot < 0) { Debug.LogWarning($"Test shortcut: no room for {item}. Free a backpack slot."); return; }
            items[slot] = item;
            stackCounts[slot] = count;
        }
        if (withAxe) Put(Gear.Axe, 0, Right);
        if (withMiningKit)
        {
            Put(Gear.Pickaxe, 0, -1);
            Put(Gear.Lantern, 0, Utility);
        }
        if (logs > 0) Put(Gear.Log, logs, -1);
        if (iron > 0) Put(Gear.Iron, iron, -1);
        if (coins > 0) Put(Gear.Coin, coins, -1);

        // The stall only still offers an axe if the player does not have one.
        for (int i = 0; i < stock.Length; i++)
        {
            if (stock[i].item != Gear.Axe) continue;
            sold[i] = withAxe;
            if (display[i]) display[i].SetActive(!withAxe);
        }
        Apply();
    }
}

public sealed partial class PlayerController
{
    string shortcutNote;
    float shortcutNoteEnd;

    bool TestShortcut(Keyboard keys)
    {
        if (keys == null) return false;
        var pad = new[] { keys.numpad1Key, keys.numpad2Key, keys.numpad3Key, keys.numpad4Key, keys.numpad5Key,
            keys.numpad6Key, keys.numpad7Key, keys.numpad8Key, keys.numpad9Key };
        int number = 0;
        for (int i = 0; i < pad.Length; i++) if (pad[i].wasPressedThisFrame) number = i + 1;
        if (number == 0) return false;
        if (climbing || tower || gathering)
        {
            Note("Get down first, then press the number again.");
            return true;
        }
        if (!population) return false;
        dialogue.Close();
        if (passenger) SkipRide();
        LeaveSeat();

        // A second press of 9 skips the boat trip too, leaving a boat at the jetty.
        if (number == 9 && dialogue.Quest.IslandStarted)
        {
            var shore = new Vector3(-2.9f, -.6f, 177.9f);
            MoveBoatToIsland();
            MoveForTesting(shore, new Vector3(-1.45f, shore.y, 177.25f));
            dialogue.Quest.LandedByBoat(shore);
            Note("9  ·  Landed on the island  ·  A boat waits at the jetty");
            return true;
        }
        ReturnBoats();
        dialogue.Quest.Jump(number, equipment, population.AxeTrader);
        TeleportTo(number);
        Note($"{number}  ·  {MainQuest.CheckpointName(number)}");
        return true;
    }

    // Beside whoever, or whatever, the step is about.
    void TeleportTo(int number)
    {
        if (number == 2)
        {
            MoveForTesting(new Vector3(25.4f, 1f, 118.3f), new Vector3(28.9f, 1f, 117.6f));
            return;
        }
        if (number == 9) { MoveBesideBoat(); return; }
        Transform person = number == 4 ? population.AxeTrader : VillageSpeaker.FindNamed(number switch {
            3 => "Freya", 7 or 8 => "Torsten", _ => "Eirik" })?.transform;
        if (!person) return;
        Vector3 at = person.position;
        // In front of them if there is room, otherwise the nearest clear side.
        foreach (float radius in new[] { 1.6f, 1.9f, 1.35f, 2.3f })
            for (int k = 0; k < 12; k++)
            {
                float angle = person.eulerAngles.y + (k + 1) / 2 * (k % 2 == 0 ? -30f : 30f);
                if (!ClearSpot(at + Quaternion.Euler(0, angle, 0) * Vector3.forward * radius, at.y, out var spot)) continue;
                if (Physics.Linecast(spot + Vector3.up, at + Vector3.up, out var wall, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && Vector3.Distance(wall.point, at + Vector3.up) > .6f) continue;
                MoveForTesting(spot, at);
                return;
            }
        MoveForTesting(at + person.forward * 1.6f, at);
    }

    // Dry ground near the given height, with room to stand.
    bool ClearSpot(Vector3 point, float height, out Vector3 spot)
    {
        spot = point;
        if (!Physics.Raycast(new Vector3(point.x, height + 1.4f, point.z), Vector3.down, out var hit, 3f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<Rowboat>()) return false;
        spot.y = hit.point.y;
        if (Mathf.Abs(spot.y - height) > .9f) return false;
        if (WaterAt(spot, out float level) && level - spot.y > .05f) return false;
        float radius = motor.radius * transform.lossyScale.x, tall = motor.height * transform.lossyScale.y;
        motor.enabled = false;
        bool blocked = Physics.CheckCapsule(spot + Vector3.up * (radius + .12f), spot + Vector3.up * (tall - radius),
            radius, ~0, QueryTriggerInteraction.Ignore);   // Includes a boat's unseen rail.
        motor.enabled = true;
        return !blocked;
    }

    void MoveBesideBoat()
    {
        // The western mainland boat, from wherever on the bank it can be boarded.
        Rowboat boat = null;
        foreach (var one in Rowboat.Active) if (!boat || one.hull.position.x < boat.hull.position.x) boat = one;
        if (!boat) return;
        for (float radius = 1.1f; radius <= 2.6f; radius += .25f)
            for (int k = 0; k < 24; k++)
            {
                Vector3 point = boat.Seat + Quaternion.Euler(0, k * 15, 0) * Vector3.forward * radius;
                if (!ClearSpot(point, boat.Seat.y, out var spot)) continue;
                Vector3 local = boat.hull.InverseTransformPoint(spot);
                Vector3 edge = boat.hull.TransformPoint(Mathf.Clamp(local.x, -.55f, .55f), .38f,
                    Mathf.Clamp(local.z, -1.2f, 1.35f));
                if (Vector3.Distance(edge, spot) > boat.BoardingRange - .25f) continue;
                MoveForTesting(spot, boat.hull.position);
                return;
            }
    }

    // Where each boat was before a shortcut borrowed it.
    readonly Dictionary<Rowboat, Pose> boatHomes = new();

    void MoveBoatToIsland()
    {
        Rowboat boat = null;
        var jetty = new Vector3(-5.9f, -.94f, 173.7f);
        foreach (var one in Rowboat.Active)
            if (!boat || Vector3.Distance(one.hull.position, jetty) < Vector3.Distance(boat.hull.position, jetty)) boat = one;
        if (!boat) return;
        // Leave it alone if a boat is already at the island.
        if (Vector3.Distance(boat.hull.position, jetty) < 8) return;
        boatHomes[boat] = new Pose(boat.hull.position, boat.hull.rotation);
        // Bow pointing back towards the village.
        PlaceBoat(boat, new Pose(jetty, Quaternion.Euler(0, 180, 0)));
    }

    void ReturnBoats()
    {
        foreach (var pair in boatHomes) if (pair.Key) PlaceBoat(pair.Key, pair.Value);
        boatHomes.Clear();
    }

    static void PlaceBoat(Rowboat boat, Pose pose)
    {
        var body = boat.GetComponent<Rigidbody>();
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = pose.position;
        body.rotation = pose.rotation;
        boat.hull.SetPositionAndRotation(pose.position, pose.rotation);
        boat.Rest();
    }

    // Out of the saddle or the boat at once. The horse or boat stays where it is.
    void LeaveSeat()
    {
        if (horse)
        {
            horse = null;
            stopping = false;
            approach.Clear();
        }
        if (aboard != null)
        {
            aboard.Rest();
            aboard = null;
            leaving = false;
        }
        motor.enabled = true;
    }

    // Steps straight off the cart into the market, without waiting for the drive.
    void SkipRide()
    {
        if (wagon) Destroy(wagon.gameObject);
        wagon = null;
        population.Arrival = null;
        passenger = false;
        arrivalZoom = 0;
        dialogue.Quest.Arrive(population.AxeTrader, equipment);
        equipment.Stow(false);
    }

    void MoveForTesting(Vector3 point, Vector3 lookAt)
    {
        if (Physics.Raycast(point + Vector3.up * 1.4f, Vector3.down, out var hit, 4, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore)) point.y = hit.point.y;
        Vector3 look = Vector3.ProjectOnPlane(lookAt - point, Vector3.up);
        if (look.sqrMagnitude > .01f) aimYaw = Quaternion.LookRotation(look).eulerAngles.y;
        motor.enabled = false;
        transform.position = point + Vector3.up * .05f;
        motor.enabled = true;
        if (water) Physics.IgnoreCollision(motor, water, true);
        HouseInterior.RefreshDoorContacts(motor);
        Physics.SyncTransforms();
        legs.Replant(aimYaw);
        planarVelocity = Vector3.zero;
        verticalSpeed = -2;
        lookAhead = 0;
    }

    void Note(string text)
    {
        shortcutNote = text;
        shortcutNoteEnd = Time.time + 2.5f;
    }

    GUIStyle noteStyle;
    readonly GUIContent noteLabel = new();

    void DrawShortcutNote()
    {
        if (Event.current.type != EventType.Repaint || Time.time >= shortcutNoteEnd) return;
        noteStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, font = GameFont.Regular };
        DrawLabel(noteStyle, noteLabel, new Rect(0, Screen.height - 160, Screen.width, 32), shortcutNote, 22, Gold);
    }
}
internal sealed partial class VillageLegs
{
    // Start the feet afresh, after being moved somewhere far away.
    internal void Replant(float yaw)
    {
        stance = goal = yaw;
        planted = turning = false;
        swing = -1;
        drop = sway = 0;
    }
}
#endif
