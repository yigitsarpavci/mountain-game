// A contact sheet: close looks at many things, drawn side by side into one picture.
using System.Linq;
using System.Threading.Tasks;
using Mountain;
using UnityEngine;

public static class Sheet
{
    /// "file.png|place|name:distance:up:aim[:turn[:index]],name:..."
    public static async Task<string> Run(string order)
    {
        var parts = order.Split('|');
        var m = Object.FindAnyObjectByType<RiderMotor>();
        if (!m) return "no rider";
        var follow = Object.FindAnyObjectByType<FollowCamera>();
        var cam = follow.GetComponent<Camera>();
        var wanted = parts[2].Split(',');
        const int W = 480, H = 330, Columns = 4;
        int rows = (wanted.Length + Columns - 1) / Columns;
        var sheet = new Texture2D(W * Columns, H * rows, TextureFormat.RGB24, false);
        var target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
        var said = "";
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < wanted.Length; i++)
        {
            var w = wanted[i].Split(':');
            var found = all.Where(t => t && t.name.StartsWith(w[0])).OrderBy(t => t.name, System.StringComparer.Ordinal).ThenBy(t => t.position.x).ToList();
            if (found.Count == 0) { said += w[0] + " not found; "; continue; }
            var what = found[w.Length > 5 ? Mathf.Min(int.Parse(w[5]), found.Count - 1) : 0];
            float far = float.Parse(w[1]), up = float.Parse(w[2]), aim = float.Parse(w[3]), turn = w.Length > 4 ? float.Parse(w[4]) : 30f;
            var at = what.position;
            m.PlaceAt(MountainShape.OnSnow(new Vector2(at.x - 14f, at.z - 14f)) + Vector3.up * 0.1f, 45f);
            follow.enabled = false;
            var side = Quaternion.Euler(0f, what.eulerAngles.y + turn, 0f) * Vector3.forward;
            cam.transform.position = at + side * far + Vector3.up * up;
            cam.transform.LookAt(at + Vector3.up * aim);
            await Task.Delay(1100);
            cam.targetTexture = target;
            cam.Render();
            cam.targetTexture = null;
            RenderTexture.active = target;
            sheet.ReadPixels(new Rect(0, 0, W, H), (i % Columns) * W, (rows - 1 - i / Columns) * H);
            RenderTexture.active = null;
        }
        follow.enabled = true;
        sheet.Apply();
        System.IO.File.WriteAllBytes(parts[0], sheet.EncodeToPNG());
        Object.Destroy(sheet); target.Release();
        return "ok " + said;
    }
}
