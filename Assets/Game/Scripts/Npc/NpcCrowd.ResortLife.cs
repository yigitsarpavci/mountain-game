using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Minimal additive hooks on NpcCrowd so ResortLifeNpc can inspect shared scene references
    /// without altering NpcCrowd's builtFor map guard or core crowd simulation.
    /// </summary>
    public partial class NpcCrowd
    {
        /// <summary>Map this crowd was built for (mirrors the builtFor guard in NpcCrowd.cs).</summary>
        public MapDefinition BuiltForMap => builtFor;
    }
}
