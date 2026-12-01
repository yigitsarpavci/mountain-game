using UnityEngine;

namespace Mountain
{
    /// <summary>The windows for ordering and shopping. The casino has its own panel.</summary>
    [RequireComponent(typeof(InteractionSystem))]
    public class VillageMenu : MonoBehaviour
    {
        readonly UiKit ui = new();
        InteractionSystem system;
        RiderLook look;
        GUIStyle button;

        static readonly (string name, int price)[] Cafe = { ("Sıcak çikolata", 40), ("Salep", 35), ("Çay", 15), ("Banitsa", 30), ("Elmalı turta", 45) };
        static readonly (string name, int price)[] Food = { ("Sosisli", 35), ("Banitsa", 30), ("Sıcak mısır", 20), ("Gözleme", 40) };
        static readonly (string name, int price)[] Bar = { ("Bira", 35), ("Sıcak şarap", 45), ("Rakiya", 40), ("Limonata", 20) };

        static readonly string[] CafeLabels = Labels(Cafe, false), FoodLabels = Labels(Food, false),
                                 BarLabels = Labels(Bar, false), CasinoBarLabels = Labels(Bar, true);

        // Which food or drink each is; made once, not every time the window is drawn.
        static readonly System.Func<string, Emote>
            CafeKind = name => name is "Banitsa" or "Elmalı turta" ? Emote.Food : Emote.HotDrink,
            FoodKind = _ => Emote.Food,
            BarKind = name => name == "Sıcak şarap" ? Emote.HotDrink : Emote.Beer;

        CachedText<int> money, wardrobe;
        CachedText<string> character;
        string[] outfitLabels;

        /// <summary>A line of a menu: the name, and the price or "ücretsiz".</summary>
        public static string OrderLabel(string name, int price) => price > 0 ? $"{name}   -   {price}" : $"{name}   -   ücretsiz";

        static string[] Labels((string name, int price)[] items, bool free) =>
            System.Array.ConvertAll(items, item => OrderLabel(item.name, free ? 0 : item.price));

        void Awake()
        {
            useGUILayout = false;
            system = GetComponent<InteractionSystem>();
        }

        void Start() => look = system.rider.GetComponent<RiderLook>();

        bool Button(Rect rect, string text, bool enabled = true)
        {
            button ??= new GUIStyle { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 23 };
            bool over = rect.Contains(Event.current.mousePosition);
            ui.Panel(rect, !enabled ? new Color(0.3f, 0.32f, 0.38f, 0.7f) : over ? UiKit.Accent : new Color(0.18f, 0.24f, 0.36f, 0.96f));
            button.normal.textColor = enabled && over ? new Color(0.1f, 0.05f, 0f) : Color.white;
            GUI.Label(rect, text, button);
            return enabled && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        void OnGUI()
        {
            if (system.Open is InteractionSystem.Screen_.None or InteractionSystem.Screen_.Casino || MapView.IsOpen) return;
            if (!UiKit.Wanted(Event.current.type)) return;
            GUI.depth = -5;
            ui.Begin(900f);
            var card = new Rect(ui.Width * 0.5f - 430f, 190f, 860f, 640f);
            ui.Panel(card, new Color(0.03f, 0.05f, 0.1f, 0.93f));
            ui.Label(new Rect(card.x + 40, card.y + 18, 500, 48), Title(), 34, Color.white, TextAnchor.MiddleLeft, true);
            int coins = Wallet.Coins;
            if (money.Stale(coins)) money.Text = $"{coins:N0} kar parası";
            ui.Label(new Rect(card.xMax - 400, card.y + 18, 360, 48), money.Text, 27, UiKit.Accent, TextAnchor.MiddleRight, true);
            var body = new Rect(card.x + 40, card.y + 90, card.width - 80, card.height - 170);

            switch (system.Open)
            {
                case InteractionSystem.Screen_.Cafe: Orders(body, Cafe, CafeLabels, CafeKind); break;
                case InteractionSystem.Screen_.Food: Orders(body, Food, FoodLabels, FoodKind); break;
                case InteractionSystem.Screen_.Bar: Orders(body, Bar, system.FreeDrinks ? CasinoBarLabels : BarLabels, BarKind); break;
                case InteractionSystem.Screen_.Shop: Shop(body); break;
            }

            if (Button(new Rect(card.center.x - 130, card.yMax - 66, 260, 46), "Kapat (F / Esc)")) system.Show(InteractionSystem.Screen_.None);
        }

        string Title() => system.Open switch
        {
            InteractionSystem.Screen_.Cafe => "Kar Kafe", InteractionSystem.Screen_.Food => "Büfe",
            InteractionSystem.Screen_.Bar => system.FreeDrinks ? "Kumarhane Barı" : "Après-Ski Bar", _ => "Kayak Dükkânı"
        };

        void Orders(Rect body, (string name, int price)[] items, string[] labels, System.Func<string, Emote> kind)
        {
            float y = body.y;
            if (system.FreeDrinks)
                ui.Label(new Rect(body.x, y + items.Length * 76f, body.width, 40), "Kumarhanede içkiler ücretsizdir.", 23, UiKit.Soft, TextAnchor.MiddleCenter);
            for (int i = 0; i < items.Length; i++)
            {
                var (name, price) = items[i];
                if (Button(new Rect(body.x, y, body.width, 62), labels[i]) && system.Buy(name, system.PriceHere(price), kind(name)))
                {
                    system.Show(InteractionSystem.Screen_.None);
                    return;
                }
                y += 76f;
            }
        }

        /// <summary>The words on the shop's buttons, rebuilt only when something is bought or put on.</summary>
        string[] OutfitLabels()
        {
            int state = look.Palette;
            for (int i = 0; i < RiderLook.Palettes.Length; i++)
                if (look.Owns(i)) state |= 1 << (i + 8);
            if (!wardrobe.Stale(state)) return outfitLabels;
            wardrobe.Text = "";
            outfitLabels ??= new string[RiderLook.Palettes.Length];
            for (int i = 0; i < outfitLabels.Length; i++)
            {
                var palette = RiderLook.Palettes[i];
                outfitLabels[i] = "      " + (look.Palette == i ? $"{palette.name}  (üzerinde)"
                                            : look.Owns(i) ? palette.name : $"{palette.name}  -  {palette.price}");
            }
            return outfitLabels;
        }

        void Shop(Rect body)
        {
            ui.Label(new Rect(body.x, body.y, body.width, 36), "Takım değiştir  (bir kez alınan hep senin)", 23, UiKit.Soft);
            var labels = OutfitLabels();
            for (int i = 0; i < RiderLook.Palettes.Length; i++)
            {
                var palette = RiderLook.Palettes[i];
                var rect = new Rect(body.x + (i % 2) * (body.width * 0.5f + 8), body.y + 52 + (i / 2) * 92, body.width * 0.5f - 8, 76);
                bool owned = look.Owns(i), worn = look.Palette == i;
                if (Button(rect, labels[i], !worn))
                {
                    if (!owned && !Wallet.Spend(palette.price)) system.Say("Yeterli kar paran yok.");
                    else look.Dress(i);
                }
                ui.Panel(new Rect(rect.x + 18, rect.y + 18, 40, 40), i == 0 ? new Color(0.8f, 0.8f, 0.85f) : palette.jacket);
            }
            if (character.Stale(look.CurrentName)) character.Text = $"Karakter: {look.CurrentName}  (değiştir)";
            if (Button(new Rect(body.x, body.yMax - 62, body.width, 54), character.Text)) look.Choose(look.Current + 1);
        }
    }
}
