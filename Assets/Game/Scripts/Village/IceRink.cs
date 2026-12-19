using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The village's skating rink made usable: ice to stand on over the painted sheet, the rule for who is on
    /// it, and a few villagers going round while somebody is near enough to see them.
    /// </summary>
    public class IceRink : MonoBehaviour
    {
        /// <summary>Half the ice, across and along, m (as VillageBuilder.SkatingRink lays it).</summary>
        public const float HalfWide = 5.5f, HalfLong = 9.5f, IceTop = 0.045f, Blade = 0.045f;

        static readonly List<IceRink> all = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Watch()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Loaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Loaded;
            Find();
        }

        static void Loaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => Find();

        /// <summary>Every rink the village builder has put in the scene.</summary>
        static void Find()
        {
            foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                var parent = renderer.transform.parent;
                if (parent && parent.name == "Skating Rink" && !parent.TryGetComponent<IceRink>(out _)) parent.gameObject.AddComponent<IceRink>();
            }
        }

        /// <summary>Whether a place is on the ice; margin widens (or, negative, narrows) it, m.</summary>
        public static bool At(Vector3 place, float margin = 0f)
        {
            foreach (var rink in all) if (rink && rink.Holds(place, margin)) return true;
            return false;
        }

        bool Holds(Vector3 place, float margin)
        {
            var p = transform.InverseTransformPoint(place);
            return Mathf.Abs(p.x) < HalfWide + margin && Mathf.Abs(p.z) < HalfLong + margin && p.y is > -0.6f and < 4f;
        }

        void Awake()
        {
            all.Add(this);
            // The painted ice has no collider: boots went through it to the snow below. This one lifts the
            // skater by the height of the blades, so that they stand on the ice and not in it.
            var ice = gameObject.AddComponent<BoxCollider>();
            ice.size = new Vector3(HalfWide * 2f, 0.1f, HalfLong * 2f);
            ice.center = new Vector3(0f, IceTop + Blade - 0.05f, 0f);
        }

        void OnDestroy()
        {
            all.Remove(this);
            foreach (var s in skaters) if (s.figure) Destroy(s.figure.gameObject);
        }

        // ---------- villagers on the ice ----------
        class Skater
        {
            public Puppet figure;
            public float at, speed, stroke, wide, aside;
        }

        const int Villagers = 3;
        const float SeenFrom = 70f;
        readonly List<Skater> skaters = new();
        NpcCrowd crowd;
        Transform viewer, rider;
        float lookAgain;

        /// <summary>A lap of the rink: a long oval, inset from the boards. Gives the place and the way along it.</summary>
        public static Vector2 Lap(float metres, float inset, out Vector2 way, out float turn)
        {
            float radius = Mathf.Max(0.8f, HalfWide - inset), straight = Mathf.Max(0f, (HalfLong - inset - radius) * 2f);
            float round = Mathf.PI * radius, length = 2f * (straight + round);
            float m = Mathf.Repeat(metres, length);
            float half = straight + round, sign = m < half ? 1f : -1f;
            if (m >= half) m -= half;
            Vector2 p;
            if (m < straight) { p = new Vector2(radius, -straight * 0.5f + m); way = new Vector2(0f, 1f); turn = 0f; }
            else
            {
                float a = (m - straight) / radius;
                p = new Vector2(Mathf.Cos(a) * radius, straight * 0.5f + Mathf.Sin(a) * radius);
                way = new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
                turn = -1f / radius;        // always to the left
            }
            p *= sign; way *= sign;
            return p;
        }

        void Update()
        {
            if (!viewer)
            {
                if (Time.unscaledTime < lookAgain) return;
                lookAgain = Time.unscaledTime + 0.5f;
                var cam = Camera.main;
                viewer = cam ? cam.transform : null;
                var motor = FindAnyObjectByType<RiderMotor>();
                rider = motor ? motor.transform : null;
                if (!viewer) return;
            }
            bool near = (viewer.position - transform.position).sqrMagnitude < SeenFrom * SeenFrom;
            if (near && skaters.Count < Villagers)
            {
                if (!crowd) crowd = FindAnyObjectByType<NpcCrowd>(FindObjectsInactive.Include);
                if (!crowd || !crowd.template) return;
                int i = skaters.Count;
                var one = new Skater { figure = crowd.MakePuppet(transform, 5 + i * 3), at = i * 14f, speed = 2.1f + i * 0.45f, wide = 1.5f + i * 1.1f };
                Skates.Put(one.figure.animator);
                skaters.Add(one);
            }
            float dt = Time.deltaTime;
            for (int i = 0; i < skaters.Count; i++)
            {
                var s = skaters[i];
                if (s.figure.gameObject.activeSelf != near) s.figure.gameObject.SetActive(near);
                if (!near) continue;
                // Pushes and glides by turns, so the pace breathes.
                float pace = s.speed * (1f + 0.12f * Mathf.Sin(Time.time * 0.9f + i * 2f));
                s.at += pace * dt;
                s.stroke = Mathf.Repeat(s.stroke + dt * 0.62f, 1f);
                var p = Lap(s.at, s.wide, out var way, out float turn);
                float wanted = 0f;
                if (rider)
                {
                    var other = transform.InverseTransformPoint(rider.position);
                    var gap = new Vector2(other.x, other.z) - p;
                    var right = new Vector2(way.y, -way.x);
                    float ahead = Vector2.Dot(gap, way), across = Vector2.Dot(gap, right);
                    if (ahead is > -1.5f and < 3.5f && Mathf.Abs(across) < 1.3f && Mathf.Abs(other.y) < 2f) wanted = across > 0f ? across - 1.3f : across + 1.3f;
                }
                s.aside = Mathf.MoveTowards(s.aside, wanted, (wanted != 0f ? 2.4f : 0.7f) * dt);
                p += new Vector2(way.y, -way.x) * s.aside;
                p = new Vector2(Mathf.Clamp(p.x, -HalfWide + 0.5f, HalfWide - 0.5f), Mathf.Clamp(p.y, -HalfLong + 0.5f, HalfLong - 0.5f));
                var t = s.figure.transform;
                t.localPosition = new Vector3(p.x, IceTop + Blade, p.y);
                t.localRotation = Quaternion.Slerp(t.localRotation, Quaternion.LookRotation(new Vector3(way.x, 0f, way.y)), 1f - Mathf.Exp(-9f * dt));
                float lean = SkatePhysics.Lean(pace, pace * turn * Mathf.Rad2Deg);
                var pose = new PoseInput { Skiing = true, Poleless = 1f, Push = turn == 0f ? 1f : 0.55f, PushPhase = s.stroke,
                                           Edge = lean / 34f, Lean = lean, Speed = 0.12f };
                s.figure.Pose(pose, MoveKind.Walk, dt, 7f);
            }
        }
    }

    /// <summary>A pair of blades under a figure's boots, put on and taken off.</summary>
    public static class Skates
    {
        static Mesh blade;
        static Material steel;

        public static void Put(RiderAnimator who)
        {
            if (!who) return;
            On(who.bootL, true);
            On(who.bootR, true);
        }

        public static void Show(RiderAnimator who, bool on)
        {
            if (!who) return;
            On(who.bootL, on);
            On(who.bootR, on);
        }

        static void On(Transform boot, bool on)
        {
            if (!boot) return;
            var has = boot.Find("Skate");
            if (!has)
            {
                if (!on) return;
                has = new GameObject("Skate").transform;
                has.SetParent(boot, false);
                has.gameObject.layer = boot.gameObject.layer;
                has.gameObject.AddComponent<MeshFilter>().sharedMesh = Blade();
                var drawn = has.gameObject.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = Steel();
                // The boots are drawn at more than one size, so the blade is sized in metres.
                var scale = boot.lossyScale;
                has.localScale = new Vector3(1f / Mathf.Max(0.01f, scale.x), 1f / Mathf.Max(0.01f, scale.y), 1f / Mathf.Max(0.01f, scale.z));
                has.localPosition = new Vector3(0f, Sole(boot), 0.02f / Mathf.Max(0.01f, scale.z));
            }
            if (has.gameObject.activeSelf != on) has.gameObject.SetActive(on);
        }

        /// <summary>The height of the sole in the boot's own space: the lowest of what is drawn there.</summary>
        static float Sole(Transform boot)
        {
            float low = 0f;
            bool any = false;
            foreach (var filter in boot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh || filter.name == "Skate") continue;
                var b = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    float y = boot.InverseTransformPoint(filter.transform.TransformPoint(corner)).y;
                    if (!any || y < low) { low = y; any = true; }
                }
            }
            return low;
        }

        static Material Steel()
        {
            if (steel) return steel;
            steel = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Skate Steel", color = new Color(0.78f, 0.81f, 0.85f) };
            steel.SetFloat("_Metallic", 0.85f);
            steel.SetFloat("_Smoothness", 0.8f);
            return steel;
        }

        /// <summary>A runner with a curled toe, and the two posts that hold it.</summary>
        static Mesh Blade()
        {
            if (blade) return blade;
            var outline = new List<Vector2[]>
            {
                new Vector2[] { new(-0.16f, -0.045f), new(0.145f, -0.045f), new(0.175f, -0.03f), new(0.18f, -0.012f), new(0.168f, -0.012f), new(0.15f, -0.026f), new(-0.16f, -0.028f) },
                new Vector2[] { new(-0.12f, -0.03f), new(-0.075f, -0.03f), new(-0.055f, 0.006f), new(-0.135f, 0.006f) },
                new Vector2[] { new(0.05f, -0.03f), new(0.095f, -0.03f), new(0.13f, 0.006f), new(0.025f, 0.006f) }
            };
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int part = 0; part < outline.Count; part++)
            {
                float half = part == 0 ? 0.0025f : 0.011f;
                var o = outline[part];
                foreach (int sign in new[] { -1, 1 })
                {
                    int at = verts.Count;
                    foreach (var p in o) verts.Add(new Vector3(half * sign, p.y, p.x));
                    for (int i = 1; i + 1 < o.Length; i++)
                    {
                        tris.Add(at);
                        tris.Add(at + (sign > 0 ? i + 1 : i));
                        tris.Add(at + (sign > 0 ? i : i + 1));
                        // Both ways round: the outline of the runner is not convex, and it is one thin sheet of steel.
                        tris.Add(at);
                        tris.Add(at + (sign > 0 ? i : i + 1));
                        tris.Add(at + (sign > 0 ? i + 1 : i));
                    }
                }
                for (int i = 0; i < o.Length; i++)
                {
                    var a = o[i]; var b = o[(i + 1) % o.Length];
                    int at = verts.Count;
                    verts.Add(new Vector3(-half, a.y, a.x)); verts.Add(new Vector3(half, a.y, a.x));
                    verts.Add(new Vector3(half, b.y, b.x)); verts.Add(new Vector3(-half, b.y, b.x));
                    tris.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3, at, at + 2, at + 1, at, at + 3, at + 2 });
                }
            }
            blade = new Mesh { name = "Skate Blade" };
            blade.SetVertices(verts);
            blade.SetTriangles(tris, 0);
            blade.RecalculateNormals();
            blade.RecalculateBounds();
            return blade;
        }
    }
}
