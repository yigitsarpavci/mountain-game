// The wingsuit in flight from four sides on one sheet: Suit.Run "out.png;palette;Top;pack"
using System.Threading.Tasks;
using Mountain;
using UnityEngine;

public static class Suit
{
    public static async Task<string> Run(string what)
    {
        var part = what.Split(';');
        var m = Object.FindAnyObjectByType<RiderMotor>();
        if (!m) return "no rider";
        var keys = m.GetComponent<KeyboardInputReader>();
        var look = m.GetComponent<RiderLook>() ? m.GetComponent<RiderLook>() : m.GetComponentInChildren<RiderLook>();
        var mine = look.Style; var palette = typeof(RiderLook).GetProperty("Palette"); int set = look.Palette;
        async Task Wait(float s) { float end = Time.time + s; while (Time.time < end) await Task.Delay(5); }
        var st = mine; st.Top = (TopStyle)System.Enum.Parse(typeof(TopStyle), part[2]); st.JacketFit = st.PantsFit = ClothingFit.Baggy; st.Backpack = part[3] == "pack"; st.JacketPrint = st.PantsPrint = 0; st.UseCustomColors = false;
        palette.SetValue(look, int.Parse(part[1])); look.SetStyle(st, save: false);
        m.TravelTo(1); await Wait(0.8f);
        keys.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.1f); keys.Override = new RiderInput(); await Wait(0.3f);
        m.Body.position += Vector3.up * 160f; m.transform.position = m.Body.position; m.Body.linearVelocity = Quaternion.Euler(0f, m.Heading, 0f) * Vector3.forward * 34f; await Wait(0.1f);
        keys.Override = new RiderInput { ToggleWingsuitPressed = true }; await Task.Delay(40); keys.Override = new RiderInput { Steer = 0.15f, Sprint = true }; await Wait(1.3f);
        string state = $"suit {m.Wingsuit} speed {m.Body.linearVelocity.magnitude:0}";
        Time.timeScale = 0.0001f; await Task.Delay(60);
        var eye = new GameObject("Suit Eye").AddComponent<Camera>(); eye.CopyFrom(Camera.main); eye.enabled = false; eye.fieldOfView = 34f; eye.nearClipPlane = 0.05f;
        const int W = 900, H = 600; var target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; eye.targetTexture = target;
        var sheet = new Texture2D(W * 2, H * 2, TextureFormat.RGB24, false); var body = m.visual; var mid = body.position + body.up * 0.85f;
        var from = new[] { -body.forward * 3.6f - body.up * 1.2f, body.forward * 3.4f + body.up * 1f, body.up * 3f - body.forward * 1.2f + body.right, -body.up * 3.2f - body.forward * 1.3f - body.right * 0.8f };
        for (int i = 0; i < 4; i++)
        {
            eye.transform.position = mid + from[i]; eye.transform.rotation = Quaternion.LookRotation(-from[i], Mathf.Abs(Vector3.Dot(from[i].normalized, Vector3.up)) > 0.9f ? body.up : Vector3.up); eye.Render();
            RenderTexture.active = target; sheet.ReadPixels(new Rect(0, 0, W, H), i % 2 * W, (1 - i / 2) * H);
        }
        sheet.Apply(); System.IO.File.WriteAllBytes(part[0], sheet.EncodeToPNG()); RenderTexture.active = null; Object.Destroy(eye.gameObject); Object.Destroy(target); Object.Destroy(sheet);
        if (part.Length > 4) return state + " held";        // a fifth part: stays so, for a closer look
        Time.timeScale = 1f; keys.Override = null; palette.SetValue(look, set); look.SetStyle(mine, save: false);
        return state;
    }
}
