using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Builds Assets/Game/Audio/Main.mixer (groups Master/Music/SFX/Ambience/UI/Voice,
    /// snapshots Outdoor/Indoor/Gondola/Paused/DeepPowder with Lowpass Simple + Attenuation duck,
    /// exposed volume parameters for all 6 groups) and Assets/Game/Audio/Resources/AudioMixerConfig.asset.
    /// </summary>
    public static class MainMixerAssetBuilder
    {
        const BindingFlags AnyBinding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const string LowpassEffectName = "Lowpass Simple";

        [InitializeOnLoadMethod]
        static void AutoBuildIfIncomplete()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                if (IsComplete()) return;
                try { Debug.Log("[MainMixerAssetBuilder] auto: " + Build()); }
                catch (Exception e) { Debug.LogWarning("[MainMixerAssetBuilder] auto-build failed: " + e.Message); }
            };
        }

        static bool IsComplete()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioRouting.MixerAssetPath);
            if (!mixer || !AssetDatabase.LoadAssetAtPath<AudioMixerConfig>(AudioRouting.ConfigAssetPath)) return false;
            var so = new SerializedObject(mixer);
            var exposed = so.FindProperty("m_ExposedParameters");
            if (exposed == null || exposed.arraySize < AudioRouting.BusCount) return false;
            var snaps = so.FindProperty("m_Snapshots");
            if (snaps == null || snaps.arraySize < AudioRouting.SnapshotCount) return false;
            if (mixer.FindMatchingGroups("Voice").Length == 0) return false;
            // A snapshot saved with no values (an older build) means the ducks and lowpasses are missing.
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(AudioRouting.MixerAssetPath))
            {
                if (sub is not AudioMixerSnapshot) continue;
                var values = new SerializedObject(sub).FindProperty("m_FloatValues");
                if (values == null || values.arraySize == 0) return false;
            }
            return true;
        }

        [MenuItem("Tools/Mountain/Build Main AudioMixer")]
        public static void BuildMenu()
        {
            string summary = Build();
            Debug.Log("[MainMixerAssetBuilder] " + summary);
        }

        public static string Build()
        {
            EnsureFolder("Assets/Game/Audio");
            EnsureFolder("Assets/Game/Audio/Resources");

            var editorAsm = typeof(Editor).Assembly;
            var mixerCtrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerController")
                ?? throw new InvalidOperationException("AudioMixerController type not found.");
            var groupCtrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerGroupController")
                ?? throw new InvalidOperationException("AudioMixerGroupController type not found.");
            var effectCtrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerEffectController")
                ?? throw new InvalidOperationException("AudioMixerEffectController type not found.");
            var snapCtrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerSnapshotController")
                ?? throw new InvalidOperationException("AudioMixerSnapshotController type not found.");
            var exposedParamType = editorAsm.GetType("UnityEditor.Audio.ExposedAudioParameter")
                ?? throw new InvalidOperationException("ExposedAudioParameter type not found.");
            var effectDefsType = editorAsm.GetType("UnityEditor.Audio.MixerEffectDefinitions")
                ?? throw new InvalidOperationException("MixerEffectDefinitions type not found.");

            // Refresh built-in DSP effect definitions and find the exact cutoff parameter name on Lowpass Simple.
            effectDefsType.GetMethod("Refresh", AnyBinding)?.Invoke(null, null);
            string cutoffParamName = ResolveCutoffParamName(effectDefsType);

            // Recreate Main.mixer cleanly so there are never orphaned groups, effects, or snapshots.
            if (AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioRouting.MixerAssetPath) != null)
                AssetDatabase.DeleteAsset(AudioRouting.MixerAssetPath);

            var createMethod = mixerCtrlType.GetMethod("CreateMixerControllerAtPath", AnyBinding)
                ?? throw new InvalidOperationException("CreateMixerControllerAtPath not found.");
            var controller = createMethod.Invoke(null, new object[] { AudioRouting.MixerAssetPath })
                ?? throw new InvalidOperationException("Failed to create Main.mixer.");
            var mixerObj = (AudioMixer)controller;

            var masterGroup = mixerCtrlType.GetProperty("masterGroup", AnyBinding).GetValue(controller);
            var createNewGroup = mixerCtrlType.GetMethod("CreateNewGroup", AnyBinding);
            var addChildToParent = mixerCtrlType.GetMethod("AddChildToParent", AnyBinding);
            var addNewSubAsset = mixerCtrlType.GetMethod("AddNewSubAsset", AnyBinding);
            var insertEffect = groupCtrlType.GetMethod("InsertEffect", AnyBinding);
            var preallocEffect = effectCtrlType.GetMethod("PreallocateGUIDs", AnyBinding);
            var preallocGroup = groupCtrlType.GetMethod("PreallocateGUIDs", AnyBinding);
            var setVol = groupCtrlType.GetMethod("SetValueForVolume", AnyBinding);
            var getVolGuid = groupCtrlType.GetMethod("GetGUIDForVolume", AnyBinding);
            var setEffectParam = effectCtrlType.GetMethod("SetValueForParameter", AnyBinding);
            var effectCtor = effectCtrlType.GetConstructor(AnyBinding, null, new[] { typeof(string) }, null)
                ?? throw new InvalidOperationException("AudioMixerEffectController(string) ctor not found.");

            var groupObjs = new object[AudioRouting.BusCount];
            var lowpassObjs = new object[AudioRouting.BusCount];
            groupObjs[(int)AudioBus.Master] = masterGroup;

            // Create child groups directly under Master: Music, SFX, Ambience, UI, Voice.
            for (int i = 1; i < AudioRouting.BusCount; i++)
            {
                var bus = (AudioBus)i;
                var grp = createNewGroup.Invoke(controller, new object[] { AudioRouting.GroupName(bus), false });
                preallocGroup?.Invoke(grp, null);
                addChildToParent.Invoke(controller, new[] { grp, masterGroup });
                groupObjs[i] = grp;

                // Attach Lowpass Simple to world buses (Music, SFX, Ambience, Voice); keep UI & Master clean.
                if (bus != AudioBus.UI)
                {
                    var lp = effectCtor.Invoke(new object[] { LowpassEffectName });
                    preallocEffect?.Invoke(lp, null);
                    addNewSubAsset.Invoke(controller, new object[] { lp, false });
                    insertEffect.Invoke(grp, new object[] { lp, 0 });
                    lowpassObjs[i] = lp;
                }
            }

            // Build the 5 snapshots: Outdoor (default), Indoor, Gondola, Paused, DeepPowder.
            var snapshotsProp = mixerCtrlType.GetProperty("snapshots", AnyBinding);
            var targetSnapProp = mixerCtrlType.GetProperty("TargetSnapshot", AnyBinding);
            var startSnapProp = mixerCtrlType.GetProperty("startSnapshot", AnyBinding);
            var cloneSnapMethod = mixerCtrlType.GetMethod("CloneNewSnapshotFromTarget", AnyBinding);

            var snapObjs = new object[AudioRouting.SnapshotCount];
            var initialSnaps = (Array)snapshotsProp.GetValue(controller);
            var outdoorSnap = initialSnaps.GetValue(0);
            ((UnityEngine.Object)outdoorSnap).name = AudioRouting.SnapshotName(AudioSnapshotKind.Outdoor);
            snapObjs[(int)AudioSnapshotKind.Outdoor] = outdoorSnap;
            targetSnapProp.SetValue(controller, outdoorSnap);
            startSnapProp.SetValue(controller, outdoorSnap);

            for (int s = 1; s < AudioRouting.SnapshotCount; s++)
            {
                targetSnapProp.SetValue(controller, outdoorSnap);
                cloneSnapMethod.Invoke(controller, new object[] { false });
                var currentSnaps = (Array)snapshotsProp.GetValue(controller);
                var cloned = currentSnaps.GetValue(currentSnaps.Length - 1);
                ((UnityEngine.Object)cloned).name = AudioRouting.SnapshotName((AudioSnapshotKind)s);
                snapObjs[s] = cloned;
            }

            // Write snapshot ducking (Attenuation dB) and Lowpass Simple cutoff (Hz) from AudioRouting profiles.
            for (int s = 0; s < AudioRouting.SnapshotCount; s++)
            {
                var kind = (AudioSnapshotKind)s;
                var profile = AudioRouting.ProfileFor(kind);
                var snap = snapObjs[s];
                targetSnapProp.SetValue(controller, snap);

                for (int b = 0; b < AudioRouting.BusCount; b++)
                {
                    var bus = (AudioBus)b;
                    setVol.Invoke(groupObjs[b], new object[] { controller, snap, profile.DuckDb(bus) });
                    if (lowpassObjs[b] != null)
                        setEffectParam.Invoke(lowpassObjs[b], new object[] { controller, snap, cutoffParamName, profile.CutoffHz(bus) });
                }
            }

            // Return active editing/start snapshot to Outdoor.
            targetSnapProp.SetValue(controller, outdoorSnap);
            startSnapProp.SetValue(controller, outdoorSnap);

            // Expose all 6 group Attenuation volumes for settings sliders.
            var exposedArray = Array.CreateInstance(exposedParamType, AudioRouting.BusCount);
            var guidField = exposedParamType.GetField("guid", AnyBinding);
            var nameField = exposedParamType.GetField("name", AnyBinding);

            for (int b = 0; b < AudioRouting.BusCount; b++)
            {
                var bus = (AudioBus)b;
                var guid = getVolGuid.Invoke(groupObjs[b], null);
                var entry = Activator.CreateInstance(exposedParamType);
                guidField.SetValue(entry, guid);
                nameField.SetValue(entry, AudioRouting.VolumeParam(bus));
                exposedArray.SetValue(entry, b);
            }

            mixerCtrlType.GetProperty("exposedParameters", AnyBinding).SetValue(controller, exposedArray);
            mixerCtrlType.GetMethod("OnChangedExposedParameter", AnyBinding)?.Invoke(controller, null);
            mixerCtrlType.GetMethod("OnSubAssetChanged", AnyBinding)?.Invoke(controller, null);
            mixerCtrlType.GetMethod("SanitizeGroupViews", AnyBinding)?.Invoke(controller, null);

            // Snapshot values live on the snapshot sub-assets: without marking them dirty every
            // snapshot was saved with no values (m_FloatValues: {}), so all of them sounded the same.
            foreach (var s in snapObjs) if (s is UnityEngine.Object so) EditorUtility.SetDirty(so);
            foreach (var g in groupObjs) if (g is UnityEngine.Object go) EditorUtility.SetDirty(go);
            foreach (var l in lowpassObjs) if (l is UnityEngine.Object lo) EditorUtility.SetDirty(lo);
            EditorUtility.SetDirty(mixerObj);

            // Create or update Assets/Game/Audio/Resources/AudioMixerConfig.asset pointing to Main.mixer.
            var config = AssetDatabase.LoadAssetAtPath<AudioMixerConfig>(AudioRouting.ConfigAssetPath);
            if (!config)
            {
                config = ScriptableObject.CreateInstance<AudioMixerConfig>();
                config.mainMixer = mixerObj;
                AssetDatabase.CreateAsset(config, AudioRouting.ConfigAssetPath);
            }
            else
            {
                config.mainMixer = mixerObj;
                EditorUtility.SetDirty(config);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            AudioRouting.Reload();

            return $"Created {AudioRouting.MixerAssetPath} (cutoffParam='{cutoffParamName}', groups={AudioRouting.BusCount}, snapshots={AudioRouting.SnapshotCount}, exposed={AudioRouting.BusCount}) and {AudioRouting.ConfigAssetPath}";
        }

        static string ResolveCutoffParamName(Type effectDefsType)
        {
            var getParams = effectDefsType.GetMethod("GetEffectParameters", AnyBinding);
            if (getParams != null)
            {
                var arr = getParams.Invoke(null, new object[] { LowpassEffectName }) as Array;
                if (arr != null)
                {
                    string fallback = null;
                    foreach (var p in arr)
                    {
                        var name = p.GetType().GetField("name", AnyBinding)?.GetValue(p) as string;
                        if (string.IsNullOrEmpty(name)) continue;
                        if (string.Equals(name, "Cutoff freq", StringComparison.OrdinalIgnoreCase))
                            return name;
                        if (fallback == null && name.IndexOf("cutoff", StringComparison.OrdinalIgnoreCase) >= 0)
                            fallback = name;
                    }
                    if (fallback != null) return fallback;
                }
            }
            return "Cutoff freq";
        }

        static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder)?.Replace('\\', '/');
            string leaf = Path.GetFileName(assetFolder);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
