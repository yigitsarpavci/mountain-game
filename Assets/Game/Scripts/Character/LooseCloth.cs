using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Builds loose, baggy outerwear shells (top + pants) over a SkinBody at runtime from the
    /// character's dressed mesh, softens skin weights for natural fabric drape, hides the tight
    /// underlying clothing submeshes, and drives wind/speed Cloth simulation on the player rider
    /// (with a cheap spring-wobble fallback if Cloth is unavailable).
    /// </summary>
    public class LooseCloth : MonoBehaviour
    {
        public bool useFallbackSpring;

        SkinnedMeshRenderer sourceRenderer;
        Mesh sourceMesh;
        Material[] sourceMaterials;
        Mesh headOnlyMesh;

        GameObject topShellGo, pantsShellGo;
        SkinnedMeshRenderer topRenderer, pantsRenderer;
        Mesh topMesh, pantsMesh;
        Cloth topCloth, pantsCloth;

        SkinBody skinBody;
        RiderMotor motor;
        Matrix4x4 meshToBody = Matrix4x4.identity;
        LooseClothBuilder.Landmarks landmarks;

        bool initialized, built, lastClothEnabled, clothPending;
        RiderStyle lastStyle;
        Vector3 lastWorldPos;
        bool hasLastWorldPos;

        // Cheap spring-wobble fallback state (allocated only if Cloth fails to initialise).
        bool fallbackActive;
        Vector3[] topBaseVerts, topWorkVerts, pantsBaseVerts, pantsWorkVerts;
        float[] topFree, pantsFree;
        Vector3 springOffset, springVel;

        public SkinnedMeshRenderer TopRenderer => topRenderer;
        public SkinnedMeshRenderer PantsRenderer => pantsRenderer;
        public Cloth TopCloth => topCloth;
        public Cloth PantsCloth => pantsCloth;
        public bool UsingFallbackSpring => fallbackActive;
        public Material OriginalSkinMaterial => sourceMaterials != null && sourceMaterials.Length > 0 ? sourceMaterials[0] : null;
        public Material OriginalGearMaterial => sourceMaterials != null && sourceMaterials.Length > 4 ? sourceMaterials[4] : null;

        /// <summary>True when this figure belongs to the local player (gets live Cloth simulation).</summary>
        public bool IsPlayerFigure()
        {
            if (!motor) motor = GetComponentInParent<RiderMotor>();
            return motor && !GetComponentInParent<Puppet>();
        }

        void EnsureInit(SkinnedMeshRenderer main, SkinBody skin)
        {
            if (initialized) return;
            sourceRenderer = main;
            skinBody = skin ? skin : GetComponent<SkinBody>();
            if (!sourceRenderer || !sourceRenderer.sharedMesh) return;

            sourceMesh = sourceRenderer.sharedMesh;
            sourceMaterials = (Material[])sourceRenderer.sharedMaterials.Clone();
            meshToBody = LooseClothBuilder.ComputeMeshToBody(
                sourceRenderer.bones, sourceMesh.bindposes,
                skinBody ? skinBody.bones : null,
                skinBody ? skinBody.restPosition : null,
                skinBody ? skinBody.restRotation : null);
            landmarks = LooseClothBuilder.Landmarks.FromRig(
                sourceRenderer.bones,
                skinBody ? skinBody.bones : null,
                skinBody ? skinBody.restPosition : null);

            // Replace the main renderer's mesh with a runtime head+neck-only copy so the original
            // tight jacket/pants never poke through and the saved mesh asset is never mutated.
            headOnlyMesh = LooseClothBuilder.BuildHeadOnlyMesh(sourceMesh, meshToBody, landmarks);
            sourceRenderer.sharedMesh = headOnlyMesh;
            if (sourceMaterials.Length > 0)
                sourceRenderer.sharedMaterials = new[] { sourceMaterials[0] };

            initialized = true;
        }

        /// <summary>Applies style and materials; rebuilds shell geometry only when fit/cut/build changes.</summary>
        public void Apply(SkinnedMeshRenderer main, SkinBody skin, RiderStyle style,
                          Material skinMat, Material jacketMat, Material pantsMat, Material accentMat,
                          bool enableCloth)
        {
            if (!main || !main.sharedMesh) return;
            EnsureInit(main, skin);
            if (!initialized) return;

            style = style.Clamped();
            var sMat = skinMat ? skinMat : OriginalSkinMaterial;
            if (sMat && sourceRenderer)
            {
                var headMats = sourceRenderer.sharedMaterials;
                if (headMats.Length != 1 || headMats[0] != sMat)
                    sourceRenderer.sharedMaterials = new[] { sMat };
            }

            var gearMat = OriginalGearMaterial ? OriginalGearMaterial : accentMat;
            bool needRebuild = !built || !lastStyle.SameShellShape(style) || lastClothEnabled != enableCloth
                               || !topRenderer || !pantsRenderer;

            if (needRebuild)
            {
                RebuildShells(style, jacketMat, pantsMat, accentMat, gearMat, enableCloth);
                lastStyle = style;
                lastClothEnabled = enableCloth;
                built = true;
            }
            else
            {
                ApplyShellMaterials(jacketMat, pantsMat, accentMat, gearMat);
            }
        }

        void ApplyShellMaterials(Material jacketMat, Material pantsMat, Material accentMat, Material gearMat)
        {
            if (topRenderer)
                topRenderer.sharedMaterials = new[] { jacketMat, accentMat, gearMat };
            if (pantsRenderer)
                pantsRenderer.sharedMaterials = new[] { pantsMat, accentMat, gearMat };
        }

        void RebuildShells(in RiderStyle style, Material jacketMat, Material pantsMat, Material accentMat, Material gearMat, bool enableCloth)
        {
            DestroyShellObjects();
            fallbackActive = false;
            clothPending = false;

            if (WearPatterns(style, jacketMat, pantsMat, accentMat, gearMat)) return;
            var builtShells = LooseClothBuilder.BuildShells(sourceMesh, meshToBody, landmarks, style);
            topMesh = builtShells.TopMesh;
            pantsMesh = builtShells.PantsMesh;

            var parent = sourceRenderer.transform.parent ? sourceRenderer.transform.parent : transform;
            topShellGo = CreateShellObject("Top Cloth Shell", parent, topMesh, new[] { jacketMat, accentMat, gearMat }, out topRenderer);
            pantsShellGo = CreateShellObject("Pants Cloth Shell", parent, pantsMesh, new[] { pantsMat, accentMat, gearMat }, out pantsRenderer);

            if (enableCloth && Application.isPlaying)
            {
                bool ok = !useFallbackSpring && TryAttachCloth(style, builtShells.TopHemMinY, builtShells.PantsHemMinY, builtShells.TallTeeSleeveCutX);
                if (!ok)
                    InitFallbackSpring(style, builtShells.TopHemMinY, builtShells.PantsHemMinY, builtShells.TallTeeSleeveCutX);
            }
        }

        /// <summary>True while the figure wears clothes hung in Blender; they swing in the shader, without a Cloth.</summary>
        public bool Patterned { get; private set; }

        /// <summary>The garments hung in Blender, when the project has them for this body and cut.</summary>
        bool WearPatterns(in RiderStyle style, Material jacketMat, Material pantsMat, Material accentMat, Material gearMat)
        {
            Patterned = false;
            bool female = sourceMesh.name.Contains("Female"), simple = sourceMesh.name.Contains("Simple");
            var top = ClothesPattern.Load(ClothesPattern.TopName(female, style, simple));
            var legs = ClothesPattern.Load(ClothesPattern.PantsName(female, style, simple));
            if (top == null || legs == null) return false;
            var map = ClothesPattern.BoneMap(sourceRenderer.bones);
            var toMesh = meshToBody.inverse;
            bool pack = style.Backpack, cargo = style.Pants == PantsStyle.Cargo;
            float build = style.BuildScale * (style.JacketFit == ClothingFit.Tight ? 0.95f : 1f);
            var fit = pack && skinBody && skinBody.restPosition?.Length > (int)SkinBody.Bone.Neck ? new ClothesPattern.PackFit(skinBody.restPosition[(int)SkinBody.Bone.Neck]) : null;
            topMesh = top.Make(sourceMesh.name + " Top", 3, p => p switch
            {
                ClothesPattern.Part.Accent => 1, ClothesPattern.Part.Gear => 2, ClothesPattern.Part.Harness => pack ? 2 : -1, _ => 0
            }, toMesh, map, sourceMesh.bindposes, build, landmarks.shoulderX, landmarks.trunkZ, pack: fit);
            if (skinBody) skinBody.PackRest = fit?.Origin;
            pantsMesh = legs.Make(sourceMesh.name + " Trousers", 3, p => p switch
            {
                ClothesPattern.Part.Accent => 1, ClothesPattern.Part.Gear => 2, ClothesPattern.Part.CargoPocket => cargo ? 0 : -1, ClothesPattern.Part.CargoStrap => cargo ? 2 : -1, _ => 0
            }, toMesh, map, sourceMesh.bindposes, style.BuildScale, landmarks.thighX, landmarks.trunkZ, new ClothesPattern.Room(top, build, landmarks.shoulderX, landmarks.trunkZ));
            var parent = sourceRenderer.transform.parent ? sourceRenderer.transform.parent : transform;
            topShellGo = CreateShellObject("Top", parent, topMesh, new[] { jacketMat, accentMat, gearMat }, out topRenderer);
            pantsShellGo = CreateShellObject("Trousers", parent, pantsMesh, new[] { pantsMat, accentMat, gearMat }, out pantsRenderer);
            Patterned = true;
            return true;
        }

        static readonly int SwayId = Shader.PropertyToID("_ClothSway");
        MaterialPropertyBlock swayBlock;
        Vector3 sway, swaySpeed, lastVelocity;

        /// <summary>
        /// The slack of the clothes: thrown back by a push, pressed back by the wind, and soon at rest again. One vector for
        /// the figure; the shader gives each place its share (w: how much the wind ripples it).
        /// </summary>
        void Swing(Vector3 velocity, float dt)
        {
            if (dt <= 1e-5f) return;
            dt = Mathf.Min(dt, 0.04f);
            var push = Vector3.ClampMagnitude((velocity - lastVelocity) / dt, 30f);
            lastVelocity = velocity;
            var air = Breeze.Wind - velocity;
            float speed = air.magnitude;
            var aim = Vector3.ClampMagnitude(air * 0.0011f, 0.03f) - push * 0.0012f;
            swaySpeed += ((aim - sway) * 120f - swaySpeed * 13f) * dt;
            sway = Vector3.ClampMagnitude(sway + swaySpeed * dt, 0.045f);
            swayBlock ??= new MaterialPropertyBlock();
            var value = new Vector4(sway.x, sway.y, sway.z, Mathf.Clamp01((speed - 3f) / 22f) * 0.008f);
            foreach (var r in new Renderer[] { topRenderer, pantsRenderer })
            {
                if (!r) continue;
                r.GetPropertyBlock(swayBlock);
                swayBlock.SetVector(SwayId, value);
                r.SetPropertyBlock(swayBlock);
            }
        }

        GameObject CreateShellObject(string goName, Transform parent, Mesh mesh, Material[] mats, out SkinnedMeshRenderer smr)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = sourceRenderer.transform.localPosition;
            go.transform.localRotation = sourceRenderer.transform.localRotation;
            go.transform.localScale = sourceRenderer.transform.localScale;
            go.layer = sourceRenderer.gameObject.layer;

            smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = sourceRenderer.bones;
            smr.rootBone = sourceRenderer.rootBone;
            smr.sharedMaterials = mats;
            smr.shadowCastingMode = sourceRenderer.shadowCastingMode;
            smr.receiveShadows = sourceRenderer.receiveShadows;
            smr.updateWhenOffscreen = sourceRenderer.updateWhenOffscreen;
            smr.skinnedMotionVectors = true;      // or the upscaler smears a figure that moves against the snow
            return go;
        }

        bool TryAttachCloth(in RiderStyle style, float topHemMinY, float pantsHemMinY, float sleeveCutX)
        {
            if (!topShellGo || !pantsShellGo) return false;
            topCloth = topShellGo.AddComponent<Cloth>();
            pantsCloth = pantsShellGo.AddComponent<Cloth>();

            var topVerts = topCloth ? topCloth.vertices : null;
            var pantsVerts = pantsCloth ? pantsCloth.vertices : null;
            if (topVerts == null || topVerts.Length == 0 || pantsVerts == null || pantsVerts.Length == 0)
            {
                if (topCloth) { Destroy(topCloth); topCloth = null; }
                if (pantsCloth) { Destroy(pantsCloth); pantsCloth = null; }
                return false;
            }

            topCloth.coefficients = LooseClothBuilder.ComputeTopClothCoefficients(
                topVerts, meshToBody, landmarks, style, topHemMinY, sleeveCutX);
            pantsCloth.coefficients = LooseClothBuilder.ComputePantsClothCoefficients(
                pantsVerts, meshToBody, landmarks, style, pantsHemMinY);

            ConfigureCloth(topCloth, isTop: true);
            ConfigureCloth(pantsCloth, isTop: false);
            // A Cloth added while time is frozen (the wardrobe pauses the game) has no simulated
            // frame yet and draws the body missing or see-through until time runs. Keep it off, so the
            // freshly built shell renders plainly skinned, opaque and instantly; it is switched on in
            // LateUpdate as soon as time runs.
            if (Time.timeScale <= 0f)
            {
                topCloth.enabled = false;
                pantsCloth.enabled = false;
                clothPending = true;
            }
            return true;
        }

        static void ConfigureCloth(Cloth cloth, bool isTop)
        {
            if (!cloth) return;
            cloth.useGravity = true;
            cloth.useTethers = true;
            // Lined ski wear is heavy: it hangs, follows the body a little late and settles at once; it does not stream.
            cloth.stretchingStiffness = 0.97f;
            cloth.bendingStiffness = isTop ? 0.5f : 0.55f;
            cloth.damping = 0.4f;
            cloth.friction = 0.5f;
            cloth.worldVelocityScale = 0.12f;
            cloth.worldAccelerationScale = 0.3f;
            cloth.clothSolverFrequency = 90f;
            cloth.sleepThreshold = 0.005f;
        }

        void InitFallbackSpring(in RiderStyle style, float topHemMinY, float pantsHemMinY, float sleeveCutX)
        {
            if (!topMesh || !pantsMesh) return;
            topMesh.MarkDynamic();
            pantsMesh.MarkDynamic();
            topBaseVerts = topMesh.vertices;
            topWorkVerts = (Vector3[])topBaseVerts.Clone();
            pantsBaseVerts = pantsMesh.vertices;
            pantsWorkVerts = (Vector3[])pantsBaseVerts.Clone();

            var topCoef = LooseClothBuilder.ComputeTopClothCoefficients(topBaseVerts, meshToBody, landmarks, style, topHemMinY, sleeveCutX);
            var pantsCoef = LooseClothBuilder.ComputePantsClothCoefficients(pantsBaseVerts, meshToBody, landmarks, style, pantsHemMinY);
            topFree = new float[topCoef.Length];
            for (int i = 0; i < topCoef.Length; i++) topFree[i] = topCoef[i].maxDistance;
            pantsFree = new float[pantsCoef.Length];
            for (int i = 0; i < pantsCoef.Length; i++) pantsFree[i] = pantsCoef[i].maxDistance;
            springOffset = springVel = Vector3.zero;
            fallbackActive = true;
        }

        void LateUpdate()
        {
            if (clothPending && Time.timeScale > 0f)
            {
                clothPending = false;
                if (topCloth) topCloth.enabled = true;
                if (pantsCloth) pantsCloth.enabled = true;
            }
            if (!built || !lastClothEnabled) return;
            if (Patterned)
            {
                if (!motor) motor = GetComponentInParent<RiderMotor>();
                Swing(motor && motor.Body ? motor.Body.linearVelocity : Vector3.zero, Time.deltaTime);
                return;
            }
            if (!topCloth && !pantsCloth && !fallbackActive) return;

            var pos = transform.position;
            bool teleported = hasLastWorldPos && (pos - lastWorldPos).sqrMagnitude > 9f;
            lastWorldPos = pos;
            hasLastWorldPos = true;

            if (teleported)
            {
                if (topCloth) topCloth.ClearTransformMotion();
                if (pantsCloth) pantsCloth.ClearTransformMotion();
                springOffset = springVel = Vector3.zero;
            }

            if (!motor) motor = GetComponentInParent<RiderMotor>();
            var vel = motor && motor.Body ? motor.Body.linearVelocity : Vector3.zero;
            float fit = RiderStyle.FitAmount(lastStyle.JacketFit);
            bool hasHood = lastStyle.Top == TopStyle.Hoodie;
            bool tucked = motor && motor.Tuck > 0.45f;
            bool airborne = motor && !motor.Grounded && !motor.Carried;

            LooseClothBuilder.ComputeWindFlutter(
                Breeze.Wind, vel, fit, hasHood, tucked, airborne, Time.time,
                out var extAccel, out var randAccel, out float windSpeed);

            if (topCloth)
            {
                topCloth.externalAcceleration = extAccel;
                topCloth.randomAcceleration = randAccel;
                topCloth.damping = Mathf.Lerp(0.42f, 0.32f, Mathf.Clamp01(windSpeed / 24f));
            }
            if (pantsCloth)
            {
                float pFit = RiderStyle.FitAmount(lastStyle.PantsFit);
                float pScale = Mathf.Lerp(0.68f, 0.96f, pFit);
                pantsCloth.externalAcceleration = extAccel * pScale;
                pantsCloth.randomAcceleration = randAccel * (pScale * 0.9f);
            }

            if (fallbackActive && Time.deltaTime > 1e-5f)
                StepFallbackSpring(extAccel, windSpeed, Time.deltaTime);
        }

        void StepFallbackSpring(Vector3 extAccelWorld, float windSpeed, float dt)
        {
            dt = Mathf.Min(dt, 0.05f);
            var target = Vector3.ClampMagnitude(extAccelWorld * 0.015f, 0.25f);
            springVel += ((target - springOffset) * 55f - springVel * 7.5f) * dt;
            springOffset = Vector3.ClampMagnitude(springOffset + springVel * dt, 0.35f);

            var localDisp = transform.InverseTransformVector(springOffset);
            float t = Time.time * (5.5f + windSpeed * 0.45f);
            float flutter = Mathf.Clamp01(windSpeed / 16f) * 0.35f;

            ApplyWobble(topMesh, topBaseVerts, topWorkVerts, topFree, localDisp, t, flutter);
            ApplyWobble(pantsMesh, pantsBaseVerts, pantsWorkVerts, pantsFree, localDisp, t * 1.15f, flutter);
        }

        static void ApplyWobble(Mesh mesh, Vector3[] baseVerts, Vector3[] workVerts, float[] free,
                                Vector3 localDisp, float phase, float flutter)
        {
            if (!mesh || baseVerts == null || free == null) return;
            for (int i = 0; i < baseVerts.Length; i++)
            {
                float f = free[i];
                if (f <= 1e-4f)
                {
                    workVerts[i] = baseVerts[i];
                    continue;
                }
                float wave = Mathf.Sin(phase + baseVerts[i].x * 14f + baseVerts[i].z * 11f) * flutter;
                workVerts[i] = baseVerts[i] + localDisp * (f * 3.5f) + new Vector3(0f, wave * f * 0.35f, wave * f * 0.55f);
            }
            mesh.vertices = workVerts;
        }

        void DestroyShellObjects()
        {
            void DropObj(ref GameObject go)
            {
                if (!go) return;
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
                go = null;
            }
            void DropMesh(ref Mesh m)
            {
                if (!m) return;
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
                m = null;
            }
            topCloth = null;
            pantsCloth = null;
            topRenderer = null;
            pantsRenderer = null;
            DropObj(ref topShellGo);
            DropObj(ref pantsShellGo);
            DropMesh(ref topMesh);
            DropMesh(ref pantsMesh);
        }

        void OnDestroy()
        {
            DestroyShellObjects();
            if (headOnlyMesh)
            {
                if (Application.isPlaying) Destroy(headOnlyMesh);
                else DestroyImmediate(headOnlyMesh);
                headOnlyMesh = null;
            }
        }
    }

    /// <summary>
    /// Pure mesh-building and Cloth-coefficient logic for LooseCloth, separated from MonoBehaviour
    /// lifecycle so EditMode tests can exercise every fit, cut, pocket, hood and coefficient rule.
    /// </summary>
    public static class LooseClothBuilder
    {
        public struct Landmarks
        {
            public float pelvisY, spine1Y, spine2Y, spine3Y, neckY;
            public float shoulderX, elbowX, wristX;
            public float thighX, kneeY, ankleY, trunkZ;
            public Vector3 upperArmL, lowerArmL, handL;
            public Vector3 thighL, calfL, footL;
            public int pelvisIdx, spine1Idx, spine3Idx, neckIdx, thighLIdx, thighRIdx, calfLIdx, calfRIdx;

            public static Landmarks Default() => new()
            {
                pelvisY = 0.95f, spine1Y = 1.05f, spine2Y = 1.18f, spine3Y = 1.32f, neckY = 1.50f,
                shoulderX = 0.175f, elbowX = 0.43f, wristX = 0.68f,
                thighX = 0.10f, kneeY = 0.50f, ankleY = 0.11f, trunkZ = -0.025f,
                upperArmL = new Vector3(-0.175f, 1.40f, -0.03f),
                lowerArmL = new Vector3(-0.43f, 1.38f, -0.04f),
                handL = new Vector3(-0.68f, 1.37f, -0.03f),
                thighL = new Vector3(-0.10f, 0.90f, -0.025f),
                calfL = new Vector3(-0.105f, 0.50f, -0.04f),
                footL = new Vector3(-0.108f, 0.11f, -0.075f),
                pelvisIdx = 0, spine1Idx = 0, spine3Idx = 0, neckIdx = 0,
                thighLIdx = 0, thighRIdx = 0, calfLIdx = 0, calfRIdx = 0
            };

            public static Landmarks FromRig(Transform[] smrBones, Transform[] skinBones, Vector3[] restPos)
            {
                var lm = Default();
                if (restPos != null && restPos.Length >= (int)SkinBody.Bone.FootR + 1)
                {
                    Vector3 R(SkinBody.Bone b) => restPos[(int)b];
                    lm.pelvisY = R(SkinBody.Bone.Pelvis).y;
                    lm.spine1Y = R(SkinBody.Bone.Spine1).y;
                    lm.spine2Y = R(SkinBody.Bone.Spine2).y;
                    lm.spine3Y = R(SkinBody.Bone.Spine3).y;
                    lm.neckY = R(SkinBody.Bone.Neck).y;
                    lm.trunkZ = R(SkinBody.Bone.Pelvis).z;
                    lm.upperArmL = R(SkinBody.Bone.UpperArmL);
                    lm.lowerArmL = R(SkinBody.Bone.LowerArmL);
                    lm.handL = R(SkinBody.Bone.HandL);
                    lm.shoulderX = Mathf.Max(0.11f, Mathf.Abs(lm.upperArmL.x));
                    lm.elbowX = Mathf.Max(lm.shoulderX + 0.12f, Mathf.Abs(lm.lowerArmL.x));
                    lm.wristX = Mathf.Max(lm.elbowX + 0.12f, Mathf.Abs(lm.handL.x));
                    lm.thighL = R(SkinBody.Bone.ThighL);
                    lm.calfL = R(SkinBody.Bone.CalfL);
                    lm.footL = R(SkinBody.Bone.FootL);
                    lm.thighX = Mathf.Max(0.06f, Mathf.Abs(lm.thighL.x));
                    lm.kneeY = lm.calfL.y;
                    lm.ankleY = lm.footL.y;
                }

                if (smrBones != null && skinBones != null && skinBones.Length >= (int)SkinBody.Bone.FootR + 1)
                {
                    int Find(SkinBody.Bone b)
                    {
                        var target = skinBones[(int)b];
                        if (!target) return 0;
                        for (int i = 0; i < smrBones.Length; i++)
                            if (smrBones[i] == target) return i;
                        return 0;
                    }
                    lm.pelvisIdx = Find(SkinBody.Bone.Pelvis);
                    lm.spine1Idx = Find(SkinBody.Bone.Spine1);
                    lm.spine3Idx = Find(SkinBody.Bone.Spine3);
                    lm.neckIdx = Find(SkinBody.Bone.Neck);
                    lm.thighLIdx = Find(SkinBody.Bone.ThighL);
                    lm.thighRIdx = Find(SkinBody.Bone.ThighR);
                    lm.calfLIdx = Find(SkinBody.Bone.CalfL);
                    lm.calfRIdx = Find(SkinBody.Bone.CalfR);
                }
                return lm;
            }
        }

        public struct ShellResult
        {
            public Mesh TopMesh;
            public Mesh PantsMesh;
            public float TopHemMinY;
            public float PantsHemMinY;
            public float TallTeeSleeveCutX;
        }

        /// <summary>
        /// Computes the exact similarity transform from mesh bind-pose space into SkinBody's T-pose
        /// body space (+y up, +z front, +x right, y=0 snow) using bindposes and rest bones.
        /// Works regardless of current animated pose or height scaling.
        /// </summary>
        public static Matrix4x4 ComputeMeshToBody(
            Transform[] smrBones, Matrix4x4[] bindposes,
            Transform[] skinBones, Vector3[] restPositions, Quaternion[] restRotations)
        {
            if (smrBones == null || bindposes == null || skinBones == null
                || restPositions == null || restRotations == null
                || skinBones.Length <= (int)SkinBody.Bone.Head
                || restPositions.Length <= (int)SkinBody.Bone.Head
                || restRotations.Length <= (int)SkinBody.Bone.Head)
                return Matrix4x4.identity;

            int pelvisK = FindBone(smrBones, skinBones[(int)SkinBody.Bone.Pelvis]);
            int headK = FindBone(smrBones, skinBones[(int)SkinBody.Bone.Head]);
            if (pelvisK < 0 || headK < 0 || pelvisK >= bindposes.Length || headK >= bindposes.Length)
                return Matrix4x4.identity;

            var invPelvis = bindposes[pelvisK].inverse;
            var invHead = bindposes[headK].inverse;
            var pelvisMesh = invPelvis.MultiplyPoint3x4(Vector3.zero);
            var headMesh = invHead.MultiplyPoint3x4(Vector3.zero);

            float meshSpan = (headMesh - pelvisMesh).magnitude;
            float bodySpan = (restPositions[(int)SkinBody.Bone.Head] - restPositions[(int)SkinBody.Bone.Pelvis]).magnitude;
            float scale = meshSpan > 1e-5f ? bodySpan / meshSpan : 1f;

            var fwdM = invPelvis.MultiplyVector(Vector3.forward);
            var upM = invPelvis.MultiplyVector(Vector3.up);
            if (fwdM.sqrMagnitude < 1e-8f || upM.sqrMagnitude < 1e-8f)
                return Matrix4x4.identity;

            var qPelvisMesh = Quaternion.LookRotation(fwdM.normalized, upM.normalized);
            var qPelvisBody = restRotations[(int)SkinBody.Bone.Pelvis];
            var rot = qPelvisBody * Quaternion.Inverse(qPelvisMesh);
            var translation = restPositions[(int)SkinBody.Bone.Pelvis] - rot * (pelvisMesh * scale);
            return Matrix4x4.TRS(translation, rot, Vector3.one * scale);
        }

        static int FindBone(Transform[] smrBones, Transform target)
        {
            if (!target) return -1;
            for (int i = 0; i < smrBones.Length; i++)
                if (smrBones[i] == target) return i;
            return -1;
        }

        /// <summary>Creates a runtime copy keeping only submesh 0 (head + neck skin), tucking the lower neck slightly in.</summary>
        public static Mesh BuildHeadOnlyMesh(Mesh source, Matrix4x4 meshToBody, in Landmarks lm)
        {
            var bodyToMesh = meshToBody.inverse;
            var srcVerts = source.vertices;
            var srcNorms = source.normals;
            var srcUvs = source.uv;
            var srcWeights = source.boneWeights;
            var tris0 = source.subMeshCount > 0 ? source.GetTriangles(0) : System.Array.Empty<int>();

            var verts = new List<Vector3>(tris0.Length / 2);
            var norms = new List<Vector3>(tris0.Length / 2);
            var uvs = new List<Vector2>(tris0.Length / 2);
            var weights = new List<BoneWeight>(tris0.Length / 2);
            var outTris = new int[tris0.Length];
            var map = new Dictionary<int, int>();

            bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;
            bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;
            bool hasWeights = srcWeights != null && srcWeights.Length == srcVerts.Length;

            for (int i = 0; i < tris0.Length; i++)
            {
                int old = tris0[i];
                if (!map.TryGetValue(old, out int idx))
                {
                    idx = verts.Count;
                    var v = srcVerts[old];
                    var p = meshToBody.MultiplyPoint3x4(v);
                    // Tuck the very bottom of the neck slightly inward so skin stays hidden under loose collars.
                    if (p.y < lm.neckY - 0.015f)
                    {
                        float tuck = SmoothStep(lm.neckY - 0.015f, lm.neckY - 0.045f, p.y);
                        var d = new Vector2(p.x, p.z - lm.trunkZ);
                        if (d.sqrMagnitude > 1e-6f)
                        {
                            var shrunk = new Vector2(0f, lm.trunkZ) + d * Mathf.Lerp(1f, 0.88f, tuck);
                            p.x = shrunk.x;
                            p.z = shrunk.y;
                            v = bodyToMesh.MultiplyPoint3x4(p);
                        }
                    }
                    verts.Add(v);
                    norms.Add(hasNorms ? srcNorms[old] : Vector3.up);
                    uvs.Add(hasUvs ? srcUvs[old] : Vector2.zero);
                    if (hasWeights) weights.Add(srcWeights[old]);
                    map[old] = idx;
                }
                outTris[i] = idx;
            }

            var mesh = new Mesh
            {
                name = source.name + " HeadOnly",
                indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            if (hasWeights) mesh.boneWeights = weights.ToArray();
            mesh.bindposes = source.bindposes;
            mesh.SetTriangles(outTris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        class WorkMesh
        {
            public readonly List<Vector3> verts = new();
            public readonly List<Vector3> norms = new();
            public readonly List<Vector2> uvs = new();
            public readonly List<BoneWeight> weights = new();
            public readonly List<Vector3> body = new();
            public readonly List<bool> isHarness = new();
            public readonly List<int>[] subTris = { new(), new(), new() };
            public bool hasWeights;
        }

        /// <summary>Builds deformed, weight-smoothed Top and Pants shell meshes for the given RiderStyle.</summary>
        public static ShellResult BuildShells(Mesh source, Matrix4x4 meshToBody, in Landmarks landmarks, in RiderStyle riderStyle)
        {
            var lm = landmarks; var style = riderStyle;   // copies: lambdas below cannot capture 'in' parameters
            var bodyToMesh = meshToBody.inverse;
            var srcVerts = source.vertices;
            var srcNorms = source.normals;
            var srcUvs = source.uv;
            var srcWeights = source.boneWeights;
            bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;
            bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;
            bool hasWeights = srcWeights != null && srcWeights.Length == srcVerts.Length;

            var srcBody = new Vector3[srcVerts.Length];
            for (int i = 0; i < srcVerts.Length; i++)
                srcBody[i] = meshToBody.MultiplyPoint3x4(srcVerts[i]);

            // ------------------------------------------------------------
            // 1. PANTS SHELL (built first so the jacket hem knows the baggy hip envelope)
            // ------------------------------------------------------------
            var pants = new WorkMesh { hasWeights = hasWeights };
            var pantsRemap = new Dictionary<int, int>();

            int AddVert(WorkMesh wm, Dictionary<int, int> remap, int old, bool harnessFlag)
            {
                if (remap.TryGetValue(old, out int idx))
                {
                    if (!harnessFlag) wm.isHarness[idx] = false;
                    return idx;
                }
                idx = wm.verts.Count;
                wm.verts.Add(srcVerts[old]);
                wm.norms.Add(hasNorms ? srcNorms[old] : Vector3.up);
                wm.uvs.Add(hasUvs ? srcUvs[old] : Vector2.zero);
                if (hasWeights) wm.weights.Add(srcWeights[old]);
                wm.body.Add(srcBody[old]);
                wm.isHarness.Add(harnessFlag);
                remap[old] = idx;
                return idx;
            }

            int subCount = source.subMeshCount;
            // Submesh 2 -> Pants main (outSub 0); Submesh 4 with centroid.y < 0.50 -> Gaiter cuff (outSub 2).
            if (subCount > 2)
            {
                var tris2 = source.GetTriangles(2);
                for (int t = 0; t < tris2.Length; t += 3)
                {
                    pants.subTris[0].Add(AddVert(pants, pantsRemap, tris2[t], false));
                    pants.subTris[0].Add(AddVert(pants, pantsRemap, tris2[t + 1], false));
                    pants.subTris[0].Add(AddVert(pants, pantsRemap, tris2[t + 2], false));
                }
            }
            if (subCount > 4)
            {
                var tris4 = source.GetTriangles(4);
                for (int t = 0; t < tris4.Length; t += 3)
                {
                    int a = tris4[t], b = tris4[t + 1], c = tris4[t + 2];
                    float cy = (srcBody[a].y + srcBody[b].y + srcBody[c].y) / 3f;
                    if (cy < 0.50f)
                    {
                        // Re-tag gaiter to main pants colour when baggy/wide so the full flared cuff reads cleanly over boots.
                        int targetSub = style.PantsFit >= ClothingFit.Regular || style.Pants != PantsStyle.Straight ? 0 : 2;
                        pants.subTris[targetSub].Add(AddVert(pants, pantsRemap, a, false));
                        pants.subTris[targetSub].Add(AddVert(pants, pantsRemap, b, false));
                        pants.subTris[targetSub].Add(AddVert(pants, pantsRemap, c, false));
                    }
                }
            }

            float pantsHemMinY = DeformPants(pants, lm, style, bodyToMesh);
            if (style.Pants == PantsStyle.Cargo && pants.verts.Count > 0)
                AddCargoPockets(pants, lm, style, bodyToMesh);

            int pantsSmoothPasses = style.PantsFit switch
            {
                ClothingFit.Tight => 0,
                ClothingFit.Regular => 2,
                ClothingFit.Baggy => 4,
                _ => 6
            } + (style.Pants == PantsStyle.Baggy ? 1 : 0);
            if (hasWeights && pantsSmoothPasses > 0)
                SmoothWeights(pants, pantsSmoothPasses, p => p.y < lm.pelvisY - 0.02f);
            RecomputeNormals(pants);

            // Measure the displaced pants hip/upper-thigh envelope so the jacket/tee hem always clears it.
            const int EnvelopeBuckets = 36;
            var pantsEnvelope = MeasureRadialEnvelope(pants.body, lm.trunkZ, lm.pelvisY - 0.34f, lm.pelvisY + 0.08f, EnvelopeBuckets);

            // ------------------------------------------------------------
            // 2. TOP SHELL (Jacket / Hoodie / Tall-Tee)
            // ------------------------------------------------------------
            var top = new WorkMesh { hasWeights = hasWeights };
            var topRemap = new Dictionary<int, int>();
            float topFit = RiderStyle.FitAmount(style.JacketFit);
            float sleeveCutX = Mathf.Lerp(lm.elbowX - 0.015f, lm.elbowX + 0.055f, topFit);

            void CopyTopSubmesh(int srcSub)
            {
                if (subCount <= srcSub) return;
                var tris = source.GetTriangles(srcSub);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    var mid = (srcBody[a] + srcBody[b] + srcBody[c]) / 3f;
                    if (srcSub == 4 && mid.y < 0.50f) continue;     // pant gaiter handled above

                    bool harness = (srcSub == 3 || srcSub == 4) && hasUvs
                                   && srcUvs[a].sqrMagnitude < 1e-10f
                                   && srcUvs[b].sqrMagnitude < 1e-10f
                                   && srcUvs[c].sqrMagnitude < 1e-10f;

                    // Drop the backpack waist/hip belt on hoodies and tall-tees so the hem drapes freely.
                    if (harness && style.Top != TopStyle.Jacket && mid.y < lm.spine1Y + 0.07f)
                        continue;
                    // No pack worn: no pack straps on the coat either.
                    if (harness && !style.Backpack)
                        continue;

                    int outSub = srcSub == 1 ? 0 : srcSub == 3 ? 1 : 2;

                    if (style.Top == TopStyle.Hoodie || style.Top == TopStyle.TallTee)
                    {
                        // Pullover look: fold front zipper triangles into main garment fabric.
                        bool frontZip = srcSub == 4 && !harness && mid.z > lm.trunkZ + 0.04f && Mathf.Abs(mid.x) < 0.025f;
                        if (frontZip) outSub = 0;
                    }

                    if (style.Top == TopStyle.TallTee && !harness)
                    {
                        // Tall-tee has a clean solid jersey body (accent kept at collar rim & hem band only).
                        if (srcSub == 3 && mid.y > lm.spine1Y + 0.02f && mid.y < lm.neckY - 0.03f)
                            outSub = 0;
                        // Forearms past the elbow become the fitted dark thermal base layer under the tee.
                        if (Mathf.Abs(mid.x) > sleeveCutX && mid.y > lm.spine3Y - 0.16f)
                            outSub = 2;
                    }

                    top.subTris[outSub].Add(AddVert(top, topRemap, a, harness));
                    top.subTris[outSub].Add(AddVert(top, topRemap, b, harness));
                    top.subTris[outSub].Add(AddVert(top, topRemap, c, harness));
                }
            }

            CopyTopSubmesh(1);
            CopyTopSubmesh(3);
            CopyTopSubmesh(4);

            float topHemMinY = DeformTop(top, lm, style, pantsEnvelope, sleeveCutX, bodyToMesh);
            if (style.Top == TopStyle.Hoodie && top.verts.Count > 0)
            {
                AddKangarooSeams(top, lm, bodyToMesh);
                AddHood(top, lm, style, bodyToMesh);
                AddHoodCowl(top, lm, style, bodyToMesh);
            }

            int topSmoothPasses = style.JacketFit switch
            {
                ClothingFit.Tight => 0,
                ClothingFit.Regular => 2,
                ClothingFit.Baggy => 4,
                _ => 6
            };
            if (hasWeights)
            {
                SoftenSkirtHemWeights(top, lm, topHemMinY);
                if (topSmoothPasses > 0)
                    SmoothWeights(top, topSmoothPasses, p => p.y < lm.neckY - 0.05f);
            }
            RecomputeNormals(top);

            return new ShellResult
            {
                TopMesh = FinaliseMesh(top, source.name + " TopShell", source.bindposes),
                PantsMesh = FinaliseMesh(pants, source.name + " PantsShell", source.bindposes),
                TopHemMinY = topHemMinY,
                PantsHemMinY = pantsHemMinY,
                TallTeeSleeveCutX = sleeveCutX
            };
        }

        static float DeformPants(WorkMesh pm, in Landmarks lm, in RiderStyle style, Matrix4x4 bodyToMesh)
        {
            if (pm.verts.Count == 0) return lm.ankleY + 0.06f;

            float pFit = RiderStyle.FitAmount(style.PantsFit);
            float styleBonus = style.Pants switch
            {
                PantsStyle.Straight => 0f,
                PantsStyle.Baggy => 0.24f,
                _ => 0.15f      // Cargo
            };
            float loose = Mathf.Clamp(pFit + styleBonus, 0f, 1.18f);
            float build = style.BuildScale;
            float hemDrop = Mathf.Lerp(0f, 0.035f, Mathf.Clamp01(loose));
            float crotchDrop = Mathf.Lerp(0f, 0.052f, Mathf.Clamp01(loose));

            float minOrigY = float.MaxValue;
            for (int i = 0; i < pm.body.Count; i++)
                if (pm.body[i].y < minOrigY) minOrigY = pm.body[i].y;

            float minOutY = float.MaxValue;
            for (int i = 0; i < pm.verts.Count; i++)
            {
                var p = pm.body[i];
                float legSign = p.x >= 0f ? 1f : -1f;

                // Build width scaling around body midline.
                p.x *= Mathf.Lerp(1f, build, 0.72f);
                p.z = lm.trunkZ + (p.z - lm.trunkZ) * Mathf.Lerp(1f, build, 0.50f);

                float hipLine = lm.pelvisY - 0.10f;
                if (p.y >= hipLine)
                {
                    // Waist/hip seat zone: widen seat and outer hips, tapering cleanly near waistband.
                    float seatT = 1f - SmoothStep(lm.pelvisY - 0.02f, lm.pelvisY + 0.06f, p.y);
                    var rad = new Vector2(p.x, p.z - lm.trunkZ);
                    float r = rad.magnitude;
                    if (r > 1e-4f)
                    {
                        float backBoost = p.z < lm.trunkZ ? 1.25f : 1f;
                        float add = loose * 0.020f * seatT * backBoost;
                        var moved = new Vector2(0f, lm.trunkZ) + rad / r * (r + add);
                        p.x = moved.x;
                        p.z = moved.y;
                    }
                }
                else
                {
                    // Leg tube from thigh down to boot cuff.
                    float tLeg = Mathf.InverseLerp(lm.ankleY + 0.08f, hipLine, p.y);      // 0 at ankle, 1 at hip
                    float legX = legSign * Mathf.Lerp(Mathf.Abs(lm.footL.x), lm.thighX, tLeg) * Mathf.Lerp(1f, build, 0.55f);
                    float legZ = Mathf.Lerp(lm.footL.z + 0.015f, lm.trunkZ, tLeg);
                    var rad = new Vector2(p.x - legX, p.z - legZ);
                    float r = rad.magnitude;
                    if (r > 1e-4f)
                    {
                        float down = 1f - tLeg;
                        // Roomy through the thigh, knee and calf, then gathered on the boot: no bell bottoms.
                        // The width falls straight from the thigh, so it adds less at the knee than a balloon would.
                        float extra = loose * Mathf.Lerp(0.016f, 0.044f, SmoothStep(0.05f, 0.4f, down)) * LegLooseness(down);
                        float minBootClear = Mathf.Lerp(0.078f, 0.088f, Mathf.Clamp01(loose)) * SmoothStep(0.55f, 0.92f, down);
                        // Gentle horizontal stacking folds just above the ski boot cuff when baggy.
                        float stackZone = SmoothStep(0.55f, 0.85f, down) * (1f - SmoothStep(0.95f, 1f, down));
                        // Each fold runs its own way round the leg: not rings on a spring.
                        float way = Mathf.Atan2(rad.y, rad.x);
                        float stackWave = loose > 0.30f
                            ? Mathf.Sin((p.y - minOrigY) * 58f + 1.3f * Mathf.Sin(way + legSign) + 0.7f * Mathf.Sin(2f * way + 2f)) * 0.008f * loose * stackZone
                            : 0f;
                        // Long soft folds hanging down the thigh and knee.
                        stackWave += Mathf.Sin(way * 5f + p.y * 6f + legSign) * 0.0045f * loose * SmoothStep(0.1f, 0.4f, down) * (1f - stackZone);
                        float targetR = Mathf.Max(r + extra, minBootClear) + stackWave;
                        // Prevent left/right inner thighs from intersecting across x = 0.
                        var dir = rad / r;
                        var moved = new Vector2(legX, legZ) + dir * targetR;
                        float minInner = Mathf.Lerp(0.008f, 0.004f, down);
                        if (legSign > 0f && moved.x < minInner) moved.x = minInner;
                        if (legSign < 0f && moved.x > -minInner) moved.x = -minInner;
                        p.x = moved.x;
                        p.z = moved.y;
                    }

                    // Drop-crotch sag for baggy/oversized freeride pants.
                    float inseamMask = (1f - SmoothStep(0.02f, 0.11f, Mathf.Abs(p.x)))
                                       * SmoothStep(lm.kneeY + 0.12f, hipLine, p.y);
                    p.y -= crotchDrop * inseamMask;

                    // Lower the hem over the ski boot cuff top so pants stack onto the boot cleanly.
                    float cuffDropT = SmoothStep(lm.kneeY - 0.05f, minOrigY, p.y);
                    p.y -= hemDrop * cuffDropT * cuffDropT;
                    // Its weight settles on the boot: the cloth above the cuff slumps down over it.
                    float settled = Mathf.InverseLerp(lm.ankleY + 0.08f, hipLine, p.y);
                    p.y -= 0.028f * Mathf.Clamp01(loose) * SmoothStep(0.42f, 0.22f, settled) * SmoothStep(0.03f, 0.13f, settled);

                    // The lower end goes round the outside of the boot's cuff, about the shin it turns with, and never
                    // hangs lower than the cuff does.
                    var ankle = new Vector3(legSign * Mathf.Abs(lm.footL.x), lm.footL.y, lm.footL.z);
                    var shinUp = (new Vector3(legSign * Mathf.Abs(lm.calfL.x), lm.calfL.y, lm.calfL.z) - ankle).normalized;
                    float low = Vector3.Dot(p - ankle, shinUp);
                    if (low < BootFit.HemLow) p += shinUp * (BootFit.HemLow - low);
                    else if (low < BootFit.HemLow + 0.05f && cuffDropT > 0.98f) p -= shinUp * (low - BootFit.HemLow);
                    p = BootFit.OverCuff(p, ankle, shinUp);
                }

                if (p.y < minOutY) minOutY = p.y;
                pm.body[i] = p;
                pm.verts[i] = bodyToMesh.MultiplyPoint3x4(p);
            }
            return minOutY < float.MaxValue ? minOutY : lm.ankleY + 0.04f;
        }

        /// <summary>
        /// How much of a top's looseness applies at this height, 0..1: none at the collar, all of it through the body,
        /// and almost none at a jacket's or hoodie's gathered hem (a tee keeps about half).
        /// </summary>
        public static float BodyLooseness(float y, float hemY, float neckY, bool openHem)
        {
            float collar = SmoothStep(neckY - 0.05f, neckY - 0.17f, y);
            float gather = SmoothStep(hemY + 0.015f, hemY + 0.12f, y);
            return collar * Mathf.Lerp(openHem ? 0.5f : 0.04f, 1f, gather);
        }

        /// <summary>How much of the trousers' looseness applies this far down the leg (0 hip, 1 ankle): the cuff is gathered on the boot.</summary>
        public static float LegLooseness(float down) => Mathf.Lerp(1f, 0.1f, SmoothStep(0.86f, 0.97f, down));

        static float DeformTop(WorkMesh tm, in Landmarks lm, in RiderStyle style,
                               float[] pantsEnvelope, float sleeveCutX, Matrix4x4 bodyToMesh)
        {
            if (tm.verts.Count == 0) return lm.pelvisY - 0.12f;

            float fit = RiderStyle.FitAmount(style.JacketFit);
            float build = style.BuildScale;
            // A loose jacket or hoodie is loose in the body only: its hem is gathered on the hips and its collar on the
            // neck, so the spare cloth hangs over the hem instead of flaring out like a skirt. A tee's hem is open but straight.
            bool tee = style.Top == TopStyle.TallTee;
            float hemDrop = tee ? fit * 0.09f + 0.095f : fit * 0.045f + (style.Top == TopStyle.Hoodie ? 0.015f : 0f);

            float minTrunkY = float.MaxValue;
            for (int i = 0; i < tm.body.Count; i++)
            {
                var q = tm.body[i];
                if (Mathf.Abs(q.x) < lm.shoulderX + 0.08f && q.y < minTrunkY)
                    minTrunkY = q.y;
            }
            if (minTrunkY > lm.pelvisY) minTrunkY = lm.pelvisY - 0.06f;

            // Measure chest radial envelope so baggy jackets/hoodies/tall-tees hang straight down
            // instead of cinching inward at the waist.
            const int Buckets = 36;
            var chestEnv = MeasureRadialEnvelope(tm.body, lm.trunkZ, lm.spine2Y, lm.spine3Y + 0.04f, Buckets, maxAbsX: lm.shoulderX + 0.05f);

            float minOutY = float.MaxValue;
            for (int i = 0; i < tm.verts.Count; i++)
            {
                var p = tm.body[i];
                float absX = Mathf.Abs(p.x);
                bool harness = tm.isHarness[i];

                // Build width scaling on torso & shoulders (tapered near collar so neck opening stays snug).
                float collarGuard = SmoothStep(lm.neckY - 0.01f, lm.neckY - 0.09f, p.y);
                float xBuild = Mathf.Lerp(1f, build, 0.78f * collarGuard);
                float zBuild = Mathf.Lerp(1f, build, 0.55f * collarGuard);

                // Smoothly separate trunk vs sleeve.
                float sleeveT = SmoothStep(lm.shoulderX + 0.01f, lm.shoulderX + 0.085f, absX)
                                * SmoothStep(lm.spine3Y - 0.18f, lm.spine3Y - 0.03f, p.y);

                // --- Trunk deformation ---
                var trunkP = p;
                trunkP.x *= xBuild;
                trunkP.z = lm.trunkZ + (trunkP.z - lm.trunkZ) * zBuild;

                if (sleeveT < 0.999f)
                {
                    float neckFade = p.y > lm.neckY - 0.075f && absX < 0.13f
                        ? SmoothStep(0.072f, 0.125f, new Vector2(p.x, p.z - lm.trunkZ).magnitude)
                        : 1f;
                    float down = SmoothStep(lm.neckY - 0.06f, minTrunkY, p.y);
                    float body = BodyLooseness(p.y, minTrunkY, lm.neckY, tee);

                    // Lengthen jacket / hoodie / tall-tee hem smoothly downward past the hips.
                    float dropT = SmoothStep(lm.spine2Y + 0.02f, minTrunkY, p.y);
                    float yShift = harness ? 0f : hemDrop * dropT * dropT;
                    trunkP.y -= yShift;
                    // The spare length slumps over the gathered hem.
                    if (!harness && !tee)
                    {
                        float above = p.y - minTrunkY;
                        trunkP.y -= 0.036f * fit * SmoothStep(0.02f, 0.075f, above) * SmoothStep(0.26f, 0.09f, above);
                    }

                    var rad = new Vector2(trunkP.x, trunkP.z - lm.trunkZ);
                    float r = rad.magnitude;
                    if (r > 1e-4f)
                    {
                        float chestRef = SampleEnvelope(chestEnv, rad) * Mathf.Lerp(1f, build, 0.65f);
                        float hangFactor = Mathf.Clamp01(fit * 0.92f + (style.Top == TopStyle.TallTee ? 0.25f : 0f));
                        float baseR = Mathf.Lerp(r, Mathf.Max(r, chestRef * 0.985f), hangFactor * down * neckFade * body);
                        // Little over the chest, where it lies on the body; the spare width shows lower down.
                        float add = (0.006f + fit * Mathf.Lerp(0.008f, 0.05f, SmoothStep(0.2f, 0.85f, down)) * body) * neckFade;
                        if (!harness)
                        {
                            // Folds hanging from the shoulders, deeper the further down they get.
                            float way = Mathf.Atan2(rad.y, rad.x);
                            add += fit * 0.0085f * SmoothStep(0.25f, 0.8f, down) * body
                                   * (Mathf.Sin(way * 7f + 1.1f * Mathf.Sin(way * 2f + 0.6f)) + 0.5f * Mathf.Sin(way * 11f + trunkP.y * 9f + 2f));
                        }
                        if (tee) add += 0.008f * down * neckFade;
                        if (harness) add += 0.011f + 0.026f * fit * body;     // over the folds, not in them

                        // Kangaroo pouch puff on lower front of Hoodie.
                        if (style.Top == TopStyle.Hoodie && !harness && trunkP.z > lm.trunkZ + 0.05f && Mathf.Abs(trunkP.x) < 0.135f)
                        {
                            float kx = 1f - SmoothStep(0.06f, 0.135f, Mathf.Abs(trunkP.x));
                            float ky = SmoothStep(minTrunkY - hemDrop + 0.03f, minTrunkY - hemDrop + 0.11f, trunkP.y)
                                       * (1f - SmoothStep(lm.spine1Y + 0.02f, lm.spine2Y - 0.02f, trunkP.y));
                            add += 0.016f * kx * ky;
                        }

                        float targetR = baseR + add;

                        // Guarantee the lower hem clears the baggy pants envelope underneath.
                        if (trunkP.y < lm.pelvisY + 0.08f && pantsEnvelope != null)
                        {
                            float clearR = SampleEnvelope(pantsEnvelope, rad) + (harness ? 0.030f : 0.022f);   // enough that a bent hip does not poke through
                            float clearBlend = SmoothStep(lm.pelvisY + 0.08f, lm.pelvisY - 0.04f, trunkP.y);
                            targetR = Mathf.Max(targetR, Mathf.Lerp(targetR, clearR, clearBlend));
                        }

                        var moved = new Vector2(0f, lm.trunkZ) + rad / r * targetR;
                        trunkP.x = moved.x;
                        trunkP.z = moved.y;
                    }
                }

                // --- Sleeve deformation ---
                var sleeveP = p;
                if (sleeveT > 0.001f)
                {
                    float armSign = p.x >= 0f ? 1f : -1f;
                    float along = Mathf.InverseLerp(lm.shoulderX, lm.wristX - 0.025f, absX);
                    float armY = along < 0.5f
                        ? Mathf.Lerp(lm.upperArmL.y, lm.lowerArmL.y, along * 2f)
                        : Mathf.Lerp(lm.lowerArmL.y, lm.handL.y, (along - 0.5f) * 2f);
                    float armZ = along < 0.5f
                        ? Mathf.Lerp(lm.upperArmL.z, lm.lowerArmL.z, along * 2f)
                        : Mathf.Lerp(lm.lowerArmL.z, lm.handL.z, (along - 0.5f) * 2f);

                    var radYZ = new Vector2(p.y - armY, p.z - armZ);
                    float r = radYZ.magnitude;
                    if (r > 1e-4f)
                    {
                        float extra;
                        if (style.Top == TopStyle.TallTee)
                        {
                            if (absX <= sleeveCutX)
                            {
                                // Wide open park tall-tee sleeve flaring near the elbow.
                                float teeAlong = Mathf.InverseLerp(lm.shoulderX, sleeveCutX, absX);
                                extra = (0.016f + fit * 0.038f) * SmoothStep(0f, 0.55f, teeAlong)
                                        + 0.014f * SmoothStep(0.75f, 1f, teeAlong);
                            }
                            else
                            {
                                // Tight thermal base layer on lower forearm underneath the tall-tee.
                                float baseT = SmoothStep(sleeveCutX, sleeveCutX + 0.025f, absX);
                                extra = Mathf.Lerp(0.004f, -0.008f, baseT);
                            }
                        }
                        else
                        {
                            // Jacket/hoodie sleeve: wide through the arm, gathered snugly at the wrist.
                            float cuffGather = Mathf.Lerp(1f, 0.08f, SmoothStep(0.74f, 0.96f, along));
                            extra = fit * Mathf.Lerp(0.014f, 0.042f, SmoothStep(0f, 0.72f, along)) * cuffGather;
                        }

                        var movedYZ = new Vector2(armY, armZ) + radYZ / r * Mathf.Max(0.028f, r + extra);
                        sleeveP.y = movedYZ.x;
                        sleeveP.z = movedYZ.y;

                        // Subtle downward fabric hang under loose sleeves.
                        if (style.Top != TopStyle.TallTee || absX <= sleeveCutX)
                            sleeveP.y -= fit * 0.016f * Mathf.Sin(Mathf.Clamp01(along) * Mathf.PI);
                        // Slack pushed up from the glove and caught in the crook of the elbow.
                        if (style.Top != TopStyle.TallTee)
                        {
                            float way = Mathf.Atan2(radYZ.y, radYZ.x);
                            float caught = Mathf.Max(SmoothStep(0.62f, 0.78f, along) * SmoothStep(0.97f, 0.9f, along),
                                                     0.7f * SmoothStep(0.36f, 0.48f, along) * SmoothStep(0.64f, 0.52f, along));
                            float ring = Mathf.Sin(absX * 150f + 1.4f * Mathf.Sin(way + armSign) + 0.8f * Mathf.Sin(way * 2f)) * 0.006f * fit * caught;
                            sleeveP.y += radYZ.x / r * ring; sleeveP.z += radYZ.y / r * ring;
                        }
                    }
                    // Shift sleeve slightly outward when broad build widens shoulders.
                    sleeveP.x = armSign * (absX + (build - 1f) * lm.shoulderX * 0.45f * (1f - along));
                }

                var finalP = Vector3.Lerp(trunkP, sleeveP, sleeveT);
                if (sleeveT < 0.25f && finalP.y < minOutY) minOutY = finalP.y;
                tm.body[i] = finalP;
                tm.verts[i] = bodyToMesh.MultiplyPoint3x4(finalP);
            }
            return minOutY < float.MaxValue ? minOutY : lm.pelvisY - 0.14f;
        }

        /// <summary>Highest front surface z of the deformed top near (x, y); the fallback if nothing is there.</summary>
        static float FrontSurfaceZ(WorkMesh tm, in Landmarks lm, float x, float y, float fallback)
        {
            float best = float.MinValue;
            for (int i = 0; i < tm.body.Count; i++)
            {
                var q = tm.body[i];
                if (tm.isHarness[i] || q.z <= lm.trunkZ) continue;
                if (Mathf.Abs(q.x - x) < 0.035f && Mathf.Abs(q.y - y) < 0.04f && q.z > best) best = q.z;
            }
            return best > float.MinValue ? best : fallback;
        }

        /// <summary>Two slanted accent seams down the front: the opening of the hoodie's kangaroo pouch, readable from the front.</summary>
        static void AddKangarooSeams(WorkMesh tm, in Landmarks lm, Matrix4x4 bodyToMesh)
        {
            var weight = SingleWeight(lm.spine1Idx);
            float yHi = lm.spine1Y + 0.01f, yLo = lm.pelvisY - 0.01f;
            foreach (float side in new[] { -1f, 1f })
            {
                float xHi = side * 0.115f, xLo = side * 0.072f;
                float zHi = FrontSurfaceZ(tm, lm, xHi, yHi, lm.trunkZ + 0.14f) + 0.004f;
                float zLo = FrontSurfaceZ(tm, lm, xLo, yLo, lm.trunkZ + 0.14f) + 0.004f;
                AddDrawstring(tm, new Vector3(xHi, yHi, zHi), new Vector3(xLo, yLo, zLo), 0.0055f, weight, bodyToMesh);
            }
        }

        /// <summary>
        /// A standing cowl collar around the neck (the hood's front half), dipping at the chin: this is
        /// what shows a hoodie from the front and side, where the folded hood behind the neck cannot be seen.
        /// </summary>
        static void AddHoodCowl(WorkMesh tm, in Landmarks lm, in RiderStyle style, Matrix4x4 bodyToMesh)
        {
            float fit = RiderStyle.FitAmount(style.JacketFit);
            float build = Mathf.Lerp(1f, style.BuildScale, 0.45f);
            const int seg = 20;
            float cz = lm.trunkZ + 0.008f;
            var weight = BlendWeights(SingleWeight(lm.spine3Idx), SingleWeight(lm.neckIdx), 0.55f);
            // Rows: base on the shoulders, body of the cowl, rolled rim (accent).
            float[] rowR = { 0.118f + fit * 0.02f, 0.104f + fit * 0.016f, 0.094f + fit * 0.01f };
            float[] rowY = { -0.050f, -0.012f, 0.020f };
            var grid = new int[3, seg + 1];
            for (int u = 0; u <= seg; u++)
            {
                float a = u / (float)seg * Mathf.PI * 2f;
                float sin = Mathf.Sin(a), cos = Mathf.Cos(a);               // cos > 0 is the front
                float dip = Mathf.Max(0f, cos) * 0.042f;                  // lower at the chin
                for (int v = 0; v < 3; v++)
                {
                    float r = rowR[v] * build;
                    var p = new Vector3(sin * r, lm.neckY + rowY[v] - (v == 0 ? 0f : dip * v * 0.5f), cz + cos * r * 0.92f);
                    grid[v, u] = PushVertex(tm, p, new Vector2(u / (float)seg, v * 0.5f), weight, bodyToMesh);
                }
            }
            for (int u = 0; u < seg; u++)
                for (int v = 0; v < 2; v++)
                {
                    float a = (u + 0.5f) / seg * Mathf.PI * 2f;
                    AddOrientedQuad(tm, v == 1 ? 1 : 0, grid[v, u], grid[v, u + 1], grid[v + 1, u + 1], grid[v + 1, u],
                                    new Vector3(Mathf.Sin(a), 0.25f, Mathf.Cos(a)), bodyToMesh);
                }
        }

        /// <summary>Adds a draped folded hood resting behind the neck/upper back plus front drawstrings.</summary>
        static void AddHood(WorkMesh tm, in Landmarks lm, in RiderStyle style, Matrix4x4 bodyToMesh)
        {
            float fit = RiderStyle.FitAmount(style.JacketFit);
            float build = style.BuildScale;
            const int uSegs = 20, vSegs = 10;
            float hoodWidth = (0.115f + fit * 0.032f) * Mathf.Lerp(1f, build, 0.45f);
            float hoodBack = 0.155f + fit * 0.055f;
            float hoodDrop = 0.125f + fit * 0.045f;
            float neckZ = lm.trunkZ + 0.008f;

            var grid = new int[vSegs + 1, uSegs + 1];
            var spineWeight = SingleWeight(lm.spine3Idx);
            var neckWeight = BlendWeights(spineWeight, SingleWeight(lm.neckIdx), 0.35f);

            for (int v = 0; v <= vSegs; v++)
            {
                float vt = v / (float)vSegs;    // 0: collar root, 0.55: back crest/fold, 0.8: thick rim, 1.0: inner lining
                for (int u = 0; u <= uSegs; u++)
                {
                    float ut = u / (float)uSegs;
                    float ang = Mathf.Lerp(-122f, 122f, ut) * Mathf.Deg2Rad;    // 0 is straight back (-z)
                    float sinA = Mathf.Sin(ang);
                    float cosA = Mathf.Cos(ang);                                // 1 at back, negative toward front collar
                    float backMask = Mathf.Clamp01((cosA + 0.35f) / 1.35f);

                    float x, y, z;
                    if (vt <= 0.65f)
                    {
                        float k = vt / 0.65f;
                        float arch = Mathf.Sin(k * Mathf.PI);
                        float width = Mathf.Lerp(0.088f * build, hoodWidth, SmoothStep(0f, 0.65f, k));
                        x = sinA * width;
                        // Curves from collar out over the upper back and droops softly like thick fleece.
                        z = neckZ - Mathf.Lerp(0.068f, hoodBack, Mathf.Pow(k, 0.85f) * backMask)
                            + (cosA < 0f ? -cosA * 0.065f * (1f - k * 0.45f) : 0f);
                        y = lm.neckY - 0.025f + 0.032f * arch * (1f - 0.4f * backMask)
                            - hoodDrop * k * k * backMask - 0.025f * k * (1f - backMask);
                    }
                    else
                    {
                        // Thick folded rim rolling inward into the hood cavity.
                        float k = (vt - 0.65f) / 0.35f;
                        float width = Mathf.Lerp(hoodWidth, hoodWidth * 0.66f, k);
                        x = sinA * width;
                        z = neckZ - Mathf.Lerp(hoodBack, 0.085f, k) * backMask
                            + (cosA < 0f ? -cosA * 0.045f : 0f);
                        y = lm.neckY - 0.025f - Mathf.Lerp(hoodDrop, hoodDrop * 0.52f, k) * backMask
                            + 0.018f * Mathf.Sin(k * Mathf.PI);
                    }

                    var p = new Vector3(x, y, z);
                    int idx = tm.verts.Count;
                    tm.body.Add(p);
                    tm.verts.Add(bodyToMesh.MultiplyPoint3x4(p));
                    tm.norms.Add(Vector3.up);
                    tm.uvs.Add(new Vector2(ut, vt));
                    if (tm.hasWeights)
                        tm.weights.Add(vt < 0.25f ? neckWeight : spineWeight);
                    tm.isHarness.Add(false);
                    grid[v, u] = idx;
                }
            }

            for (int v = 0; v < vSegs; v++)
            {
                int sub = v >= vSegs - 2 ? 1 : 0;      // inner fold rim in accent colour, outer hood in jacket colour
                for (int u = 0; u < uSegs; u++)
                {
                    int a0 = grid[v, u], b0 = grid[v, u + 1];
                    int b1 = grid[v + 1, u + 1], a1 = grid[v + 1, u];
                    var mid = (tm.body[a0] + tm.body[b0] + tm.body[b1] + tm.body[a1]) * 0.25f;
                    var wantOut = new Vector3(mid.x, v < vSegs - 2 ? 0.35f : 0.7f, mid.z - neckZ).normalized;
                    if (v >= vSegs - 2) wantOut = -wantOut;
                    AddOrientedQuad(tm, sub, a0, b0, b1, a1, wantOut, bodyToMesh);
                }
            }

            // Two short drawstrings hanging down the front collar in accent material.
            float frontZ = lm.trunkZ + 0.135f * Mathf.Lerp(1f, build, 0.55f) + fit * 0.028f;
            foreach (float side in new[] { -1f, 1f })
                AddDrawstring(tm, new Vector3(side * 0.036f, lm.neckY - 0.045f, frontZ),
                              new Vector3(side * 0.040f, lm.neckY - 0.165f, frontZ + 0.006f),
                              0.0045f, spineWeight, bodyToMesh);
        }

        static void AddDrawstring(WorkMesh tm, Vector3 top, Vector3 bot, float radius, BoneWeight weight, Matrix4x4 bodyToMesh)
        {
            const int sides = 5;
            var ringA = new int[sides];
            var ringB = new int[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var off = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                ringA[i] = PushVertex(tm, top + off, new Vector2(i / (float)sides, 1f), weight, bodyToMesh);
                ringB[i] = PushVertex(tm, bot + off, new Vector2(i / (float)sides, 0f), weight, bodyToMesh);
            }
            for (int i = 0; i < sides; i++)
            {
                int n = (i + 1) % sides;
                float a = (i + 0.5f) * Mathf.PI * 2f / sides;
                var want = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                AddOrientedQuad(tm, 1, ringA[i], ringA[n], ringB[n], ringB[i], want, bodyToMesh);
            }
        }

        /// <summary>Adds two boxy 3D cargo pockets with contrasting top flaps on the outer thighs.</summary>
        static void AddCargoPockets(WorkMesh pm, in Landmarks lm, in RiderStyle style, Matrix4x4 bodyToMesh)
        {
            float yBot = lm.kneeY + 0.08f;
            float yTop = lm.kneeY + 0.24f;
            float depth = 0.022f;

            foreach (float side in new[] { -1f, 1f })
            {
                // Measure the actual displaced outer-thigh X and Z centre on this side.
                float maxOuterX = lm.thighX + 0.09f;
                float sumZ = 0f;
                int countZ = 0;
                for (int i = 0; i < pm.body.Count; i++)
                {
                    var p = pm.body[i];
                    if (p.y < yBot || p.y > yTop || p.x * side <= 0.02f) continue;
                    float ax = Mathf.Abs(p.x);
                    if (ax > maxOuterX) maxOuterX = ax;
                    if (ax > lm.thighX) { sumZ += p.z; countZ++; }
                }
                float midZ = countZ > 0 ? sumZ / countZ : lm.trunkZ - 0.01f;
                float innerX = side * (maxOuterX - 0.010f);
                float outerX = side * (maxOuterX + depth);
                float halfW = 0.056f;

                var thighW = SingleWeight(side < 0f ? lm.thighLIdx : lm.thighRIdx);
                var hipW = BlendWeights(thighW, SingleWeight(lm.pelvisIdx), 0.18f);

                // Main cargo pouch (pants submesh 0).
                AddBox(pm, 0,
                       Mathf.Min(innerX, outerX), Mathf.Max(innerX, outerX),
                       yBot, yTop - 0.025f,
                       midZ - halfW, midZ + halfW,
                       thighW, hipW, bodyToMesh);

                // Slightly proud overhanging top flap (accent submesh 1).
                float flapOut = side * (maxOuterX + depth + 0.005f);
                AddBox(pm, 1,
                       Mathf.Min(innerX, flapOut), Mathf.Max(innerX, flapOut),
                       yTop - 0.042f, yTop + 0.004f,
                       midZ - halfW - 0.004f, midZ + halfW + 0.004f,
                       hipW, hipW, bodyToMesh);
            }
        }

        static void AddBox(WorkMesh wm, int sub, float x0, float x1, float y0, float y1, float z0, float z1,
                           BoneWeight lowW, BoneWeight highW, Matrix4x4 bodyToMesh)
        {
            var c = new[]
            {
                new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1),
                new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1)
            };
            var idx = new int[8];
            for (int i = 0; i < 8; i++)
                idx[i] = PushVertex(wm, c[i], new Vector2((i & 1) == 0 ? 0f : 1f, i < 4 ? 0f : 1f),
                                    i < 4 ? lowW : highW, bodyToMesh);

            AddOrientedQuad(wm, sub, idx[0], idx[1], idx[5], idx[4], Vector3.back, bodyToMesh);
            AddOrientedQuad(wm, sub, idx[2], idx[3], idx[7], idx[6], Vector3.forward, bodyToMesh);
            AddOrientedQuad(wm, sub, idx[1], idx[2], idx[6], idx[5], Vector3.right, bodyToMesh);
            AddOrientedQuad(wm, sub, idx[3], idx[0], idx[4], idx[7], Vector3.left, bodyToMesh);
            AddOrientedQuad(wm, sub, idx[4], idx[5], idx[6], idx[7], Vector3.up, bodyToMesh);
            AddOrientedQuad(wm, sub, idx[3], idx[2], idx[1], idx[0], Vector3.down, bodyToMesh);
        }

        static int PushVertex(WorkMesh wm, Vector3 bodyPos, Vector2 uv, BoneWeight weight, Matrix4x4 bodyToMesh)
        {
            int idx = wm.verts.Count;
            wm.body.Add(bodyPos);
            wm.verts.Add(bodyToMesh.MultiplyPoint3x4(bodyPos));
            wm.norms.Add(Vector3.up);
            wm.uvs.Add(uv);
            if (wm.hasWeights) wm.weights.Add(weight);
            wm.isHarness.Add(false);
            return idx;
        }

        static void AddOrientedQuad(WorkMesh wm, int sub, int a0, int b0, int b1, int a1,
                                    Vector3 wantBodyOutward, Matrix4x4 bodyToMesh)
        {
            var wantMesh = bodyToMesh.MultiplyVector(wantBodyOutward);
            var n = Vector3.Cross(wm.verts[b0] - wm.verts[a0], wm.verts[b1] - wm.verts[a0]);
            var tris = wm.subTris[sub];
            if (Vector3.Dot(n, wantMesh) >= 0f)
            {
                tris.Add(a0); tris.Add(b0); tris.Add(b1);
                tris.Add(a0); tris.Add(b1); tris.Add(a1);
            }
            else
            {
                tris.Add(b0); tris.Add(a0); tris.Add(a1);
                tris.Add(b0); tris.Add(a1); tris.Add(b1);
            }
        }

        /// <summary>Blends lengthened jacket/tall-tee hem weights across pelvis and thighs so it lifts cleanly in a tuck.</summary>
        static void SoftenSkirtHemWeights(WorkMesh tm, in Landmarks lm, float hemMinY)
        {
            if (lm.pelvisIdx == lm.thighLIdx && lm.pelvisIdx == lm.thighRIdx && lm.pelvisIdx == 0) return;
            float waistY = lm.spine1Y + 0.02f;
            for (int i = 0; i < tm.verts.Count; i++)
            {
                var p = tm.body[i];
                if (p.y >= waistY || Mathf.Abs(p.x) > lm.shoulderX + 0.15f) continue;
                float down = SmoothStep(waistY, hemMinY, p.y);
                float front = SmoothStep(-0.07f, 0.06f, p.z - lm.trunkZ);
                // The front hem follows the thigh almost fully, so a knee driven forward in a stride or a climb
                // lifts the coat instead of pushing through it (the seat hem keeps most of the pelvis).
                float thighShare = Mathf.Lerp(0.3f, 0.92f, front);
                float rightShare = SmoothStep(-0.08f, 0.08f, p.x);

                var thighMix = BlendWeights(SingleWeight(lm.thighLIdx), SingleWeight(lm.thighRIdx), rightShare);
                var hemWeight = BlendWeights(SingleWeight(lm.pelvisIdx), thighMix, thighShare);
                tm.weights[i] = BlendWeights(tm.weights[i], hemWeight, Mathf.Min(1f, down * 1.1f));
            }
        }

        /// <summary>Laplacian smoothing of skin weights across welded vertex adjacency so baggy fabric drapes softly.</summary>
        static void SmoothWeights(WorkMesh wm, int passes, System.Func<Vector3, bool> movable)
        {
            int count = wm.verts.Count;
            if (count == 0 || wm.weights.Count != count) return;

            var weld = WeldMap(wm.verts);
            var adj = new Dictionary<int, List<int>>(count);
            var seen = new HashSet<long>();
            void Link(int a, int b)
            {
                a = weld[a]; b = weld[b];
                if (a == b) return;
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (!seen.Add(key)) return;
                if (!adj.TryGetValue(a, out var la)) adj[a] = la = new List<int>(6);
                if (!adj.TryGetValue(b, out var lb)) adj[b] = lb = new List<int>(6);
                la.Add(b);
                lb.Add(a);
            }
            for (int s = 0; s < wm.subTris.Length; s++)
            {
                var tris = wm.subTris[s];
                for (int t = 0; t < tris.Count; t += 3)
                {
                    Link(tris[t], tris[t + 1]);
                    Link(tris[t + 1], tris[t + 2]);
                    Link(tris[t + 2], tris[t]);
                }
            }

            var cur = wm.weights.ToArray();
            var next = new BoneWeight[count];
            var accum = new Dictionary<int, float>(8);
            var order = new List<KeyValuePair<int, float>>(8);

            for (int pass = 0; pass < passes; pass++)
            {
                System.Array.Copy(cur, next, count);
                foreach (var pair in adj)
                {
                    int w = pair.Key;
                    if (wm.isHarness[w] || !movable(wm.body[w])) continue;
                    var nbrs = pair.Value;
                    if (nbrs.Count == 0) continue;

                    accum.Clear();
                    void AddBW(in BoneWeight bw, float scale)
                    {
                        if (bw.weight0 > 1e-5f) accum[bw.boneIndex0] = (accum.TryGetValue(bw.boneIndex0, out var v0) ? v0 : 0f) + bw.weight0 * scale;
                        if (bw.weight1 > 1e-5f) accum[bw.boneIndex1] = (accum.TryGetValue(bw.boneIndex1, out var v1) ? v1 : 0f) + bw.weight1 * scale;
                        if (bw.weight2 > 1e-5f) accum[bw.boneIndex2] = (accum.TryGetValue(bw.boneIndex2, out var v2) ? v2 : 0f) + bw.weight2 * scale;
                        if (bw.weight3 > 1e-5f) accum[bw.boneIndex3] = (accum.TryGetValue(bw.boneIndex3, out var v3) ? v3 : 0f) + bw.weight3 * scale;
                    }
                    AddBW(cur[w], 0.62f);
                    float nShare = 0.38f / nbrs.Count;
                    for (int k = 0; k < nbrs.Count; k++) AddBW(cur[nbrs[k]], nShare);

                    next[w] = Top4Normalised(accum, order, cur[w]);
                }
                (cur, next) = (next, cur);
            }

            for (int i = 0; i < count; i++)
                wm.weights[i] = cur[weld[i]];
        }

        static BoneWeight SingleWeight(int bone) => new() { boneIndex0 = Mathf.Max(0, bone), weight0 = 1f };

        static BoneWeight BlendWeights(in BoneWeight a, in BoneWeight b, float t)
        {
            t = Mathf.Clamp01(t);
            var sum = new Dictionary<int, float>(8);
            void Add(int idx, float w) { if (w > 1e-5f) sum[idx] = (sum.TryGetValue(idx, out var v) ? v : 0f) + w; }
            Add(a.boneIndex0, a.weight0 * (1f - t)); Add(a.boneIndex1, a.weight1 * (1f - t));
            Add(a.boneIndex2, a.weight2 * (1f - t)); Add(a.boneIndex3, a.weight3 * (1f - t));
            Add(b.boneIndex0, b.weight0 * t); Add(b.boneIndex1, b.weight1 * t);
            Add(b.boneIndex2, b.weight2 * t); Add(b.boneIndex3, b.weight3 * t);
            return Top4Normalised(sum, new List<KeyValuePair<int, float>>(8), a);
        }

        static BoneWeight Top4Normalised(Dictionary<int, float> sum, List<KeyValuePair<int, float>> order, in BoneWeight fallback)
        {
            order.Clear();
            foreach (var kv in sum) order.Add(kv);
            order.Sort((x, y) => y.Value.CompareTo(x.Value));
            float total = 0f;
            for (int i = 0; i < order.Count && i < 4; i++) total += order[i].Value;
            if (total <= 1e-6f) return fallback;
            var r = new BoneWeight();
            if (order.Count > 0) { r.boneIndex0 = order[0].Key; r.weight0 = order[0].Value / total; }
            if (order.Count > 1) { r.boneIndex1 = order[1].Key; r.weight1 = order[1].Value / total; }
            if (order.Count > 2) { r.boneIndex2 = order[2].Key; r.weight2 = order[2].Value / total; }
            if (order.Count > 3) { r.boneIndex3 = order[3].Key; r.weight3 = order[3].Value / total; }
            return r;
        }

        /// <summary>
        /// Cloth coefficients for the Top shell: shoulders/collar/chest pinned (0),
        /// hems, hoodie hood and loose sleeve ends free to react to wind and speed.
        /// </summary>
        public static ClothSkinningCoefficient[] ComputeTopClothCoefficients(
            Vector3[] clothLocalVerts, Matrix4x4 meshToBody, in Landmarks lm, in RiderStyle style,
            float topHemMinY, float sleeveCutX)
        {
            var coeffs = new ClothSkinningCoefficient[clothLocalVerts.Length];
            float fit = RiderStyle.FitAmount(style.JacketFit);
            bool tee = style.Top == TopStyle.TallTee;
            float maxHem = tee ? Mathf.Lerp(0.03f, 0.07f, fit) : Mathf.Lerp(0.008f, 0.05f, fit);
            float maxSleeve = Mathf.Lerp(0.010f, 0.055f, fit);
            float maxHood = 0.052f + fit * 0.022f;
            float hemStart = tee ? lm.pelvisY + 0.07f : lm.spine2Y;

            for (int i = 0; i < clothLocalVerts.Length; i++)
            {
                var p = meshToBody.MultiplyPoint3x4(clothLocalVerts[i]);
                float absX = Mathf.Abs(p.x);
                float maxDist = 0f;

                // 1. Lower jacket / hoodie / tall-tee hem.
                if (absX < lm.shoulderX + 0.16f && p.y < hemStart)
                {
                    float down = SmoothStep(hemStart, topHemMinY, p.y);
                    // A gathered hem stays on the hips while the body of the jacket above it billows.
                    maxDist = Mathf.Max(maxDist, (tee ? down * down : 4f * down * (1f - down)) * maxHem);
                }

                // 2. Resting hoodie hood behind the neck/upper back.
                if (style.Top == TopStyle.Hoodie && p.y > lm.spine3Y - 0.04f
                    && p.z < lm.trunkZ - 0.065f && absX < lm.shoulderX + 0.04f)
                {
                    float backT = SmoothStep(lm.trunkZ - 0.075f, lm.trunkZ - 0.21f, p.z);
                    maxDist = Mathf.Max(maxDist, backT * maxHood);
                }

                // 3. Loose sleeve cuffs (for TallTee, only the open short-sleeve cuff moves; base layer stays pinned).
                if (absX > lm.shoulderX + 0.09f && p.y > lm.spine3Y - 0.18f)
                {
                    if (style.Top == TopStyle.TallTee)
                    {
                        if (absX <= sleeveCutX + 0.015f)
                        {
                            float t = SmoothStep(lm.shoulderX + 0.12f, sleeveCutX, absX);
                            maxDist = Mathf.Max(maxDist, t * (0.032f + fit * 0.020f));
                        }
                    }
                    else
                    {
                        float along = Mathf.InverseLerp(lm.shoulderX + 0.09f, lm.wristX - 0.03f, absX);
                        // Keep the very wrist edge tucked inside the glove pinned, let mid-forearm billow.
                        float billow = SmoothStep(0f, 0.72f, along) * (1f - SmoothStep(0.90f, 1f, along));
                        maxDist = Mathf.Max(maxDist, billow * maxSleeve);
                    }
                }

                coeffs[i] = new ClothSkinningCoefficient
                {
                    maxDistance = maxDist,
                    collisionSphereDistance = maxDist > 1e-4f ? 0.024f : float.MaxValue
                };
            }
            return coeffs;
        }

        /// <summary>
        /// Cloth coefficients for the Pants shell: waist/seat/upper thighs pinned (0),
        /// lower pant legs and boot-top cuffs move with wind and speed.
        /// </summary>
        public static ClothSkinningCoefficient[] ComputePantsClothCoefficients(
            Vector3[] clothLocalVerts, Matrix4x4 meshToBody, in Landmarks lm, in RiderStyle style,
            float pantsHemMinY)
        {
            var coeffs = new ClothSkinningCoefficient[clothLocalVerts.Length];
            float pFit = RiderStyle.FitAmount(style.PantsFit);
            float loose = Mathf.Clamp01(pFit + (style.Pants == PantsStyle.Baggy ? 0.22f : style.Pants == PantsStyle.Cargo ? 0.12f : 0f));
            float maxCuff = Mathf.Lerp(0.018f, 0.068f, loose);
            float kneeStart = lm.kneeY + 0.06f;
            float thighTop = lm.pelvisY - 0.12f;

            for (int i = 0; i < clothLocalVerts.Length; i++)
            {
                var p = meshToBody.MultiplyPoint3x4(clothLocalVerts[i]);
                float maxDist = 0f;
                if (p.y < kneeStart)
                {
                    float down = SmoothStep(kneeStart, pantsHemMinY + 0.02f, p.y);
                    // Taper slightly at the very bottom cap so the cuff doesn't invert under the boot.
                    float bottomGuard = SmoothStep(pantsHemMinY - 0.005f, pantsHemMinY + 0.025f, p.y);
                    // The calf moves; the cuff itself is held by the boot.
                    maxDist = 4f * down * (1f - down) * bottomGuard * maxCuff * 0.7f
                            * SmoothStep(lm.ankleY + BootFit.HemHigh, lm.ankleY + BootFit.HemHigh + 0.10f, p.y);
                }
                // From the thigh down to the knee the leg of the trousers hangs a little too.
                maxDist = Mathf.Max(maxDist, SmoothStep(thighTop, lm.kneeY + 0.18f, p.y) * SmoothStep(lm.kneeY - 0.12f, lm.kneeY + 0.02f, p.y) * loose * 0.028f);
                coeffs[i] = new ClothSkinningCoefficient
                {
                    maxDistance = maxDist,
                    collisionSphereDistance = maxDist > 1e-4f ? 0.022f : float.MaxValue
                };
            }
            return coeffs;
        }

        static float[] MeasureRadialEnvelope(List<Vector3> bodyPos, float trunkZ, float minY, float maxY,
                                             int buckets, float maxAbsX = 10f)
        {
            var table = new float[buckets];
            for (int i = 0; i < bodyPos.Count; i++)
            {
                var p = bodyPos[i];
                if (p.y < minY || p.y > maxY || Mathf.Abs(p.x) > maxAbsX) continue;
                var d = new Vector2(p.x, p.z - trunkZ);
                int b = AngleBucket(d, buckets);
                if (d.magnitude > table[b]) table[b] = d.magnitude;
            }
            for (int pass = 0; pass < 3; pass++)
            {
                var blurred = (float[])table.Clone();
                for (int b = 0; b < buckets; b++)
                    blurred[b] = Mathf.Max(table[b], 0.5f * (table[(b + 1) % buckets] + table[(b + buckets - 1) % buckets]));
                table = blurred;
            }
            return table;
        }

        static int AngleBucket(Vector2 d, int buckets)
        {
            float u = Mathf.Atan2(d.y, d.x) / (2f * Mathf.PI) + 0.5f;
            return ((Mathf.FloorToInt(u * buckets) % buckets) + buckets) % buckets;
        }

        static float SampleEnvelope(float[] table, Vector2 d)
        {
            int n = table.Length;
            float at = (Mathf.Atan2(d.y, d.x) / (2f * Mathf.PI) + 0.5f) * n - 0.5f;
            int b0 = ((Mathf.FloorToInt(at) % n) + n) % n;
            int b1 = (b0 + 1) % n;
            return Mathf.Lerp(table[b0], table[b1], at - Mathf.Floor(at));
        }

        static int[] WeldMap(IReadOnlyList<Vector3> verts)
        {
            var weld = new int[verts.Count];
            var first = new Dictionary<Vector3Int, int>(verts.Count);
            for (int i = 0; i < verts.Count; i++)
            {
                var k = Vector3Int.RoundToInt(verts[i] * 50000f);
                if (!first.TryGetValue(k, out int f)) first[k] = f = i;
                weld[i] = f;
            }
            return weld;
        }

        static void RecomputeNormals(WorkMesh wm)
        {
            int count = wm.verts.Count;
            if (count == 0) return;
            var weld = WeldMap(wm.verts);
            var accum = new Vector3[count];
            for (int s = 0; s < wm.subTris.Length; s++)
            {
                var tris = wm.subTris[s];
                for (int t = 0; t < tris.Count; t += 3)
                {
                    int a = weld[tris[t]], b = weld[tris[t + 1]], c = weld[tris[t + 2]];
                    var n = Vector3.Cross(wm.verts[b] - wm.verts[a], wm.verts[c] - wm.verts[a]);
                    accum[a] += n; accum[b] += n; accum[c] += n;
                }
            }
            for (int i = 0; i < count; i++)
            {
                var n = accum[weld[i]];
                if (n.sqrMagnitude > 1e-12f) wm.norms[i] = n.normalized;
            }
        }

        /// <summary>
        /// Pure aerodynamic cloth-flutter model: computes steady wind push + vortex-shedding
        /// oscillatory flutter scaled by relative airspeed, garment looseness, hood, tuck, and air.
        /// </summary>
        public static void ComputeWindFlutter(
            Vector3 ambientWind, Vector3 riderVelocity, float fitAmount, bool hasHood,
            bool tucked, bool airborne, float time,
            out Vector3 externalAccel, out Vector3 randomAccel, out float airspeed)
        {
            var relWind = ambientWind - riderVelocity;
            airspeed = Mathf.Min(relWind.magnitude, 32f);
            var windDir = airspeed > 1e-3f ? relWind / relWind.magnitude : Vector3.back;
            var cross = Vector3.Cross(Vector3.up, windDir);
            if (cross.sqrMagnitude < 1e-4f) cross = Vector3.right;
            cross.Normalize();

            float loose = Mathf.Lerp(0.65f, 1.32f, Mathf.Clamp01(fitAmount))
                        * (hasHood ? 1.15f : 1f)
                        * (tucked ? 0.68f : 1f)
                        * (airborne ? 1.22f : 1f);

            float speed01 = Mathf.Clamp01(airspeed / 26f);
            // Well under its own weight (9.8) even flat out: the wind presses the cloth on the body in front and draws it
            // out a little behind, but never lifts it.
            float dragMag = Mathf.Min(6.5f, (airspeed * 0.1f + airspeed * airspeed * 0.009f) * loose);
            // High-frequency aerodynamic flutter ripples the hood and hem perpendicular to airflow.
            float freq = Mathf.Lerp(4f, 13f, speed01);
            float ripple = (Mathf.Sin(time * freq) * 0.65f + Mathf.Sin(time * freq * 1.63f + 1.1f) * 0.35f)
                           * (speed01 * speed01) * 2.2f * loose;
            float lift = (airborne ? 2.4f : 0f) * speed01 * loose;

            externalAccel = windDir * dragMag + cross * ripple + Vector3.up * lift;
            float turb = Mathf.Clamp(airspeed * 0.1f * loose, 0f, 2.6f);
            randomAccel = new Vector3(turb, turb * 0.58f, turb);
        }

        static Mesh FinaliseMesh(WorkMesh wm, string name, Matrix4x4[] bindposes)
        {
            var mesh = new Mesh
            {
                name = name,
                indexFormat = wm.verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(wm.verts);
            mesh.SetNormals(wm.norms);
            mesh.SetUVs(0, wm.uvs);
            if (wm.hasWeights) mesh.boneWeights = wm.weights.ToArray();
            if (bindposes != null && bindposes.Length > 0) mesh.bindposes = bindposes;
            mesh.subMeshCount = wm.subTris.Length;
            for (int s = 0; s < wm.subTris.Length; s++)
                mesh.SetTriangles(wm.subTris[s], s);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static float SmoothStep(float a, float b, float x)
        {
            if (Mathf.Approximately(a, b)) return x >= b ? 1f : 0f;
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
