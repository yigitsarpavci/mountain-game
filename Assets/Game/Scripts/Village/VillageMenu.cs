using UnityEngine;

namespace Mountain
{
    /// <summary>The windows for ordering and shopping. The casino has its own panel.</summary>
    [RequireComponent(typeof(InteractionSystem))]
    public class VillageMenu : MonoBehaviour
    {
        readonly UiKit ui = new();
        InteractionSystem system;

        static readonly (string name, int price)[] Cafe = { ("Sıcak çikolata", 40), ("Salep", 35), ("Çay", 15), ("Börek", 30), ("Elmalı turta", 45) };
        static readonly (string name, int price)[] Food = { ("Sosisli", 35), ("Börek", 30), ("Sıcak mısır", 20), ("Gözleme", 40) };
        static readonly (string name, int price)[] Bar = { ("Bira", 35), ("Sıcak şarap", 45), ("Rakiya", 40), ("Limonata", 20) };

        // The labels are made once for each language, not every time the window is drawn.
        static string[] cafeLabels, foodLabels, barLabels, casinoBarLabels;
        static GameSettings.Language labelLang = (GameSettings.Language)(-1);
        static void EnsureLabels()
        {
            if (labelLang == GameSettings.Lang && cafeLabels != null) return;
            labelLang = GameSettings.Lang;
            cafeLabels = Labels(Cafe, false); foodLabels = Labels(Food, false);
            barLabels = Labels(Bar, false); casinoBarLabels = Labels(Bar, true);
        }
        static string[] CafeLabels { get { EnsureLabels(); return cafeLabels; } }
        static string[] FoodLabels { get { EnsureLabels(); return foodLabels; } }
        static string[] BarLabels { get { EnsureLabels(); return barLabels; } }
        static string[] CasinoBarLabels { get { EnsureLabels(); return casinoBarLabels; } }

        // Which food or drink each is; made once, not every time the window is drawn.
        static readonly System.Func<string, Emote>
            CafeKind = name => name is "Börek" or "Elmalı turta" ? Emote.Food : Emote.HotDrink,
            FoodKind = _ => Emote.Food,
            BarKind = name => name == "Sıcak şarap" ? Emote.HotDrink : Emote.Beer;

        CachedText<int> money;

        /// <summary>A line of a menu: the name, and the price or "ücretsiz".</summary>
        public static string OrderLabel(string name, int price) => price > 0 ? $"{SignTranslations.Localize(name)}   -   {price}" : $"{SignTranslations.Localize(name)}   -   " + GameSettings.T("ücretsiz", "free");

        static string[] Labels((string name, int price)[] items, bool free) =>
            System.Array.ConvertAll(items, item => OrderLabel(item.name, free ? 0 : item.price));

        void Awake()
        {
            useGUILayout = false;
            system = GetComponent<InteractionSystem>();
        }

        readonly PadNav nav = new();

        bool Button(Rect rect, string text, bool enabled = true)
        {
            bool padPressed = nav.Next(rect, enabled, out bool focused);
            bool over = (!PadNav.UsingPad && rect.Contains(Event.current.mousePosition)) || focused;
            ui.ButtonFace(rect, text, 22, enabled, over);
            return enabled && (GUI.Button(rect, GUIContent.none, GUIStyle.none) || padPressed);
        }

        void OnGUI()
        {
            if (GameMenu.IsOpen) return;
            if (system.Open is InteractionSystem.Screen_.None or InteractionSystem.Screen_.Casino || MapView.IsOpen) return;
            if (!UiKit.Wanted(Event.current.type)) return;
            GUI.depth = -5;
            nav.Begin();
            ui.Begin(900f);
            // In the middle of the screen, but never up over the message line above it.
            var card = new Rect(ui.Width * 0.5f - 430f, Mathf.Max(200f, ui.Height * 0.5f - 320f), 860f, 640f);
            ui.Sheet(card, new Color(0.045f, 0.062f, 0.095f, 0.95f));
            ui.Panel(new Rect(card.x + 40f, card.y + 70f, 56f, 4f), UiKit.Accent);
            ui.Label(new Rect(card.x + 40, card.y + 18, 500, 48), Title(), 34, Color.white, TextAnchor.MiddleLeft, true);
            int coins = Wallet.Coins;
            if (money.Stale(coins)) money.Text = GameSettings.T($"{UiKit.FormatNumber(coins)} kar parası", $"{UiKit.FormatNumber(coins)} snow coins");
            ui.Label(new Rect(card.xMax - 400, card.y + 18, 360, 48), money.Text, 27, UiKit.Accent, TextAnchor.MiddleRight, true);
            var body = new Rect(card.x + 40, card.y + 90, card.width - 80, card.height - 170);

            switch (system.Open)
            {
                case InteractionSystem.Screen_.Cafe: Orders(body, Cafe, CafeLabels, CafeKind); break;
                case InteractionSystem.Screen_.Food: Orders(body, Food, FoodLabels, FoodKind); break;
                case InteractionSystem.Screen_.Bar: Orders(body, Bar, system.FreeDrinks ? CasinoBarLabels : BarLabels, BarKind); break;
            }

            if (Button(new Rect(card.center.x - 130, card.yMax - 66, 260, 46), GameSettings.T("Kapat (F / Esc)", "Close (F / Esc)"))) system.Show(InteractionSystem.Screen_.None);
        }

        string Title() => system.Open switch
        {
            InteractionSystem.Screen_.Cafe => GameSettings.T("Kar Kafe", "Snow Cafe"), InteractionSystem.Screen_.Food => GameSettings.T("Büfe", "Snack Bar"),
            _ => system.FreeDrinks ? GameSettings.T("Kumarhane Barı", "Casino Bar") : "Après-Ski Bar"
        };

        void Orders(Rect body, (string name, int price)[] items, string[] labels, System.Func<string, Emote> kind)
        {
            float y = body.y;
            if (system.FreeDrinks)
                ui.Label(new Rect(body.x, y + items.Length * 76f, body.width, 40), GameSettings.T("İçkiler bizden.", "Drinks are on the house."), 23, UiKit.Soft, TextAnchor.MiddleCenter);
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
    }
}
