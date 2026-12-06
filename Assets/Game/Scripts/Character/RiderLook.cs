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
            public readonly Color jacket, pants, accent;
            public Palette_(string name, int price, Color jacket, Color pants, Color accent)
            {
                this.name = name; this.price = price; this.jacket = jacket; this.pants = pants; this.accent = accent;
            }
        }

        /// <summary>Colour sets sold in the ski shop. The first is the character's own.</summary>
        public static readonly Palette_[] Palettes =
        {
            new("Standart Takım", 0, Color.white, Color.white, Color.white),
            new("Gece Mavisi", 200, new Color(0.05f, 0.14f, 0.4f), new Color(0.04f, 0.05f, 0.09f), new Color(0.2f, 0.75f, 1f)),
            new("Karanlık Orman", 300, new Color(0.06f, 0.24f, 0.14f), new Color(0.14f, 0.11f, 0.07f), new Color(0.92f, 0.72f, 0.1f)),
            new("Kar Leoparı", 450, new Color(0.88f, 0.9f, 0.92f), new Color(0.2f, 0.21f, 0.24f), new Color(0.1f, 0.1f, 0.12f)),
            new("Kızıl Ayı", 600, new Color(0.5f, 0.03f, 0.05f), new Color(0.06f, 0.05f, 0.05f), new Color(0.95f, 0.92f, 0.85f)),
            new("Retro 80'ler", 800, new Color(0.95f, 0.16f, 0.6f), new Color(0.06f, 0.55f, 0.6f), new Color(1f, 0.88f, 0.1f)),
            new("Altın Madalya", 2000, new Color(0.9f, 0.66f, 0.1f), new Color(0.05f, 0.05f, 0.06f), new Color(0.98f, 0.96f, 0.9f)),
            // Sold since: added at the end, so what is already owned keeps its number.
            new("Buz Mavisi", 0, new Color(0.55f, 0.82f, 0.95f), new Color(0.12f, 0.2f, 0.3f), new Color(0.97f, 0.98f, 1f)),
            new("Mandalina", 150, new Color(0.98f, 0.45f, 0.04f), new Color(0.13f, 0.14f, 0.17f), new Color(0.99f, 0.92f, 0.78f)),
            new("Lavanta", 250, new Color(0.55f, 0.42f, 0.82f), new Color(0.2f, 0.16f, 0.3f), new Color(0.82f, 0.96f, 0.66f)),
            new("Çam ve Krem", 350, new Color(0.86f, 0.8f, 0.64f), new Color(0.1f, 0.24f, 0.18f), new Color(0.75f, 0.3f, 0.12f)),
            new("Gece Siyahı", 500, new Color(0.035f, 0.037f, 0.045f), new Color(0.035f, 0.037f, 0.045f), new Color(0.95f, 0.12f, 0.1f)),
            new("Neon Limon", 700, new Color(0.72f, 0.96f, 0.08f), new Color(0.07f, 0.08f, 0.1f), new Color(0.08f, 0.85f, 0.9f)),
            new("Bordo Klasik", 900, new Color(0.33f, 0.04f, 0.12f), new Color(0.55f, 0.52f, 0.46f), new Color(0.93f, 0.76f, 0.42f)),
            new("Okyanus", 1000, new Color(0.02f, 0.42f, 0.55f), new Color(0.02f, 0.1f, 0.2f), new Color(1f, 0.55f, 0.35f)),
            new("Buzul Pembesi", 1200, new Color(0.98f, 0.66f, 0.74f), new Color(0.93f, 0.93f, 0.95f), new Color(0.3f, 0.2f, 0.42f))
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
        public void Mirror(int outfit, int palette, int skis = 0, int board = 0)
        {
            if (skis != SkiDesign) WearGear(skis, false);
            if (board != BoardDesign) WearGear(board, true);
            Palette = Mathf.Clamp(palette, 0, Palettes.Length - 1);
            Wear(outfit);
        }

        void Start()
        {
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
            if (dyed == null) return;
            foreach (var material in dyed) Destroy(material);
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

        public void Wear(int index)
        {
            Current = ((index % outfits.Length) + outfits.Length) % outfits.Length;
            var outfit = outfits[Current];
            Material jacket = outfit.jacket, pants = outfit.pants, accent = outfit.accent;
            if (Palette > 0 && Application.isPlaying)
            {
                // Copies, so the saved materials are never altered.
                dyed ??= new[] { new Material(jacket), new Material(pants), new Material(accent) };
                var colours = Palettes[Palette];
                dyed[0].SetColor("_BaseColor", colours.jacket);
                dyed[1].SetColor("_BaseColor", colours.pants);
                dyed[2].SetColor("_BaseColor", colours.accent);
                jacket = dyed[0]; pants = dyed[1]; accent = dyed[2];
            }
            foreach (var part in jacketParts) part.sharedMaterial = jacket;
            foreach (var part in pantsParts) part.sharedMaterial = pants;
            foreach (var part in accentParts) part.sharedMaterial = accent;
            torso.profile = outfit.torso;
            pelvis.localScale = outfit.pelvisScale;
            for (int i = 0; i < outfits.Length; i++)
                if (outfits[i].hair) outfits[i].hair.SetActive(i == Current);
            if (outfit.skin)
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
            for (int i = 0; i < outfits.Length; i++)
                if (outfits[i].skin) SkinOf(outfits[i]).SetActive(i == Current);
        }
    }
}
