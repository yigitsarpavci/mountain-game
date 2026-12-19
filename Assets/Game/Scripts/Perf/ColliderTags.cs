using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>Remembers which marker components sit above a collider, so ray hits that repeat every frame do not
    /// walk the hierarchy each time. Static scenery only changes with the scene, which clears the cache.</summary>
    public static class ColliderTags
    {
        [System.Flags]
        public enum Tag : byte { None = 0, Obstacle = 1, Barrier = 2, Blocker = 4, OwnBlocker = 8 }

        const int Limit = 4096;
        static readonly Dictionary<Collider, Tag> known = new Dictionary<Collider, Tag>(512);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            known.Clear();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnScene;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnScene;
        }

        static void OnScene(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => known.Clear();

        static Tag Read(Collider c)
        {
            var t = Tag.None;
            if (c.GetComponentInParent<Obstacle>()) t |= Tag.Obstacle;
            if (c.GetComponentInParent<Barrier>()) t |= Tag.Barrier;
            if (c.GetComponentInParent<CameraBlocker>()) t |= Tag.Blocker;
            if (c.GetComponent<CameraBlocker>()) t |= Tag.OwnBlocker;
            return t;
        }

        public static Tag Of(Collider c)
        {
            if (!c) return Tag.None;
            // Outside Play, tests add components to live objects: always look.
            if (!Application.isPlaying) return Read(c);
            if (known.TryGetValue(c, out var t)) return t;
            if (known.Count >= Limit) known.Clear();
            return known[c] = Read(c);
        }

        public static bool Has(Collider c, Tag any) => (Of(c) & any) != 0;
    }
}
