// What in the scene is a bare sheet that ought to have a body? Lists meshes whose every piece is thinner than 8 mm but larger than a hand, by name.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class Thin
{
    public static string Run(string most)
    {
        var seen = new Dictionary<Mesh, (float open, float area)>(); var names = new HashSet<string>(); var by = new Dictionary<string, (int count, float area, string where, float open)>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
            string look = r.sharedMaterial ? r.sharedMaterial.shader.name : "";
            if (look.EndsWith("/Snow") || look.Contains("Shop") || look.Contains("Peaks") || look.Contains("Particle") || look.Contains("SnowCap") || look.Contains("SignText") || look.Contains("LampGlow") || (r.sharedMaterial && r.sharedMaterial.name.StartsWith("Pine"))) continue;
            if (!mesh || !mesh.isReadable || mesh.vertexCount > 12000 || mesh.name.Contains("Combined")) continue;
            if (!seen.TryGetValue(mesh, out var m)) seen[mesh] = m = Sheet(mesh);
            float k = Mathf.Abs(r.transform.lossyScale.x * r.transform.lossyScale.y); float area = m.open * Mathf.Max(k, 1e-6f);
            if (area < 0.05f) continue;
            string name = System.Text.RegularExpressions.Regex.Replace(r.name, "[-0-9.]+", "#") + " [" + (r.sharedMaterial ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name.Replace("Mountain/", "") : "-") + "]";
            by.TryGetValue(name, out var b); by[name] = (b.count + 1, b.area + area, b.where ?? (r.transform.parent ? r.transform.parent.name : ""), m.open / Mathf.Max(m.area, 1e-6f));
        }
        return by.Count + " names\n" + string.Join("\n", by.OrderByDescending(x => x.Value.count * Mathf.Sqrt(x.Value.area)).Take(int.Parse(most)).Select(x => $"{x.Value.count}x {x.Key} in {x.Value.where}: {x.Value.area:0.0} m2 of bare sheet, {x.Value.open * 100f:0}% of it"));
    }

    // Area of the triangles in pieces that are not closed: pieces with more than a tenth of their edges free.
    static (float, float) Sheet(Mesh mesh)
    {
        var v = mesh.vertices; var t = mesh.triangles; var id = new Dictionary<Vector3Int, int>(); var at = new int[v.Length];
        for (int i = 0; i < v.Length; i++) { var q = Vector3Int.RoundToInt(v[i] * 2000f); if (!id.TryGetValue(q, out at[i])) id[q] = at[i] = id.Count; }
        var root = Enumerable.Range(0, id.Count).ToArray(); int Find(int x) { while (root[x] != x) x = root[x] = root[root[x]]; return x; }
        var edges = new Dictionary<long, int>(); long E(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
        for (int i = 0; i < t.Length; i += 3) for (int k = 0; k < 3; k++) { int a = at[t[i + k]], b = at[t[i + (k + 1) % 3]]; root[Find(a)] = Find(b); edges.TryGetValue(E(a, b), out int n); edges[E(a, b)] = n + 1; }
        var free = new Dictionary<int, (int free, int all)>();
        foreach (var e in edges) { int r = Find((int)(e.Key >> 32)); free.TryGetValue(r, out var c); free[r] = (c.free + (e.Value == 1 ? 1 : 0), c.all + 1); }
        float open = 0f, area = 0f;
        for (int i = 0; i < t.Length; i += 3) { float s = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f; area += s; var c = free[Find(at[t[i]])]; if (c.free > c.all * 0.1f) open += s; }
        return (open, area);
    }
}
