// Tries the skinned body on the player in the open scene (not saved):
//   unity command script run --file Tools/PlayTests/SkinTry.cs --entry SkinTry.Player
using System.Collections.Generic;
using Mountain;
using Mountain.EditorTools;
using UnityEditor;
using UnityEngine;

public static class SkinTry
{
    public static string Player()
    {
        var motor = Object.FindAnyObjectByType<RiderMotor>();
        var animator = motor.GetComponentInChildren<RiderAnimator>(true);
        var look = motor.GetComponentInChildren<RiderLook>(true);
        string folder = "Assets/Game/Generated/Zirve";
        Material Mat(string name, Color c, float smooth)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth);
            return m;
        }
        SkinDresser.Forget();
        for (int i = animator.body.childCount - 1; i >= 0; i--)
            if (animator.body.GetChild(i).name.StartsWith("Skin ")) Object.DestroyImmediate(animator.body.GetChild(i).gameObject);
        animator.skins = null;
        var o = look.outfits;
        var gear = Mat("Dark", new Color(0.06f, 0.065f, 0.08f), 0.4f);
        var male = SkinDresser.Dress(folder, animator.body, animator, false, o[0].jacket, o[0].pants, o[0].accent, gear, Mat, true);
        var female = SkinDresser.Dress(folder, animator.body, animator, true, o[1].jacket, o[1].pants, o[1].accent, gear, Mat, true);
        foreach (var r in male.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh.subMeshCount >= 4) o[0].skin = r;
        foreach (var r in female.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh.subMeshCount >= 4) o[1].skin = r;
        female.gameObject.SetActive(false);
        var faceSkin = new HashSet<Material>();
        foreach (var r in animator.head.GetComponentsInChildren<MeshRenderer>(true))
        {
            var n = r.sharedMaterial ? r.sharedMaterial.name : "";
            if (n.StartsWith("Skin") || n.StartsWith("Eye") || n.StartsWith("Iris") || n.StartsWith("Lips")) faceSkin.Add(r.sharedMaterial);
        }
        SkinDresser.HideOldBody(animator, faceSkin);
        return SkinDresser.DressLog + $" ok male bones={male.bones.Length} missing={System.Array.FindAll(male.bones, b => !b).Length} faceMats={faceSkin.Count} body={animator.body.name}";
    }
}

public static class SkinShot
{
    /// <summary>Renders the player's skinned body as it stands in the open scene (edit mode, bind pose).</summary>
    public static string Bind(string file)
    {
        var motor = Object.FindAnyObjectByType<RiderMotor>();
        var skin = motor.GetComponentInChildren<SkinBody>(false);
        var t = skin.transform;
        var was = t.position;
        t.position = was + Vector3.up * 30f;        // clear of anything around it
        var go = new GameObject("Shot Camera");
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = 30f;
        var front = t.forward;
        go.transform.position = t.position + front * 2.6f + Vector3.up * 1.0f + t.right * 0.8f;
        go.transform.rotation = Quaternion.LookRotation(t.position + Vector3.up * 0.95f - go.transform.position);
        var rt = new RenderTexture(800, 1000, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(800, 1000, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 800, 1000), 0, 0);
        System.IO.File.WriteAllBytes(file, tex.EncodeToPNG());
        RenderTexture.active = null;
        Object.DestroyImmediate(go); Object.DestroyImmediate(rt);
        t.position = was;
        return "saved " + skin.name;
    }
}
