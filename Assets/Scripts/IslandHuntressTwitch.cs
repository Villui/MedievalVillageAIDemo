using UnityEngine;

// Twitches the dead deer's legs and head one by one. It is a single frozen mesh, so
// each point carries, in spare UV sets, how much it belongs to each leg and the head.
// Those and the joint positions were taken from the rigged deer it was posed from.
public sealed partial class IslandHuntress
{
    // Hip and knee of each leg in the mesh: front left, front right, back left, back right.
    static readonly Vector3[] Hips = {
        new(.102f, .225f, .235f), new(.073f, .456f, .254f), new(-.105f, .216f, -.261f), new(-.043f, .496f, -.316f) };
    static readonly Vector3[] Knees = {
        new(.347f, .187f, .434f), new(.350f, .305f, .256f), new(.086f, .178f, -.360f), new(.117f, .377f, -.418f) };
    static readonly Vector3 NeckRoot = new(-.173f, .302f, .5f), SkullRoot = new(-.54f, .238f, .538f);

    readonly Quaternion[] hip = new Quaternion[4], knee = new Quaternion[4];
    bool settled;
    WaterContactEffects waterEffects;
    float twitchPower;
    readonly float[] previousKick = new float[2];
    readonly bool[] contracting = new bool[2];
    // The top of the neck, where Astrid lays her hand: at rest, and as it twitches.
    Vector3 neckTop, neckNow;

    MeshFilter body;
    Mesh frozen, moving;
    Vector3[] restPoints, restNormals, points, normals;
    readonly System.Collections.Generic.List<Vector4> upper = new(), lower = new(), skull = new();

    void ReadyCarcass()
    {
        DropCarcassCopy();
        body = carcass ? carcass.GetComponentInChildren<MeshFilter>() : null;
        if (!body) return;
        frozen = body.sharedMesh;
        frozen.GetUVs(2, upper);
        frozen.GetUVs(3, lower);
        frozen.GetUVs(4, skull);
        settled = false;
        PlanSpasms();
        waterEffects = FindAnyObjectByType<WaterContactEffects>();
        previousKick[0] = previousKick[1] = twitchPower = 0;
        contracting[0] = contracting[1] = false;
        if (upper.Count != frozen.vertexCount || lower.Count != frozen.vertexCount || skull.Count != frozen.vertexCount) { Debug.LogWarning("The dead deer has no limb weights.", this); body = null; return; }
        restPoints = frozen.vertices;
        restNormals = frozen.normals;
        points = new Vector3[restPoints.Length];
        normals = new Vector3[restNormals.Length];
        moving = Instantiate(frozen);
        moving.MarkDynamic();
        body.sharedMesh = moving;

        Vector3 middle = Vector3.zero;
        int count = 0;
        for (int v = 0; v < restPoints.Length; v++)
            if (skull[v].x > .6f && skull[v].y < .4f) { middle += restPoints[v]; count++; }
        middle = count > 0 ? middle / count : Vector3.Lerp(NeckRoot, SkullRoot, .4f);
        float top = middle.y;
        for (int v = 0; v < restPoints.Length; v++)
            if (skull[v].x > .6f && Vector2.Distance(new(restPoints[v].x, restPoints[v].z), new(middle.x, middle.z)) < .1f)
                top = Mathf.Max(top, restPoints[v].y);
        neckTop = neckNow = new Vector3(middle.x, top, middle.z);
    }

    // Quick contraction, slower release. The distal joint follows the same impulse.
    static float Pulse(float t, float attack, float release) =>
        Ease(0, attack, t) * (1 - Ease(attack, attack + release, t));

    // Plan once so every joint samples the same burst, even at different frame rates.
    readonly (float start, float length, float attack, float echo, Vector3 gain)[] bursts =
        new (float, float, float, float, Vector3)[14];

    void PlanSpasms()
    {
        var random = new System.Random();
        float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        float start = TwitchStart;
        for (int i = 0; i < bursts.Length; i++)
        {
            // Jitter the boundaries of a progressively faster rhythm, keeping the last one fixed.
            float beat = i + 1 == bursts.Length ? bursts.Length : i + Range(.7f, 1.3f);
            float progress = (Mathf.Sqrt(25f + 36f * beat) - 5f) / 18f;
            float end = Mathf.Lerp(TwitchStart, Strike, progress);
            float length = Mathf.Min(end - start, Range(.32f, .62f));
            float echo = length > .29f && random.NextDouble() < .48 ? Range(.38f, .82f) : 0;
            float peak = Mathf.Lerp(.13f, .97f, progress) * Range(.78f, 1f);
            Vector3 gain = new(Range(.45f, 1f), Range(.45f, 1f), Range(.4f, 1f));
            gain[random.Next(2)] = 1f;
            bursts[i] = (start, length, Range(.16f, .32f), echo, gain * peak);
            start = end;
        }
    }

    float Spasm(float t, int group)
    {
        if (t <= TwitchStart) return 0;
        if (t >= Strike)
            return Pulse(t - Strike, .065f, .42f)
                + .15f * Pulse(t - Strike - .4f, .06f, .21f);

        for (int i = bursts.Length - 1; i >= 0; i--)
        {
            var burst = bursts[i];
            if (t < burst.start) continue;
            float phase = (t - burst.start) / burst.length;
            if (phase >= 1) return 0;
            float end = burst.echo > 0 ? .64f : 1f;
            float kick = Pulse(phase, burst.attack, end - burst.attack);
            float echo = burst.echo * Pulse(phase - .51f, .14f, .35f);
            return burst.gain[group] * Mathf.Max(kick, echo);
        }
        return 0;
    }

    void TrackKick(int leg, float amount)
    {
        int pair = leg / 2;
        float previous = previousKick[pair];
        if (amount > previous) contracting[pair] = true;
        else if (amount < previous && contracting[pair])
        {
            contracting[pair] = false;
            if (waterEffects && previous > .06f)
            {
                // Use the lower leg of the pair, where the kick reaches the shallows.
                int low = leg - 1;
                Vector3 joint = Hips[low] + hip[low] * (Knees[low] - Hips[low]);
                waterEffects.EmitKick(body.transform.TransformPoint(joint), previous);
            }
        }
        previousKick[pair] = amount;
        twitchPower = Mathf.Max(twitchPower, amount);
    }

    void Twitch()
    {
        twitchPower = 0;
        if (!body || settled || clock < TwitchStart) return;
        if (clock >= Strike + .86f)
        {
            ResetCarcass();
            return;
        }

        for (int i = 0; i < 4; i++)
        {
            // The legs underneath bear the weight and barely lift.
            bool front = i < 2, underneath = (i & 1) == 0;
            float t = clock - (front ? 0 : .075f) - (underneath ? .045f : 0);
            float strength = underneath ? .24f : 1f;
            int group = front ? 0 : 1;
            float a = Spasm(t, group) * strength, b = Spasm(t - .045f, group) * strength;
            if (!underneath) TrackKick(i, a);
            Vector3 along = Vector3.ProjectOnPlane(Knees[i] - Hips[i], Vector3.up).normalized;
            Vector3 lift = Vector3.Cross(along, Vector3.up);
            hip[i] = Quaternion.AngleAxis(a * (front ? -7 : 6), Vector3.up)
                * Quaternion.AngleAxis(a * 6, lift);
            knee[i] = Quaternion.AngleAxis(b * (front ? 13 : -12), Vector3.up);
        }
        // Once Astrid braces the neck, only a small residual movement remains.
        float nod = Spasm(clock - .03f, 2) * (1 - .8f * Ease(KneelStart, KneelStart + 1.2f, clock));
        Quaternion neckTurn = Quaternion.Euler(0, nod * 3, -nod * 4);
        Quaternion headTurn = Quaternion.Euler(nod * 2, Spasm(clock - .085f, 2) * 4, 0);

        for (int v = 0; v < restPoints.Length; v++)
        {
            Vector3 p = restPoints[v], n = restNormals[v];
            // Outermost joint first, so each turns about where it lies at rest.
            Swing(ref p, ref n, SkullRoot, headTurn, skull[v].y);
            Swing(ref p, ref n, NeckRoot, neckTurn, skull[v].x);
            for (int i = 0; i < 4; i++)
            {
                Swing(ref p, ref n, Knees[i], knee[i], lower[v][i]);
                Swing(ref p, ref n, Hips[i], hip[i], upper[v][i]);
            }
            points[v] = p;
            normals[v] = n;
        }
        Vector3 neckPoint = neckTop, up = Vector3.up;
        Swing(ref neckPoint, ref up, NeckRoot, neckTurn, 1);
        neckNow = neckPoint;
        moving.vertices = points;
        moving.normals = normals;
        moving.RecalculateBounds();
    }

    static void Swing(ref Vector3 point, ref Vector3 normal, Vector3 pivot, Quaternion turn, float weight)
    {
        if (weight <= 0) return;
        // Rotate around the joint even for partially weighted vertices, preserving radius.
        if (weight < 1) turn = Quaternion.Lerp(Quaternion.identity, turn, weight);
        point = pivot + turn * (point - pivot);
        normal = turn * normal;
    }

    void ResetCarcass()
    {
        if (!moving || settled) return;
        settled = true;
        neckNow = neckTop;
        moving.vertices = restPoints;
        moving.normals = restNormals;
        moving.RecalculateBounds();
    }

    void DropCarcassCopy()
    {
        if (body && frozen) body.sharedMesh = frozen;
        if (moving) Destroy(moving);
        moving = null;
    }
}
