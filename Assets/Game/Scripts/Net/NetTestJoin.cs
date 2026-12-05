using System.Collections;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Test hook for a built game: started with "-mtnjoin CODE" it skips the start menu, joins
    /// that session, writes what it sees to the log and (with "-mtnshot FILE") saves a screenshot,
    /// then quits. Does nothing in a normal launch.
    /// </summary>
    public class NetTestJoin : MonoBehaviour
    {
        string code, shot;

        static string Argument(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var join = Argument("-mtnjoin");
            if (join == null) return;
            GameMenu.SkipStartMenu = true;
            Application.runInBackground = true;
            var go = new GameObject("Net Test Join");
            DontDestroyOnLoad(go);
            var test = go.AddComponent<NetTestJoin>();
            test.code = join;
            test.shot = Argument("-mtnshot");
        }

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(5f);
            var net = NetSession.Instance;
            net.Join(code);
            float until = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < until && !NetSession.Online) yield return null;
            Debug.Log($"[NetTest] state={net.State} status={net.Status}");
            for (int i = 0; i < 8 && NetSession.Online; i++)
            {
                yield return new WaitForSecondsRealtime(3f);
                Debug.Log($"[NetTest] players={net.Players} {net.Describe()}");
            }
            if (shot != null) { ScreenCapture.CaptureScreenshot(shot); yield return new WaitForSecondsRealtime(2f); }
            net.Leave();
            yield return new WaitForSecondsRealtime(2f);
            Application.Quit();
        }
    }
}
