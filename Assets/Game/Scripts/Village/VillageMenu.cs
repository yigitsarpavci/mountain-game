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

        void Awake() => system = GetComponent<InteractionSystem>();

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
            GUI.depth = -5;
            ui.Begin();
            var card = new Rect(ui.Width * 0.5f - 430f, 190f, 860f, 640f);
            ui.Panel(card, new Color(0.03f, 0.05f, 0.1f, 0.93f));
            ui.Label(new Rect(card.x + 40, card.y + 18, 500, 48), Title(), 34, Color.white, TextAnchor.MiddleLeft, true);
            ui.Label(new Rect(card.xMax - 400, card.y + 18, 360, 48), $"{Wallet.Coins:N0} kar parası", 27, UiKit.Accent, TextAnchor.MiddleRight, true);
            var body = new Rect(card.x + 40, card.y + 90, card.width - 80, card.height - 170);

            switch (system.Open)
            {
                case InteractionSystem.Screen_.Cafe: Orders(body, Cafe, name => name is "Banitsa" or "Elmalı turta" ? Emote.Food : Emote.HotDrink); break;
                case InteractionSystem.Screen_.Food: Orders(body, Food, _ => Emote.Food); break;
                case InteractionSystem.Screen_.Bar: Orders(body, Bar, name => name == "Sıcak şarap" ? Emote.HotDrink : Emote.Beer); break;
                case InteractionSystem.Screen_.Shop: Shop(body); break;
            }

            if (Button(new Rect(card.center.x - 130, card.yMax - 66, 260, 46), "Kapat (F / Esc)")) system.Show(InteractionSystem.Screen_.None);
        }

        string Title() => system.Open switch
        {
            InteractionSystem.Screen_.Cafe => "Kar Kafe", InteractionSystem.Screen_.Food => "Büfe",
            InteractionSystem.Screen_.Bar => "Après-Ski Bar", _ => "Kayak Dükkânı"
        };

        void Orders(Rect body, (string name, int price)[] items, System.Func<string, Emote> kind)
        {
            float y = body.y;
            foreach (var (name, price) in items)
            {
                if (Button(new Rect(body.x, y, body.width, 62), $"{name}   —   {price}") && system.Buy(name, price, kind(name)))
                    system.Show(InteractionSystem.Screen_.None);
                y += 76f;
            }
        }

        void Shop(Rect body)
        {
            ui.Label(new Rect(body.x, body.y, body.width, 36), "Takım değiştir  (bir kez alınan hep senin)", 23, UiKit.Soft);
            for (int i = 0; i < RiderLook.Palettes.Length; i++)
            {
                var palette = RiderLook.Palettes[i];
                var rect = new Rect(body.x + (i % 2) * (body.width * 0.5f + 8), body.y + 52 + (i / 2) * 92, body.width * 0.5f - 8, 76);
                bool owned = look.Owns(i), worn = look.Palette == i;
                string label = worn ? $"{palette.name}  (üzerinde)" : owned ? palette.name : $"{palette.name}  —  {palette.price}";
                if (Button(rect, "      " + label, !worn))
                {
                    if (!owned && !Wallet.Spend(palette.price)) system.Say("Yeterli kar paran yok.");
                    else look.Dress(i);
                }
                ui.Panel(new Rect(rect.x + 18, rect.y + 18, 40, 40), i == 0 ? new Color(0.8f, 0.8f, 0.85f) : palette.jacket);
            }
            if (Button(new Rect(body.x, body.yMax - 62, body.width, 54), $"Karakter: {look.CurrentName}  (değiştir)")) look.Choose(look.Current + 1);
        }
    }
}
