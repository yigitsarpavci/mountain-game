using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Mountain;
using UnityEngine;
using UnityEngine.UIElements;

/// Opens every menu page and tab in both languages and lists each text that leaves its own box, its card or the screen,
/// and each pair of texts lying over each other.
public static class Overflow
{
    static bool Shown(VisualElement e)
    {
        for (; e != null; e = e.parent)
            if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden || e.resolvedStyle.opacity < 0.05f) return false;
        return true;
    }

    static bool Boxed(VisualElement e) =>
        e.resolvedStyle.backgroundColor.a > 0.03f || e.resolvedStyle.borderTopWidth > 0.5f && e.resolvedStyle.borderTopColor.a > 0.03f;

    static int Look(string page, StringBuilder o)
    {
        int bad = 0;
        foreach (var doc in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude))
        {
            var root = doc.rootVisualElement;
            if (root == null || root.panel == null) continue;
            var screen = root.panel.visualTree.worldBound;
            var texts = root.Query<TextElement>().ToList().Where(t => !string.IsNullOrWhiteSpace(t.text) && Shown(t) && t.worldBound.width > 0).ToList();
            var rects = new List<(Rect r, TextElement t)>();
            foreach (var t in texts)
            {
                var c = t.contentRect;
                bool wraps = t.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                var size = t.MeasureTextSize(t.text, wraps ? c.width + 1f : 0, wraps ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                float scale = t.worldBound.width / Mathf.Max(t.layout.width, 0.01f);
                string why = null;
                if (size.x > c.width + 2f) why = $"text {size.x:F0} wide in {c.width:F0}";
                else if (size.y > c.height + 3f) why = $"text {size.y:F0} tall in {c.height:F0}";
                var w = t.worldBound;
                if (w.xMin < screen.xMin - 1 || w.yMin < screen.yMin - 1 || w.xMax > screen.xMax + 1 || w.yMax > screen.yMax + 1) why = "off the screen";
                for (var p = t.parent; why == null && p != null; p = p.parent)
                {
                    if (!Boxed(p)) continue;
                    var b = p.worldBound;
                    if (b.width < 12 * scale) continue;
                    if (w.xMin < b.xMin - 1.5f || w.yMin < b.yMin - 1.5f || w.xMax > b.xMax + 1.5f || w.yMax > b.yMax + 1.5f)
                        why = $"leaves its box {p.name}.{string.Join(".", p.GetClasses())} by {Mathf.Max(b.xMin - w.xMin, b.yMin - w.yMin, w.xMax - b.xMax, w.yMax - b.yMax):F0}";
                    break;
                }
                if (why != null) { bad++; o.AppendLine($"{page}: \"{t.text.Replace('\n', '/')}\" {why}"); }
                var tight = new Rect(w.center.x - size.x * scale * 0.5f, w.center.y - size.y * scale * 0.4f, size.x * scale, size.y * scale * 0.8f);
                if (t.resolvedStyle.unityTextAlign is TextAnchor.UpperLeft or TextAnchor.MiddleLeft or TextAnchor.LowerLeft) tight.x = w.xMin;
                foreach (var (r, other) in rects)
                    if (r.Overlaps(tight) && Mathf.Min(r.xMax, tight.xMax) - Mathf.Max(r.xMin, tight.xMin) > 3 && Mathf.Min(r.yMax, tight.yMax) - Mathf.Max(r.yMin, tight.yMin) > 3)
                    { bad++; o.AppendLine($"{page}: \"{t.text.Replace('\n', '/')}\" lies over \"{other.text.Replace('\n', '/')}\""); }
                rects.Add((tight, t));
            }
        }
        return bad;
    }

    public static async Task<string> Run(string language)
    {
        const System.Reflection.BindingFlags In = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        var was = GameSettings.Lang;
        GameSettings.Lang = language == "en" ? GameSettings.Language.English : GameSettings.Language.Turkish;
        var o = new StringBuilder();
        int bad = 0, pages = 0;
        async Task Page(string name) { await Task.Delay(450); bad += Look(language + " " + name, o); pages++; }
        try
        {
            GameMenu.CloseIfOpen();
            await Page("hud");
            GameMenu.OpenPause();
            var menu = Object.FindAnyObjectByType<GameMenu>();
            await Page("esc");
            var show = typeof(GameMenu).GetMethod("Show", In);
            foreach (GameSettings.SettingsGroup g in GameSettings.SettingsGroups)
            {
                typeof(GameMenu).GetField("settingsTab", In).SetValue(menu, g);
                show.Invoke(menu, new object[] { GameMenu.Page.Settings });
                await Page("settings " + g);
            }
            foreach (var p in new[] { GameMenu.Page.Stats, GameMenu.Page.Online, GameMenu.Page.Wardrobe, GameMenu.Page.Start })
            {
                show.Invoke(menu, new object[] { p });
                await Page(p.ToString());
            }
            show.Invoke(menu, new object[] { GameMenu.Page.Pause });
            foreach (MetaHubUi.Tab t in System.Enum.GetValues(typeof(MetaHubUi.Tab)))
            {
                MetaHubUi.CloseIfOpen();
                MetaHubUi.Open(t);
                await Page("goals " + t);
            }
            MetaHubUi.CloseIfOpen();
            GameMenu.CloseIfOpen();
            PrototypeHud.OpenHelp();
            await Page("help");
            PrototypeHud.CloseHelp();
            MapView.OpenIfClosed();
            await Page("map");
            Object.FindAnyObjectByType<MapView>().Show(false);
        }
        finally { GameSettings.Lang = was; }
        return $"{Screen.width}x{Screen.height} {pages} pages, {bad} problems\n{o}";
    }
}
