using UnityEngine;

// Going down on one knee to pick a plant. Laid over the standing pose, so it
// blends in from whatever the body was doing and back out again. Everything runs
// on smooth timed curves that overlap, so some part of him is always moving.
internal sealed partial class VillageLegs
{
    internal const float GatherTime = 1.25f, GraspTime = .56f;
    // Kneel on both knees, so that no raised knee juts out in front.
    internal bool BothKnees;

    // Height of the knee joint above the ground when the knee is resting on it.
    const float KneeRest = .082f;

    // x: how far down he is. y: how far the back is bent. z: how far the hand is out to the plant.
    static Vector3 GatherBody(float t) => Path(t, stackalloc (float, Vector3)[] {
        (0, Vector3.zero), (.17f, new(.5f, .3f, .08f)), (.38f, new(1, .82f, .68f)),
        (GraspTime, new(1, 1, 1)), (.68f, new(1, .86f, .62f)), (.88f, new(.9f, .46f, .12f)),
        (GatherTime, Vector3.zero) });

    // x: carrying the picked plant back to the belt. y: weight settling onto the knee.
    static Vector3 GatherCarry(float t) => Path(t, stackalloc (float, Vector3)[] {
        (.2f, Vector3.zero), (.45f, new(0, 1, 0)), (GraspTime, new(0, .35f, 0)),
        (.84f, new(1, .65f, 0)), (1.02f, new(.6f, 0, 0)), (GatherTime, Vector3.zero) });

    float GroundAt(Vector3 point)
    {
        float height = actor.position.y, nearest = float.PositiveInfinity;
        int count = Physics.RaycastNonAlloc(new Vector3(point.x, actor.position.y + .5f * scale, point.z),
            Vector3.down, hits, 1.1f * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.collider == waterSurface || hit.transform.IsChildOf(actor) || hit.normal.y < .65f ||
                hit.distance >= nearest) continue;
            nearest = hit.distance;
            height = hit.point.y;
        }
        return height;
    }

    // plant is the base of the chosen plant. The knee on the reaching side goes down
    // and the other foot steps forward. Returns how tightly the hand should be closed.
    internal float Gather(Vector3 plant, bool left, float t, bool otherHandFree)
    {
        if (t <= 0 || t >= GatherTime) return 0;
        Vector3 body = GatherBody(t), carry = GatherCarry(t);
        float kneel = Mathf.Clamp01(body.x), bent = body.y, reach = Mathf.Clamp01(body.z);
        float stow = Mathf.Clamp01(carry.x), settle = carry.y;
        Vector3 forward = Yaw(stance) * Vector3.forward, right = Yaw(stance) * Vector3.right;
        float side = left ? -1 : 1;
        int down = left ? 0 : 1, front = 1 - down;

        // Remember the standing legs before the hips move.
        Vector3 standingDown = feet[down].ankle.position, standingFront = feet[front].ankle.position;
        Quaternion downRest = feet[down].ankle.rotation, frontRest = feet[front].ankle.rotation;
        Vector3 downKnee = feet[down].knee.position - (feet[down].hip.position + standingDown) * .5f;
        Vector3 frontKnee = feet[front].knee.position - (feet[front].hip.position + standingFront) * .5f;

        float thigh = Vector3.Distance(feet[down].hip.position, feet[down].knee.position);
        float shin = Vector3.Distance(feet[down].knee.position, feet[down].ankle.position);
        float ground = GroundAt(actor.position - forward * (.1f * scale) + right * (side * .13f * scale));
        float kneeHeight = ground + KneeRest * scale;

        Transform arm = left ? leftArm : rightArm, elbow = left ? leftElbow : rightElbow;
        Transform wrist = left ? leftWrist : rightWrist, finger = left ? leftIndex : rightIndex;
        float armLength = Vector3.Distance(arm.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position);
        float palm = Vector3.Distance(wrist.position, finger.position) + .035f * scale;

        // Hips: down over the kneeling leg, sinking a little further as the weight arrives,
        // and shifting towards the front foot while the hand is out.
        pelvis.rotation = Quaternion.AngleAxis(17 * bent, right) * Quaternion.AngleAxis(-side * 5 * reach, forward)
            * pelvis.rotation;
        Vector3 hips = (feet[0].hip.position + feet[1].hip.position) * .5f;
        Vector3 lowered = actor.position + forward * (.07f * scale * reach - .03f * scale)
            - right * (side * .035f * scale * settle);
        lowered.y = kneeHeight + thigh * (.99f - .045f * settle);
        pelvis.position += (lowered - hips) * kneel;

        // Back: twist the reaching shoulder forward, then bend as far as the plant needs.
        spine.rotation = Quaternion.AngleAxis(side * -18 * reach + side * 8 * stow, Vector3.up) * spine.rotation;
        float lean = 30 * bent;
        spine.rotation = Quaternion.AngleAxis(lean, right) * spine.rotation;
        Vector3 toPlant = arm.position - plant;
        float need = 0, closest = float.PositiveInfinity;
        for (int angle = 0; angle <= 66; angle += 3)
        {
            Vector3 shoulder = spine.position + Quaternion.AngleAxis(angle, right) * (arm.position - spine.position);
            float gap = Vector3.Distance(shoulder, plant) - armLength * .93f - palm;
            if (Mathf.Max(0, gap) >= closest) continue;
            closest = Mathf.Max(0, gap);
            need = angle;
            if (closest <= 0) break;
        }
        // The chest curls over after the back, giving a rounder line than one hinge.
        spine.rotation = Quaternion.AngleAxis(need * reach * .65f, right) * spine.rotation;
        chest.rotation = Quaternion.AngleAxis(need * reach * .35f + 6 * settle, right) * chest.rotation;

        // Kneeling leg: knee resting on the ground, shin lying back, toes tucked under.
        void KneelOn(int index, Vector3 standing, Quaternion rest, Vector3 standingKnee)
        {
            var foot = feet[index];
            Vector3 hip = foot.hip.position;
            float drop = Mathf.Min(thigh * .995f, Mathf.Max(0, hip.y - kneeHeight));
            Vector3 knee = hip - Vector3.up * drop - forward * Mathf.Sqrt(Mathf.Max(0, thigh * thigh - drop * drop));
            float rise = .075f * scale;
            Vector3 ankle = knee + Vector3.up * rise - forward * Mathf.Sqrt(Mathf.Max(0, shin * shin - rise * rise));
            // The foot swings back just off the ground on the way down and up.
            Vector3 target = Vector3.Lerp(standing, ankle, kneel)
                + Vector3.up * (.06f * scale * Mathf.Sin(kneel * Mathf.PI));
            Vector3 bend = Vector3.Slerp(standingKnee.normalized, (forward * .4f - Vector3.up).normalized, kneel);
            Bend(foot.hip, foot.knee, foot.ankle, target, bend);
            foot.ankle.rotation = Quaternion.Slerp(rest,
                Quaternion.AngleAxis(70, right) * Yaw(stance) * foot.bind, kneel);
            if (foot.toes)
                foot.toes.rotation = Quaternion.AngleAxis(-62 * kneel, right) * foot.toes.rotation;
        }
        KneelOn(down, standingDown, downRest, downKnee);

        if (BothKnees) KneelOn(front, standingFront, frontRest, frontKnee);
        else
        {
            // Front foot: a short step forward, flat on the ground with the knee up.
            {
                var foot = feet[front];
                Vector3 planted = actor.position + forward * (.3f * scale) - right * (side * .16f * scale);
                planted.y = GroundAt(planted) + foot.home.y;
                Vector3 target = Vector3.Lerp(standingFront, planted, kneel)
                    + Vector3.up * (.1f * scale * Mathf.Sin(kneel * Mathf.PI));
                Vector3 bend = Vector3.Slerp(frontKnee.normalized, (forward + Vector3.up * .5f).normalized, kneel);
                Bend(foot.hip, foot.knee, foot.ankle, target, bend);
                foot.ankle.rotation = Quaternion.Slerp(frontRest, Yaw(stance) * foot.bind, kneel);
            }
        }

        // Eyes on the plant going down, then following it in to the belt.
        Vector3 belt = pelvis.position + forward * (.2f * scale) + right * (side * .22f * scale) + Vector3.up * (.04f * scale);
        if (head)
        {
            Vector3 gaze = Vector3.Lerp(plant, belt, stow) - head.position;
            Quaternion turn = Quaternion.FromToRotation(head.rotation * headFrame * Vector3.forward, gaze);
            head.rotation = Quaternion.Slerp(Quaternion.identity, turn, .55f * kneel) * head.rotation;
        }

        // The reaching hand: wrist a palm short of the base, so the fingers close on it.
        Vector3 rest = wrist.position;
        Vector3 towards = ((plant - arm.position).normalized + Vector3.down).normalized;
        Vector3 grasp = plant - towards * palm;
        // It pulls the stem up and free, then draws it in to the belt.
        float tug = Mathf.Clamp01((t - GraspTime) / .12f) * (1 - stow);
        grasp += (Vector3.up * .1f - forward * .05f) * (tug * scale);
        Vector3 hand = Vector3.Lerp(rest, grasp, reach);
        hand = Vector3.Lerp(hand, belt, stow)
            + (Vector3.up * .08f + right * (side * .07f)) * (scale * Mathf.Sin(reach * Mathf.PI) * (1 - stow));
        Bend(arm, elbow, wrist, hand, right * (side * .8f) - forward * .35f + Vector3.up * .15f);
        Quaternion aim = Quaternion.FromToRotation(finger.position - wrist.position, plant - wrist.position);
        wrist.rotation = Quaternion.Slerp(Quaternion.identity, aim, reach * (1 - stow)) * wrist.rotation;

        // An empty other hand steadies him on the front knee.
        if (otherHandFree)
        {
            Transform otherArm = left ? rightArm : leftArm, otherElbow = left ? rightElbow : leftElbow;
            Transform otherWrist = left ? rightWrist : leftWrist;
            Vector3 onKnee = feet[front].knee.position + Vector3.up * (.08f * scale) - forward * (.03f * scale);
            Bend(otherArm, otherElbow, otherWrist, Vector3.Lerp(otherWrist.position, onKnee, kneel),
                -right * (side * .8f) - forward * .5f);
        }

        return Mathf.Clamp01((t - GraspTime + .1f) / .14f) * Mathf.Clamp01((GatherTime - .12f - t) / .2f);
    }
}
