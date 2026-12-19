// Close pictures of the rider frozen in a carve: shoulders, boots, head and hands, from several sides (needs Play).
//   Close.Sheet "out.png;steer;throttle;Jacket|Hoodie|TallTee;Regular|Baggy|Oversized;helmet|beanie|none"
using System.Threading.Tasks; using Mountain; using UnityEngine;
public static class Close
{
    public static async Task<string> Sheet(string what)
    {
        var a = what.Split(';'); var m = Object.FindAnyObjectByType<RiderMotor>(); var keys = m.GetComponent<KeyboardInputReader>(); var look = m.GetComponent<RiderLook>(); var mine = look.Style;
        async Task Wait(float s) { float end = Time.time + s; while (Time.time < end) await Task.Delay(4); }
        Time.timeScale = 1f; var s = mine;
        s.Top = (TopStyle)System.Enum.Parse(typeof(TopStyle), a[3]); s.JacketFit = s.PantsFit = (ClothingFit)System.Enum.Parse(typeof(ClothingFit), a[4]); s.NeckGaiter = true; s.Backpack = false;
        s.Headwear = a[5] == "helmet" ? HeadwearStyle.Helmet : a[5] == "beanie" ? HeadwearStyle.Beanie : HeadwearStyle.None; look.SetStyle(s, false);
        m.TravelTo(1); await Wait(0.6f);
        for (int go = 0; go < 4 && m.Kind != MoveKind.Ski; go++) { keys.Override = new RiderInput { ToggleSkiPressed = true }; await Task.Yield(); await Wait(0.06f); keys.Override = new RiderInput(); await Wait(0.5f); }
        var run = MountainShape.Pistes[0]; var at = NpcSpacing.OnRun(run, 120f, 0f); var down = NpcSpacing.Downhill(run, 120f);
        m.PlaceOnSnow(SnowSurface.OnSnow(at), Mathf.Atan2(down.x, down.y) * Mathf.Rad2Deg); await Wait(0.1f);
        m.Body.linearVelocity = Vector3.ProjectOnPlane(new Vector3(down.x, 0f, down.y), MountainShape.Normal(at.x, at.y)).normalized * 13f;
        var c = System.Globalization.CultureInfo.InvariantCulture;
        keys.Override = new RiderInput { Steer = float.Parse(a[1], c), Throttle = float.Parse(a[2], c) }; await Wait(0.75f);
        Time.timeScale = 0.0001f; await Task.Delay(80);
        var skin = m.GetComponentInChildren<SkinBody>(); Vector3 B(SkinBody.Bone b) => skin.bones[(int)b].position;
        var f = m.visual.forward; var r = m.visual.right; var up = Vector3.up; const int W = 640, H = 640;
        var spots = new (Vector3 at, Vector3 from, float d)[] {
            (B(SkinBody.Bone.UpperArmL), -r + up * .2f, 1.15f), (B(SkinBody.Bone.UpperArmR), r + up * .2f, 1.15f), (B(SkinBody.Bone.Spine3), f + up * .1f, 1.5f), (B(SkinBody.Bone.Spine3), -f + up * .5f, 1.5f),
            (B(SkinBody.Bone.FootL), -r + up * .15f, 0.95f), (B(SkinBody.Bone.FootR), -f + up * .25f, 0.95f), (B(SkinBody.Bone.Neck), f + r * .5f, 0.8f), (B(SkinBody.Bone.Head) + up * .08f, -f + r * .35f, 0.8f) };
        var eye = new GameObject("Close Eye").AddComponent<Camera>(); eye.CopyFrom(Camera.main); eye.enabled = false; eye.fieldOfView = 36f; eye.nearClipPlane = 0.03f;
        var t = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; eye.targetTexture = t; var sheet = new Texture2D(W * 4, H * 2, TextureFormat.RGB24, false);
        for (int i = 0; i < spots.Length; i++) { eye.transform.position = spots[i].at + spots[i].from.normalized * spots[i].d; eye.transform.LookAt(spots[i].at); eye.Render(); RenderTexture.active = t; sheet.ReadPixels(new Rect(0, 0, W, H), i % 4 * W, (1 - i / 4) * H); }
        sheet.Apply(); System.IO.File.WriteAllBytes(a[0], sheet.EncodeToPNG()); RenderTexture.active = null; Object.Destroy(eye.gameObject); Object.Destroy(t); Object.Destroy(sheet);
        Time.timeScale = 1f; keys.Override = null; look.SetStyle(mine, false);
        return $"edge {m.Edge:0.00} speed {m.Body.linearVelocity.magnitude:0}";
    }
}
