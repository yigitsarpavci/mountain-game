// Is another player drawn as they are? Your own state goes through the real wire format into a RemoteRider standing beside you;
// both on one sheet, with what each of them wears and does. Online.Run "out.png;case,case,…" with cases stand ski board suit jet carry wing
using System.Linq;
using System.Threading.Tasks;
using Mountain;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public static class Online
{
    public static async Task<string> Run(string what)
    {
        var part = what.Split(';'); var cases = part[1].Split(',');
        var m = Object.FindAnyObjectByType<RiderMotor>(); if (!m) return "no rider";
        var keys = m.GetComponent<KeyboardInputReader>(); var look = m.GetComponent<RiderLook>() ? m.GetComponent<RiderLook>() : m.GetComponentInChildren<RiderLook>();
        var mine = look.Style; int set = look.Palette; var palette = typeof(RiderLook).GetProperty("Palette");
        var there = new RemoteRider(77); string map = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        Vector3 aside = Vector3.zero;
        void Send()
        {
            var s = RiderState.From(m, map); s.Position += aside;
            using var w = new FastBufferWriter(RiderState.MaxBytes, Allocator.Temp); s.Write(w); using var r = new FastBufferReader(w, Allocator.Temp);
            if (RiderState.TryRead(r, out var got)) there.Take(got);
        }
        async Task Wait(float s) { float end = Time.time + s; int f = -1; while (Time.time < end) { if (f != Time.frameCount) { f = Time.frameCount; Send(); there.Tick(Time.deltaTime, map); } await Task.Delay(3); } }
        const int W = 900, H = 520; var target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; var sheet = new Texture2D(W, H * cases.Length, TextureFormat.RGB24, false);
        string said = "";
        for (int n = 0; n < cases.Length; n++)
        {
            string c = cases[n]; var st = mine; st.UseCustomColors = false; st.JacketPrint = (byte)(n % 3 == 1 ? 3 : 0); st.PantsPrint = 0; st.Top = (TopStyle)(n % 3); st.JacketFit = st.PantsFit = ClothingFit.Baggy; st.Backpack = n % 2 == 0; st.NeckGaiter = n % 2 == 1; st.Headwear = (HeadwearStyle)(n % 4);
            palette.SetValue(look, 3 + n); look.SetStyle(st, save: false);
            keys.Override = new RiderInput(); m.TravelTo(1); await Wait(0.6f);
            if (c != "stand") { keys.Override = c == "board" ? new RiderInput { ToggleSnowboardPressed = true } : new RiderInput { ToggleSkiPressed = true }; await Wait(0.05f); }
            m.Heading = MountainShape.PisteHeading(0, 250f); keys.Override = new RiderInput { Throttle = c == "stand" ? 0f : 1f, Steer = c == "stand" ? 0f : 0.5f }; await Wait(c is "ski" or "board" ? 2f : 0.3f);
            if (c is "suit" or "jet" or "wing")
            {
                m.Body.position += Vector3.up * 160f; m.transform.position = m.Body.position; m.Body.linearVelocity = Quaternion.Euler(0f, m.Heading, 0f) * Vector3.forward * 30f; await Wait(0.1f);
                if (c != "wing") { keys.Override = new RiderInput { ToggleWingsuitPressed = true }; await Wait(0.02f); }
                keys.Override = new RiderInput { Sprint = c == "jet", Steer = 0.1f }; await Wait(1.2f);
            }
            var b = m.visual; aside = b.right * 2.6f; await Wait(0.25f);
            said += $"{c}: {there.Describe()} rocket={there.Last.Rocketing}/{m.Rocketing} suit={there.Last.Wingsuit}/{m.Wingsuit}\n";
            Time.timeScale = 0.0001f; await Task.Delay(40);
            var eye = new GameObject("Eye").AddComponent<Camera>(); eye.CopyFrom(Camera.main); eye.enabled = false; eye.fieldOfView = 34f; eye.nearClipPlane = 0.05f; eye.targetTexture = target;
            bool fly = c is "suit" or "jet"; var other = there.Figure ? there.Figure.transform.position : b.position + aside;
            var mid = (b.position + other) * 0.5f + Vector3.up * 0.9f; var from = fly ? -b.forward * 4.5f + Vector3.up * 4f : b.forward * -6f + Vector3.up * 1.2f;
            eye.transform.position = mid + from; eye.transform.rotation = Quaternion.LookRotation(-from); eye.Render();
            RenderTexture.active = target; sheet.ReadPixels(new Rect(0, 0, W, H), 0, (cases.Length - 1 - n) * H); RenderTexture.active = null; Object.Destroy(eye.gameObject); Time.timeScale = 1f;
        }
        sheet.Apply(); System.IO.File.WriteAllBytes(part[0], sheet.EncodeToPNG()); Object.Destroy(target); Object.Destroy(sheet); there.Destroy();
        keys.Override = null; palette.SetValue(look, set); look.SetStyle(mine, save: false);
        return said;
    }
}
