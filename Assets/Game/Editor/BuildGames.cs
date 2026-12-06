using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Mountain.EditorTools
{
    public static class BuildGames
    {
        static readonly string[] Scenes = { "Assets/Game/Zirve.unity", "Assets/Game/Bansko.unity" };
        // itch.io refuses any file over 200 MB; both maps together make a 470 MB data file,
        // so the browser demo carries Bansko only (the in-game map switch hides itself).
        static readonly string[] WebScenes = { "Assets/Game/Bansko.unity" };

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
                // A quick rebuild straight after a web build left out the ambient occlusion
                // files: a black screen and one error every frame. So the cache is cleared.
                options = BuildOptions.CleanBuildCache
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
            // Brotli (.br) avoids Apple Safari bug #247421: itch.io serves .data.gz with
            // Content-Encoding: gzip + Content-Type: application/octet-stream, which Safari
            // refuses to decompress on fetch(). itch.io serves .br over HTTPS with
            // Content-Encoding: br, and Brotli also shrinks Web.data well under 200 MB.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            // The browser unpacks the files itself (itch.io labels .br/.gz files so it can). The
            // page's own unpacking loaded the game through a temporary "blob:" address, which
            // failed in Safari: "both async and sync fetching of the wasm failed".
            PlayerSettings.WebGL.decompressionFallback = false;
            // Safari can refuse a large block of memory up front, so it starts small and grows.
            // The code is compiled for speed rather than for a small download.
            PlayerSettings.WebGL.initialMemorySize = 32;
            PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSpeed);
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "RuntimeSpeed");
            var options = new BuildPlayerOptions
            {
                scenes = WebScenes,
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
        autoSyncPersistentDataPath: true,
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
            // While the game is still loading Unity does not ask errorHandler: it opens its dialog
            // straight away. So the empty browser message is also stopped before Unity hears it.
            // This listener has to be there before the loader adds its own.
            const string beforeLoader = "var script = document.createElement(\"script\");";
            if (!html.Contains(beforeLoader))
            {
                Debug.LogError($"[BuildWeb] {path} has changed: the early error filter was not applied.");
                return;
            }
            html = html.Replace(beforeLoader, @"window.addEventListener(""error"", function(event) {
        if (event.message !== ""Script error."" || event.filename || event.error) return;
        event.stopImmediatePropagation();
        console.warn('Ignored a ""Script error."" with no details (raised by the browser, not by the game).');
      }, true);

      " + beforeLoader);
            File.WriteAllText(path, html);
        }

        public static void RebuildAndBuildWeb()
        {
            PrototypeSceneBuilder.BuildAll();
            BuildWeb();
        }
    }
}
