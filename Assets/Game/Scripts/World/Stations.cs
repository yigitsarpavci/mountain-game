using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Places the rider can travel to: where the map starts, part way down each run, the
    /// foot of each lift, and the village.
    /// </summary>
    public static class Stations
    {
        public static int FirstLift => MountainShape.Pistes.Length + 1;
        public static int VillageIndex => FirstLift + MountainShape.Lifts.Length;
        public static int Count => VillageIndex + 1 + MountainShape.Map.Summits.Length;
        /// <summary>The station on one of the map's further summits.</summary>
        public static int SummitIndex(int which) => VillageIndex + 1 + which;

        static float MidPoint(int piste) => Mathf.Min(250f, MountainShape.Pistes[piste].Length * 0.4f);

        public static string Name(int index) =>
            index <= 0 ? MountainShape.Map.SpawnName :
            index < FirstLift ? MountainShape.Pistes[index - 1].Name :
            index < VillageIndex ? MountainShape.Lifts[index - FirstLift].Name :
            index == VillageIndex ? "Çarşı" :
            MountainShape.Map.Summits[Mathf.Min(index, Count - 1) - VillageIndex - 1].name;

        static MapDefinition knownFor;
        static (Vector3 position, float heading)?[] known;

        /// <summary>Position on the snow and the heading to face.</summary>
        public static (Vector3 position, float heading) Get(int index)
        {
            var map = MountainShape.Map;
            if (knownFor != map)
            {
                knownFor = map;
                known = new (Vector3, float)?[Count];
            }
            index = Mathf.Clamp(index, 0, Count - 1);
            // A lift's gate means building its whole loop, and the map asks every frame.
            return known[index] ??= Find(map, index);
        }

        static (Vector3 position, float heading) Find(MapDefinition map, int index)
        {
            Vector3 point;
            float heading;
            if (index <= 0)
            {
                point = MountainShape.OnSnow(map.Spawn);
                heading = map.SpawnHeading;
            }
            else if (index < FirstLift)
            {
                point = MountainShape.PistePoint(index - 1, MidPoint(index - 1));
                heading = MountainShape.PisteHeading(index - 1, MidPoint(index - 1));
            }
            else if (index < VillageIndex)
            {
                var loop = new LiftLoop(index - FirstLift);
                var gate = LiftSystem.Gate(loop, false);
                var on = loop.Path.PointAt(loop.BoardUp);
                var outward = Vector3.ProjectOnPlane(gate - on, Vector3.up).normalized;
                point = gate + outward * 1.6f;
                point.y = MountainShape.Height(point.x, point.z);
                heading = Mathf.Atan2(-outward.x, -outward.z) * Mathf.Rad2Deg;
            }
            else if (index > VillageIndex)
            {
                var summit = map.Summits[index - VillageIndex - 1];
                point = MountainShape.OnSnow(summit.at);
                heading = summit.heading;
            }
            else
            {
                var facing = Quaternion.Euler(0f, map.VillageYaw, 0f) * Vector3.forward;
                point = MountainShape.OnSnow(map.Village - new Vector2(facing.x, facing.z) * 22f);
                heading = map.VillageYaw;
            }
            return (point + Vector3.up * 0.1f, heading);
        }
    }
}
