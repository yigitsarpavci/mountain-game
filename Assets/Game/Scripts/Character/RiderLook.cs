using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>Which character is playing. Swaps colours, body shape and hair; remembered between games.</summary>
    public class RiderLook : MonoBehaviour
    {
        const string Key = "mountain.look";

        [System.Serializable]
        public class Outfit
        {
            public string name;
            public Material jacket, pants, accent;
            public Vector2[] torso;      // the jacket's outline
            public Vector3 pelvisScale = new(0.34f, 0.22f, 0.25f);
            public GameObject hair;          // optional
            public SkinnedMeshRenderer skin; // the skinned body (SkinBody): skin, jacket, trousers, trim
        }

        public readonly struct Palette_
        {
            public readonly string name;
            public readonly int price;
            public readonly Color jacket, pants, accent, second;
            /// <summary>Which panels the top and the trousers are pieced from (ClothPanels.hlsl).</summary>
            public readonly int cut, pantsCut;
            public Palette_(string name, int price, Color jacket, Color pants, Color accent, Color second, int cut, int pantsCut)
            {
                this.name = name; this.price = price; this.jacket = jacket; this.pants = pants; this.accent = accent;
                this.second = second; this.cut = cut; this.pantsCut = pantsCut;
            }
        }

        static Color Hex(int rgb) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>Colour sets sold in the ski shop: the washed earth tones, colour blocks and one or two loud shells of real
        /// freeride and street outerwear. The first is the character's own.</summary>
        public static readonly Palette_[] Palettes =
        {
            new("Standart Takım", 0, Hex(0xFFFFFF), Hex(0xFFFFFF), Hex(0xFFFFFF), Hex(0xFFFFFF), 1, 0),
            new("Gece Mavisi", 200, Hex(0x22304A), Hex(0x16181C), Hex(0xA9C4D6), Hex(0xC9CFD2), 1, 0),
            new("Karanlık Orman", 300, Hex(0x3C4A3B), Hex(0x2B2823), Hex(0xC99A3A), Hex(0x23261F), 5, 0),
            new("Kar Leoparı", 450, Hex(0xD9D6CD), Hex(0x5B5C5E), Hex(0x2A2B2D), Hex(0x2F3134), 3, 2),
            new("Kızıl Ayı", 600, Hex(0x8C2F22), Hex(0x201D1C), Hex(0xE4D9C3), Hex(0x2A2422), 2, 0),
            new("Retro 80'ler", 800, Hex(0xE9E4DA), Hex(0x2C5F63), Hex(0xE7B33C), Hex(0xC2477F), 2, 1),
            new("Altın Madalya", 2000, Hex(0xC79434), Hex(0x171717), Hex(0xF0E9DA), Hex(0x191919), 4, 1),
            new("Buz Mavisi", 0, Hex(0xA9C3CF), Hex(0x3A4650), Hex(0xF0F1EE), Hex(0x4C6472), 5, 0),
            new("Mandalina", 150, Hex(0xD9662A), Hex(0x33363A), Hex(0xF3E6CD), Hex(0xEFE3CC), 1, 0),
            new("Lavanta", 250, Hex(0xA99BC4), Hex(0x3A3644), Hex(0xDFE3B4), Hex(0x4B4460), 7, 0),
            new("Çam ve Krem", 350, Hex(0xE3D8BF), Hex(0x34463A), Hex(0xB4562E), Hex(0x34463A), 6, 0),
            new("Gece Siyahı", 500, Hex(0x1A1B1D), Hex(0x1A1B1D), Hex(0xC93A2A), Hex(0x26282B), 0, 0),
            new("Neon Limon", 700, Hex(0xC3D64A), Hex(0x26292C), Hex(0xE8ECE6), Hex(0x2B2F33), 1, 3),
            new("Bordo Klasik", 900, Hex(0x5B2330), Hex(0xA3977F), Hex(0xD9B877), Hex(0xC8B998), 4, 0),
            new("Okyanus", 1000, Hex(0x2B6773), Hex(0x1D2B38), Hex(0xE98A5C), Hex(0x17303F), 6, 0),
            new("Buzul Pembesi", 1200, Hex(0xE3B3B5), Hex(0xE6E2DA), Hex(0x6A5570), Hex(0xF1EBE3), 7, 2)
        };

        /// <summary>What the man and the woman come dressed in.</summary>
        public static readonly Palette_[] Own =
        {
            new(null, 0, Hex(0xC4562B), Hex(0x24272B), Hex(0xE9DDC5), Hex(0x23272C), 1, 0),
            new(null, 0, Hex(0x8C9A84), Hex(0x4A3B35), Hex(0xC9693F), Hex(0xE4DBC7), 1, 0)
        };

        public readonly struct Swatch
        {
            public readonly string name;
            public readonly string en;
            public readonly Color color;
            public Swatch(string name, string en, Color color) { this.name = name; this.en = en; this.color = color; }
        }

        /// <summary>16 free freeride colour swatches usable for jacket, pants and accent independently.</summary>
        public static readonly Swatch[] Swatches =
        {
            new("Kar Beyazı", "Snow White", Hex(0xE6E6E2)),
            new("Kemik Krem", "Bone Cream", Hex(0xD9CDB4)),
            new("Taş Grisi", "Stone Grey", Hex(0x8A8C8C)),
            new("Kömür", "Charcoal", Hex(0x36393D)),
            new("Gece Siyahı", "Jet Black", Hex(0x18191B)),
            new("Alev Turuncu", "Blaze Orange", Hex(0xD9602A)),
            new("Kızıl", "Crimson", Hex(0x9C2B27)),
            new("Bordo", "Burgundy", Hex(0x5B2330)),
            new("Hardal", "Mustard", Hex(0xC7962F)),
            new("Neon Limon", "Acid Lime", Hex(0xC3D64A)),
            new("Orman", "Pine Green", Hex(0x2F4537)),
            new("Haki", "Olive", Hex(0x6D6D4B)),
            new("Buz Mavisi", "Glacier Blue", Hex(0x9DBCCB)),
            new("Lacivert", "Cobalt Navy", Hex(0x25365A)),
            new("Turkuaz", "Teal", Hex(0x2D6F76)),
            new("Lavanta", "Lilac", Hex(0xA698C6))
        };

        /// <summary>6 skin tones ordered from fair to deep.</summary>
        public static readonly Swatch[] SkinTones =
        {
            new("Açık", "Fair", new Color(0.96f, 0.84f, 0.75f)),
            new("Buğday", "Light", new Color(0.90f, 0.73f, 0.60f)),
            new("Orta", "Medium", new Color(0.80f, 0.60f, 0.45f)),
            new("Bronz", "Tan", new Color(0.66f, 0.45f, 0.32f)),
            new("Esmer", "Brown", new Color(0.47f, 0.30f, 0.21f)),
            new("Koyu", "Deep", new Color(0.30f, 0.19f, 0.14f))
        };

        const string PaletteKey = "mountain.palette", OwnedKey = "mountain.owned";

        bool ownedLoaded;
        int ownedMask;

        void LoadOwned()
        {
            if (ownedLoaded) return;
            ownedMask = PlayerPrefs.GetInt(OwnedKey, 0);
            ownedLoaded = true;
        }

        public int Palette { get; private set; }
        public bool Owns(int palette)
        {
            if (palette == 0) return true;
            LoadOwned();
            return (ownedMask & (1 << palette)) != 0;
        }

        /// <summary>
        /// Pure pay decision for dressing a colour set: clamps <paramref name="palette"/>,
        /// checks whether it is already owned or affordable with <paramref name="coins"/>, and
        /// returns the charge (0 if free or already owned) and updated ownership bitmask.
        /// </summary>
        public static bool TryBuyPalette(int palette, int ownedMask, int coins,
                                         out int clamped, out int cost, out int nextOwnedMask)
        {
            clamped = Mathf.Clamp(palette, 0, Palettes.Length - 1);
            bool owned = clamped == 0 || (ownedMask & (1 << clamped)) != 0;
            int price = owned ? 0 : Palettes[clamped].price;
            if (price > 0 && coins < price)
            {
                cost = 0;
                nextOwnedMask = ownedMask;
                return false;
            }
            cost = price;
            nextOwnedMask = ownedMask | (1 << clamped);
            return true;
        }

        Material[] dyed;
        Material dyedSkin, beanieMat;
        RiderStyle style = RiderStyle.Default;
        bool styleLoaded;

        public RiderStyle Style
        {
            get
            {
                EnsureStyleLoaded();
                return style;
            }
        }

        void EnsureStyleLoaded()
        {
            if (styleLoaded) return;
            style = RiderStyle.Load();
            styleLoaded = true;
        }

        /// <summary>Updates fit, top/pants cut, headwear, body proportions, skin tone or custom swatches.</summary>
        public void SetStyle(RiderStyle next, bool save = true)
        {
            style = next.Clamped();
            styleLoaded = true;
            if (save) style.Save();
            if (outfits != null && outfits.Length > 0) Wear(Current);
        }

        /// <summary>Finds the closest free swatch index for a given RGB colour (used when switching from a palette to custom colours).</summary>
        public static byte NearestSwatch(Color c)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < Swatches.Length; i++)
            {
                var s = Swatches[i].color;
                float dr = c.r - s.r, dg = c.g - s.g, db = c.b - s.b;
                float d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = i; }
            }
            return (byte)best;
        }

        /// <summary>
        /// Puts on a colour set, paying for it the first time. False if it cannot be paid for:
        /// then nothing changes.
        /// </summary>
        public bool Dress(int palette)
        {
            LoadOwned();
            if (!TryBuyPalette(palette, ownedMask, Wallet.Coins, out int clamped, out int cost, out int nextOwned))
                return false;
            if (cost > 0 && !Wallet.Spend(cost)) return false;
            Palette = clamped;
            ownedMask = nextOwned;
            EnsureStyleLoaded();
            // The set as it is sold: colours picked one by one and prints come off.
            if (style.UseCustomColors || style.JacketPrint > 0 || style.PantsPrint > 0)
            {
                style.UseCustomColors = false;
                style.JacketPrint = style.PantsPrint = 0;
                style.Save();
            }
            PlayerPrefs.SetInt(OwnedKey, ownedMask);
            PlayerPrefs.SetInt(PaletteKey, Palette);
            PlayerPrefs.Save();
            Wear(Current);
            return true;
        }

        public Outfit[] outfits;
        public Renderer[] jacketParts, pantsParts, accentParts;
        public BodyTube torso;
        public Transform pelvis;

        public int Current { get; private set; }
        public string CurrentName => outfits[Current].name;

        /// <summary>Dresses another player's figure as theirs is, without touching what is saved here.</summary>
        public void Mirror(int outfit, int palette, int skis = 0, int board = 0) =>
            Mirror(outfit, palette, skis, board, styleLoaded ? style : RiderStyle.Default);

        /// <summary>Dresses another player's figure with full style customisation, without touching PlayerPrefs.</summary>
        public void Mirror(int outfit, int palette, int skis, int board, RiderStyle remoteStyle)
        {
            style = remoteStyle.Clamped();
            styleLoaded = true;
            if (skis != SkiDesign) WearGear(skis, false);
            if (board != BoardDesign) WearGear(board, true);
            Palette = Mathf.Clamp(palette, 0, Palettes.Length - 1);
            Wear(outfit);
        }

        /// <summary>Dresses an NPC puppet with given materials and a baggy shell (no Cloth simulation).</summary>
        public void DressPuppet(int figure, Material jacket, Material pants, Material accent, RiderStyle npcStyle)
        {
            if (outfits == null || outfits.Length == 0) return;
            style = npcStyle.Clamped();
            styleLoaded = true;
            Current = ((figure % outfits.Length) + outfits.Length) % outfits.Length;
            var outfit = outfits[Current];
            var j = jacket ? jacket : outfit.jacket;
            var p = pants ? pants : outfit.pants;
            var a = accent ? accent : outfit.accent;
            ApplyParts(outfit, j, p, a, enableCloth: false);
        }

        void Start()
        {
            EnsureStyleLoaded();
            Palette = Mathf.Clamp(PlayerPrefs.GetInt(PaletteKey, 0), 0, Palettes.Length - 1);
            Wear(PlayerPrefs.GetInt(Key, 0));
            WearGear(GearDesigns.Saved(false), false);
            WearGear(GearDesigns.Saved(true), true);
        }

        public int SkiDesign { get; private set; }
        public int BoardDesign { get; private set; }
        readonly Material[] ownTop = new Material[2], printed = new Material[2];

        /// <summary>Buys (the first time) and uses a design for the skis or the board.</summary>
        public bool DressGear(int design, bool board)
        {
            if (!GearDesigns.Take(design, board)) return false;
            WearGear(design, board);
            return true;
        }

        Renderer[] Decks(bool board)
        {
            var animator = GetComponent<RiderAnimator>();
            if (!animator) return System.Array.Empty<Renderer>();
            var shapes = board ? new[] { animator.board } : new[] { animator.skiL, animator.skiR };
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var shape in shapes)
                if (shape && shape.TryGetComponent(out Renderer r)) list.Add(r);
            return list.ToArray();
        }

        /// <summary>The top sheet the figure came with, for showing it beside the others.</summary>
        public Texture OwnSheet(bool board)
        {
            int slot = board ? 1 : 0;
            var decks = Decks(board);
            var own = ownTop[slot] ? ownTop[slot] : decks.Length > 0 ? decks[0].sharedMaterial : null;
            return own ? own.mainTexture : null;
        }

        void WearGear(int design, bool board)
        {
            design = Mathf.Clamp(design, 0, GearDesigns.All.Length - 1);
            if (board) BoardDesign = design; else SkiDesign = design;
            if (!Application.isPlaying) return;
            int slot = board ? 1 : 0;
            foreach (var deck in Decks(board))
            {
                var materials = deck.sharedMaterials;
                if (materials.Length == 0) continue;
                if (!ownTop[slot]) ownTop[slot] = materials[0];
                if (design == 0) materials[0] = ownTop[slot];
                else
                {
                    // A copy, so the saved material is never altered.
                    if (!printed[slot]) printed[slot] = new Material(ownTop[slot]);
                    printed[slot].SetTexture("_BaseMap", GearDesigns.Sheet(design, board));
                    materials[0] = printed[slot];
                }
                deck.sharedMaterials = materials;
            }
        }

        void OnDestroy()
        {
            foreach (var material in printed)
                if (material) Destroy(material);
            if (dyedSkin) Destroy(dyedSkin);
            if (beanieMat) Destroy(beanieMat);
            if (dyed == null) return;
            foreach (var material in dyed) if (material) Destroy(material);
        }

        void Update()
        {
            if (MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen || GameMenu.IsOpen) return;
            if (Keyboard.current == null || !Keyboard.current.kKey.wasPressedThisFrame) return;
            Choose(Current + 1);
        }

        /// <summary>Switches character and remembers it.</summary>
        public void Choose(int index)
        {
            Wear(index);
            PlayerPrefs.SetInt(Key, Current);
            PlayerPrefs.Save();
        }

        /// <summary>The whole skinned model (bones and all) an outfit's body belongs to.</summary>
        static GameObject SkinOf(Outfit outfit) => outfit.skin.GetComponentInParent<SkinBody>(true).gameObject;

        /// <summary>The wingsuit is on: the same colours, cut close (WingsuitVisual). The chosen style stays as it is.</summary>
        [System.NonSerialized] public bool Suited;

        public void Wear(int index)
        {
            if (outfits == null || outfits.Length == 0) return;
            if (Application.isPlaying) EnsureStyleLoaded();
            if (!Suited) { WearNow(index); return; }
            var chosen = style;
            style.Top = TopStyle.Jacket;
            style.JacketFit = style.PantsFit = ClothingFit.Tight;
            style.Pants = default;
            style.Backpack = true;          // the rig hangs on the same harness
            try { WearNow(index); } finally { style = chosen; }
        }

        void WearNow(int index)
        {
            Current = ((index % outfits.Length) + outfits.Length) % outfits.Length;
            var outfit = outfits[Current];
            Material jacket = outfit.jacket, pants = outfit.pants, accent = outfit.accent;
            bool needDye = Application.isPlaying && (style.UseCustomColors || Palette > 0 || style.JacketPrint > 0 || style.PantsPrint > 0 || style.Top != TopStyle.Jacket);
            if (needDye)
            {
                // Copies, so the saved materials are never altered.
                dyed ??= new[] { new Material(jacket), new Material(pants), new Material(accent) };
                Color jCol, pCol, aCol;
                if (style.UseCustomColors)
                {
                    jCol = Swatches[style.JacketSwatch].color;
                    pCol = Swatches[style.PantsSwatch].color;
                    aCol = Swatches[style.AccentSwatch].color;
                }
                else if (Palette > 0)
                {
                    var colours = Palettes[Palette];
                    jCol = colours.jacket;
                    pCol = colours.pants;
                    aCol = colours.accent;
                }
                else
                {
                    jCol = outfit.jacket && outfit.jacket.HasProperty("_BaseColor") ? outfit.jacket.GetColor("_BaseColor") : Color.white;
                    pCol = outfit.pants && outfit.pants.HasProperty("_BaseColor") ? outfit.pants.GetColor("_BaseColor") : Color.white;
                    aCol = outfit.accent && outfit.accent.HasProperty("_BaseColor") ? outfit.accent.GetColor("_BaseColor") : Color.white;
                }
                if (Palette == 0 && !style.UseCustomColors) { dyed[0].CopyPropertiesFromMaterial(outfit.jacket); dyed[1].CopyPropertiesFromMaterial(outfit.pants); }
                float jSmooth = outfit.jacket && outfit.jacket.HasProperty("_Smoothness") ? outfit.jacket.GetFloat("_Smoothness") : 0.28f;
                float pSmooth = outfit.pants && outfit.pants.HasProperty("_Smoothness") ? outfit.pants.GetFloat("_Smoothness") : 0.18f;
                FabricPrints.Apply(dyed[0], style.JacketPrint, jCol, jSmooth);
                FabricPrints.Apply(dyed[1], style.PantsPrint, pCol, pSmooth);
                dyed[2].SetColor("_BaseColor", aCol);
                Pieced(dyed[0], dyed[1], Palette > 0 && !style.UseCustomColors ? Palettes[Palette] : !style.UseCustomColors ? Own[Current % 2] : new Palette_(null, 0, jCol, pCol, aCol, Second(jCol, aCol), 1, 0));
                jacket = dyed[0]; pants = dyed[1]; accent = dyed[2];
            }

            bool playerCloth = Application.isPlaying && GetComponent<RiderMotor>() && !GetComponent<Puppet>();
            ApplyParts(outfit, jacket, pants, accent, playerCloth);
        }

        /// <summary>The second cloth for colours picked one by one: the trim, or the same colour deeper when the trim is the coat's own.</summary>
        static Color Second(Color coat, Color trim)
        {
            float far = Mathf.Abs(coat.r - trim.r) + Mathf.Abs(coat.g - trim.g) + Mathf.Abs(coat.b - trim.b);
            return far > 0.25f ? trim : new Color(coat.r * 0.5f, coat.g * 0.5f, coat.b * 0.5f);
        }

        /// <summary>A saved jacket and trousers made up as a set is cut (the builder's and the crowd's).</summary>
        public static void Sew(Material top, Material legs, in Palette_ set)
        {
            FabricPrints.Piece(top, set.cut, FabricPrints.Kind.Shell, set.second, set.accent);
            FabricPrints.Piece(legs, set.pantsCut, FabricPrints.Kind.Twill, set.second, set.accent);
        }

        void Pieced(Material top, Material legs, in Palette_ set)
        {
            bool printed = style.JacketPrint > 0;
            var kind = style.Top == TopStyle.Jacket ? FabricPrints.Kind.Shell : FabricPrints.Kind.Cotton;
            // A printed coat has plain shoulders.
            FabricPrints.Piece(top, printed ? (style.Top == TopStyle.Jacket ? 1 : 0) : set.cut, kind, set.second, set.accent, printed);
            FabricPrints.Piece(legs, style.PantsPrint > 0 ? 0 : set.pantsCut, FabricPrints.Kind.Twill, set.second, set.accent, style.PantsPrint > 0);
        }

        void ApplyParts(Outfit outfit, Material jacket, Material pants, Material accent, bool enableCloth)
        {
            if (jacketParts != null)
                foreach (var part in jacketParts) if (part) part.sharedMaterial = jacket;
            if (pantsParts != null)
                foreach (var part in pantsParts) if (part) part.sharedMaterial = pants;
            if (accentParts != null)
                foreach (var part in accentParts) if (part) part.sharedMaterial = accent;

            float build = Application.isPlaying ? style.BuildScale : 1f;
            float jFit = Application.isPlaying ? RiderStyle.FitAmount(style.JacketFit) : 0f;
            float pFit = Application.isPlaying ? RiderStyle.FitAmount(style.PantsFit) : 0f;
            if (torso)
            {
                torso.profile = outfit.torso;
                torso.profileScale = new Vector2(build * (1f + jFit * 0.16f), Mathf.Lerp(1f, build, 0.7f) * (1f + jFit * 0.16f));
            }
            if (pelvis)
                pelvis.localScale = Vector3.Scale(outfit.pelvisScale, new Vector3(build * (1f + pFit * 0.12f), 1f, Mathf.Lerp(1f, build, 0.6f) * (1f + pFit * 0.12f)));

            for (int i = 0; i < outfits.Length; i++)
                if (outfits[i].hair) outfits[i].hair.SetActive(i == Current);

            if (Application.isPlaying)
            {
                var animator = GetComponent<RiderAnimator>();
                SkiKinds.Fit(animator, style.Skis);
                if (TryGetComponent(out RiderMotor motor) && !GetComponent<Puppet>()) motor.UseSkis(style.Skis);
                if (animator && animator.body)
                    animator.body.localScale = Vector3.one * style.Height;
                if (animator)
                {
                    // The pack is a wardrobe choice (off unless chosen); a figure with a motor also
                    // has it hidden every frame while the camera is at its eyes.
                    bool pack = style.Backpack && !Suited;       // the jet rig stands in its place
                    animator.wearBackpack = pack;
                    // A roomier or broader coat stands further off the back: the pack rides out with it.
                    animator.packPush = (style.BuildScale - 1.01f) * 0.09f + (RiderStyle.FitAmount(style.JacketFit) - 0.35f) * 0.04f;   // zero for the default regular fit
                    if (animator.backpack && animator.backpack.gameObject.activeSelf != pack)
                        animator.backpack.gameObject.SetActive(pack);
                }
                if (outfit.hair)
                {
                    HeadwearBuilder.Apply(outfit.hair, style.Headwear, Current == 1, accent, ref beanieMat, style.NeckGaiter);
                    var figure = outfit.skin ? outfit.skin.GetComponentInParent<SkinBody>(true) : null;
                    if (figure) figure.RefitHeadlamp(outfit.hair.transform);
                }
            }

            for (int i = 0; i < outfits.Length; i++)
                if (outfits[i].skin) SkinOf(outfits[i]).SetActive(i == Current);

            if (outfit.skin)
            {
                if (Application.isPlaying)
                {
                    var skinBody = outfit.skin.GetComponentInParent<SkinBody>(true);
                    if (skinBody)
                    {
                        skinBody.buildScale = build;
                        skinBody.cloth = Mathf.Max(RiderStyle.FitAmount(style.JacketFit), RiderStyle.FitAmount(style.PantsFit));
                        var cloth = skinBody.EnsureCloth();
                        var origSkin = cloth.OriginalSkinMaterial
                            ? cloth.OriginalSkinMaterial
                            : (outfit.skin.sharedMaterials.Length > 0 ? outfit.skin.sharedMaterials[0] : null);
                        var skinMat = ResolveSkinMaterial(origSkin, Current == 1);
                        cloth.Apply(outfit.skin, skinBody, style, skinMat, jacket, pants, accent, enableCloth);
                    }
                }
                else
                {
                    var worn = outfit.skin.sharedMaterials;
                    if (worn.Length >= 4 && (worn[1] != jacket || worn[2] != pants || worn[3] != accent))
                    {
                        worn[1] = jacket;
                        worn[2] = pants;
                        worn[3] = accent;
                        outfit.skin.sharedMaterials = worn;
                    }
                }
            }
        }

        Material ResolveSkinMaterial(Material originalSkin, bool female)
        {
            if (!originalSkin || style.SkinTone < 0 || style.SkinTone >= SkinTones.Length)
                return originalSkin;
            if (!dyedSkin || dyedSkin.shader != originalSkin.shader)
            {
                if (dyedSkin) Destroy(dyedSkin);
                dyedSkin = new Material(originalSkin) { name = "BodySkin Runtime" };
            }
            else
            {
                dyedSkin.CopyPropertiesFromMaterial(originalSkin);
            }
            var target = SkinTones[style.SkinTone].color;
            // What the painted skins are like to begin with.
            var reference = female ? new Color(0.86f, 0.64f, 0.52f) : new Color(0.87f, 0.60f, 0.46f);
            var tint = new Color(
                Mathf.Clamp(target.r / Mathf.Max(0.08f, reference.r), 0.25f, 2.05f),
                Mathf.Clamp(target.g / Mathf.Max(0.08f, reference.g), 0.25f, 2.05f),
                Mathf.Clamp(target.b / Mathf.Max(0.08f, reference.b), 0.25f, 2.05f),
                1f);
            dyedSkin.SetColor("_BaseColor", tint);
            return dyedSkin;
        }
    }
}
