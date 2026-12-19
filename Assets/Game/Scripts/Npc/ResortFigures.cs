using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The people of the resort groups (boot stompers, ski patrol, ski school, snow sitters,
    /// photo stops) drawn with the same figures as NpcCrowd: a live Puppet (skinned body, posed
    /// by RiderPoser) when near, the frozen wardrobe mesh when further off, nothing past that.
    /// Live puppets are pooled and capped, and posed less often the further off they are.
    /// </summary>
    public class ResortFigures : MonoBehaviour
    {
        public const int MaxLive = 14;
        public const float ComeAlive = 42f, FadeBack = 50f, FineWithin = 13f;

        public enum Far { Stand, Sit, Plough, Ski, Walk }
        public enum Socket { Back, RightHand, LeftHand }

        static ResortFigures instance;
        static NpcCrowd crowd;

        readonly List<Puppet> spare = new();
        readonly Dictionary<Puppet, int> keys = new();
        int liveCount;

        static ResortFigures Pool
        {
            get
            {
                if (!instance) instance = new GameObject("Resort Figure Pool").AddComponent<ResortFigures>();
                return instance;
            }
        }

        public static NpcCrowd Crowd
        {
            get
            {
                if (!crowd) crowd = FindAnyObjectByType<NpcCrowd>();
                return crowd;
            }
        }

        /// <summary>Whether this scene has the figure pipeline (template, clothes and frozen wardrobes).</summary>
        public static bool Available => Crowd && Crowd.template && Crowd.jackets != null && Crowd.jackets.Length > 0
                                        && Crowd.wardrobes != null && Crowd.wardrobes.Length > 0;

        /// <summary>One person of a group. The root is what the group moves; scale it for a child.</summary>
        public class Figure
        {
            public Transform root;
            public readonly int colour;
            public Puppet puppet;
            public bool patrolPack;                 // wears a pack carrying the white rescue cross
            readonly List<(Transform thing, Socket socket)> extras = new();
            readonly MeshFilter filter;
            readonly MeshRenderer far;
            NpcCrowd.Look shown;
            float waited;
            int frame;

            public Figure(Transform root, int colour)
            {
                this.root = root;
                this.colour = colour;
                filter = root.gameObject.AddComponent<MeshFilter>();
                far = root.gameObject.AddComponent<MeshRenderer>();
                far.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                far.enabled = false;
            }

            /// <summary>A prop that rides on the puppet's back or right hand while it is live.</summary>
            public void AddExtra(Transform thing, Socket socket)
            {
                extras.Add((thing, socket));
                thing.SetParent(root, false);
                thing.gameObject.SetActive(false);
            }

            NpcCrowd.Look FarLook(Far kind, float walkPhase)
            {
                var c = Crowd;
                var w = c.wardrobes[Mathf.Abs(colour) % c.wardrobes.Length];
                switch (kind)
                {
                    case Far.Sit: return w.sit;
                    case Far.Plough: return w.plough;
                    case Far.Ski: return w.ski != null && w.ski.Length > 0 ? w.ski[w.ski.Length / 2] : w.stand;
                    case Far.Walk:
                        if (w.walk != null && w.walk.Length > 0)
                        {
                            int n = w.walk.Length;
                            return w.walk[Mathf.Clamp((int)(Mathf.Repeat(walkPhase, Mathf.PI * 2f) / (Mathf.PI * 2f) * n), 0, n - 1)];
                        }
                        return w.stand;
                    default: return w.stand;
                }
            }

            /// <summary>Drops the figure from view altogether (too far off).</summary>
            public void Hide()
            {
                if (puppet) Release();
                if (far.enabled) far.enabled = false;
            }

            /// <summary>
            /// Shows the figure as it should be for this range: live when near (posed anew, less often
            /// the further off), the frozen mesh while in view, nothing beyond seenSq. Zero allocation.
            /// </summary>
            public void Tick(float rangeSq, float seenSq, in PoseInput pose, MoveKind kind, float dt, Far farKind, float ease = 8f)
            {
                if (!Available || rangeSq > seenSq) { Hide(); return; }
                bool wantLive = rangeSq < (puppet ? FadeBack * FadeBack : ComeAlive * ComeAlive);
                if (wantLive && !puppet) Acquire();
                if (!wantLive && puppet) Release();

                if (puppet)
                {
                    waited += dt;
                    frame++;
                    int every = NpcCrowd.PoseEvery(Mathf.Sqrt(rangeSq), false);   // takes metres, not squared metres
                    if (frame % every == 0 || waited > 0.2f)
                    {
                        puppet.SetFine(rangeSq < FineWithin * FineWithin);
                        puppet.Pose(pose, kind, waited, ease);
                        waited = 0f;
                    }
                    return;
                }

                var look = FarLook(farKind, pose.WalkPhase);
                if (look == null || !look.mesh) { if (far.enabled) far.enabled = false; return; }
                if (!ReferenceEquals(look, shown))
                {
                    shown = look;
                    filter.sharedMesh = look.mesh;
                    far.sharedMaterials = look.materials;
                }
                if (!far.enabled) far.enabled = true;
            }

            void Acquire()
            {
                var pool = Pool;
                if (pool.liveCount >= MaxLive) return;
                var c = Crowd;
                int w = Mathf.Abs(colour);
                int cc = (w / 2) % c.jackets.Length;
                Puppet found = null;
                for (int i = pool.spare.Count - 1; i >= 0; i--)
                    if (pool.keys[pool.spare[i]] == w) { found = pool.spare[i]; pool.spare.RemoveAt(i); break; }
                if (!found && pool.spare.Count > 0)
                {
                    found = pool.spare[pool.spare.Count - 1];
                    pool.spare.RemoveAt(pool.spare.Count - 1);
                }
                if (!found) found = c.MakePuppet(pool.transform, colour);
                found.Dress(w % 2, c.jackets[cc], c.trousers[cc], c.trims[cc], patrolPack);
                pool.keys[found] = w;
                found.transform.SetParent(root, false);
                found.gameObject.SetActive(true);
                found.Snap();
                puppet = found;
                pool.liveCount++;
                waited = 0f;
                for (int i = 0; i < extras.Count; i++)
                {
                    var anchor = extras[i].socket == Socket.Back ? puppet.animator.backpack : extras[i].socket == Socket.LeftHand ? puppet.animator.gloveL : puppet.animator.gloveR;
                    if (!anchor) continue;
                    extras[i].thing.SetParent(anchor, false);
                    extras[i].thing.gameObject.SetActive(true);
                }
                if (far.enabled) far.enabled = false;
            }

            void Release()
            {
                var pool = Pool;
                for (int i = 0; i < extras.Count; i++)
                {
                    extras[i].thing.SetParent(root, false);
                    extras[i].thing.gameObject.SetActive(false);
                }
                puppet.transform.SetParent(pool.transform, false);
                puppet.gameObject.SetActive(false);
                pool.spare.Add(puppet);
                pool.liveCount--;
                puppet = null;
            }
        }

        /// <summary>A figure for a group, with its root under parent. colour: wardrobe index (figure = colour % 2, clothes = colour / 2).</summary>
        public static Figure Make(Transform parent, string name, int colour, float scale = 1f)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localScale = Vector3.one * scale;
            return new Figure(root, colour);
        }
    }
}
