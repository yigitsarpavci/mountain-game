using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The recorded sounds (public domain, see Audio/SOURCES.md), by name. Loops are cut to
    /// join up; strokes (steps, hooves, coins) come in numbered sets so no two in a row match.
    /// </summary>
    public static class SoundBank
    {
        static readonly Dictionary<string, AudioClip> clips = new();
        static readonly Dictionary<string, AudioClip[]> sets = new();

        public static AudioClip Get(string name)
        {
            if (clips.TryGetValue(name, out var clip)) return clip;     // a missing one is remembered too
            clip = Resources.Load<AudioClip>("Sounds/" + name);
            if (!clip) Debug.LogWarning("Missing sound: " + name);
            return clips[name] = clip;
        }

        /// <summary>All of name1, name2, ... that there are.</summary>
        public static AudioClip[] Set(string name)
        {
            if (sets.TryGetValue(name, out var set)) return set;
            var found = new List<AudioClip>();
            for (int i = 1; ; i++)
            {
                var clip = Resources.Load<AudioClip>("Sounds/" + name + i);
                if (!clip) break;
                found.Add(clip);
            }
            if (found.Count == 0) Debug.LogWarning("Missing sound set: " + name);
            return sets[name] = found.ToArray();
        }

        public static AudioClip Any(string name)
        {
            var set = Set(name);
            return set.Length == 0 ? null : set[Random.Range(0, set.Length)];
        }
    }
}
