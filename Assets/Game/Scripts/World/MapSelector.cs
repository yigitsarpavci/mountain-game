using UnityEngine;

namespace Mountain
{
    /// <summary>Tells the game which mountain this scene is, before anything else wakes up.</summary>
    [DefaultExecutionOrder(-1000)]
    public class MapSelector : MonoBehaviour
    {
        public MapId map;

        void Awake() => MountainShape.Use(map);
    }
}
