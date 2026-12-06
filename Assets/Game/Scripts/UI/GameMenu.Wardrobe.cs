using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mountain
{
    /// <summary>
    /// The wardrobe: character, outfit, skis and board, bought with snow coins and tried on
    /// the rider there and then. Opened in the ski shop or from the pause menu.
    /// </summary>
    public partial class GameMenu
    {
        enum Rack { Outfit, Skis, Board, Character }

        Rack rack = Rack.Outfit;
        bool wardrobeFromShop;
        string wardrobeSays = "";
        int wardrobeFocus = -1;

        public static void OpenWardrobe()
        {
            if (!instance || instance.page != Page.Closed) return;
            instance.wardrobeFromShop = true;
            instance.wardrobeSays = "";
            instance.Open(Page.Wardrobe);
        }

        void LeaveWardrobe()
        {
            if (wardrobeFromShop) Close();
            else Show(Page.Pause);
        }

        Selectable BuildWardrobe()
        {
            var look = FindAnyObjectByType<RiderMotor>()?.GetComponent<RiderLook>();
            Title(GameSettings.T("Gardırop", "Wardrobe"), 48);
            var coins = Label(panel, GameSettings.T($"{UiKit.FormatNumber(Wallet.Coins)} kar parası", $"{UiKit.FormatNumber(Wallet.Coins)} snow coins"), 26, Accent);
            Size(coins.gameObject, 780f, 34f);
            if (!look) return MenuButton(GameSettings.T("Geri", "Back"), LeaveWardrobe);

            var tabs = Strip(780f, 56f, 10f);
            var names = new[]
            {
                GameSettings.T("Kıyafet", "Outfit"), GameSettings.T("Kayak", "Skis"),
                "Snowboard", GameSettings.T("Karakter", "Character")
            };
            Selectable first = null;
            for (int i = 0; i < names.Length; i++)
            {
                var which = (Rack)i;
                var tab = MakeButton(tabs, names[i], () => { rack = which; wardrobeSays = ""; wardrobeFocus = -1; BuildPage(); }, 187f, 56f, 24);
                if (which == rack)
                {
                    tab.colors = Colors(Chosen, Chosen);
                    first = tab;
                }
            }

            WardrobeStage.Open(rack == Rack.Skis ? WardrobeStage.Showing.Skis : rack == Rack.Board ? WardrobeStage.Showing.Board : WardrobeStage.Showing.Rider);

            if (rack == Rack.Outfit)
            {
                var grid = Grid(4, new Vector2(187f, 116f), RiderLook.Palettes.Length);
                for (int i = 0; i < RiderLook.Palettes.Length; i++)
                {
                    int index = i;
                    var palette = RiderLook.Palettes[i];
                    var tile = Tile(grid, i, look.Palette == i, () => Choose(index, look.Owns(index), palette.price, () => look.Dress(index)));
                    var colours = i == 0 ? new[] { new Color(0.93f, 0.33f, 0.06f), new Color(0.09f, 0.11f, 0.16f), new Color(0.75f, 0.78f, 0.82f) }
                                         : new[] { palette.jacket, palette.pants, palette.accent };
                    Patch(tile, colours[0], new Vector2(0.08f, 0.55f), new Vector2(0.5f, 0.92f));
                    Patch(tile, colours[1], new Vector2(0.5f, 0.55f), new Vector2(0.74f, 0.92f));
                    Patch(tile, colours[2], new Vector2(0.74f, 0.55f), new Vector2(0.92f, 0.92f));
                    Words(tile, palette.name, 19, Color.white, 0.25f, 0.52f);
                    Words(tile, Tag(look.Palette == i, look.Owns(i), palette.price), 17, look.Palette == i ? Accent : Soft, 0.04f, 0.27f);
                    if (wardrobeFocus == i) first = tile.GetComponent<Button>();
                }
            }
            else if (rack != Rack.Character)
            {
                bool board = rack == Rack.Board;
                int worn = board ? look.BoardDesign : look.SkiDesign;
                var grid = Grid(2, new Vector2(385f, 86f), GearDesigns.All.Length);
                for (int i = 0; i < GearDesigns.All.Length; i++)
                {
                    int index = i;
                    var design = GearDesigns.All[i];
                    bool owned = GearDesigns.Owns(i, board);
                    var tile = Tile(grid, i, worn == i, () => Choose(index, owned, design.price, () => look.DressGear(index, board)));
                    // The sheet itself, lying across the tile, tail to the left.
                    var picture = new GameObject("Sheet", typeof(RectTransform), typeof(RawImage));
                    picture.transform.SetParent(tile, false);
                    var raw = picture.GetComponent<RawImage>();
                    raw.texture = GearDesigns.Sheet(i, board) ? GearDesigns.Sheet(i, board) : look.OwnSheet(board);
                    raw.uvRect = new Rect(0.22f, 0.02f, 0.76f, 0.96f);
                    raw.raycastTarget = false;
                    var rect = raw.rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.69f);
                    rect.sizeDelta = new Vector2(board ? 38f : 28f, 352f);
                    rect.localRotation = Quaternion.Euler(0f, 0f, -90f);
                    Words(tile, design.name, 20, Color.white, 0.04f, 0.38f, TextAnchor.MiddleLeft);
                    Words(tile, Tag(worn == i, owned, design.price), 18, worn == i ? Accent : Soft, 0.04f, 0.38f, TextAnchor.MiddleRight);
                    if (wardrobeFocus == i) first = tile.GetComponent<Button>();
                }
            }
            else
            {
                var grid = Grid(2, new Vector2(385f, 150f), look.outfits.Length);
                for (int i = 0; i < look.outfits.Length; i++)
                {
                    int index = i;
                    var tile = Tile(grid, i, look.Current == i, () => { look.Choose(index); wardrobeFocus = index; BuildPage(); });
                    Words(tile, GameSettings.T(look.outfits[i].name, i == 0 ? "Man" : "Woman"), 34, Color.white, 0.4f, 0.85f);
                    Words(tile, look.Current == i ? GameSettings.T("seçili", "selected") : "", 20, Accent, 0.12f, 0.4f);
                }
            }

            Size(Label(panel, wardrobeSays, 22, UiKit.Danger).gameObject, 780f, 28f);
            Size(Label(panel, GameSettings.T("Q / E, sağ çubuk veya fareyle sürükle: döndür", "Q / E, right stick or drag: turn"), 20, Soft).gameObject, 780f, 28f);
            MenuButton(GameSettings.T("Tamam", "Done"), LeaveWardrobe);
            return first;
        }

        static string Tag(bool worn, bool owned, int price) =>
            worn ? GameSettings.T("kullanımda", "in use") : owned ? GameSettings.T("sizin", "owned")
            : price == 0 ? GameSettings.T("ücretsiz", "free") : UiKit.FormatNumber(price);

        void Choose(int index, bool owned, int price, Action take)
        {
            wardrobeFocus = index;
            if (!owned && Wallet.Coins < price) wardrobeSays = GameSettings.T("Kar paranız yetersiz. Pistte numara yaparak kazanabilirsiniz.", "Not enough coins. Land tricks to earn more.");
            else
            {
                wardrobeSays = "";
                take();
            }
            BuildPage();
        }

        RectTransform Strip(float width, float height, float gap)
        {
            var row = new GameObject("Strip", typeof(RectTransform));
            row.transform.SetParent(panel, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = gap;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            Size(row, width, height);
            return (RectTransform)row.transform;
        }

        Transform Grid(int columns, Vector2 cell, int count)
        {
            var go = new GameObject("Grid", typeof(RectTransform));
            go.transform.SetParent(panel, false);
            var grid = go.AddComponent<GridLayoutGroup>();
            grid.cellSize = cell;
            grid.spacing = new Vector2(10f, 8f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            grid.childAlignment = TextAnchor.UpperCenter;
            int rows = (count + columns - 1) / columns;
            Size(go, 780f, rows * cell.y + (rows - 1) * 8f);
            return go.transform;
        }

        Transform Tile(Transform grid, int index, bool chosen, Action onClick)
        {
            var image = Box("Tile", grid, Color.white);
            var button = image.gameObject.AddComponent<Button>();
            button.colors = Colors(Button, ButtonHover);
            button.onClick.AddListener(() => onClick());
            if (chosen)
            {
                var rim = Box("Chosen", image.transform, Accent);
                rim.sprite = UiKit.PatchSprite(true);
                rim.raycastTarget = false;
                Stretch(rim.rectTransform);
            }
            return image.transform;
        }

        void Patch(Transform tile, Color color, Vector2 from, Vector2 to)
        {
            var patch = Box("Colour", tile, color);
            patch.sprite = null;
            patch.raycastTarget = false;
            var rect = patch.rectTransform;
            rect.anchorMin = from;
            rect.anchorMax = to;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        void Words(Transform tile, string text, int size, Color color, float from, float to, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var label = Label(tile, text, size, color, anchor);
            var rect = label.rectTransform;
            rect.anchorMin = new Vector2(0.05f, from);
            rect.anchorMax = new Vector2(0.95f, to);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
