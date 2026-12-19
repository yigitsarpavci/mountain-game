using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Mountain.EditorTools
{
    public static class BuildGames
    {
        static readonly string[] Scenes = { "Assets/Game/Zirve.unity" };

        [MenuItem("Mountain/Build macOS")]
        public static void BuildMacOS()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneOSX)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX);
            Directory.CreateDirectory("Builds/macOS");
            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = "Builds/macOS/MountainGame.app",
                target = BuildTarget.StandaloneOSX,
                // A build from an old cache once left out the ambient occlusion files: a black
                // screen and one error every frame. So the cache is cleared.
                options = BuildOptions.CleanBuildCache
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[BuildMacOS] {report.summary.result} size={report.summary.totalSize / (1024f * 1024f):F1}MB time={report.summary.totalTime.TotalSeconds:F1}s errors={report.summary.totalErrors}");
        }
    }
}
