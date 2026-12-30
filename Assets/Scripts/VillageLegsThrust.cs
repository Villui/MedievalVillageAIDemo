using UnityEngine;

// The knife arm and the steadying hand, laid over whatever pose the body already has.
internal sealed partial class VillageLegs
{
    internal Vector3 RightGrip => socketR ? socketR.position : rightWrist.position;
    internal Vector3 RightShoulder => rightArm.position;
    internal Vector3 Hips => pelvis.position;

    Vector3 support;
    Quaternion supportRotation;
    bool supportLocked;

    // Keep the near foot bearing weight while the other leg folds under her.
    internal void KneelByDeer(Vector3 point, float time)
    {
        if (time <= 0 || time >= GatherTime) { supportLocked = false; return; }
        var foot = feet[0];
        Vector3 standing = foot.ankle.position;
        Quaternion rest = foot.ankle.rotation;
        Vector3 forward = Yaw(stance) * Vector3.forward;
        if (!supportLocked)
        {
            support = standing;
            support.y = GroundAt(support) + foot.home.y;
            supportRotation = Yaw(stance) * foot.bind;
            supportLocked = true;
        }
        Gather(point, false, time, false);
        float weight = Mathf.SmoothStep(0, 1, Mathf.Min(time, GatherTime - time) / .16f);
        Vector3 outside = -(Yaw(stance) * Vector3.right);
        Bend(foot.hip, foot.knee, foot.ankle, Vector3.Lerp(standing, support, weight),
            forward + outside * (.44f * weight));
        foot.ankle.rotation = Quaternion.Slerp(rest, supportRotation, weight);
    }

    (Transform bone, Quaternion closed)[] knifeFingers;

    internal void GripKnife(Vector3 handle, Quaternion blade, float reach, float close, float swing)
    {
        if (reach <= 0) return;
        // Solve for the wrist only after accounting for the handle's offset inside the fist.
        Vector3 forward = Yaw(stance) * Vector3.forward, right = Yaw(stance) * Vector3.right;
        Vector3 offset = RightGrip - rightWrist.position;
        Quaternion hand = Quaternion.LookRotation(rightPinky.position - rightIndex.position,
            socketR ? offset : rightIndex.position - rightWrist.position);
        Quaternion aim = Quaternion.LookRotation(blade * Vector3.forward, forward - right * .25f)
            * Quaternion.Inverse(hand);
        Quaternion wrist = Quaternion.Slerp(Quaternion.identity, aim, reach) * rightWrist.rotation;
        Vector3 target = handle - aim * offset;
        Vector3 pole = right - forward * Mathf.Lerp(.65f, .14f, swing) - Vector3.up * .2f;
        Bend(rightArm, rightElbow, rightWrist, Vector3.Lerp(rightWrist.position, target, reach), pole);
        rightWrist.rotation = wrist;
        if (close <= 0) return;
        if (knifeFingers == null)
        {
            var fingers = new System.Collections.Generic.List<(Transform, Quaternion)>();
            foreach (var joint in rightWrist.GetComponentsInChildren<Transform>())
            {
                string name = joint.name;
                int index = name.IndexOf("Finger", System.StringComparison.Ordinal);
                if (index < 0 || index + 6 >= name.Length || name.StartsWith("Thumb")) continue;
                float curl = name[index + 6] switch { '1' => -76, '2' => -96, '3' => -63, _ => 0 };
                if (curl != 0) fingers.Add((joint, Quaternion.Euler(0, curl, 0)));
            }
            knifeFingers = fingers.ToArray();
        }
        foreach (var finger in knifeFingers)
            finger.bone.localRotation = Quaternion.Slerp(finger.bone.localRotation, finger.closed, close);
    }

    // The left hand laid flat on something, fingers pointing along the given direction.
    internal void Rest(Vector3 point, Vector3 along, float weight)
    {
        if (weight <= 0) return;
        Vector3 right = Yaw(stance) * Vector3.right;
        float palm = Vector3.Distance(leftWrist.position, leftIndex.position);
        Vector3 wrist = point - along * palm + Vector3.up * (.045f * scale);
        Bend(leftArm, leftElbow, leftWrist, Vector3.Lerp(leftWrist.position, wrist, weight), -right + Vector3.up * .2f);

        Vector3 fingers = (along + Vector3.down * .3f).normalized;
        Quaternion aim = Quaternion.FromToRotation(leftIndex.position - leftWrist.position, fingers);
        leftWrist.rotation = Quaternion.Slerp(Quaternion.identity, aim, weight) * leftWrist.rotation;
        // Turn the palm down: the little finger goes to the outside.
        Vector3 across = Vector3.ProjectOnPlane(leftPinky.position - leftIndex.position, fingers);
        Vector3 wanted = Vector3.Cross(fingers, Vector3.up);
        float roll = Vector3.SignedAngle(across, wanted, fingers);
        leftWrist.rotation = Quaternion.AngleAxis(roll * weight, fingers) * leftWrist.rotation;
    }
}