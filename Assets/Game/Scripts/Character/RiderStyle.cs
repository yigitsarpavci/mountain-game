using UnityEngine;

namespace Mountain
{
    public enum ClothingFit : byte
    {
        Tight = 0,      // Dar
        Regular = 1,    // Normal
        Baggy = 2,      // Bol
        Oversized = 3   // Çok bol
    }

    public enum TopStyle : byte
    {
        Jacket = 0,     // Mont
        Hoodie = 1,     // Kapüşonlu
        TallTee = 2     // Uzun tişört
    }

    public enum PantsStyle : byte
    {
        Straight = 0,   // Düz
        Baggy = 1,      // Bol
        Cargo = 2       // Kargo
    }

    public enum HeadwearStyle : byte
    {
        Helmet = 0,     // Kask
        Beanie = 1,     // Bere
        None = 2,       // Bere+kask yok
        PomBeanie = 3   // Ponponlu bere
    }

    /// <summary>
    /// All freeride clothing, headwear, body proportion and custom swatch choices for a rider.
    /// Compactly packable into 5 bytes (uint + byte; bits 26 and 27 carry the gaiter and the pack) for network sync and persisted in PlayerPrefs.
    /// </summary>
    public struct RiderStyle : System.IEquatable<RiderStyle>
    {
        public const float MinHeight = 0.92f;
        public const float MaxHeight = 1.08f;
        public const int DefaultSkinTone = -1;      // use the character's own tone
        public const int SkinToneCount = 6;
        public const int SwatchCount = 16;
        public const int FabricPrintCount = FabricPrints.PrintCount;

        public ClothingFit JacketFit;
        public ClothingFit PantsFit;
        public TopStyle Top;
        public PantsStyle Pants;
        public HeadwearStyle Headwear;
        /// <summary>A neck gaiter over the collar (bit 26 on the wire; absent in older packets = off).</summary>
        public bool NeckGaiter;
        /// <summary>A freeride backpack with its shovel (bit 27 on the wire; default off).</summary>
        public bool Backpack;
        /// <summary>Height scale in [0.92, 1.08].</summary>
        public float Height;
        /// <summary>Build in [0, 1]: 0 slim, 0.5 regular, 1 broad.</summary>
        public float Build;
        /// <summary>0..5 for explicit skin tones, or -1 for the character's default tone.</summary>
        public int SkinTone;
        /// <summary>When true, colours come from the free swatch indices instead of a shop Palette.</summary>
        public bool UseCustomColors;
        public byte JacketSwatch;
        public byte PantsSwatch;
        public byte AccentSwatch;
        /// <summary>Fabric print index (0 = solid colour, 1..12 = CC0 fabric prints). JacketPrint travels in bits 28..31 of the style bits; PantsPrint in bits 0..3 of the extras byte.</summary>
        public byte JacketPrint;
        public byte PantsPrint;
        /// <summary>The kind of ski (bits 4..6 of the extras byte; 0 = all-mountain, as in older packets).</summary>
        public SkiKind Skis;

        /// <summary>Default look: a regular-fit jacket and straight pants. Baggy is a wardrobe choice.</summary>
        public static RiderStyle Default => new()
        {
            JacketFit = ClothingFit.Regular,
            PantsFit = ClothingFit.Regular,
            Top = TopStyle.Jacket,
            Pants = PantsStyle.Straight,
            Headwear = HeadwearStyle.Helmet,
            NeckGaiter = false,
            Backpack = false,
            Height = 1f,
            Build = 0.5f,
            SkinTone = DefaultSkinTone,
            UseCustomColors = false,
            JacketSwatch = 5,
            PantsSwatch = 3,
            AccentSwatch = 0
        };

        /// <summary>A clean freeride look for NPC puppets without extreme height/build shifts.</summary>
        public static RiderStyle ForNpc(int seed)
        {
            int h = Mathf.Abs(seed * 73856093);
            var s = Default;
            // Most people on the hill wear regular-fit gear; about one in four goes baggy.
            bool baggy = (h & 3) == 0;
            s.JacketFit = baggy ? ClothingFit.Baggy : ClothingFit.Regular;
            s.PantsFit = baggy ? ClothingFit.Baggy : ClothingFit.Regular;
            s.Top = (h % 5) == 0 ? TopStyle.Hoodie : TopStyle.Jacket;
            s.Pants = baggy ? (((h >> 4) & 1) == 0 ? PantsStyle.Baggy : PantsStyle.Cargo) : PantsStyle.Straight;
            s.Headwear = (h % 6) == 0 ? (((h >> 9) & 1) == 0 ? HeadwearStyle.Beanie : HeadwearStyle.PomBeanie) : HeadwearStyle.Helmet;
            // About one in five wears a neck gaiter, one in four a pack.
            s.NeckGaiter = ((h >> 11) % 5) == 0;
            s.Backpack = ((h >> 13) & 3) == 0;
            // Most on the pistes ride piste or all-mountain skis; now and then someone has wide or twin-tip ones.
            s.Skis = ((h >> 16) % 10) switch { < 4 => SkiKind.Piste, < 7 => SkiKind.AllMountain, 7 => SkiKind.Powder, 8 => SkiKind.Park, _ => SkiKind.Race };
            return s;
        }

        public RiderStyle Clamped()
        {
            var s = this;
            s.JacketFit = (ClothingFit)Mathf.Clamp((int)s.JacketFit, 0, 3);
            s.PantsFit = (ClothingFit)Mathf.Clamp((int)s.PantsFit, 0, 3);
            s.Top = (TopStyle)Mathf.Clamp((int)s.Top, 0, 2);
            s.Pants = (PantsStyle)Mathf.Clamp((int)s.Pants, 0, 2);
            s.Headwear = (HeadwearStyle)Mathf.Clamp((int)s.Headwear, 0, 3);
            s.Height = float.IsNaN(s.Height) ? 1f : Mathf.Clamp(s.Height, MinHeight, MaxHeight);
            s.Build = float.IsNaN(s.Build) ? 0.5f : Mathf.Clamp01(s.Build);
            s.SkinTone = s.SkinTone < 0 ? DefaultSkinTone : Mathf.Clamp(s.SkinTone, 0, SkinToneCount - 1);
            s.JacketSwatch = (byte)Mathf.Clamp(s.JacketSwatch, 0, SwatchCount - 1);
            s.PantsSwatch = (byte)Mathf.Clamp(s.PantsSwatch, 0, SwatchCount - 1);
            s.AccentSwatch = (byte)Mathf.Clamp(s.AccentSwatch, 0, SwatchCount - 1);
            s.JacketPrint = (byte)Mathf.Clamp(s.JacketPrint, 0, FabricPrintCount);
            s.PantsPrint = (byte)Mathf.Clamp(s.PantsPrint, 0, FabricPrintCount);
            s.Skis = (SkiKind)Mathf.Clamp((int)s.Skis, 0, SkiKinds.Count - 1);
            return s;
        }

        /// <summary>Width multiplier for body build: 0.86 (slim) .. 1.00 (normal) .. 1.16 (broad).</summary>
        public float BuildScale => Mathf.Lerp(0.86f, 1.16f, Mathf.Clamp01(Build));

        /// <summary>Normalised looseness 0..1 for a ClothingFit level.</summary>
        public static float FitAmount(ClothingFit fit) => fit switch
        {
            ClothingFit.Tight => 0f,
            ClothingFit.Regular => 0.35f,
            ClothingFit.Baggy => 0.72f,
            _ => 1f
        };

        /// <summary>True when geometry of the cloth shell depends on these fields (materials/headwear/skin excluded).</summary>
        public bool SameShellShape(in RiderStyle other) =>
            JacketFit == other.JacketFit && PantsFit == other.PantsFit
            && Top == other.Top && Pants == other.Pants
            && Backpack == other.Backpack
            && Mathf.Abs(Build - other.Build) < 0.005f;

        /// <summary>Packs all choices into 5 bytes (4-byte bitfield + 1-byte body proportions).</summary>
        public void Pack(out uint styleBits, out byte bodyShape) => Pack(out styleBits, out bodyShape, out _);

        /// <summary>
        /// Wire extras byte (the 6th byte): bits 0..3 = PantsPrint (0 = solid), bits 4..6 = the kind of ski,
        /// bit 7 spare (senders write 0, readers ignore it). 0 = no extras.
        /// </summary>
        public static byte PackExtras(byte pantsPrint, SkiKind skis = SkiKind.AllMountain) =>
            (byte)(Mathf.Clamp(pantsPrint, 0, 15) | (Mathf.Clamp((int)skis, 0, SkiKinds.Count - 1) << 4));

        public void Pack(out uint styleBits, out byte bodyShape, out byte extras)
        {
            extras = PackExtras(PantsPrint, Skis);
            var s = Clamped();
            uint skinEncoded = s.SkinTone < 0 ? 7u : (uint)s.SkinTone;
            styleBits = ((uint)s.JacketFit & 3u)
                      | (((uint)s.PantsFit & 3u) << 2)
                      | (((uint)s.Top & 3u) << 4)
                      | (((uint)s.Pants & 3u) << 6)
                      | (((uint)s.Headwear & 3u) << 8)
                      | ((skinEncoded & 7u) << 10)
                      | (s.UseCustomColors ? (1u << 13) : 0u)
                      | (((uint)s.JacketSwatch & 15u) << 14)
                      | (((uint)s.PantsSwatch & 15u) << 18)
                      | (((uint)s.AccentSwatch & 15u) << 22)
                      | (s.NeckGaiter ? (1u << 26) : 0u)
                      | (s.Backpack ? (1u << 27) : 0u)
                      | (((uint)s.JacketPrint & 15u) << 28);

            int hNib = Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(MinHeight, MaxHeight, s.Height) * 15f), 0, 15);
            int bNib = Mathf.Clamp(Mathf.RoundToInt(s.Build * 15f), 0, 15);
            bodyShape = (byte)(hNib | (bNib << 4));
        }

        /// <summary>Restores choices from the 5-byte wire representation.</summary>
        public static RiderStyle Unpack(uint styleBits, byte bodyShape) => Unpack(styleBits, bodyShape, 0);

        /// <summary>As Unpack, plus the extras byte (pants print in bits 0..3); extras 0 = no print.</summary>
        public static RiderStyle Unpack(uint styleBits, byte bodyShape, byte extras)
        {
            int skinRaw = (int)((styleBits >> 10) & 7u);
            int hNib = bodyShape & 15;
            int bNib = (bodyShape >> 4) & 15;
            return new RiderStyle
            {
                JacketFit = (ClothingFit)(styleBits & 3u),
                PantsFit = (ClothingFit)((styleBits >> 2) & 3u),
                Top = (TopStyle)Mathf.Min(2, (int)((styleBits >> 4) & 3u)),
                Pants = (PantsStyle)Mathf.Min(2, (int)((styleBits >> 6) & 3u)),
                Headwear = (HeadwearStyle)(int)((styleBits >> 8) & 3u),
                NeckGaiter = ((styleBits >> 26) & 1u) != 0u,
                Backpack = ((styleBits >> 27) & 1u) != 0u,
                SkinTone = skinRaw >= SkinToneCount ? DefaultSkinTone : skinRaw,
                UseCustomColors = ((styleBits >> 13) & 1u) != 0u,
                JacketSwatch = (byte)((styleBits >> 14) & 15u),
                PantsSwatch = (byte)((styleBits >> 18) & 15u),
                AccentSwatch = (byte)((styleBits >> 22) & 15u),
                JacketPrint = (byte)((styleBits >> 28) & 15u),
                PantsPrint = (byte)(extras & 15),
                Skis = (SkiKind)((extras >> 4) & 7),
                Height = Mathf.Lerp(MinHeight, MaxHeight, hNib / 15f),
                Build = bNib / 15f
            }.Clamped();
        }

        // PlayerPrefs keys (all new; existing mountain.look / palette / owned keys stay untouched).
        const string KeyJacketFit = "mountain.style.jacketFit";
        const string KeyPantsFit = "mountain.style.pantsFit";
        const string KeyTop = "mountain.style.top";
        const string KeyPants = "mountain.style.pants";
        const string KeyHeadwear = "mountain.style.headwear";
        const string KeyGaiter = "mountain.style.gaiter";
        const string KeyBackpack = "mountain.style.backpack";
        const string KeyHeight = "mountain.style.height";
        const string KeyBuild = "mountain.style.build";
        const string KeySkin = "mountain.style.skin";
        const string KeyCustomColors = "mountain.style.customColors";
        const string KeyJacketSwatch = "mountain.style.jacketSwatch";
        const string KeyPantsSwatch = "mountain.style.pantsSwatch";
        const string KeyAccentSwatch = "mountain.style.accentSwatch";
        const string KeyJacketPrint = "mountain.style.jacketPrint";
        const string KeyPantsPrint = "mountain.style.pantsPrint";
        const string KeySkis = "mountain.style.skis";

        public static RiderStyle Load()
        {
            var d = Default;
            return new RiderStyle
            {
                JacketFit = (ClothingFit)PlayerPrefs.GetInt(KeyJacketFit, (int)d.JacketFit),
                PantsFit = (ClothingFit)PlayerPrefs.GetInt(KeyPantsFit, (int)d.PantsFit),
                Top = (TopStyle)PlayerPrefs.GetInt(KeyTop, (int)d.Top),
                Pants = (PantsStyle)PlayerPrefs.GetInt(KeyPants, (int)d.Pants),
                Headwear = (HeadwearStyle)PlayerPrefs.GetInt(KeyHeadwear, (int)d.Headwear),
                NeckGaiter = PlayerPrefs.GetInt(KeyGaiter, 0) != 0,
                Backpack = PlayerPrefs.GetInt(KeyBackpack, 0) != 0,
                Height = PlayerPrefs.GetFloat(KeyHeight, d.Height),
                Build = PlayerPrefs.GetFloat(KeyBuild, d.Build),
                SkinTone = PlayerPrefs.GetInt(KeySkin, d.SkinTone),
                UseCustomColors = PlayerPrefs.GetInt(KeyCustomColors, 0) != 0,
                JacketSwatch = (byte)PlayerPrefs.GetInt(KeyJacketSwatch, d.JacketSwatch),
                PantsSwatch = (byte)PlayerPrefs.GetInt(KeyPantsSwatch, d.PantsSwatch),
                AccentSwatch = (byte)PlayerPrefs.GetInt(KeyAccentSwatch, d.AccentSwatch),
                JacketPrint = (byte)PlayerPrefs.GetInt(KeyJacketPrint, 0),
                PantsPrint = (byte)PlayerPrefs.GetInt(KeyPantsPrint, 0),
                Skis = (SkiKind)PlayerPrefs.GetInt(KeySkis, 0)
            }.Clamped();
        }

        public void Save()
        {
            var s = Clamped();
            PlayerPrefs.SetInt(KeyJacketFit, (int)s.JacketFit);
            PlayerPrefs.SetInt(KeyPantsFit, (int)s.PantsFit);
            PlayerPrefs.SetInt(KeyTop, (int)s.Top);
            PlayerPrefs.SetInt(KeyPants, (int)s.Pants);
            PlayerPrefs.SetInt(KeyHeadwear, (int)s.Headwear);
            PlayerPrefs.SetInt(KeyGaiter, s.NeckGaiter ? 1 : 0);
            PlayerPrefs.SetInt(KeyBackpack, s.Backpack ? 1 : 0);
            PlayerPrefs.SetFloat(KeyHeight, s.Height);
            PlayerPrefs.SetFloat(KeyBuild, s.Build);
            PlayerPrefs.SetInt(KeySkin, s.SkinTone);
            PlayerPrefs.SetInt(KeyCustomColors, s.UseCustomColors ? 1 : 0);
            PlayerPrefs.SetInt(KeyJacketSwatch, s.JacketSwatch);
            PlayerPrefs.SetInt(KeyPantsSwatch, s.PantsSwatch);
            PlayerPrefs.SetInt(KeyAccentSwatch, s.AccentSwatch);
            PlayerPrefs.SetInt(KeyJacketPrint, s.JacketPrint);
            PlayerPrefs.SetInt(KeyPantsPrint, s.PantsPrint);
            PlayerPrefs.SetInt(KeySkis, (int)s.Skis);
            PlayerPrefs.Save();
        }

        public bool Equals(RiderStyle other) =>
            JacketFit == other.JacketFit && PantsFit == other.PantsFit
            && Top == other.Top && Pants == other.Pants && Headwear == other.Headwear
            && NeckGaiter == other.NeckGaiter && Backpack == other.Backpack
            && Mathf.Abs(Height - other.Height) < 1e-4f
            && Mathf.Abs(Build - other.Build) < 1e-4f
            && SkinTone == other.SkinTone
            && UseCustomColors == other.UseCustomColors
            && JacketSwatch == other.JacketSwatch
            && PantsSwatch == other.PantsSwatch
            && AccentSwatch == other.AccentSwatch
            && JacketPrint == other.JacketPrint
            && PantsPrint == other.PantsPrint
            && Skis == other.Skis;

        public override bool Equals(object obj) => obj is RiderStyle other && Equals(other);

        public override int GetHashCode()
        {
            Pack(out uint bits, out byte body);
            return unchecked(((int)bits * 397) ^ body);
        }

        public static bool operator ==(RiderStyle a, RiderStyle b) => a.Equals(b);
        public static bool operator !=(RiderStyle a, RiderStyle b) => !a.Equals(b);
    }
}
