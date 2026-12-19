using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Looks over the built scene once and notes everything other people must go round:
    /// whatever has a collider, and also the many things that are only a picture (lamp posts,
    /// benches, signs, rails, the net). The merging of pictures leaves each part's object and
    /// its size in place, so those can still be measured.
    /// </summary>
    public static class NpcSurvey
    {
        // The groups of the scene whose parts are measured even without a collider.
        static readonly string[] Groups =
        {
            "Village", "Old Village", "Casino Fixtures", "Signs", "Floodlights", "Park Rails", "Boundary", "Helipad", "Flags", "Piste Markers"
        };

        /// <summary>How much room the parked helicopter and its pad are given, m.</summary>
        const float HelipadRadius = 6.5f;
        /// <summary>A pine's low branches spread this far for each unit of its size, m.</summary>
        const float BranchSpread = 1f;

        public static ObstacleMap Gather()
        {
            var map = new ObstacleMap();
            int snow = LayerMask.NameToLayer(SnowSurface.LayerName);
            foreach (var collider in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
            {
                // Not the snow, not anything that moves, not places that only notice you.
                if (!collider.enabled || collider.isTrigger || collider.attachedRigidbody || collider.gameObject.layer == snow) continue;
                Add(map, collider);
            }
            foreach (var group in Groups)
            {
                var root = GameObject.Find(group);
                if (root) AddParts(map, root.transform);
            }
            foreach (var line in Object.FindObjectsByType<LiftLine>(FindObjectsInactive.Exclude))
            {
                var structure = line.transform.Find("Structure");
                if (structure) AddParts(map, structure);
            }
            map.Add(Footprint.Circle(MountainShape.Map.Helipad, HelipadRadius));
            return map;
        }

        static void Add(ObstacleMap map, Collider collider)
        {
            var t = collider.transform;
            if (collider is BoxCollider box)
            {
                var half = box.size * 0.5f;
                AddBox(map, t.TransformPoint(box.center), t.TransformVector(new Vector3(half.x, 0f, 0f)),
                       t.TransformVector(new Vector3(0f, half.y, 0f)), t.TransformVector(new Vector3(0f, 0f, half.z)));
                return;
            }
            var bounds = collider.bounds;
            var at = new Vector2(bounds.center.x, bounds.center.z);
            if (!Footprint.InTheWay(bounds.min.y, bounds.max.y, MountainShape.Height(at.x, at.y))) return;
            float radius = (bounds.extents.x + bounds.extents.z) * 0.5f;
            if (collider is CapsuleCollider trunk)
            {
                var scale = t.lossyScale;
                float size = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                radius = t.name == "Tree" ? BranchSpread * size : trunk.radius * size;
                at = new Vector2(t.position.x, t.position.z);
            }
            map.Add(Footprint.Circle(at, radius));
        }

        static void AddBox(ObstacleMap map, Vector3 centre, Vector3 a, Vector3 b, Vector3 c)
        {
            var footprint = Footprint.FromBox(centre, a, b, c, out float halfHeight);
            if (Footprint.InTheWay(centre.y - halfHeight, centre.y + halfHeight, MountainShape.Height(centre.x, centre.z)))
                map.Add(footprint);
        }

        /// <summary>Every plain shape under a group that has no collider of its own.</summary>
        static void AddParts(ObstacleMap map, Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(false))
            {
                string name = t.name;
                bool cube = name == "Cube", sphere = name == "Sphere", tall = name == "Cylinder" || name == "Capsule";
                if (!cube && !sphere && !tall || t.TryGetComponent<Collider>(out _)) continue;
                var a = t.TransformVector(new Vector3(0.5f, 0f, 0f));
                var b = t.TransformVector(new Vector3(0f, tall ? 1f : 0.5f, 0f));
                var c = t.TransformVector(new Vector3(0f, 0f, 0.5f));
                var centre = t.position;
                // An upright round thing is a circle, not the square round it.
                float wide = a.magnitude, deep = c.magnitude;
                if (!cube && Mathf.Abs(b.normalized.y) > 0.9f && Mathf.Abs(wide - deep) < 0.15f * Mathf.Max(wide, deep))
                {
                    float half = Mathf.Abs(a.y) + Mathf.Abs(b.y) + Mathf.Abs(c.y);
                    if (sphere) half = Mathf.Abs(b.y);
                    if (Footprint.InTheWay(centre.y - half, centre.y + half, MountainShape.Height(centre.x, centre.z)))
                        map.Add(Footprint.Circle(new Vector2(centre.x, centre.z), Mathf.Max(wide, deep)));
                    continue;
                }
                AddBox(map, centre, a, b, c);
            }
        }
    }
}
