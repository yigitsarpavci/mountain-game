using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class CrowdTracksTests
    {
        [Test]
        public void LineIsUnbrokenAndJumpsStartANewOne()
        {
            var material = new Material(Shader.Find("Mountain/SnowTrack"));
            var tracks = new CrowdTracks("Test Tracks", material, 64);
            try
            {
                var line = new CrowdTracks.Line();
                for (int i = 0; i <= 30; i++) tracks.Add(ref line, new Vector3(Mathf.Sin(i * 0.3f), 0f, i * 0.6f), Vector3.up, 0.05f);
                Assert.AreEqual(30, tracks.Laid);
                tracks.Flush();
                var mesh = Object.FindObjectsByType<MeshFilter>().First(f => f.name == "Test Tracks").sharedMesh;
                var at = mesh.vertices;
                for (int piece = 1; piece < 30; piece++)
                {
                    Assert.AreEqual(at[piece * 4 - 2], at[piece * 4], "each piece begins on the edge the last ended on");
                    Assert.AreEqual(at[piece * 4 - 1], at[piece * 4 + 1]);
                }
                tracks.Add(ref line, new Vector3(50f, 0f, 50f), Vector3.up, 0.05f);
                Assert.AreEqual(30, tracks.Laid, "nothing is drawn across a jump");
                for (int i = 1; i <= 60; i++) tracks.Add(ref line, new Vector3(50f, 0f, 50f + i * 0.6f), Vector3.up, 0.05f);
                Assert.DoesNotThrow(tracks.Flush, "round the end of the buffer");
            }
            finally
            {
                foreach (var f in Object.FindObjectsByType<MeshFilter>().Where(f => f.name == "Test Tracks").ToArray())
                {
                    Object.DestroyImmediate(f.sharedMesh);
                    Object.DestroyImmediate(f.gameObject);
                }
                Object.DestroyImmediate(material);
            }
        }
    }
}
