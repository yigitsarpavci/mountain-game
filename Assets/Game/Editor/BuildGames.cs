using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Mountain.EditorTools
{
    public static class BuildGames
    {
        static readonly string[] Scenes = { "Assets/Game/Zirve.unity", "Assets/Game/Bansko.unity" };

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
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[BuildMacOS] {report.summary.result} size={report.summary.totalSize / (1024f * 1024f):F1}MB time={report.summary.totalTime.TotalSeconds:F1}s errors={report.summary.totalErrors}");
        }

        [MenuItem("Mountain/Build Web")]
        public static void BuildWeb()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            Directory.CreateDirectory("Builds/Web");
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = "Builds/Web",
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[BuildWeb] {report.summary.result} size={report.summary.totalSize / (1024f * 1024f):F1}MB time={report.summary.totalTime.TotalSeconds:F1}s errors={report.summary.totalErrors}");
        }
        public static void RebuildAndBuildWeb()
        {
            PrototypeSceneBuilder.BuildAll();
            BuildWeb();
        }
    }
}
