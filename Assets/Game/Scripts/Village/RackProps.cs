using UnityEngine;

namespace Mountain
{
    /// <summary>The modelled skis and snowboard (Tools/Blender/rack_parts.py) for the racks put up while the game runs. Filled by the map builder.</summary>
    public class RackProps : ScriptableObject
    {
        public Mesh skiPaint, skiDark, skiMark, boardPaint, boardDark, boardMark;

        public static RackProps Load()
        {
            var props = Resources.Load<RackProps>("Props/RackProps");
            return props ? props : CreateInstance<RackProps>();
        }
    }
}
