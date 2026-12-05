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
            new("Altın Madalya", 2000, new Color(0.9f, 0.66f, 0.1f), new Color(0.05f, 0.05f, 0.06f), new Color(0.98f, 0.96f, 0.9f))
        };

        const string PaletteKey = "mountain.palette", OwnedKey = "mountain.owned";

        bool ownedLoaded;
        int ownedMask;

        public int Palette { get; private set; }
        public bool Owns(int palette)
        {
            if (palette == 0) return true;
            if (!ownedLoaded)
            {
                ownedMask = PlayerPrefs.GetInt(OwnedKey, 0);
                ownedLoaded = true;
            }
            return (ownedMask & (1 << palette)) != 0;
        }

        Material[] dyed;

        /// <summary>Puts on a colour set (and remembers that it is now owned).</summary>
        public void Dress(int palette)
        {
            Palette = Mathf.Clamp(palette, 0, Palettes.Length - 1);
            if (!ownedLoaded)
            {
                ownedMask = PlayerPrefs.GetInt(OwnedKey, 0);
                ownedLoaded = true;
            }
            ownedMask |= 1 << Palette;
            PlayerPrefs.SetInt(OwnedKey, ownedMask);
            PlayerPrefs.SetInt(PaletteKey, Palette);
            PlayerPrefs.Save();
            Wear(Current);
        }

        public Outfit[] outfits;
        public Renderer[] jacketParts, pantsParts, accentParts;
        public BodyTube torso;
        public Transform pelvis;

        public int Current { get; private set; }
        public string CurrentName => outfits[Current].name;

        /// <summary>Dresses another player's figure as theirs is, without touching what is saved here.</summary>
        public void Mirror(int outfit, int palette)
        {
            Palette = Mathf.Clamp(palette, 0, Palettes.Length - 1);
            Wear(outfit);
        }

        void Start()
        {
            Palette = Mathf.Clamp(PlayerPrefs.GetInt(PaletteKey, 0), 0, Palettes.Length - 1);
            Wear(PlayerPrefs.GetInt(Key, 0));
        }

        void OnDestroy()
        {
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
