// Looks at every object of the open map and lists, kind by kind, those that do not sit in the snow as it is drawn:
// hanging in the air altogether, or with a gap under one side that can be seen.
using System.Collections.Generic; using System.Linq; using System.Text; using UnityEngine; using Mountain;
public static class Seated
{
    const int Sides = 12;
    static readonly Dictionary<Mesh, Vector3[]> points = new();

    static Vector3[] Points(Mesh m)
    {
        if (points.TryGetValue(m, out var p)) return p;
        if (!m.isReadable) return points[m] = null;
        var all = m.vertices; int step = Mathf.Max(1, all.Length / 900);
        return points[m] = all.Where((_, i) => i % step == 0).ToArray();
    }

    public static float Ground(Vector3 at)
    {
        float h = MountainShape.Height(at.x, at.z);
        return SnowSurface.Raycast(new Vector3(at.x, h + 12f, at.z), Vector3.down, out var hit, 40f) ? hit.point.y : h;
    }

    /// Gap under the thing: the least of it (above 0: it hangs free), and the worst of twelve sides.
    public static bool Gaps(Transform t, Mesh mesh, out float least, out float side)
    {
        least = side = float.MaxValue; var p = Points(mesh); if (p == null || p.Length == 0) return false;
        var world = new Vector3[p.Length]; var low = new Vector3(1e9f, 1e9f, 1e9f); var high = -low;
        for (int i = 0; i < p.Length; i++) { world[i] = t.TransformPoint(p[i]); low = Vector3.Min(low, world[i]); high = Vector3.Max(high, world[i]); }
        var mid = (low + high) * 0.5f; var lowest = new Vector3[Sides]; var found = new bool[Sides];
        // In each direction, the lowest place of the outer half.
        float reach = Mathf.Max(0.02f, Mathf.Min(high.x - low.x, high.z - low.z) * 0.25f);
        foreach (var w in world)
        {
            var off = new Vector2(w.x - mid.x, w.z - mid.z); if (off.magnitude < reach) continue;
            int s = Mathf.Clamp((int)((Mathf.Atan2(off.y, off.x) / (2f * Mathf.PI) + 0.5f) * Sides), 0, Sides - 1);
            if (!found[s] || w.y < lowest[s].y) { lowest[s] = w; found[s] = true; }
        }
        side = float.MinValue; least = float.MaxValue;
        for (int s = 0; s < Sides; s++) if (found[s]) { float g = lowest[s].y - Ground(lowest[s]); side = Mathf.Max(side, g); least = Mathf.Min(least, g); }
        return side > float.MinValue;
    }

    static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"[\d\(\)]+", "#");

    public static string Run(string only)
    {
        Physics.SyncTransforms(); var sb = new StringBuilder(); var map = MountainShape.Map; points.Clear();
        var kinds = new Dictionary<string, List<(float least, float side, Vector3 at, float size)>>();
        foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var mesh = f.sharedMesh; if (!mesh || f.gameObject.layer == LayerMask.NameToLayer(SnowSurface.LayerName)) continue;
            string name = Plain(f.name); if (only != "" && !name.Contains(only)) continue;
            var size = Vector3.Scale(mesh.bounds.size, f.transform.lossyScale); float big = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)); if (big > 60f || big < 0.1f) continue;
            var at = f.transform.position; if (at.x < map.MinX || at.x > map.MaxX || at.z < map.MinZ || at.z > map.MaxZ) continue;
            if (!Gaps(f.transform, mesh, out float least, out float side)) continue;
            string key = (f.transform.parent ? Plain(f.transform.parent.name) + "/" : "") + name;
            if (!kinds.TryGetValue(key, out var l)) kinds[key] = l = new(); l.Add((least, side, at, big));
        }
        foreach (var k in kinds.OrderByDescending(k => k.Value.Count(v => v.least > 0.05f || v.side > 0.15f)))
        {
            int air = k.Value.Count(v => v.least > 0.05f), gap = k.Value.Count(v => v.side > 0.15f); if (air + gap == 0) continue;
            var worst = k.Value.OrderByDescending(v => v.side).First();
            sb.Append($"{k.Key}: {k.Value.Count}, in the air {air}, gap under a side {gap}, worst {worst.side:0.00} m (size {worst.size:0.0}) at {worst.at.x:0},{worst.at.y:0},{worst.at.z:0}\n");
        }
        System.IO.File.WriteAllText("Temp/seated.txt", sb.ToString()); return sb.ToString();
    }
}
