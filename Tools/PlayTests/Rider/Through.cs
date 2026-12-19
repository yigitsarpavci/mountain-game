// How deep things run into each other on the rider, over a few seconds of riding: poles into the body, boots out through the trouser legs (needs Play).
//   Through.Measure "Regular|Baggy|Oversized;ski|board|walk"
using System.Collections.Generic; using System.Text; using System.Threading.Tasks; using Mountain; using UnityEngine;
public static class Through
{
    public static async Task<string> Measure(string what)
    {
        var a = what.Split(';'); var m = Object.FindAnyObjectByType<RiderMotor>(); var keys = m.GetComponent<KeyboardInputReader>(); var look = m.GetComponent<RiderLook>(); var mine = look.Style;
        async Task Wait(float s) { float end = Time.time + s; while (Time.time < end) await Task.Delay(4); }
        Time.timeScale = 1f; var st = mine; st.JacketFit = st.PantsFit = (ClothingFit)System.Enum.Parse(typeof(ClothingFit), a[0]); look.SetStyle(st, false);
        var want = a[1] == "board" ? MoveKind.Snowboard : a[1] == "ski" ? MoveKind.Ski : MoveKind.Walk;
        m.TravelTo(1); await Wait(0.5f);
        for (int go = 0; go < 4 && want != MoveKind.Walk && m.Kind != want; go++) { keys.Override = want == MoveKind.Ski ? new RiderInput { ToggleSkiPressed = true } : new RiderInput { ToggleSnowboardPressed = true }; await Task.Yield(); await Wait(0.06f); keys.Override = new RiderInput(); await Wait(0.5f); }
        var said = new StringBuilder($"{a[0]} {m.Kind}\n");
        var tries = new (string name, float steer, float go)[] { ("carve right", 0.95f, 0.1f), ("carve left", -0.95f, 0.1f), ("tuck", 0f, 1f), ("straight", 0f, 0f), ("brake", 0f, -1f) };
        var run = MountainShape.Pistes[0]; var rods = new PoleClear.Rod[6]; var boot = new Mesh(); var legs = new Mesh();
        foreach (var t in tries)
        {
            var at = NpcSpacing.OnRun(run, 120f, 0f); var down = NpcSpacing.Downhill(run, 120f);
            m.PlaceOnSnow(SnowSurface.OnSnow(at), Mathf.Atan2(down.x, down.y) * Mathf.Rad2Deg); await Wait(0.1f);
            if (want != MoveKind.Walk) m.Body.linearVelocity = Vector3.ProjectOnPlane(new Vector3(down.x, 0f, down.y), MountainShape.Normal(at.x, at.y)).normalized * 13f;
            keys.Override = new RiderInput { Steer = t.steer, Throttle = t.go };
            float pole = 0f, poleSum = 0f; int n = 0, bad = 0; float worst = 0f; string where = "";
            for (int shot = 0; shot < 12; shot++)
            {
                await Wait(0.11f);
                var an = m.GetComponentInChildren<RiderAnimator>(); var skin = m.GetComponentInChildren<SkinBody>();
                foreach (var (p, side) in new[] { (an.poleL, -1f), (an.poleR, 1f) })
                    if (p && p.gameObject.activeInHierarchy)
                    {
                        skin.PoleRods(side, rods); var half = p.localRotation * Vector3.up * p.localScale.y;
                        float d = Mathf.Max(0f, PoleClear.Depth(p.localPosition - half, p.localPosition + half, rods, 6)); pole = Mathf.Max(pole, d); poleSum += d; n++;
                    }
                SkinnedMeshRenderer cloth = null; foreach (var r in m.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.name == "Trousers") cloth = r;
                if (!cloth) return said + "no trousers";
                cloth.BakeMesh(legs, true); var cv = legs.vertices; var toWorld = cloth.transform.localToWorldMatrix;
                foreach (var (b, foot, calf) in new[] { (an.bootL, SkinBody.Bone.FootL, SkinBody.Bone.CalfL), (an.bootR, SkinBody.Bone.FootR, SkinBody.Bone.CalfR) })
                {
                    var o = skin.bones[(int)foot].position; var up = (skin.bones[(int)calf].position - o).normalized; var x = Vector3.Cross(up, m.visual.forward).normalized; var z = Vector3.Cross(x, up);
                    const int A = 20, H = 22; var outer = new float[A * H]; var inner = new float[A * H];
                    void Put(Vector3 w, float[] into) { var q = w - o; float h = Vector3.Dot(q, up); int hi = Mathf.FloorToInt((h + 0.02f) / 0.015f); if (hi < 0 || hi >= H) return; float px = Vector3.Dot(q, x), pz = Vector3.Dot(q, z); float r = Mathf.Sqrt(px * px + pz * pz); if (r > 0.3f) return; int ai = Mathf.Min(A - 1, (int)((Mathf.Atan2(pz, px) / (2 * Mathf.PI) + 0.5f) * A)); into[hi * A + ai] = Mathf.Max(into[hi * A + ai], r); }
                    foreach (var v in cv) Put(toWorld.MultiplyPoint3x4(v), outer);
                    foreach (var r in b.GetComponentsInChildren<SkinnedMeshRenderer>()) { r.BakeMesh(boot, true); var w = r.transform.localToWorldMatrix; var bv = boot.vertices; foreach (int q in boot.triangles) Put(w.MultiplyPoint3x4(bv[q]), inner); }
                    for (int k = 0; k < outer.Length; k++) if (outer[k] > 0f && inner[k] > outer[k] + 0.002f) { bad++; if (inner[k] - outer[k] > worst) { worst = inner[k] - outer[k]; where = $"h{(k / A * 0.015f - 0.02f) * 100:0}cm a{(k % A + 0.5f) / A * 360 - 180:0}"; } }
                }
            }
            said.AppendLine($"{t.name,-12} pole worst {pole * 100:0.0} cm mean {(n > 0 ? poleSum / n : 0) * 100:0.0} | boot out of trousers worst {worst * 100:0.0} cm at {where}, places {bad / 12f:0.0} a frame | edge {m.Edge:0.0}");
        }
        keys.Override = null; look.SetStyle(mine, false); Object.Destroy(boot); Object.Destroy(legs);
        return said.ToString();
    }
}
