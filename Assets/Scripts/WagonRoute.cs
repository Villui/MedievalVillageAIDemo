using System.Collections.Generic;
using UnityEngine;

// The same XZ bends used by TownTrails and CampTrails, in travel order.
// Distances refer to the horse. The axle follows the path a drawbar length behind.
internal sealed class WagonRoute
{
    static readonly Vector2[] Bends = {
        new(83.715f,120.074f), new(82,120.4f), new(76,121.2f), new(71,122.02f),
        new(66,122.5f), new(58,122.25f), new(51,121.6f), new(43,120.55f),
        new(35,120.4f), new(27,121), new(21,121.45f), new(16,121.35f),
        new(11,121.6f), new(5,121.8f), new(-2,121.4f), new(-8,121.3f),
        new(-14,121.6f), new(-21,121.25f), new(-28,121.3f), new(-35,121.2f),
        new(-41,120.8f), new(-46,121.3f), new(-51.5f,122.18f),
        new(-53.45f,121.42f), new(-53.71f,119.71f), new(-53.68f,116.04f),
        new(-54.64f,111.22f), new(-56.72f,106.34f), new(-58.52f,102.38f),
        new(-59.21f,97.95f), new(-58.86f,92.6f), new(-59.16f,87.34f),
        new(-60.58f,82.3f), new(-61.86f,78.31f), new(-61.54f,75.52f), new(-61.95f,74.1f)
    };
    const float Interval = .25f;
    readonly List<Vector3> samples = new();
    public float End => (samples.Count-1)*Interval;
    public float Stop { get; private set; }

    public bool Build()
    {
        var landscape = GameObject.Find("Landscape");
        if (!landscape) return false;
        var floors = new List<Collider>();
        foreach (var mesh in landscape.GetComponentsInChildren<MeshCollider>())
            if (mesh.enabled && mesh.name.StartsWith("Plane_")) floors.Add(mesh);

        // Subdivide the bends, then resample by distance for a uniform speed.
        Vector2 previous = Bends[0];
        float accumulated = 0;
        for (int i=0; i<Bends.Length-1; i++)
        {
            Vector2 a = Bends[Mathf.Max(0,i-1)], b = Bends[i];
            Vector2 c = Bends[i+1], d = Bends[Mathf.Min(i+2,Bends.Length-1)];
            int steps = Mathf.CeilToInt(Vector2.Distance(b,c)*10);
            for (int j=1; j<=steps; j++)
            {
                float t = (float)j/steps;
                Vector2 next = b + .5f*t*((c-a) + t*((2*a-5*b+4*c-d) + t*(3*(b-c)+d-a)));
                float segment = Vector2.Distance(previous,next);
                while (samples.Count*Interval <= accumulated+segment)
                {
                    Vector2 p = Vector2.Lerp(previous,next,(samples.Count*Interval-accumulated)/segment);
                    if (!Ground(floors,p,out var point))
                    {
                        Debug.LogWarning("No wagon road surface at " + p);
                        return false;
                    }
                    samples.Add(point);
                    if (Stop == 0 && p.x <= -7.5f) Stop = End;
                }
                accumulated += segment;
                previous = next;
            }
        }
        // Round terrain slope changes along the approach without moving the road laterally.
        int last = Mathf.Min(samples.Count-5, Mathf.RoundToInt(Stop/Interval));
        float[] heights = new float[samples.Count];
        for (int i=0; i<samples.Count; i++) heights[i] = samples[i].y;
        for (int i=4; i<=last; i++)
        {
            Vector3 p = samples[i];
            float y = 5*heights[i];
            for (int j=1; j<=4; j++) y += (5-j)*(heights[i-j]+heights[i+j]);
            p.y = Mathf.Lerp(p.y, y/25, Mathf.Clamp01((last-i)/4f));
            samples[i] = p;
        }
        return Stop > 0;
    }

    static bool Ground(List<Collider> floors, Vector2 p, out Vector3 point)
    {
        var ray = new Ray(new Vector3(p.x,12,p.y),Vector3.down);
        point = default;
        float best = 30;
        foreach (var floor in floors)
            if (floor.bounds.IntersectRay(ray) && floor.Raycast(ray,out var hit,best))
            {
                point = hit.point;
                best = hit.distance;
            }
        return best < 30;
    }

    public Vector3 At(float distance)
    {
        float index = Mathf.Clamp(distance,0,End)/Interval;
        int i = Mathf.Min((int)index,samples.Count-2);
        // A uniform cubic spline keeps vertical velocity continuous across terrain triangles.
        float t = index-i, u = 1-t;
        Vector3 b = samples[i], c = samples[i+1];
        Vector3 a = i > 0 ? samples[i-1] : 2*b-c;
        Vector3 d = i+2 < samples.Count ? samples[i+2] : 2*c-b;
        return (u*u*u*a + (4-6*t*t+3*t*t*t)*b + (4-6*u*u+3*u*u*u)*c + t*t*t*d)/6f;
    }

    public Vector3 Forward(float distance) => (At(distance+.6f)-At(distance-.6f)).normalized;
}
