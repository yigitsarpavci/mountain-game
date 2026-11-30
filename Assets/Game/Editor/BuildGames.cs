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
            // Growing the web player's memory copies all of it and stalls the game, so it starts
            // with enough. The code is compiled for speed rather than for a small download.
            PlayerSettings.WebGL.initialMemorySize = 512;
            PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSpeed);
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "RuntimeSpeed");
            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = "Builds/Web",
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded) TuneWebPage("Builds/Web/index.html");
            Debug.Log($"[BuildWeb] {report.summary.result} size={report.summary.totalSize / (1024f * 1024f):F1}MB time={report.summary.totalTime.TotalSeconds:F1}s errors={report.summary.totalErrors}");
        }
        /// <summary>
        /// Two changes to the page Unity writes. A "Script error." with no details comes from the
        /// browser (usually inside a frame, as on itch.io), not from the game, and no longer opens
        /// a dialog; every other error still does. And on high-density screens the game is drawn at
        /// no more than 1.25 pixels per point: drawing all of a Retina screen's pixels (four times
        /// as many) was most of the web version's load.
        /// </summary>
        static void TuneWebPage(string path)
        {
            const string anchor = "showBanner: unityShowBanner,";
            const string added = anchor + @"
        devicePixelRatio: Math.min(window.devicePixelRatio || 1, 1.25),
        errorHandler: function(message) {
          if (String(message).trim() !== ""Script error."") return false;
          console.warn('Ignored a ""Script error."" with no details (raised by the browser, not by the game).');
          return true;
        },";
            var html = File.ReadAllText(path);
            if (!html.Contains(anchor))
            {
                Debug.LogError($"[BuildWeb] {path} has changed: the page tuning was not applied.");
                return;
            }
            html = html.Replace(anchor, added);
            // The browser version is a demo: say so under the game, and where the full one is.
            const string footer = "<div id=\"unity-warning\">";
            html = html.Replace(footer, "<p style=\"max-width:960px;margin:6px 0;font:13px/1.4 sans-serif;color:#555\">"
                + "Browser demo with lighter graphics. For the full game, download the computer version from "
                + "<a href=\"https://github.com/yigitsarpavci/mountain-game/releases/latest\" target=\"_blank\" rel=\"noopener\">GitHub Releases</a>.</p>\n      " + footer);
            File.WriteAllText(path, html);
        }

        public static void RebuildAndBuildWeb()
        {
            PrototypeSceneBuilder.BuildAll();
            BuildWeb();
        }
    }
}
