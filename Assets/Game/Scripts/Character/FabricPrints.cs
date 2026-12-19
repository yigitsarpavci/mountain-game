using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Catalog and runtime loader for the 12 seamless fabric prints (drawn by Tools/Textures/fabric_prints.py) under
    /// Assets/Game/Textures/Fabric/Resources/Fabric/ (index 0 = Solid colour without a print).
    /// </summary>
    public static class FabricPrints
    {
        public readonly struct Entry
        {
            public readonly string Key;
            public readonly string NameTr;
            public readonly string NameEn;
            public readonly float Tile;
            public readonly float Smoothness;
            public readonly float BumpScale;
            public readonly Color PreviewColor;
            /// <summary>Whose normal map it shares.</summary>
            public readonly string Weave;

            public Entry(string key, string nameTr, string nameEn, float tile, float smoothness, float bumpScale, Color preview, string weave = null)
            {
                Key = key;
                NameTr = nameTr;
                NameEn = nameEn;
                Tile = tile;
                Smoothness = smoothness;
                BumpScale = bumpScale;
                PreviewColor = preview;
                Weave = weave;
            }
        }

        /// <summary>Index 0 = Solid (uses palette/swatch colour); 1..12 = the 12 fabric prints.</summary>
        public static readonly Entry[] All =
        {
            new(null,                  "Düz Renk",        "Solid Color",     1f,   0.25f, 0f,    new Color(0.55f, 0.58f, 0.64f)),
            new("camo_terrain", "Arazi Kamuflaj", "Terrain Camo", 3.0f, 0.22f, 0.60f, new Color(0.44f, 0.42f, 0.32f), "camo_snow"),
            new("camo_snow", "Kar Kamuflaj", "Snow Camo", 3.0f, 0.22f, 0.60f, new Color(0.87f, 0.89f, 0.89f), "camo_snow"),
            new("topo_lines", "Topo Çizgi", "Topo Lines", 2.6f, 0.28f, 0.55f, new Color(0.11f, 0.13f, 0.13f), "camo_snow"),
            new("plaid_rust", "Pas Ekose", "Rust Plaid", 2.6f, 0.10f, 0.80f, new Color(0.55f, 0.23f, 0.13f), "flannel_blue_grey"),
            new("plaid_sage", "Adaçayı Ekose", "Sage Plaid", 2.6f, 0.10f, 0.80f, new Color(0.49f, 0.52f, 0.44f), "flannel_blue_grey"),
            new("plaid_shadow", "Gölge Ekose", "Shadow Plaid", 2.6f, 0.10f, 0.80f, new Color(0.23f, 0.25f, 0.28f), "flannel_blue_grey"),
            new("checker_washed", "Yıkanmış Dama", "Washed Checker", 3.4f, 0.15f, 0.60f, new Color(0.66f, 0.64f, 0.58f), "camo_snow"),
            new("acid_wash", "Asit Yıkama", "Acid Wash", 2.4f, 0.14f, 0.60f, new Color(0.29f, 0.30f, 0.31f), "denim_indigo"),
            new("shibori_indigo", "Shibori Boyama", "Shibori Dye", 2.2f, 0.14f, 0.50f, new Color(0.12f, 0.20f, 0.31f), "camo_snow"),
            new("ridge_sunset", "Gün Batımı Sırtları", "Sunset Ridges", 2.0f, 0.24f, 0.50f, new Color(0.73f, 0.38f, 0.24f), "camo_snow"),
            new("denim_washed", "Yıkanmış Denim", "Washed Denim", 3.0f, 0.13f, 0.75f, new Color(0.35f, 0.42f, 0.50f), "denim_indigo"),
            new("aura_fade", "Aura Geçiş", "Aura Fade", 1.6f, 0.24f, 0.45f, new Color(0.80f, 0.72f, 0.85f), "camo_snow")
        };

        public const int PrintCount = 12;

        static Texture2D[] cachedAlbedo;
        static Texture2D[] cachedNormal;
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int SheenId = Shader.PropertyToID("_Sheen");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            cachedAlbedo = null;
            cachedNormal = null;
        }

        static readonly int CutId = Shader.PropertyToID("_ClothCut"), SecondId = Shader.PropertyToID("_ClothB"), ThirdId = Shader.PropertyToID("_ClothC"), CreasesId = Shader.PropertyToID("_ClothCreases");

        /// <summary>What a cloth is: how it shines, creases and is woven (the numbers Surface.shader reads).</summary>
        public enum Kind { Shell, Cotton, Twill }

        /// <summary>
        /// How a garment is pieced together: its panels, their second and third colours and the cloth. The seams and panels are
        /// drawn by Surface.shader on the garment's own pattern, so they stay sharp however near the camera is.
        /// </summary>
        public static void Piece(Material mat, int cut, Kind kind, Color second, Color third, bool printed = false)
        {
            if (!mat || !mat.HasProperty(CutId)) return;
            mat.EnableKeyword("_CLOTH");
            mat.SetFloat("_Cloth", 1f);         // the switch the keyword belongs to: loading a material turns it back off otherwise
            mat.SetVector(CutId, new Vector4(cut, (int)kind, kind == Kind.Shell ? 0.85f : kind == Kind.Twill ? 0.5f : 0.35f, printed ? 1f : 0f));
            mat.SetColor(SecondId, second);
            mat.SetColor(ThirdId, third);
            mat.SetFloat(SheenId, kind == Kind.Cotton ? 0.55f : kind == Kind.Twill ? 0.3f : 0.15f);
            if (!printed) mat.SetFloat(SmoothnessId, kind == Kind.Shell ? 0.36f : kind == Kind.Twill ? 0.22f : 0.1f);
            if (!mat.GetTexture(CreasesId)) mat.SetTexture(CreasesId, Creases);
        }

        static Texture2D creases;
        public static Texture2D Creases => creases ? creases : creases = Resources.Load<Texture2D>("Fabric/cloth_creases");

        public static int ClampIndex(int index) => Mathf.Clamp(index, 0, All.Length - 1);

        public static Texture2D Albedo(int index)
        {
            index = ClampIndex(index);
            if (index == 0) return null;
            cachedAlbedo ??= new Texture2D[All.Length];
            if (!cachedAlbedo[index])
                cachedAlbedo[index] = Resources.Load<Texture2D>("Fabric/" + All[index].Key + "_albedo");
            return cachedAlbedo[index];
        }

        public static Texture2D Normal(int index)
        {
            index = ClampIndex(index);
            if (index == 0) return null;
            cachedNormal ??= new Texture2D[All.Length];
            if (!cachedNormal[index])
                cachedNormal[index] = Resources.Load<Texture2D>("Fabric/" + All[index].Weave + "_normal");
            return cachedNormal[index];
        }

        /// <summary>
        /// Applies a fabric print (or clears it back to solid colour when printIndex == 0) onto
        /// a runtime material instance without touching saved asset materials.
        /// </summary>
        public static void Apply(Material mat, int printIndex, Color solidBaseColor, float defaultSmoothness)
        {
            if (!mat) return;
            printIndex = ClampIndex(printIndex);
            var entry = All[printIndex];
            if (printIndex == 0)
            {
                if (mat.HasProperty(BaseMapId)) mat.SetTexture(BaseMapId, null);
                if (mat.HasProperty(BaseMapStId)) mat.SetVector(BaseMapStId, new Vector4(1f, 1f, 0f, 0f));
                if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, solidBaseColor);
                if (mat.HasProperty(BumpMapId)) mat.SetTexture(BumpMapId, null);
                mat.DisableKeyword("_NORMALMAP");
                if (mat.HasProperty(SmoothnessId)) mat.SetFloat(SmoothnessId, defaultSmoothness);
                return;
            }

            var albedo = Albedo(printIndex);
            var normal = Normal(printIndex);
            if (mat.HasProperty(BaseMapId)) mat.SetTexture(BaseMapId, albedo);
            if (mat.HasProperty(BaseMapStId)) mat.SetVector(BaseMapStId, new Vector4(entry.Tile, entry.Tile, 0f, 0f));
            // Keep fabric print hues faithful when albedo is present; fall back to PreviewColor if missing.
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, albedo ? Color.white : entry.PreviewColor);
            if (mat.HasProperty(BumpMapId))
            {
                mat.SetTexture(BumpMapId, normal);
                if (normal)
                {
                    mat.EnableKeyword("_NORMALMAP");
                    if (mat.HasProperty(BumpScaleId)) mat.SetFloat(BumpScaleId, entry.BumpScale);
                }
                else
                {
                    mat.DisableKeyword("_NORMALMAP");
                }
            }
            if (mat.HasProperty(SmoothnessId)) mat.SetFloat(SmoothnessId, entry.Smoothness);
            if (mat.HasProperty(SheenId)) mat.SetFloat(SheenId, Mathf.Lerp(0.12f, 0.42f, 1f - entry.Smoothness));
        }
    }
}
