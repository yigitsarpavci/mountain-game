// Every wardrobe pairing side by side, one picture a call, so that pieces running into each other show at once (needs Play on a map).
//   script run --file Tools/PlayTests/Rider/Pairs.cs --entry Pairs.Sheet --args '["out.png;m;back;stand;Jacket-Regular-pack,Hoodie-Baggy-pack-beanie,…"]'
// Piece flags: pack, gaiter, helmet | beanie | pom | none, baggy | cargo; views: front, side, back, high; poses: stand, ski, board.
using System.Threading.Tasks;
using Mountain;
using UnityEngine;

public static class Pairs
{
    const int W = 480, H = 640, Across = 4;

    public static async Task<string> Sheet(string what)
    {
        var part = what.Split(';');
        var m = Object.FindAnyObjectByType<RiderMotor>();
        if (!m) return "no rider";
        Time.timeScale = 1f;
        var keys = m.GetComponent<KeyboardInputReader>();
        var look = m.GetComponent<RiderLook>() ? m.GetComponent<RiderLook>() : m.GetComponentInChildren<RiderLook>();
        var mine = look.Style;
        var palette = typeof(RiderLook).GetProperty("Palette");
        int set = look.Palette, who = look.Current;
        look.Wear(part[1] == "f" ? 1 : 0);
        async Task Wait(float s) { float end = Time.time + s; while (Time.time < end) await Task.Delay(5); }
        async Task Press(RiderInput input) { keys.Override = input; await Wait(0.15f); keys.Override = new RiderInput(); await Wait(0.15f); }
        m.TravelTo(1);
        await Wait(0.8f);
        if (part[3] != "stand")
        {
            await Press(part[3] == "ski" ? new RiderInput { ToggleSkiPressed = true } : new RiderInput { ToggleSnowboardPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            keys.Override = new RiderInput { Throttle = 1 };
            await Wait(2.2f);
            keys.Override = new RiderInput { Steer = 0.5f, Throttle = 0.3f };
            await Wait(0.7f);
        }
        var sets = part[4].Split(',');
        int rows = (sets.Length + Across - 1) / Across;
        var sheet = new Texture2D(W * Mathf.Min(Across, sets.Length), H * rows, TextureFormat.RGB24, false);
        var eye = new GameObject("Pairs Eye").AddComponent<Camera>();
        eye.CopyFrom(Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>());
        eye.enabled = false;
        eye.fieldOfView = 30f;
        eye.nearClipPlane = 0.05f;
        var target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
        eye.targetTexture = target;
        for (int i = 0; i < sets.Length; i++)
        {
            var f = sets[i].Split('-');
            var s = mine;
            s.Top = (TopStyle)System.Enum.Parse(typeof(TopStyle), f[0]);
            s.JacketFit = s.PantsFit = (ClothingFit)System.Enum.Parse(typeof(ClothingFit), f[1]);
            bool Has(string flag) => System.Array.IndexOf(f, flag) > 1;
            s.Backpack = Has("pack");
            s.NeckGaiter = Has("gaiter");
            s.Headwear = Has("beanie") ? HeadwearStyle.Beanie : Has("pom") ? HeadwearStyle.PomBeanie : Has("none") ? HeadwearStyle.None : HeadwearStyle.Helmet;
            s.Pants = Has("baggy") ? PantsStyle.Baggy : Has("cargo") ? PantsStyle.Cargo : PantsStyle.Straight;
            // p3: the shop's set 3; j4, l4: print 4 on the coat or the trousers; else the figure's own colours.
            int Number(char c) { foreach (var x in f) if (x.Length > 1 && x[0] == c && char.IsDigit(x[1])) return int.Parse(x.Substring(1)); return 0; }
            s.JacketPrint = (byte)Number('j'); s.PantsPrint = (byte)Number('l'); s.UseCustomColors = false;
            palette.SetValue(look, Number('p'));
            Time.timeScale = 1f;
            look.SetStyle(s, save: false);
            await Task.Delay(120);
            Time.timeScale = 0.001f;
            await Task.Delay(60);
            var b = m.visual;
            float angle = part[2] switch { "front" => 18f, "side" => 90f, "back" => 205f, "high" => 215f, _ => 0f };
            var mid = b.position + Vector3.up * (part[2] == "high" ? 1.3f : 0.95f);
            eye.transform.position = mid + Quaternion.AngleAxis(angle, Vector3.up) * b.forward * (part[2] == "high" ? 1.5f : part[2] == "front" ? 2.6f : 3.6f) + Vector3.up * (part[2] == "high" ? 0.75f : 0.15f);
            eye.transform.LookAt(mid);
            eye.Render();
            RenderTexture.active = target;
            sheet.ReadPixels(new Rect(0, 0, W, H), i % Across * W, (rows - 1 - i / Across) * H);
        }
        sheet.Apply();
        System.IO.File.WriteAllBytes(part[0], sheet.EncodeToPNG());
        RenderTexture.active = null;
        Object.Destroy(eye.gameObject); Object.Destroy(target); Object.Destroy(sheet);
        Time.timeScale = 1f;
        keys.Override = null;
        palette.SetValue(look, set);
        look.Wear(who);
        look.SetStyle(mine, save: false);
        return sets.Length + " pairs";
    }
}
