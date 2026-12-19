using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    // People too far off for a live figure are drawn from a few fixed poses. Swapping those made limbs and whole bodies
    // jump, so the nearer of them get a mesh of their own whose vertices glide from pose to pose.
    public partial class NpcCrowd
    {
        /// <summary>Out to here (m) the fixed poses are blended; past it a body is a few pixels high.</summary>
        const float BlendWithin = 130f;
        const int MostBlends = 14;

        class Blend
        {
            public Mesh mesh;
            public NativeArray<float> shown;
            public Person person;
            public Mesh shape;      // whose triangles the mesh carries
            public int usedAt;
        }

        readonly List<Blend> blends = new();

        [BurstCompile]
        struct Glide : IJob
        {
            [ReadOnly] public NativeArray<float> a, b;
            public NativeArray<float> shown;
            public float mix, follow;

            public void Execute()
            {
                for (int i = 0; i < shown.Length; i++)
                {
                    float wanted = a[i] + (b[i] - a[i]) * mix;
                    shown[i] += (wanted - shown[i]) * follow;
                }
            }
        }

        /// <summary>Splits a place along a row of poses into the two either side of it and how far it is between them.</summary>
        public static void Between(float place, int count, bool loops, out int a, out int b, out float mix)
        {
            if (loops)
            {
                place = Mathf.Repeat(place, count);
                a = Mathf.Min((int)place, count - 1);
                b = (a + 1) % count;
            }
            else
            {
                place = Mathf.Clamp(place, 0f, count - 1);
                a = Mathf.Min((int)place, count - 1);
                b = Mathf.Min(a + 1, count - 1);
            }
            mix = Mathf.Clamp01(place - a);
        }

        /// <summary>Draws someone part way between two poses, gliding there from how they were last drawn.</summary>
        /// <returns>False when they are too far off, or have a live figure: wear a fixed pose instead.</returns>
        bool WearBetween(Person p, Look from, Look to, float mix, float quickness, float rangeSq, float dt)
        {
            if (p.live != null || rangeSq > BlendWithin * BlendWithin) return false;
            var a = from.mesh; var b = to.mesh;
            if (!a || !b || a.vertexCount != b.vertexCount || a.GetVertexBufferStride(0) != b.GetVertexBufferStride(0) || !a.isReadable || !b.isReadable)
                return false;
            var blend = BlendFor(p, a, out bool fresh);
            if (blend == null) return false;
            if (!fresh)
            {
                // Nobody sees the ones behind the eye; further off every second frame looks the same.
                if (!p.renderer.isVisible) return true;
                if (rangeSq > 22f * 22f)
                {
                    if (((Time.frameCount + p.seed) & 1) != 0) return true;
                    dt *= 2f;
                }
            }
            using (var dataA = Mesh.AcquireReadOnlyMeshData(a))
            using (var dataB = Mesh.AcquireReadOnlyMeshData(b))
            {
                new Glide
                {
                    a = dataA[0].GetVertexData<float>(0), b = dataB[0].GetVertexData<float>(0), shown = blend.shown,
                    mix = mix, follow = fresh ? 1f : 1f - Mathf.Exp(-quickness * dt)
                }.Run();
            }
            const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            blend.mesh.SetVertexBufferData(blend.shown, 0, 0, blend.shown.Length, 0, Quiet);
            if (p.filter.sharedMesh != blend.mesh) p.filter.sharedMesh = blend.mesh;
            if (fresh) p.renderer.sharedMaterials = from.materials;
            p.current = null;       // a fixed pose worn next must put its own mesh back
            return true;
        }

        Blend BlendFor(Person p, Mesh shape, out bool fresh)
        {
            fresh = false;
            Blend spare = null;
            foreach (var one in blends)
            {
                if (one.person == p)
                {
                    fresh = one.usedAt < Time.frameCount - 3 || one.shape != shape && !SameBody(one.shape, shape);
                    if (fresh) Fit(one, shape);
                    one.usedAt = Time.frameCount;
                    return one;
                }
                if (one.usedAt < Time.frameCount - 3) spare = one;
            }
            if (spare == null)
            {
                if (blends.Count >= MostBlends) return null;
                blends.Add(spare = new Blend());
            }
            spare.person = p;
            spare.usedAt = Time.frameCount;
            Fit(spare, shape);
            fresh = true;
            return spare;
        }

        // Poses of one wardrobe and sport differ in their vertices only.
        static bool SameBody(Mesh a, Mesh b) => a && b && a.vertexCount == b.vertexCount && a.subMeshCount == b.subMeshCount;

        static void Fit(Blend blend, Mesh shape)
        {
            if (blend.mesh) Destroy(blend.mesh);
            blend.mesh = Instantiate(shape);
            blend.mesh.name = "Bot between poses";
            blend.mesh.MarkDynamic();
            var bounds = shape.bounds;
            bounds.Expand(0.8f);        // room for any pose, so it never has to be measured again
            blend.mesh.bounds = bounds;
            blend.shape = shape;
            int floats = shape.vertexCount * shape.GetVertexBufferStride(0) / 4;
            if (blend.shown.IsCreated && blend.shown.Length == floats) return;
            if (blend.shown.IsCreated) blend.shown.Dispose();
            blend.shown = new NativeArray<float>(floats, Allocator.Persistent);
        }

        void DropBlends()
        {
            foreach (var one in blends)
            {
                if (one.shown.IsCreated) one.shown.Dispose();
                if (one.mesh) Destroy(one.mesh);
            }
            blends.Clear();
        }
    }
}
