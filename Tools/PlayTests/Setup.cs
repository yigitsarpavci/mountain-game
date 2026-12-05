// One-off project setup steps, run in the Editor (not in Play):
//   unity command script run --file Tools/PlayTests/Setup.cs --entry Setup.SunShafts
using Mountain;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class Setup
{
    /// <summary>Adds the sun shafts to the desktop renderer only (the web build uses the Mobile one).</summary>
    public static string SunShafts()
    {
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        if (!data) return "no PC renderer";
        foreach (var f in data.rendererFeatures)
            if (f is SunShaftsFeature existing)
            {
                existing.settings.shader = Shader.Find("Hidden/Mountain/SunShafts");
                existing.Create();
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
                return "already there; shader=" + (existing.settings.shader ? "ok" : "missing");
            }
        var feature = ScriptableObject.CreateInstance<SunShaftsFeature>();
        feature.name = "Sun Shafts";
        feature.settings.shader = Shader.Find("Hidden/Mountain/SunShafts");
        AssetDatabase.AddObjectToAsset(feature, data);
        data.rendererFeatures.Add(feature);
        var so = new SerializedObject(data);
        var map = so.FindProperty("m_RendererFeatureMap");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
        so.ApplyModifiedProperties();
        feature.Create();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return "added; shader=" + (feature.settings.shader ? "ok" : "missing");
    }
}
