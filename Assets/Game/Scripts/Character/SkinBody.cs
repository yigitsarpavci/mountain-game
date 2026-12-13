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
        /// <summary>
        /// How each glove should sit on this body's forearm, in the body's space (left, right):
        /// the arm is solved here with the body's own bone lengths, so its elbow is not the pose's.
        /// </summary>
        [System.NonSerialized] public Quaternion GloveL = Quaternion.identity, GloveR = Quaternion.identity;
        [System.NonSerialized] public Vector3 GloveAtL, GloveAtR;   // where the body's hands ended up
        [System.NonSerialized] public bool GlovesSolved;
        bool headHidden;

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
            Material Paint(Color day, Color night)
            {
                var m = new Material(shader);
                m.SetColor("_DayColor", day);
                m.SetColor("_NightColor", night);
                return m;
            }
            var dark = Paint(new Color(0.08f, 0.08f, 0.1f), new Color(0.04f, 0.04f, 0.05f));
            var lens = Paint(new Color(0.7f, 0.7f, 0.66f), new Color(8f, 6.6f, 4.4f));
            void Part(string name, Vector3 at, Vector3 size, Material m)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                Object.Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(root, false);
                go.transform.localPosition = at;
                go.transform.localScale = size;
                go.GetComponent<Renderer>().sharedMaterial = m;
            }
            Part("Strap", new Vector3(0f, 0.045f, 0f), new Vector3(0.205f, 0.02f, 0.215f), dark);
            Part("Housing", new Vector3(0f, 0.05f, 0.125f), new Vector3(0.075f, 0.05f, 0.04f), dark);
            Part("Lens", new Vector3(0f, 0.05f, 0.147f), new Vector3(0.055f, 0.035f, 0.01f), lens);
            lamp = root;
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
            var naturalShoulder = clavPos + spine3Now * Quaternion.Inverse(spine3Rest) * (Rest(upper) - Rest(clavicle));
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
            Aim(lower, solvedElbow, wrist, pole, Rest(hand) - Rest(lower), Vector3.back);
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

        void Leg(Bone thigh, Bone calf, Bone foot, Vector3 poseHip, Vector3 knee, Vector3 ankle, Transform boot, Quaternion hips)
        {
            var pelvisNow = Quaternion.Inverse(body.rotation) * B(Bone.Pelvis).rotation;
            var socketHip = Local(Bone.Pelvis) + pelvisNow * Quaternion.Inverse(restRotation[(int)Bone.Pelvis]) * (Rest(thigh) - Rest(Bone.Pelvis));
            var hip = Vector3.Lerp(socketHip, poseHip, 0.25f);
            float thighLen = (Rest(calf) - Rest(thigh)).magnitude;
            float calfLen = (Rest(foot) - Rest(calf)).magnitude;
            var hint = Bend(poseHip, knee, ankle, hips * Vector3.forward);
            var solvedKnee = SolveTwoBone(hip, ankle, thighLen, calfLen, hint);
            var pole = Bend(hip, solvedKnee, ankle, hips * Vector3.forward);
            Aim(thigh, hip, solvedKnee, pole, Rest(calf) - Rest(thigh), Vector3.forward);
            Aim(calf, solvedKnee, ankle, pole, Rest(foot) - Rest(calf), Vector3.forward);
            var f = B(foot);
            f.position = body.TransformPoint(ankle);
            // A boot standing flat and facing ahead is the foot at rest.
            var bootRotation = boot ? Quaternion.Inverse(body.rotation) * boot.rotation : hips;
            f.rotation = body.rotation * (bootRotation * restRotation[(int)foot]);
            f.localScale = Vector3.one * footScale;
        }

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
