using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;

namespace Mountain.Tests
{
    /// <summary>A map whose mesh files went missing still opens, with helicopters, chairs and cabins silently invisible.</summary>
    public class SceneMeshTests
    {
        [Test]
        public void EveryMeshFileTheSavedMapUsesExists([Values("Zirve")] string map)
        {
            string path = $"Assets/Game/{map}.unity";
            if (!File.Exists(path)) Assert.Ignore("not built here");
            var line = new Regex(@"^\s*m_(?:Shared)?Mesh: \{fileID: -?\d+, guid: ([0-9a-f]{32})");
            var uses = new Dictionary<string, int>();
            foreach (var text in File.ReadLines(path))
            {
                if (!text.Contains("Mesh: {")) continue;
                var match = line.Match(text);
                if (!match.Success) continue;
                uses.TryGetValue(match.Groups[1].Value, out int n);
                uses[match.Groups[1].Value] = n + 1;
            }
            Assert.Greater(uses.Count, 5, "the map refers to its mesh files");
            foreach (var pair in uses)
            {
                var file = AssetDatabase.GUIDToAssetPath(pair.Key);
                Assert.IsTrue(file.StartsWith("Library/") || file.StartsWith("Resources/") || File.Exists(file),
                              $"{map}: {pair.Value} objects lost their mesh file {pair.Key} ({file})");
            }
        }
    }
}
