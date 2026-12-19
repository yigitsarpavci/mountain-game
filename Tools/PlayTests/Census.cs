// What the camera has to draw from where it stands: visible renderers grouped by where they come from.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

public static class Census
{
    static readonly Dictionary<Mesh, int> triangles = new();
    static int Tris(Mesh m) { if (!m) return 0; if (triangles.TryGetValue(m, out int n)) return n; for (int i = 0; i < m.subMeshCount; i++) n += (int)(m.GetIndexCount(i) / 3); return triangles[m] = n; }
    static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"[\d\(\)]+", "#");

    public static async Task<string> Run(string where)
    {
        var m = Object.FindAnyObjectByType<Mountain.RiderMotor>();
        if (!m) return "no rider";
        m.TravelTo(where == "village" ? Mountain.Stations.VillageIndex : int.Parse(where));
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 4f) await Task.Delay(10);
        var groups = new Dictionary<string, (int r, int sub, long tri, int shadow, int skin)>();
        (int r, int sub, long tri, int skin) all = default;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!r.isVisible || r.forceRenderingOff || !r.enabled) continue;
            var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
            var t = r.transform; var path = new List<string>();
            for (; t; t = t.parent) path.Insert(0, Plain(t.name));
            string key = string.Join("/", path.Take(3)) + (path.Count > 4 ? "/…/" : "/") + (path.Count > 3 ? path[^1] : "");
            groups.TryGetValue(key, out var g);
            int tri = r.isPartOfStaticBatch ? 0 : Tris(mesh), sub = r.sharedMaterials.Length;
            groups[key] = (g.r + 1, g.sub + sub, g.tri + tri, g.shadow + (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off ? 1 : 0), g.skin + (r is SkinnedMeshRenderer ? 1 : 0));
            all = (all.r + 1, all.sub + sub, all.tri + tri, all.skin + (r is SkinnedMeshRenderer ? 1 : 0));
        }
        var sb = new StringBuilder($"{where}: renderers {all.r} submeshes {all.sub} tris {all.tri / 1000}k skinned {all.skin}; people {Object.FindObjectsByType<Mountain.RiderAnimator>(FindObjectsSortMode.None).Length}\nBY SUBMESH\n");
        foreach (var g in groups.OrderByDescending(x => x.Value.sub).Take(22)) sb.Append($"{g.Value.sub} sub {g.Value.r} r {g.Value.tri / 1000}k {g.Value.shadow} sh {g.Value.skin} skin  {g.Key}\n");
        sb.Append("BY TRIANGLE\n");
        foreach (var g in groups.OrderByDescending(x => x.Value.tri).Take(16)) sb.Append($"{g.Value.tri / 1000}k {g.Value.r} r  {g.Key}\n");
        return sb.ToString();
    }
}
