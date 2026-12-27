using System;
using UnityEngine;

// Getting on and off a horse. Every pose is keyed in the saddle's frame:
// x points out to the side the rider uses, y is up and z is toward the horse's head.
// The leg on that side is the near leg. The far leg is the one that crosses the croup.
internal sealed partial class VillageLegs
{
    internal const float MountTime = 1.8f, DismountTime = 1.92f;
    const float Touchdown = 1.5f;

    // Palm contacts on the saddle: both near-side edges, and the far side of the pommel.
    static readonly Vector3 FrontEdge = new(.14f, -.08f, .2f);
    static readonly Vector3 RearEdge = new(.14f, -.12f, -.17f);
    static readonly Vector3 FarPommel = new(-.1f, -.06f, .2f);
    // Matches the feet and hips in Ride.
    static readonly Vector3 NearStirrup = new(.315f, -.48f, .094f);
    static readonly Vector3 FarStirrup = new(-.315f, -.48f, .094f);
    static readonly Vector3 Seated = new(0, .105f, 0);

    float vaultClock;

    internal float Facing => stance;
    internal bool Stepping => swing >= 0;

    static float Ease(float t, float from, float to) => Mathf.SmoothStep(0, 1, (t - from) / (to - from));

    // Smooth curve through timed points, starting and ending at rest.
    static Vector3 Path(float t, ReadOnlySpan<(float time, Vector3 at)> keys)
    {
        int last = keys.Length - 1;
        if (t <= keys[0].time) return keys[0].at;
        if (t >= keys[last].time) return keys[last].at;
        int i = 0;
        while (t > keys[i + 1].time) i++;
        var a = keys[i];
        var b = keys[i + 1];
        float span = b.time - a.time;
        Vector3 into = i == 0 ? Vector3.zero : (b.at - keys[i - 1].at) / (b.time - keys[i - 1].time);
        Vector3 away = i + 1 == last ? Vector3.zero : (keys[i + 2].at - a.at) / (keys[i + 2].time - a.time);
        float u = (t - a.time) / span, v = 1 - u;
        return a.at * (v * v * (1 + 2 * u)) + b.at * (u * u * (3 - 2 * u))
            + into * (span * u * v * v) - away * (span * u * u * v);
    }

    // side is -1 for the horse's left and 1 for its right. ground is where the rider stands
    // before mounting, or lands after dismounting.
    internal void Vault(VillageHorse horse, float side, float t, Vector3 ground, bool down)
    {
        Vector3 origin = horse.Seat, ahead = horse.transform.forward, outward = horse.transform.right * side;
        Vector3 World(Vector3 p) => origin + outward * p.x + Vector3.up * p.y + ahead * p.z;
        Vector3 Local(Vector3 p)
        {
            p -= origin;
            return new Vector3(Vector3.Dot(p, outward), p.y, Vector3.Dot(p, ahead));
        }

        int near = side < 0 ? 0 : 1, far = 1 - near;
        float riding = horse.transform.eulerAngles.y, flank = riding - side * 90;
        if (t < vaultClock || t == 0) vaultClock = -1;
        bool landing = down && vaultClock < Touchdown && t >= Touchdown;
        vaultClock = t;

        // The idle clip supplies the standing hip height. Pose settles the hips slightly below it.
        Vector3 stand = Local(ground + pelvis.position - actor.position - Vector3.up * (.025f * scale));
        Vector3 hips, nearFoot, farFoot, nearPalm, farPalm;
        Vector2 lean;           // Degrees at the hips and at the spine.
        float yaw, seated;      // seated turns the knees and toes out around the barrel.
        float nearAir, farAir;  // How far each foot follows its shin instead of the ground.
        float nearBrace, farBrace, reins, grip, balance = 0;

        if (!down)
        {
            float push = .055f * Ease(t, .52f, .68f);
            Vector3 nearStart = Local(feet[near].start) + Vector3.up * push;
            Vector3 farStart = Local(feet[far].start) + Vector3.up * push;
            if (t == 0)
            {
                foreach (var foot in feet) { foot.start = foot.point; foot.startRotation = foot.rotation; }
                nearStart = Local(feet[near].point);
                farStart = Local(feet[far].point);
            }
            hips = Path(t, stackalloc (float, Vector3)[] {
                (0, stand), (.34f, stand + new Vector3(-.05f, 0, .01f)),
                (.54f, stand + new Vector3(-.055f, -.095f, .01f)), (.69f, new(.42f, -.59f, .02f)),
                (.8f, new(.385f, -.3f, .01f)), (.93f, new(.33f, -.03f, 0)), (1.07f, new(.26f, .1f, -.02f)),
                (1.23f, new(.15f, .17f, -.03f)), (1.42f, new(.04f, .165f, -.01f)), (1.68f, Seated) });
            nearFoot = Path(t, stackalloc (float, Vector3)[] {
                (.68f, nearStart), (.8f, new(.44f, -.99f, .03f)), (.93f, new(.38f, -.66f, .04f)),
                (1.15f, new(.34f, -.52f, .06f)), (1.55f, NearStirrup) });
            farFoot = Path(t, stackalloc (float, Vector3)[] {
                (.68f, farStart), (.8f, new(.5f, -.97f, -.18f)), (.92f, new(.52f, -.6f, -.38f)),
                (1.04f, new(.42f, -.17f, -.58f)), (1.15f, new(.2f, .1f, -.65f)), (1.26f, new(-.04f, .14f, -.58f)),
                (1.38f, new(-.26f, -.02f, -.36f)), (1.52f, new(-.335f, -.32f, -.04f)), (1.7f, FarStirrup) });
            lean = Path(t, stackalloc (float, Vector3)[] {
                (0, Vector3.zero), (.34f, new(3, 9)), (.54f, new(8, 13)), (.78f, new(8, 10)), (.95f, new(17, 15)),
                (1.15f, new(25, 17)), (1.4f, new(13, 16)), (1.7f, new(0, 9)) });
            yaw = Mathf.LerpAngle(flank, riding, Ease(t, 1, 1.5f));
            seated = Ease(t, 1.2f, 1.65f);
            nearAir = Ease(t, .66f, .84f) * (1 - Ease(t, 1.1f, 1.5f));
            farAir = Ease(t, .66f, .84f) * (1 - Ease(t, 1.42f, 1.68f));
            nearPalm = FrontEdge;
            // The rear hand has to make way for the leg coming over.
            float cross = Ease(t, .98f, 1.2f);
            farPalm = Vector3.Lerp(RearEdge, FarPommel, cross) + Vector3.up * (.09f * Mathf.Sin(cross * Mathf.PI));
            nearBrace = Ease(t, .02f, .3f) * (1 - Ease(t, 1.46f, 1.72f));
            farBrace = Ease(t, .08f, .36f) * (1 - Ease(t, 1.42f, 1.68f));
            reins = Ease(t, 1.3f, 1.5f);
            grip = Ease(t, 1.54f, 1.78f);
        }
        else
        {
            foreach (var foot in feet) Target(foot, ground, flank, Vector3.zero, out foot.end, out foot.endRotation);
            Vector3 nearEnd = Local(feet[near].end), farEnd = Local(feet[far].end);
            // Scale the flight to wherever there was room to land.
            Vector3 Fly(float along, float height, float z) =>
                new(Mathf.Lerp(.37f, stand.x, along), height, Mathf.Lerp(0, stand.z, along) + z);
            hips = Path(t, stackalloc (float, Vector3)[] {
                (.2f, Seated), (.48f, new(.04f, .17f, -.01f)), (.68f, new(.15f, .185f, -.03f)),
                (.84f, new(.27f, .1f, -.02f)), (.98f, new(.34f, -.03f, 0)), (1.1f, new(.37f, -.1f, 0)),
                (1.2f, Fly(.08f, -.01f, 0)), (1.3f, Fly(.34f, -.05f, 0)), (1.4f, Fly(.66f, -.27f, 0)),
                (Touchdown, stand + new Vector3(-.07f, -.07f, 0)), (1.62f, stand + new Vector3(-.03f, -.2f, 0)),
                (DismountTime, stand) });
            nearFoot = Path(t, stackalloc (float, Vector3)[] {
                (.45f, NearStirrup), (.8f, new(.34f, -.52f, .07f)), (.98f, new(.38f, -.69f, .05f)),
                (1.12f, new(.41f, -.785f, .07f)), (1.3f, Fly(.4f, -.7f, .1f)), (1.41f, Fly(.8f, -.95f, .11f)),
                (Touchdown, nearEnd) });
            farFoot = Path(t, stackalloc (float, Vector3)[] {
                (.26f, FarStirrup), (.41f, new(-.335f, -.29f, -.07f)), (.53f, new(-.25f, .0f, -.37f)),
                (.64f, new(-.04f, .15f, -.58f)), (.75f, new(.2f, .11f, -.64f)), (.87f, new(.42f, -.18f, -.52f)),
                (.99f, new(.47f, -.57f, -.24f)), (1.12f, new(.43f, -.775f, -.13f)), (1.3f, Fly(.42f, -.73f, -.13f)),
                (1.41f, Fly(.82f, -.99f, -.12f)), (Touchdown, farEnd) });
            lean = Path(t, stackalloc (float, Vector3)[] {
                (0, new(0, 9)), (.3f, new(7, 16)), (.55f, new(22, 19)), (.75f, new(24, 18)), (.98f, new(15, 16)),
                (1.1f, new(13, 18)), (1.3f, new(0, 5)), (Touchdown, new(9, 9)), (1.62f, new(16, 15)),
                (DismountTime, Vector3.zero) });
            yaw = Mathf.LerpAngle(riding, flank, Ease(t, .5f, .98f));
            seated = 1 - Ease(t, .3f, .75f);
            nearAir = Ease(t, .6f, .9f) * (1 - Ease(t, 1.32f, Touchdown));
            farAir = Ease(t, .28f, .5f) * (1 - Ease(t, 1.32f, Touchdown));
            nearPalm = FrontEdge;
            // Once the leg is across, the outside hand returns to the back of the saddle for the push.
            float cross = Ease(t, .78f, .98f);
            farPalm = Vector3.Lerp(FarPommel, RearEdge, cross) + Vector3.up * (.09f * Mathf.Sin(cross * Mathf.PI));
            float release = 1 - Ease(t, 1.21f, 1.35f);
            nearBrace = Ease(t, .08f, .34f) * release;
            farBrace = Ease(t, .12f, .38f) * release;
            reins = 1 - Ease(t, .3f, .5f);
            grip = 1 - Ease(t, 0, .18f);
            balance = Ease(t, 1.2f, 1.36f) * (1 - Ease(t, 1.62f, DismountTime));
        }

        planted = turning = false;
        swing = -1;
        drop = sway = armPhase = elbowPhase = motion = gait = 0;
        this.lean = Vector3.zero;
        stance = goal = yaw;
        Vector3 forward = Yaw(yaw) * Vector3.forward, right = Yaw(yaw) * Vector3.right;
        pelvis.SetPositionAndRotation(World(hips),
            Quaternion.AngleAxis(lean.x, right) * Yaw(yaw - actor.eulerAngles.y) * pelvis.rotation);
        spine.rotation = Quaternion.AngleAxis(lean.y, right) * spine.rotation;
        // Keep the eyes up while the back leans over the saddle.
        if (head) head.rotation = Quaternion.AngleAxis(-.5f * Mathf.Max(0, lean.x + lean.y - 9), right) * head.rotation;

        for (int i = 0; i < 2; i++)
        {
            var foot = feet[i];
            float turnout = i == 0 ? -1 : 1, air = i == near ? nearAir : farAir;
            foot.point = World(i == near ? nearFoot : farFoot);
            Vector3 knee = forward + right * (turnout * .75f * seated);
            // Against the flank there is no room to bend toward the horse, so the near knee follows its side.
            if (i == near) knee = Vector3.Lerp(knee, ahead + outward * .75f, down ? 1 - Ease(t, 1.12f, 1.3f) : Ease(t, .78f, .95f));
            Bend(foot.hip, foot.knee, foot.ankle, foot.point, knee);
            Quaternion level = Yaw(yaw + turnout * 12 * seated) * foot.bind;
            if (!down) level = Quaternion.Slerp(foot.startRotation, level, Ease(t, .66f, .85f));
            else level = Quaternion.Slerp(level, foot.endRotation, Ease(t, 1.35f, Touchdown));
            Quaternion trailing = Quaternion.FromToRotation(Vector3.down, foot.ankle.position - foot.knee.position) * level;
            foot.rotation = Quaternion.Slerp(level, trailing, air);
            foot.ankle.rotation = foot.rotation;
        }

        for (int i = 0; i < 2; i++)
        {
            float outside = i == 0 ? -1 : 1;
            Transform arm = i == 0 ? leftArm : rightArm, elbow = i == 0 ? leftElbow : rightElbow;
            Transform wrist = i == 0 ? leftWrist : rightWrist;
            if (reins > 0)
            {
                Vector3 hold = origin + ahead * .35f + Vector3.up * .214f
                    + horse.transform.right * (outside * .145f) + horse.Tack.Sway(i);
                Bend(arm, elbow, wrist, Vector3.Lerp(wrist.position, hold, reins),
                    -Vector3.up + right * (outside * .7f) - forward * .45f);
            }
            if (balance > 0)
            {
                Vector3 spread = arm.position + right * (outside * .25f) + forward * .17f - Vector3.up * .27f;
                Bend(arm, elbow, wrist, Vector3.Lerp(wrist.position, spread, balance), -forward + right * (outside * .4f));
            }
            float brace = i == near ? nearBrace : farBrace;
            if (brace <= 0) continue;
            // Lift the palm over the saddle edge instead of sliding it through the leather.
            Vector3 contact = World(i == near ? nearPalm : farPalm) + Vector3.up * (.1f * Mathf.Sin(brace * Mathf.PI));
            BraceHand(i, contact, forward, right, brace);
        }
        HoldReins(grip);
        horse.Tack.Ride(this, grip);
        if (landing) Landed?.Invoke(ground);
    }
}
