using System.Collections.Generic;
using UnityEngine;

// Clip the high-detail tree once at felling time, in the upright falling body's space.
internal static class TreeCut
{
    public static Mesh Slice(Mesh source, Matrix4x4 toBody, out float hinge)
    {
        hinge = 0;
        if (!source.isReadable) return null;
        var positions = source.vertices;
        var normals = source.normals;
        var uv = source.uv;
        var colors = source.colors32;
        var tangents = source.tangents;
        var normalMatrix = toBody.inverse.transpose;
        var points = new List<Vector3>(positions.Length);
        var shading = new List<Vector3>(positions.Length);
        var tex = new List<Vector2>(positions.Length);
        var tint = new List<Color32>();
        var basis = new List<Vector4>();
        var faces = new List<int>[source.subMeshCount];
        var rim = new List<(int a, int b, int material)>();
        var map = new int[positions.Length];
        for (int i = 0; i < positions.Length; ++i)
        {
            positions[i] = toBody.MultiplyPoint3x4(positions[i]);
            map[i] = -1;
        }

        int Vertex(int a, int b, float t)
        {
            if (a == b && map[a] >= 0) return map[a];
            int index = points.Count;
            var p = Vector3.Lerp(positions[a], positions[b], t);
            if (a != b) p.y = 0;
            else map[a] = index;
            points.Add(p);
            if (normals.Length > 0)
                shading.Add(normalMatrix.MultiplyVector(Vector3.Lerp(normals[a], normals[b], t)).normalized);
            tex.Add(uv.Length > 0 ? Vector2.Lerp(uv[a], uv[b], t) : Vector2.zero);
            if (colors.Length > 0) tint.Add(Color32.Lerp(colors[a], colors[b], t));
            if (tangents.Length > 0)
            {
                Vector3 v = toBody.MultiplyVector(Vector4.Lerp(tangents[a], tangents[b], t)).normalized;
                basis.Add(new Vector4(v.x, v.y, v.z, tangents[a].w));
            }
            return index;
        }

        // Each triangle above the plane yields a triangle or a clipped quad.
        var polygon = new int[4];
        for (int s = 0; s < faces.Length; s++)
        {
            var indices = source.GetTriangles(s);
            var triangles = faces[s] = new List<int>(indices.Length);
            for (int i = 0; i < indices.Length; i += 3)
            {
                int count = 0;
                for (int j = 0; j < 3; j++)
                {
                    int a = indices[i+j], b = indices[i+(j+1)%3];
                    float y = positions[a].y, next = positions[b].y;
                    if (y >= 0) polygon[count++] = Vertex(a, a, 0);
                    if ((y < 0 && next > 0) || (y > 0 && next < 0))
                        polygon[count++] = Vertex(a, b, y / (y - next));
                }
                if (count < 3) continue;
                for (int j = 2; j < count; j++)
                {
                    triangles.Add(polygon[0]);
                    triangles.Add(polygon[j-1]);
                    triangles.Add(polygon[j]);
                }
                for (int j = 0; j < count; j++)
                {
                    int a = polygon[j], b = polygon[(j+1)%count];
                    if (points[a].y == 0 && points[b].y == 0) rim.Add((a,b,s));
                }
            }
        }
        if (rim.Count == 0) return null;

        // A flat end grain needs its own downward normals, separate from the bark.
        Vector3 center = Vector3.zero;
        foreach (var edge in rim)
        {
            center += points[edge.a] + points[edge.b];
            hinge = Mathf.Max(hinge, points[edge.a].z, points[edge.b].z);
        }
        center /= 2 * rim.Count;
        int Cap(Vector3 p, int sample)
        {
            points.Add(p);
            if (shading.Count > 0) shading.Add(Vector3.down);
            tex.Add(tex[sample]);
            if (tint.Count > 0) tint.Add(tint[sample]);
            if (basis.Count > 0) basis.Add(new Vector4(1,0,0,1));
            return points.Count - 1;
        }
        foreach (var edge in rim)
        {
            var triangles = faces[edge.material];
            triangles.Add(Cap(center, edge.a));
            triangles.Add(Cap(points[edge.b], edge.a));
            triangles.Add(Cap(points[edge.a], edge.a));
        }
        var result = new Mesh { name = "Cut " + source.name };
        if (points.Count > 65535) result.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        result.SetVertices(points);
        result.SetUVs(0, tex);
        if (tint.Count > 0) result.SetColors(tint);
        if (basis.Count > 0) result.SetTangents(basis);
        result.subMeshCount = faces.Length;
        for (int s = 0; s < faces.Length; s++) result.SetTriangles(faces[s], s, false);
        if (shading.Count > 0) result.SetNormals(shading);
        else result.RecalculateNormals();
        result.RecalculateBounds();
        return result;
    }
}

