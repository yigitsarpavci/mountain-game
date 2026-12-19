using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Places the rider can travel to: where the map starts, part way down and at the top of
    /// each run, the foot and the top of each lift, the village, the summits and named places.
    /// </summary>
    public static class Stations
    {
        public static int FirstLift => MountainShape.Pistes.Length + 1;
        public static int VillageIndex => FirstLift + MountainShape.Lifts.Length;
        /// <summary>The station on one of the map's further summits.</summary>
        public static int SummitIndex(int which) => VillageIndex + 1 + which;
        /// <summary>The top of each run, just below where it starts.</summary>
        public static int FirstPisteTop => VillageIndex + 1 + MountainShape.Map.Summits.Length;
        /// <summary>Beside each lift's top station, where riders step off.</summary>
        public static int FirstLiftTop => FirstPisteTop + MountainShape.Pistes.Length;
        /// <summary>Named places: the helipad, the heli-ski drop, sports grounds and the like.</summary>
        public static int FirstPlace => FirstLiftTop + MountainShape.Lifts.Length;
        public static int Count => FirstPlace + MountainShape.Map.Places.Length;

        public static int PisteTop(int piste) => FirstPisteTop + piste;
        public static int LiftTop(int lift) => FirstLiftTop + lift;
        public static int Place(int which) => FirstPlace + which;

        /// <summary>The station of a named place, or -1 if this map has none of that name.</summary>
        public static int PlaceNamed(string name)
        {
            var places = MountainShape.Map.Places;
            for (int i = 0; i < places.Length; i++)
                if (places[i].name == name) return FirstPlace + i;
            return -1;
        }

        const float TopStep = 18f;      // a little way down a run, clear of the crowd at its start

        static float MidPoint(int piste) => Mathf.Min(250f, MountainShape.Pistes[piste].Length * 0.4f);

        public static string Name(int index) =>
            index <= 0 ? SignTranslations.Localize(MountainShape.Map.SpawnName) :
            index < FirstLift ? SignTranslations.Localize(MountainShape.Pistes[index - 1].Name) :
            index < VillageIndex ? SignTranslations.Localize(MountainShape.Lifts[index - FirstLift].Name) :
            index == VillageIndex ? SignTranslations.Localize(MountainShape.Map.Sites[0].Name) :
            index < FirstPisteTop ? MountainShape.Map.Summits[index - VillageIndex - 1].name :
            index < FirstLiftTop ? SignTranslations.Localize(MountainShape.Pistes[index - FirstPisteTop].Name) + GameSettings.T(" (başlangıç)", " (start)") :
            index < FirstPlace ? SignTranslations.Localize(MountainShape.Lifts[index - FirstLiftTop].Name) + GameSettings.T(" (üst istasyon)", " (top station)") :
            SignTranslations.Localize(MountainShape.Map.Places[Mathf.Min(index, Count - 1) - FirstPlace].name);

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
            else if (index >= FirstPlace)
            {
                var place = map.Places[index - FirstPlace];
                point = MountainShape.OnSnow(place.at);
                heading = place.heading;
            }
            else if (index >= FirstLiftTop)
            {
                // Beside the top station, on the side riders step off, facing down the hill.
                int lift = index - FirstLiftTop;
                var direction = LiftLayout.Direction(lift);                // top toward bottom
                var side = Vector3.Cross(Vector3.up, direction);
                point = LiftLayout.TopStation(lift) + side * 8.5f - direction;
                point.y = MountainShape.Height(point.x, point.z);
                heading = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            }
            else if (index >= FirstPisteTop)
            {
                int piste = index - FirstPisteTop;
                float along = Mathf.Min(TopStep, MountainShape.Pistes[piste].Length * 0.1f);
                point = MountainShape.PistePoint(piste, along);
                heading = MountainShape.PisteHeading(piste, along);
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
