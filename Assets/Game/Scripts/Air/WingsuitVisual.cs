using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The wingsuit's wings: one from each sleeve down the flank to the thigh, and one between the legs. Each is two skins
    /// of cloth over ribs, blown up by the air into cells as a real suit's are, hung every frame on the bones of the body
    /// that is drawn, and made of the same cloth, colours and print as the jacket worn.
    /// </summary>
    [DefaultExecutionOrder(400)]        // after the figure has been posed
    public class WingsuitVisual : MonoBehaviour
    {
        public RiderMotor motor;
        public Material cloth;
        /// <summary>For another player's figure, which has no motor: whether their suit is spread.</summary>
        public bool remoteOpen;
        /// <summary>And whether their rocket motor burns.</summary>
        public bool remoteRocket;

        // Points along the span and the chord of one skin; a rib falls on every sixth point of the span.
        const int ArmSpan = 37, LegSpan = 25, Chord = 17;
        const float ArmCells = 6f, LegCells = 4f;

        JetVisual jets;
        RiderLook look;
        bool suited;
        RiderAnimator animator;
        SkinBody[] skins;
        Mesh mesh;
        MeshRenderer view;
        Material sewn;
        Material wornFrom;
        float open;
        Vector3[] vertices;
        Vector2[] uv;
        Vector4[] folds, place;

        static int Points => (ArmSpan * 2 + LegSpan) * Chord * 2;

        void Start()
        {
            animator = GetComponentInChildren<RiderAnimator>();
            vertices = new Vector3[Points];
            uv = new Vector2[Points];
            folds = new Vector4[Points];
            place = new Vector4[Points];
            var triangles = new int[((ArmSpan - 1) * 2 + LegSpan - 1) * (Chord - 1) * 2 * 6];
            int v = 0, t = 0;
            for (int wing = 0; wing < 3; wing++)
            {
                int span = wing < 2 ? ArmSpan : LegSpan;
                for (int skin = 0; skin < 2; skin++)
                {
                    bool flip = (skin == 1) != (wing == 1);
                    for (int i = 0; i + 1 < span; i++)
                        for (int k = 0; k + 1 < Chord; k++)
                        {
                            int a = v + i * Chord + k, b = a + Chord;
                            triangles[t++] = a; triangles[t++] = flip ? b : a + 1; triangles[t++] = flip ? a + 1 : b;
                            triangles[t++] = b; triangles[t++] = flip ? b + 1 : a + 1; triangles[t++] = flip ? a + 1 : b + 1;
                        }
                    for (int i = 0; i < span; i++)
                        for (int k = 0; k < Chord; k++, v++)
                        {
                            float u = i / (span - 1f), c = Chordwise(k);
                            // Which wing cloth this is, for ClothPanels.hlsl: along the span in ribs, along the chord, 2 = an arm wing, 3 = the legs'.
                            place[v] = new Vector4(u * (wing < 2 ? ArmCells : LegCells), c, u, wing < 2 ? 2f : 3f);
                            var flat = new Vector2(u * (wing < 2 ? 0.62f : 0.5f) + wing * 0.7f, c * 0.85f);
                            uv[v] = flat * 0.5f;
                            folds[v] = new Vector4(1f, 0f, flat.x, flat.y);
                        }
                }
            }
            mesh = new Mesh { name = "Wingsuit" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.SetUVs(3, folds);
            mesh.SetUVs(5, place);
            mesh.triangles = triangles;
            var go = new GameObject("Wingsuit Cloth");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = cloth;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            view.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            view.enabled = false;
        }

        void OnDisable()
        {
            if (view) view.enabled = false;
            jets?.Hide();
            suited = false;
            if (look) look.Suited = false;
            open = 0f;
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (sewn) Destroy(sewn);
            jets?.Destroy();
            if (view) Destroy(view.gameObject);
        }

        /// <summary>Cut from the jacket being worn, so the suit always goes with the clothes.</summary>
        void Tailor(SkinBody skin)
        {
            Material coat = null;
            if (skin)
                foreach (var r in skin.GetComponentsInChildren<SkinnedMeshRenderer>())
                    if (r.name == "Top" && r.sharedMaterial) { coat = r.sharedMaterial; break; }
            if (!coat || !coat.HasProperty("_ClothCut")) { view.sharedMaterial = cloth; return; }
            if (!sewn || sewn.shader != coat.shader) { if (sewn) Destroy(sewn); sewn = new Material(coat) { name = "Wingsuit Runtime" }; }
            else sewn.CopyPropertiesFromMaterial(coat);
            var cut = coat.GetVector("_ClothCut");
            Color first = coat.GetColor("_BaseColor"), second = coat.GetColor("_ClothB");
            // One-colour jackets get a darker frame, so that ribs and edges still read.
            if (Mathf.Abs(first.r - second.r) + Mathf.Abs(first.g - second.g) + Mathf.Abs(first.b - second.b) < 0.15f && cut.w < 0.5f) second = first * 0.45f;
            FabricPrints.Piece(sewn, 8, FabricPrints.Kind.Shell, second, coat.GetColor("_ClothC"), cut.w > 0.5f);
            view.sharedMaterial = sewn;
            jets.Paint(second, coat.GetColor("_ClothC"));
        }

        /// <summary>In flight the clothes are the suit's: cut close, in the same colours, with the rig's harness in place of a backpack's.</summary>
        void Suit(bool on)
        {
            if (suited == on) return;
            suited = on;
            if (!look) look = GetComponentInChildren<RiderLook>();
            if (!look) return;
            look.Suited = on;
            look.Wear(look.Current);
        }

        SkinBody Worn()
        {
            skins ??= animator.GetComponentsInChildren<SkinBody>(true);
            foreach (var s in skins) if (s && s.gameObject.activeInHierarchy && s.bones != null && s.bones.Length > (int)SkinBody.Bone.FootR) return s;
            return null;
        }

        void LateUpdate()
        {
            if (!view) return;
            // Nothing to stretch it on: hidden, not left hanging where it last was.
            if (!animator || !animator.body) { view.enabled = false; jets?.Hide(); Suit(false); open = 0f; return; }
            bool spread = motor ? motor.Wingsuit && !motor.Grounded : remoteOpen;
            bool was = view.enabled;
            open = Mathf.MoveTowards(open, spread ? 1f : 0f, Time.deltaTime * 2.5f);
            view.enabled = open > 0.01f;
            if (!view.enabled) { jets?.Hide(); Suit(false); return; }
            SkinBody skin;
            jets ??= new JetVisual();
            if (!was) { Suit(true); Tailor(Worn()); }
            skin = Worn();

            var body = animator.body;
            var p = animator.Drawn;
            Vector3 At(SkinBody.Bone bone, Vector3 posed) => skin && skin.bones[(int)bone] ? skin.bones[(int)bone].position : body.TransformPoint(posed);
            float size = body.lossyScale.y;
            Vector3 up = -body.forward, out_ = body.right, down = -body.up;        // up: the side of the back
            float wind = motor ? Mathf.Clamp01(motor.Body.linearVelocity.magnitude / 40f) : 0.8f;
            float full = Mathf.SmoothStep(0f, 1f, open);
            Vector3 hipL = At(SkinBody.Bone.ThighL, p.HipL), hipR = At(SkinBody.Bone.ThighR, p.HipR);
            Vector3 kneeL = At(SkinBody.Bone.CalfL, p.KneeL), kneeR = At(SkinBody.Bone.CalfR, p.KneeR);
            Vector3 footL = At(SkinBody.Bone.FootL, p.FootL), footR = At(SkinBody.Bone.FootR, p.FootR);
            // Bones are named by the body's own left and right; which is which on screen does not matter here.
            float sideL = Mathf.Sign(Vector3.Dot(hipL - hipR, out_));
            int v = 0;
            ArmWing(ref v, At(SkinBody.Bone.UpperArmL, p.ShoulderL), At(SkinBody.Bone.LowerArmL, p.ElbowL), At(SkinBody.Bone.HandL, p.HandL), hipL, kneeL, out_ * sideL, up, down, size, full, wind, 0f);
            ArmWing(ref v, At(SkinBody.Bone.UpperArmR, p.ShoulderR), At(SkinBody.Bone.LowerArmR, p.ElbowR), At(SkinBody.Bone.HandR, p.HandR), hipR, kneeR, -out_ * sideL, up, down, size, full, wind, 2.1f);
            LegWing(ref v, hipL, kneeL, footL, hipR, kneeR, footR, up, down, size, full, wind);
            // The cloth is kept in the body's own space and travels with it: the picture's smoothing then knows how it moves.
            view.transform.SetPositionAndRotation(body.position, body.rotation);
            var into = view.transform.worldToLocalMatrix;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = into.MultiplyPoint3x4(vertices[i]);
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (animator.backpack) jets.Place(animator.backpack, motor && FollowCamera.InFirstPerson);
            jets.Burn(motor ? motor.Rocketing : remoteRocket, Time.deltaTime);
        }

        /// <summary>How thick the wing is along its chord: round at the front, thin at the back.</summary>
        static float Section(float c)
        {
            float nose = 1f - Mathf.Clamp01(c / 0.30f);
            return Mathf.Sqrt(Mathf.Max(0f, 1f - nose * nose)) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Max(0f, c - 0.30f) / 0.70f), 0.75f);
        }

        /// <summary>Points crowd toward the nose, where the curve is tightest.</summary>
        static float Chordwise(int k) => Mathf.Pow(k / (Chord - 1f), 1.5f);

        /// <summary>0 on a rib, 1 in the middle of a cell.</summary>
        static float Cell(float u, float cells) => Mathf.Abs(Mathf.Sin(u * cells * Mathf.PI));

        void ArmWing(ref int v, Vector3 shoulder, Vector3 elbow, Vector3 hand, Vector3 hip, Vector3 knee, Vector3 side, Vector3 up, Vector3 down, float size, float full, float wind, float phase)
        {
            // Behind: from the outside of the thigh to a tip just below the hand.
            Vector3 root = Vector3.Lerp(hip, knee, 0.92f) + side * (0.05f * size), flank = hip + side * (0.05f * size) - down * (0.12f * size);
            Vector3 tip = hand + (hand - elbow).normalized * (0.05f * size) + down * (0.30f * size);
            Vector3 from = shoulder + down * (0.02f * size) - side * (0.03f * size);
            for (int skin = 0; skin < 2; skin++)
                for (int i = 0; i < ArmSpan; i++)
                {
                    float u = i / (ArmSpan - 1f), cell = Cell(u, ArmCells);
                    var front = u < 0.5f ? Vector3.Lerp(from, elbow, u * 2f) : Vector3.Lerp(elbow, hand, u * 2f - 1f);
                    var back = Vector3.Lerp(root, tip, u) - down * (Mathf.Sin(u * Mathf.PI) * 0.10f * size);        // hollowed, as the taut hem pulls
                    var chord = back - front;
                    front += chord.normalized * (0.01f * size);                                                         // the nose runs inside the sleeve
                    // As deep as the chest where it leaves the body, so that suit and flyer are one wing; closed round at the hand.
                    float thick = Mathf.Lerp(0.14f, 0.085f, Mathf.Sqrt(u)) * Mathf.Sqrt(Mathf.Clamp01((1f - u) * 9f + 0.02f)) * size;
                    for (int k = 0; k < Chord; k++, v++)
                    {
                        float c = Chordwise(k), c2 = c * Mathf.Lerp(0.12f, 1f, full);
                        var at = Vector3.Lerp(front, back, c2);
                        at += (flank - Vector3.Lerp(from, root, 0.5f)) * (4f * c2 * (1f - c2) * (1f - u) * (1f - u));
                        at -= down * ((1f - cell) * 0.018f * size * c * c);                                            // the hem is drawn in at each rib
                        float flutter = Mathf.Sin(Time.time * 31f + u * 19f + phase) * 0.011f * c * c * c * wind;
                        float swell = Section(c) * thick * (0.66f + 0.44f * cell) * Mathf.Lerp(0.3f, 1f, full);
                        vertices[v] = at + up * ((skin == 0 ? swell : -swell * 0.7f) + (flutter + 0.05f * c * (1f - c) * full) * size);
                    }
                }
        }

        void LegWing(ref int v, Vector3 hipL, Vector3 kneeL, Vector3 footL, Vector3 hipR, Vector3 kneeR, Vector3 footR, Vector3 up, Vector3 down, float size, float full, float wind)
        {
            Vector3 Leg(Vector3 hip, Vector3 knee, Vector3 foot, float c)
            {
                // From just under the seat, past the ankle, to a tail behind the feet.
                float on = 0.22f + c * 0.92f;
                return on < 0.5f ? Vector3.Lerp(hip, knee, on * 2f) : Vector3.LerpUnclamped(knee, foot, on * 2f - 1f);
            }
            for (int skin = 0; skin < 2; skin++)
                for (int i = 0; i < LegSpan; i++)
                {
                    float u = i / (LegSpan - 1f), cell = Cell(u, LegCells), middle = Mathf.Sin(u * Mathf.PI);
                    for (int k = 0; k < Chord; k++, v++)
                    {
                        float c = Chordwise(k);
                        var at = Vector3.Lerp(Leg(hipL, kneeL, footL, c * Mathf.Lerp(0.5f, 1f, full)), Leg(hipR, kneeR, footR, c * Mathf.Lerp(0.5f, 1f, full)), u);
                        at -= down * ((middle * 0.10f + (1f - cell) * 0.016f) * c * c * size);
                        float flutter = Mathf.Sin(Time.time * 27f + u * 15f) * 0.012f * c * c * c * wind;
                        float swell = Section(Mathf.Lerp(0.10f, 1f, c)) * 0.15f * size * (0.64f + 0.46f * cell) * full;
                        vertices[v] = at + up * ((skin == 0 ? swell : -swell * 0.7f) + flutter * size);
                    }
                }
        }
    }
}
