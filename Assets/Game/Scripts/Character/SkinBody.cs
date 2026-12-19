using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A ready-made skinned body (Quaternius Universal Base Characters, CC0) worn over the drawn
    /// pose. RiderAnimator still works out every joint; this only lays the body's bones on them:
    /// each bone starts at its joint and is turned to point at the next, its twist taken from
    /// which way the knee or elbow bends. Helmet, goggles, gloves, boots and backpack stay the
    /// game's own and sit on the same joints, so they fit the body exactly.
    /// </summary>
    public class SkinBody : MonoBehaviour
    {
        public enum Bone
        {
            Pelvis, Spine1, Spine2, Spine3, Neck, Head,
            ClavicleL, UpperArmL, LowerArmL, HandL,
            ClavicleR, UpperArmR, LowerArmR, HandR,
            ThighL, CalfL, FootL, ThighR, CalfR, FootR
        }

        /// <summary>The bone names in the model, in the order of <see cref="Bone"/>.</summary>
        public static readonly string[] Names =
        {
            "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
            "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
            "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
            "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r"
        };

        public Transform body;                  // the space the pose is in (RiderAnimator.body's figure)
        public Transform[] bones;               // by Bone
        public Renderer[] faceRenderers;        // eyes and eyebrows, hidden in first-person view
        // The bind pose, in the body's space, taken by the builder (Capture).
        public Vector3[] restPosition;
        public Quaternion[] restRotation;
        /// <summary>The helmet's head origin from the head bone, in the body's space at rest.</summary>
        public Vector3 restHeadCentre;
        public float handScale = 0.5f, footScale = 0.85f;
        /// <summary>Lateral shoulder/hip proportion multiplier driven by RiderStyle.BuildScale (0.86..1.16).</summary>
        public float buildScale = 1f;
        /// <summary>Gets or attaches the runtime loose-cloth shell controller on this skinned body.</summary>
        public LooseCloth EnsureCloth() => GetComponent<LooseCloth>() ?? gameObject.AddComponent<LooseCloth>();
        /// <summary>
        /// How each glove should sit on this body's forearm, in the body's space (left, right):
        /// the arm is solved here with the body's own bone lengths, so its elbow is not the pose's.
        /// </summary>
        [System.NonSerialized] public Quaternion GloveL = Quaternion.identity, GloveR = Quaternion.identity;
        [System.NonSerialized] public Vector3 GloveAtL, GloveAtR;   // where the body's hands ended up
        [System.NonSerialized] public bool GlovesSolved;
        /// <summary>From ankle to knee of the legs as drawn, in the body's space.</summary>
        [System.NonSerialized] public Vector3 ShinL = Vector3.up, ShinR = Vector3.up;
        /// <summary>Where the backpack's origin sits on the top worn now (body space, at rest); none: the pose's own place for it.</summary>
        [System.NonSerialized] public Vector3? PackRest;
        bool headHidden;

        /// <summary>The backpack hangs on the upper back as drawn, so it never leaves the cloth it presses on.</summary>
        public bool PackAt(out Vector3 at, out Quaternion turn)
        {
            at = default; turn = Quaternion.identity;
            if (!PackRest.HasValue || bones == null || restRotation == null) return false;
            const Bone on = ClothesPattern.PackFit.On;
            turn = Quaternion.Inverse(body.rotation) * B(on).rotation * Quaternion.Inverse(restRotation[(int)on]);
            at = Local(on) + turn * (PackRest.Value - Rest(on));
            return true;
        }

        Transform B(Bone b) => bones[(int)b];
        Vector3 Rest(Bone b) => restPosition[(int)b];

        /// <summary>Records the bind pose. Call with the model standing in its T-pose, facing +z.</summary>
        public void Capture(Transform space, Vector3 headOriginWorld, Renderer[] extraFace = null)
        {
            body = space;
            faceRenderers = extraFace;
            restPosition = new Vector3[bones.Length];
            restRotation = new Quaternion[bones.Length];
            var inverse = Quaternion.Inverse(space.rotation);
            for (int i = 0; i < bones.Length; i++)
            {
                restPosition[i] = space.InverseTransformPoint(bones[i].position);
                restRotation[i] = inverse * bones[i].rotation;
            }
            restHeadCentre = space.InverseTransformPoint(headOriginWorld) - Rest(Bone.Head);
        }

        Transform lamp;
        Material lampDark, lampLens;      // runtime copies, destroyed with the body

        void OnDestroy()
        {
            if (lampDark) Destroy(lampDark);
            if (lampLens) Destroy(lampLens);
            if (lampTrim) Destroy(lampTrim);
        }

        /// <summary>
        /// A small headlamp on the forehead: a dark housing with a lens that lights up at
        /// night (the same lens shader as the floodlights). Made once, on the head bone, so it
        /// turns with the head and goes with it in first person.
        /// </summary>
        public void EnsureHeadlamp()
        {
            if (lamp || bones == null || restRotation == null || bones.Length <= (int)Bone.Head || !B(Bone.Head)) return;
            var shader = Shader.Find("Mountain/LampGlow");
            if (!shader) return;
            var rot = Quaternion.Inverse(restRotation[(int)Bone.Head]);
            var root = new GameObject("Headlamp Visual").transform;
            root.SetParent(B(Bone.Head), false);
            root.localPosition = rot * restHeadCentre;
            root.localRotation = rot;
            var lens = new Material(shader);
            lens.SetColor("_DayColor", new Color(0.62f, 0.66f, 0.68f));
            lens.SetColor("_NightColor", new Color(8f, 6.6f, 4.4f));
            var cloth = Shader.Find("Mountain/Surface");
            var dark = new Material(cloth ? cloth : shader);
            dark.SetColor("_BaseColor", new Color(0.055f, 0.058f, 0.064f));
            dark.SetFloat("_Smoothness", 0.42f);
            lampDark = dark; lampLens = lens;
            lampTrim = new Material(dark);
            lampTrim.SetColor("_BaseColor", new Color(0.10f, 0.105f, 0.115f));
            lamp = root;
            HeadStrap.Put(root, headwear, Rest(Bone.Head) + restHeadCentre, name.Contains("Kad"), dark, lampTrim, lens);
        }

        Material lampTrim;
        Transform headwear;

        /// <summary>What is on the head has changed: the lamp's strap is measured round it anew.</summary>
        public void RefitHeadlamp(Transform on)
        {
            headwear = on;
            if (!lamp) return;
            foreach (var f in lamp.GetComponentsInChildren<MeshFilter>(true)) Destroy(f.sharedMesh);
            Destroy(lamp.gameObject);
            Destroy(lampDark); Destroy(lampLens); Destroy(lampTrim);
            lamp = null;
        }

        /// <summary>
        /// The middle of this body's head, and how far round it a camera must stay to see none of
        /// it from inside (helmet included); false while the body is not set up.
        /// </summary>
        public bool HeadSphere(out Vector3 centre, out float radius)
        {
            centre = default; radius = 0f;
            if (bones == null || bones.Length <= (int)Bone.Head || !B(Bone.Head) || !body) return false;
            float scale = body.lossyScale.y;
            centre = B(Bone.Head).position + body.up * (0.1f * scale);     // the skull's middle, above the bone
            radius = 0.26f * scale;
            return true;
        }

        /// <summary>Hides the skull, neck, eyes and brows when looking through the rider's own eyes, keeping body and limbs.</summary>
        public void SetFirstPerson(bool ownEyes)
        {
            if (bones == null || bones.Length <= (int)Bone.Head) return;
            var headBone = B(Bone.Head);
            if (headBone) headBone.localScale = ownEyes ? Vector3.zero : Vector3.one;
            // The neck folds down into the collar too: otherwise its skin stretches up to the
            // vanished head and looks like a stalk when you glance down at your chest.
            var neckBone = B(Bone.Neck);
            if (neckBone) neckBone.localScale = ownEyes ? Vector3.one * 0.05f : Vector3.one;
            if (headHidden == ownEyes) return;
            headHidden = ownEyes;
            if (faceRenderers != null)
                foreach (var r in faceRenderers)
                    if (r) r.enabled = !ownEyes;
        }

        /// <summary>
        /// Lays the bones on the joints just drawn (all in the body's space). Called by
        /// RiderAnimator at the end of Apply, so a frozen crowd pose gets it too.
        /// </summary>
        public void Follow(in RiderPose p, Vector3 footL, Vector3 footR, Quaternion hips, Quaternion chest,
                           Transform head, Transform bootL, Transform bootR, Vector3 shoulderL, Vector3 shoulderR,
                           bool ownEyes = false)
        {
            if (bones == null || bones.Length != Names.Length || restRotation == null || !body) return;

            // Hips and spine: square to the stance, leaning with the back; the spine bones share
            // the bend between pelvis and chest.
            var spine = p.Chest - p.Hip;
            var up = spine.sqrMagnitude > 1e-6f ? spine.normalized : Vector3.up;
            // The pelvis tips forward with the back (a tuck folds at the hips, not only the waist).
            var hipUp = Vector3.Slerp(Vector3.up, up, 0.7f);
            var hipFrame = Frame(hips * Vector3.forward, p.Free ? up : hipUp);
            var chestFrame = Frame(chest * Vector3.forward, up);
            float restSpan = Rest(Bone.Neck).y - Rest(Bone.Pelvis).y;
            float scale = restSpan > 0.01f ? Mathf.Clamp(spine.magnitude / (restSpan * 0.96f), 0.88f, 1.06f) : 1f;
            Place(Bone.Pelvis, p.Hip + hipFrame * new Vector3(0f, -0.02f, -0.022f), hipFrame);
            Stack(Bone.Spine1, Bone.Pelvis, Quaternion.Slerp(hipFrame, chestFrame, 0.32f), scale);
            Stack(Bone.Spine2, Bone.Spine1, Quaternion.Slerp(hipFrame, chestFrame, 0.66f), scale);
            Stack(Bone.Spine3, Bone.Spine2, chestFrame, scale);

            // The head sits where the helmet is: its eye-anchored origin on the head's point.
            var headRotation = Quaternion.Inverse(body.rotation) * head.rotation;
            var headPivot = p.Head - headRotation * restHeadCentre;
            Stack(Bone.Neck, Bone.Spine3, chestFrame, scale);
            Aim(Bone.Neck, Local(Bone.Neck), headPivot, chestFrame * Vector3.forward, Rest(Bone.Head) - Rest(Bone.Neck), Vector3.forward);
            Place(Bone.Head, headPivot, headRotation);
            SetFirstPerson(ownEyes);

            // Arms: keep each figure's own natural shoulder breadth and height on its ribcage
            // (so the woman does not get linebacker shoulders), lifting the collarbone gently when reaching high.
            GloveL = Arm(Bone.ClavicleL, Bone.UpperArmL, Bone.LowerArmL, Bone.HandL, shoulderL, p.ElbowL, p.HandL, chestFrame, p.WristL, out GloveAtL);
            GloveR = Arm(Bone.ClavicleR, Bone.UpperArmR, Bone.LowerArmR, Bone.HandR, shoulderR, p.ElbowR, p.HandR, chestFrame, p.WristR, out GloveAtR);
            GlovesSolved = true;

            // Legs: keep thighs in the pelvis hip sockets while still reaching the exact ankle/boot target.
            Leg(Bone.ThighL, Bone.CalfL, Bone.FootL, p.HipL, p.KneeL, footL, bootL, hips);
            Leg(Bone.ThighR, Bone.CalfR, Bone.FootR, p.HipR, p.KneeR, footR, bootR, hips);
        }

        Quaternion Arm(Bone clavicle, Bone upper, Bone lower, Bone hand, Vector3 poseShoulder, Vector3 elbow, Vector3 wrist, Quaternion chest, float wristBend, out Vector3 handAt)
        {
            Stack(clavicle, Bone.Spine3, chest, 1f);
            var clavPos = Local(clavicle);
            var spine3Rest = restRotation[(int)Bone.Spine3];
            var spine3Now = Quaternion.Inverse(body.rotation) * B(Bone.Spine3).rotation;
            var shoulderGap = Rest(upper) - Rest(clavicle);
            if (!Mathf.Approximately(buildScale, 1f)) shoulderGap.x *= Mathf.Lerp(1f, buildScale, 0.55f);
            var naturalShoulder = clavPos + spine3Now * Quaternion.Inverse(spine3Rest) * shoulderGap;
            // Subtle collarbone shrug when the hand rises above the shoulder (wing toggles, drinking).
            float lift = Mathf.Clamp((wrist.y - naturalShoulder.y) * 0.14f, -0.01f, 0.035f);
            var reach = wrist - naturalShoulder;
            var forwardGive = Vector3.Project(reach, chest * Vector3.forward) * 0.06f;
            var shoulder = Vector3.Lerp(naturalShoulder + chest * Vector3.up * lift + forwardGive, poseShoulder, 0.2f);
            Aim(clavicle, clavPos, shoulder, chest * Vector3.up, Rest(upper) - Rest(clavicle), Vector3.up);

            float upperLen = (Rest(lower) - Rest(upper)).magnitude;
            float lowerLen = (Rest(hand) - Rest(lower)).magnitude;
            // Keep the bend the pose gave the elbow. This body's shoulder sits elsewhere and its
            // arm is longer, so reaching for the pose's hand as it is pulled the arm out straight
            // as a plank. Only a hand that rests on something (a pole grip, a cup) keeps its place.
            if (Mathf.Abs(wristBend) > 0.01f)
            {
                float bend = Vector3.Angle(elbow - poseShoulder, wrist - elbow) * Mathf.Deg2Rad;
                float armReach = Mathf.Sqrt(upperLen * upperLen + lowerLen * lowerLen + 2f * upperLen * lowerLen * Mathf.Cos(bend));
                var toHand = wrist - shoulder;
                if (armReach < toHand.magnitude && toHand.sqrMagnitude > 1e-8f) wrist = shoulder + toHand.normalized * armReach;
            }
            handAt = wrist;
            var hint = Bend(poseShoulder, elbow, wrist, chest * Vector3.back);
            var solvedElbow = SolveTwoBone(shoulder, wrist, upperLen, lowerLen, hint);
            var pole = Bend(shoulder, solvedElbow, wrist, chest * Vector3.back);
            Aim(upper, shoulder, solvedElbow, pole, Rest(lower) - Rest(upper), Vector3.back);
            // Reaching forward or overhead pulls the jacket sleeve cuff slightly back up the forearm
            // while the hand and glove stay anchored at the exact wrist point.
            float pullBack = SleevePullBack(shoulder, wrist, chest, upperLen + lowerLen);
            var forearmDir = wrist - solvedElbow;
            var sleeveOrigin = forearmDir.sqrMagnitude > 1e-6f
                ? solvedElbow - forearmDir.normalized * pullBack
                : solvedElbow;
            Aim(lower, sleeveOrigin, wrist, pole, Rest(hand) - Rest(lower), Vector3.back);
            var h = B(hand);
            h.position = body.TransformPoint(wrist);
            h.rotation = B(lower).rotation * Quaternion.Inverse(restRotation[(int)lower]) * restRotation[(int)hand];
            // The wrist bends about the elbow's hinge axis (forward is +), so a swinging hand trails.
            var hinge = Vector3.Cross(wrist - solvedElbow, pole);
            if (Mathf.Abs(wristBend) > 0.01f && hinge.sqrMagnitude > 1e-8f)
                h.rotation = body.rotation * Quaternion.AngleAxis(-wristBend, hinge.normalized) * Quaternion.Inverse(body.rotation) * h.rotation;
            h.localScale = Vector3.one * handScale;

            // The glove: fingers on down the forearm, its back turned with the elbow's hinge, so
            // it stays on the sleeve and does not spin about when the hand goes up overhead.
            var along = solvedElbow - wrist;
            if (along.sqrMagnitude < 1e-8f || hinge.sqrMagnitude < 1e-8f) return Quaternion.FromToRotation(Vector3.down, (wrist - elbow).normalized);
            var up = along.normalized;
            var axis = Vector3.ProjectOnPlane(hinge, up).normalized;
            var glove = Quaternion.LookRotation(Vector3.Cross(axis, up), up);
            return Mathf.Abs(wristBend) > 0.01f ? Quaternion.AngleAxis(-wristBend, axis) * glove : glove;
        }

        /// <summary>
        /// How far a jacket sleeve pulls back up the forearm (m, 0..0.032) when the arm reaches
        /// forward or overhead (poling, grabbing, wiping goggles, raising a drink).
        /// </summary>
        public static float SleevePullBack(Vector3 shoulder, Vector3 wrist, Quaternion chest, float armSpan)
        {
            if (armSpan <= 1e-4f) return 0f;
            var reach = wrist - shoulder;
            float ext = Mathf.InverseLerp(0.62f, 0.96f, reach.magnitude / armSpan);
            float overhead = Mathf.InverseLerp(-0.08f, 0.34f, reach.y);
            float forward = Mathf.InverseLerp(0.16f, 0.52f, Vector3.Dot(reach, chest * Vector3.forward));
            float factor = Mathf.Clamp01(ext * 0.55f + overhead * 0.55f + forward * 0.30f);
            return factor * 0.032f;
        }

        void Leg(Bone thigh, Bone calf, Bone foot, Vector3 poseHip, Vector3 knee, Vector3 ankle, Transform boot, Quaternion hips)
        {
            var pelvisNow = Quaternion.Inverse(body.rotation) * B(Bone.Pelvis).rotation;
            var hipGap = Rest(thigh) - Rest(Bone.Pelvis);
            if (!Mathf.Approximately(buildScale, 1f)) hipGap.x *= Mathf.Lerp(1f, buildScale, 0.45f);
            var socketHip = Local(Bone.Pelvis) + pelvisNow * Quaternion.Inverse(restRotation[(int)Bone.Pelvis]) * hipGap;
            var hip = Vector3.Lerp(socketHip, poseHip, 0.25f);
            float thighLen = (Rest(calf) - Rest(thigh)).magnitude;
            float calfLen = (Rest(foot) - Rest(calf)).magnitude;
            var hint = Bend(poseHip, knee, ankle, hips * Vector3.forward);
            var solvedKnee = SolveTwoBone(hip, ankle, thighLen, calfLen, hint);
            var pole = Bend(hip, solvedKnee, ankle, hips * Vector3.forward);
            Aim(thigh, hip, solvedKnee, pole, Rest(calf) - Rest(thigh), Vector3.forward);
            Aim(calf, solvedKnee, ankle, pole, Rest(foot) - Rest(calf), Vector3.forward);
            if (foot == Bone.FootL) ShinL = solvedKnee - ankle; else ShinR = solvedKnee - ankle;
            var f = B(foot);
            f.position = body.TransformPoint(ankle);
            // A boot standing flat and facing ahead is the foot at rest.
            var bootRotation = boot ? Quaternion.Inverse(body.rotation) * boot.rotation : hips;
            f.rotation = body.rotation * (bootRotation * restRotation[(int)foot]);
            f.localScale = Vector3.one * footScale;
        }

        /// <summary>What a ski pole on one side has to pass (body space), as thick as the clothes on it: trunk, both legs, its own upper arm.</summary>
        public int PoleRods(float side, PoleClear.Rod[] into)
        {
            Vector3 pelvis = Local(Bone.Pelvis), chest = Local(Bone.Spine3);
            bool left = side < 0f;
            into[0] = new PoleClear.Rod(pelvis, chest, 0.2f + cloth * 0.05f);
            into[1] = new PoleClear.Rod(Local(left ? Bone.ThighL : Bone.ThighR), Local(left ? Bone.CalfL : Bone.CalfR), 0.115f + cloth * 0.035f);
            into[2] = new PoleClear.Rod(Local(left ? Bone.CalfL : Bone.CalfR), Local(left ? Bone.FootL : Bone.FootR), 0.105f + cloth * 0.025f);
            into[3] = new PoleClear.Rod(Local(left ? Bone.ThighR : Bone.ThighL), Local(left ? Bone.CalfR : Bone.CalfL), 0.115f + cloth * 0.035f);
            into[4] = new PoleClear.Rod(Local(left ? Bone.CalfR : Bone.CalfL), Local(left ? Bone.FootR : Bone.FootL), 0.105f + cloth * 0.025f);
            into[5] = new PoleClear.Rod(Local(left ? Bone.UpperArmL : Bone.UpperArmR), Local(left ? Bone.LowerArmL : Bone.LowerArmR), 0.06f + cloth * 0.025f, false);
            return 6;
        }
        /// <summary>How roomy the clothes are, 0 tight .. 1 (RiderLook).</summary>
        [System.NonSerialized] public float cloth = 0.35f;

        static Vector3 SolveTwoBone(Vector3 root, Vector3 target, float lenA, float lenB, Vector3 bendDir)
        {
            var toTarget = target - root;
            float d = toTarget.magnitude;
            if (d < 1e-5f) return root + bendDir * lenA;
            var dir = toTarget / d;
            float maxReach = (lenA + lenB) * 0.998f;
            float clamped = Mathf.Clamp(d, Mathf.Abs(lenA - lenB) + 0.01f, maxReach);
            float cosA = Mathf.Clamp((lenA * lenA + clamped * clamped - lenB * lenB) / (2f * lenA * clamped), -1f, 1f);
            float along = lenA * cosA * (d > maxReach ? d / maxReach : 1f);
            float outDist = lenA * Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            var perp = Vector3.ProjectOnPlane(bendDir, dir);
            if (perp.sqrMagnitude < 1e-6f) perp = Vector3.ProjectOnPlane(Vector3.forward, dir);
            return root + dir * along + perp.normalized * outDist;
        }

        /// <summary>Which way a middle joint points out of the line between its ends (fallback if it is straight).</summary>
        static Vector3 Bend(Vector3 a, Vector3 middle, Vector3 c, Vector3 fallback)
        {
            var line = c - a;
            var off = middle - a;
            if (line.sqrMagnitude > 1e-6f) off -= Vector3.Project(off, line);
            // Blended, never switched: a nearly straight arm (poling) would otherwise flip its
            // twist from one frame to the next as the bend crosses a threshold.
            var pole = off + fallback.normalized * 0.04f;
            return pole.sqrMagnitude > 1e-8f ? pole.normalized : fallback;
        }

        static Quaternion Frame(Vector3 forward, Vector3 up)
        {
            forward = Vector3.ProjectOnPlane(forward, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.Cross(Vector3.right, up);
            return Quaternion.LookRotation(forward, up);
        }

        Vector3 Local(Bone b) => body.InverseTransformPoint(B(b).position);

        /// <summary>Puts a bone at a point, turned by a frame from its rest.</summary>
        void Place(Bone b, Vector3 at, Quaternion frame)
        {
            var t = B(b);
            t.position = body.TransformPoint(at);
            t.rotation = body.rotation * (frame * restRotation[(int)b]);
        }

        /// <summary>A bone above its parent, the rest gap between them turned by the parent's frame.</summary>
        void Stack(Bone b, Bone parent, Quaternion frame, float scale)
        {
            var parentRest = restRotation[(int)parent];
            var parentNow = Quaternion.Inverse(body.rotation) * B(parent).rotation;
            var gap = parentNow * Quaternion.Inverse(parentRest) * (Rest(b) - Rest(parent)) * scale;
            Place(b, Local(parent) + gap, frame);
        }

        /// <summary>
        /// A bone from one point toward another: its rest direction turned onto the new one,
        /// twisted so its rest pole lines up with the pole given.
        /// </summary>
        void Aim(Bone b, Vector3 from, Vector3 to, Vector3 pole, Vector3 restDirection, Vector3 restPole)
        {
            var direction = to - from;
            if (direction.sqrMagnitude < 1e-8f || restDirection.sqrMagnitude < 1e-8f) return;
            var now = Quaternion.LookRotation(direction, pole);
            var then = Quaternion.LookRotation(restDirection, restPole);
            var t = B(b);
            t.position = body.TransformPoint(from);
            t.rotation = body.rotation * (now * Quaternion.Inverse(then) * restRotation[(int)b]);
        }
    }
}
