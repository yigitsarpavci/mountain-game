using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>The two wheels: V opens the rides, F (when F has nothing else to do) the flight and gear one.</summary>
    public enum WheelKind { Vehicle, Flight }

    /// <summary>What a slice can ask for. Each maps to one of the old direct keys.</summary>
    public enum WheelItem { None, Atv, Car, Snowmobile, Horse, Sledge, Skis, Wing, Wingsuit, Carry, Snowboard }

    /// <summary>One slice: its words and the old direct key that still works (empty if there is none).</summary>
    public readonly struct WheelEntry
    {
        public readonly WheelItem Item;
        public readonly string Key;
        readonly string name, glyph, description, nameEn, glyphEn, descriptionEn;

        public string Name => GameSettings.T(name, nameEn);
        public string Glyph => GameSettings.T(glyph, glyphEn);
        public string Description => GameSettings.T(description, descriptionEn);

        public WheelEntry(WheelItem item, string name, string glyph, string key, string description,
                          string nameEn, string glyphEn, string descriptionEn)
        {
            Item = item;
            this.name = name;
            this.glyph = glyph;
            Key = key;
            this.description = description;
            this.nameEn = nameEn;
            this.glyphEn = glyphEn;
            this.descriptionEn = descriptionEn;
        }
    }

    /// <summary>The slices of both wheels. The order is fixed, so a slice is always in the same place.</summary>
    public static class WheelCatalog
    {
        public static readonly WheelEntry[] Vehicle =
        {
            new(WheelItem.Atv, "ATV", "ATV", "", "Dört tekerlekli arazi aracı", "ATV", "ATV", "Four-wheeled off-roader"),
            new(WheelItem.Car, "Araba", "4x4", "X", "Hızlı, geniş, yer ister", "Car", "4x4", "Fast and wide, needs room"),
            new(WheelItem.Snowmobile, "Kar motoru", "KM", "Y", "Karda hızlı sürüş", "Snowmobile", "SM", "Fast ride on snow"),
            new(WheelItem.Horse, "At", "AT", "P", "Doğal binek · Shift: dörtnal", "Horse", "HO", "Natural ride · Shift: gallop"),
            new(WheelItem.Sledge, "Kızak", "KZ", "L", "Yokuş aşağı kayan kızak", "Sled", "SL", "Slides downhill"),
            new(WheelItem.Skis, "Kayak", "KY", "E", "Araçtan in, kayağa geç", "Skis", "SK", "Get off and ski")
        };

        public static readonly WheelEntry[] Flight =
        {
            new(WheelItem.Wing, "Yamaç paraşütü", "YP", "O", "Kayakla kanat aç, süzül", "Paraglider", "PG", "Open wings on skis, glide"),
            new(WheelItem.Wingsuit, "Wingsuit", "WS", "I", "Uçuş tulumu · Shift: roket", "Wingsuit", "WS", "Flight suit · Shift: rocket"),
            new(WheelItem.Carry, "Taşıma", "TŞ", "N", "Elde · omuzda · sırtta · gizli", "Carry", "CR", "Hand · shoulder · back · hidden"),
            new(WheelItem.Snowboard, "Snowboard", "SB", "B", "Snowboard giy / çıkar", "Snowboard", "SB", "Put on / take off"),
            new(WheelItem.Skis, "Kayak", "KY", "E", "Kayak giy / çıkar", "Skis", "SK", "Put on / take off")
        };

        public static WheelEntry[] For(WheelKind kind) => kind == WheelKind.Vehicle ? Vehicle : Flight;

        /// <summary>The slice that holds an item, or -1.</summary>
        public static int IndexOf(WheelKind kind, WheelItem item)
        {
            var entries = For(kind);
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].Item == item) return i;
            return -1;
        }
    }

    /// <summary>What the rules need to know about the rider, gathered once a frame.</summary>
    public struct RiderFacts
    {
        public MoveKind Kind;
        public bool Grounded, Crashed, Carried, Sitting, Indoor, WingOpen, Wingsuit, HasStoredGear;
        public float Speed, FlatSpeed;
    }

    /// <summary>
    /// Which slices may be chosen right now, and why not. This mirrors the conditions the direct
    /// keys already have in RiderMotor, so the wheel never offers what the key would refuse.
    /// </summary>
    public static class WheelRules
    {
        /// <summary>Same limits as RiderMotor: a ride is changed on the ground at a walking pace.</summary>
        public const float MaxRideChangeSpeed = 3f, WingMinSpeed = 8f;

        /// <summary>Null when the item can be used, otherwise a short Turkish reason.</summary>
        public static string Check(WheelItem item, in RiderFacts f)
        {
            if (f.Carried) return GameSettings.T("Liftteyken olmaz", "Not while on a lift");
            if (f.Sitting) return GameSettings.T("Otururken olmaz", "Not while seated");
            if (f.Crashed) return GameSettings.T("Düştün", "You crashed");
            if (item == WheelItem.Carry)
            {
                if (f.Kind == MoveKind.Ski) return null;        // on skis the same key puts the poles away
                if (f.Kind != MoveKind.Walk) return GameSettings.T("Önce yaya ol", "On foot only");
                return f.HasStoredGear ? null : GameSettings.T("Taşıyacak bir şey yok", "Nothing to carry");
            }
            if (f.Indoor) return GameSettings.T("İçeride olmaz", "Not indoors");
            switch (item)
            {
                case WheelItem.Wing:
                    if (f.Kind != MoveKind.Ski) return GameSettings.T("Kayak gerekir", "Skis required");
                    if (f.Wingsuit) return GameSettings.T("Wingsuit açıkken olmaz", "Not while in a wingsuit");
                    return f.WingOpen || f.Grounded || f.FlatSpeed >= WingMinSpeed ? null : GameSettings.T("Biraz hızlan", "Pick up some speed");
                case WheelItem.Wingsuit:
                    return f.Kind == MoveKind.Ski ? null : GameSettings.T("Kayak gerekir", "Skis required");
                case WheelItem.None:
                    return GameSettings.T("Seçilemez", "Unavailable");
                default:
                    if (!f.Grounded) return GameSettings.T("Havadayken olmaz", "Not in the air");
                    return f.Speed < MaxRideChangeSpeed ? null : GameSettings.T("Önce yavaşla", "Slow down first");
            }
        }

        /// <summary>True when the item is what the rider is on or doing now (choosing it again undoes it).</summary>
        public static bool IsActive(WheelItem item, in RiderFacts f) => item switch
        {
            WheelItem.Atv => f.Kind == MoveKind.Atv,
            WheelItem.Car => f.Kind == MoveKind.Car,
            WheelItem.Snowmobile => f.Kind == MoveKind.Snowmobile,
            WheelItem.Horse => f.Kind == MoveKind.Horse,
            WheelItem.Sledge => f.Kind == MoveKind.Sled,
            WheelItem.Skis => f.Kind == MoveKind.Ski,
            WheelItem.Snowboard => f.Kind == MoveKind.Snowboard,
            WheelItem.Wing => f.WingOpen,
            WheelItem.Wingsuit => f.Wingsuit,
            _ => false
        };
    }

    /// <summary>Angles and slices. Slice 0 is at the top and they run clockwise.</summary>
    public static class RadialMath
    {
        /// <summary>Degrees clockwise from straight up, 0 to 360, for an offset with x right and y up.</summary>
        public static float AngleOf(Vector2 offset) =>
            (Mathf.Atan2(offset.x, offset.y) * Mathf.Rad2Deg + 360f) % 360f;

        public static float CenterAngle(int index, int count) => count <= 0 ? 0f : 360f * index / count;

        public static int SliceFromAngle(float degrees, int count)
        {
            if (count <= 0) return -1;
            float step = 360f / count;
            float a = ((degrees % 360f) + 360f) % 360f;
            return (int)((a + step * 0.5f) / step) % count;
        }

        /// <summary>The slice an offset from the centre points at, or -1 inside the dead zone.</summary>
        public static int SliceFromOffset(Vector2 offset, int count, float deadRadius)
        {
            if (count <= 0 || offset.sqrMagnitude <= deadRadius * deadRadius) return -1;
            return SliceFromAngle(AngleOf(offset), count);
        }
    }

    /// <summary>
    /// The wheel's own state, without any engine calls: which slice is lit, and when the choice
    /// is made. Times are passed in (unscaled seconds) so it can be tested.
    /// </summary>
    public sealed class RadialWheelModel
    {
        /// <summary>Seconds after the last press that the lit slice is chosen by itself.</summary>
        public const float AutoCommitSeconds = 0.7f;

        public bool IsOpen { get; private set; }
        public int Count { get; private set; }
        public int Highlight { get; private set; }
        public float LastInputAt { get; private set; }
        /// <summary>Held pad or pointer in use: nothing is chosen on a timer.</summary>
        public bool AutoCommit { get; private set; }
        public bool HoldMode { get; private set; }

        public void Open(int count, int start, float now, bool hold = false)
        {
            Count = Mathf.Max(1, count);
            Highlight = Mathf.Clamp(start, 0, Count - 1);
            LastInputAt = now;
            HoldMode = hold;
            AutoCommit = !hold;
            IsOpen = true;
        }

        /// <summary>The key pressed again: the next slice (or the previous one).</summary>
        public void Step(int direction, float now)
        {
            if (!IsOpen) return;
            Highlight = ((Highlight + direction) % Count + Count) % Count;
            LastInputAt = now;
            AutoCommit = !HoldMode;
        }

        public void Press(float now) => Step(1, now);

        /// <summary>The pointer or a stick points at a slice. A pointer in use means a click or a key decides.</summary>
        public bool Hover(int slice, float now)
        {
            if (!IsOpen || slice < 0 || slice >= Count) return false;
            AutoCommit = false;
            LastInputAt = now;
            bool changed = slice != Highlight;
            Highlight = slice;
            return changed;
        }

        public bool AutoCommitDue(float now) => IsOpen && AutoCommit && now - LastInputAt >= AutoCommitSeconds;

        /// <summary>0..1: how far the timer to the automatic choice has run (0 when there is none).</summary>
        public float AutoCommitProgress(float now) =>
            IsOpen && AutoCommit ? Mathf.Clamp01((now - LastInputAt) / AutoCommitSeconds) : 0f;

        /// <summary>Chooses the lit slice and closes; returns its index, or -1 if it was not open.</summary>
        public int Confirm()
        {
            if (!IsOpen) return -1;
            IsOpen = false;
            return Highlight;
        }

        /// <summary>Chooses a given slice (a click) and closes.</summary>
        public int ConfirmAt(int slice)
        {
            if (!IsOpen) return -1;
            if (slice >= 0 && slice < Count) Highlight = slice;
            IsOpen = false;
            return Highlight;
        }

        public void Cancel() => IsOpen = false;
    }

    /// <summary>
    /// Slows time while the wheel is open and gives it back exactly as it was. If anything else
    /// (the pause menu, the map) changes the time scale in the meantime, the lease is dropped
    /// and the other owner's value is left alone.
    /// </summary>
    public struct TimeScaleLease
    {
        public const float Slow = 0.3f, EaseRate = 16f;
        float saved, lastSet;

        public bool Active { get; private set; }
        public float Saved => saved;

        /// <summary>False if the game is paused: there is nothing to slow.</summary>
        public bool Begin(float current)
        {
            if (current <= 0.01f) return false;
            saved = lastSet = current;
            Active = true;
            return true;
        }

        /// <summary>The value to set this frame, eased toward the slow one.</summary>
        public float Step(float current, float target, float unscaledDt)
        {
            if (!Active) return current;
            if (!Mathf.Approximately(current, lastSet))
            {
                Active = false;         // someone else owns the time now
                return current;
            }
            target = Mathf.Min(target, saved);
            float next = Mathf.Lerp(current, target, 1f - Mathf.Exp(-EaseRate * unscaledDt));
            if (Mathf.Abs(next - target) < 0.005f) next = target;
            lastSet = next;
            return next;
        }

        /// <summary>What the time scale should be after the wheel is gone.</summary>
        public float End(float current)
        {
            bool ours = Active && Mathf.Approximately(current, lastSet);
            Active = false;
            return ours ? saved : current;
        }

        /// <summary>The time scale without the wheel's slowing (for a menu that remembers it).</summary>
        public float Unslowed(float current) => Active && Mathf.Approximately(current, lastSet) ? saved : current;
    }

    /// <summary>
    /// Modern Unity 6 UI Toolkit radial selection wheels (matching 05_arac_secim.png):
    /// V for rides, F (when F has nothing else to do) for flight and gear. Drawn with crisp
    /// Painter2D vector wedges, line-art icons, smooth orange slice highlight and device-aware hints.
    /// </summary>
    [DefaultExecutionOrder(-60)]     // before the menus and lift keys see this frame's presses
    public class RadialWheel : MonoBehaviour
    {
        const float WheelDim = 680f, LabelWide = 160f;
        const float Outer = WheelDim * RadialWheelCanvasElement.OuterFraction;
        const float AnimSeconds = 0.14f, PointerDead = 72f, PadAimDead = 0.5f;

        /// <summary>True while the wheel is up (and its keys belong to it).</summary>
        public static bool IsOpen { get; private set; }
        /// <summary>The frame the wheel last closed in, so the key that closed it does nothing else.</summary>
        public static int ClosedFrame { get; private set; } = -1;
        /// <summary>Open now, or closed during this very frame.</summary>
        public static bool Busy => IsOpen || ClosedFrame == Time.frameCount;
        /// <summary>The wheel was opened from the pad: the pad's shoulder buttons are the wheel's.</summary>
        public static bool PadMode { get; private set; }

        /// <summary>What a quick tap re-picks.</summary>
        public static WheelItem LastVehicle { get; private set; } = WheelItem.Atv;
        public static WheelItem LastFlight { get; private set; } = WheelItem.Wing;

        static RadialWheel active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsOpen = PadMode = false;
            ClosedFrame = -1;
            LastVehicle = WheelItem.Atv;
            LastFlight = WheelItem.Wing;
            active = null;
        }

        /// <summary>The time scale without the wheel's slowing, for a menu that stores it before pausing.</summary>
        public static float Unslowed(float timeScale) => active ? active.lease.Unslowed(timeScale) : timeScale;

        /// <summary>A direct key was used: a quick tap of the wheel key will pick that again.</summary>
        public static void Note(WheelItem item)
        {
            if (item is WheelItem.Atv or WheelItem.Car or WheelItem.Snowmobile or WheelItem.Horse or WheelItem.Sledge) LastVehicle = item;
            else if (item is WheelItem.Wing or WheelItem.Wingsuit or WheelItem.Carry or WheelItem.Snowboard) LastFlight = item;
        }

        // ----- the pieces it works with -----
        RiderMotor rider;
        KeyboardInputReader reader;
        InteractionSystem village;
        LiftSystem lifts;
        float lookedForLifts = -10f;

        readonly RadialWheelModel model = new();
        TimeScaleLease lease;
        WheelKind kind;
        WheelEntry[] entries = WheelCatalog.Vehicle;
        readonly string[] reasons = new string[8];
        readonly bool[] enabledFlags = new bool[8];
        readonly bool[] activeNow = new bool[8];
        RiderFacts facts;
        float openAmount, spin;
        bool prevCursorVisible;
        CursorLockMode prevCursorLock;
        Vector2 lastMouse;

        // UI Toolkit elements.
        UIDocument doc;
        VisualElement root, wheelContainer, sliceLabelsHost, footerHints;
        RadialWheelCanvasElement wheelCanvas;
        Label headerTitleLbl, headerSubLbl, centerTitleLbl, centerDescLbl, centerStatusLbl;
        readonly List<(VisualElement box, Label name, VisualElement cap, Label capTxt)> sliceLabelPool = new();

        void Awake()
        {
            BuildUi();
        }

        void OnDisable()
        {
            if (active == this) active = null;
            if (model.IsOpen || IsOpen) Close(false);
            openAmount = 0f;
            if (root != null) root.style.display = DisplayStyle.None;
        }

        void BuildUi()
        {
            doc = UiToolkitHost.CreateDocument(transform, "Radial Wheel UI", 400f);
            root = doc.rootVisualElement;
            root.AddToClassList("root-layer");
            root.style.display = DisplayStyle.None;
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;
            root.pickingMode = PickingMode.Ignore;

            // Soft dim overlay behind wheel.
            var dim = new VisualElement { pickingMode = PickingMode.Ignore };
            dim.AddToClassList("backdrop-dim");
            dim.AddToClassList("backdrop-dim--light");
            root.Add(dim);

            // Top title & instruction stack (matching 05_arac_secim.png).
            var header = new VisualElement { pickingMode = PickingMode.Ignore };
            header.style.position = Position.Absolute;
            header.style.top = 56;
            header.style.left = 0;
            header.style.right = 0;
            header.style.alignItems = Align.Center;
            root.Add(header);

            headerTitleLbl = UiToolkitHost.UseDisplayFont(new Label("ARAÇ SEÇ"), extraBold: true);
            headerTitleLbl.style.fontSize = 44;
            headerTitleLbl.style.color = AlpinePalette.Snow;
            headerTitleLbl.style.letterSpacing = 1.5f;
            header.Add(headerTitleLbl);

            headerSubLbl = new Label("");
            headerSubLbl.style.fontSize = 17;
            headerSubLbl.style.color = AlpinePalette.Ice;
            headerSubLbl.style.marginTop = 2;
            header.Add(headerSubLbl);

            // Wheel container (scales smoothly on open/close).
            wheelContainer = new VisualElement { pickingMode = PickingMode.Ignore };
            wheelContainer.style.width = WheelDim;
            wheelContainer.style.height = WheelDim;
            wheelContainer.style.alignItems = Align.Center;
            wheelContainer.style.justifyContent = Justify.Center;
            root.Add(wheelContainer);

            wheelCanvas = new RadialWheelCanvasElement();
            wheelCanvas.style.position = Position.Absolute;
            wheelCanvas.style.left = 0;
            wheelCanvas.style.top = 0;
            wheelCanvas.style.right = 0;
            wheelCanvas.style.bottom = 0;
            wheelContainer.Add(wheelCanvas);

            sliceLabelsHost = new VisualElement { pickingMode = PickingMode.Ignore };
            sliceLabelsHost.style.position = Position.Absolute;
            sliceLabelsHost.style.left = 0;
            sliceLabelsHost.style.top = 0;
            sliceLabelsHost.style.right = 0;
            sliceLabelsHost.style.bottom = 0;
            wheelContainer.Add(sliceLabelsHost);

            for (int i = 0; i < 8; i++)
            {
                var box = new VisualElement { pickingMode = PickingMode.Ignore };
                box.style.position = Position.Absolute;
                box.style.width = LabelWide;
                box.style.alignItems = Align.Center;
                box.style.display = DisplayStyle.None;

                var nl = UiToolkitHost.UseBodyBold(new Label(""));
                nl.style.fontSize = 17;
                nl.style.color = AlpinePalette.Snow;
                nl.style.unityTextAlign = TextAnchor.MiddleCenter;
                nl.style.whiteSpace = WhiteSpace.NoWrap;
                nl.style.height = 20;
                nl.style.marginTop = nl.style.marginBottom = nl.style.marginLeft = nl.style.marginRight = 0;
                nl.style.paddingTop = nl.style.paddingBottom = nl.style.paddingLeft = nl.style.paddingRight = 0;
                box.Add(nl);

                var cap = UiToolkitHost.MakeKeycap("");
                cap.style.height = 20;
                cap.style.minWidth = 24;
                cap.style.marginRight = 0;
                cap.style.marginTop = 4;
                cap.style.paddingLeft = 5;
                cap.style.paddingRight = 5;
                var capTxt = cap.Q<Label>();
                capTxt.style.fontSize = 12;
                box.Add(cap);

                sliceLabelsHost.Add(box);
                sliceLabelPool.Add((box, nl, cap, capTxt));
            }

            // Center text readout inside the dark central circle.
            var centerBox = new VisualElement { pickingMode = PickingMode.Ignore };
            centerBox.style.width = 230;
            centerBox.style.alignItems = Align.Center;
            wheelContainer.Add(centerBox);

            centerTitleLbl = UiToolkitHost.UseDisplayFont(new Label(""), extraBold: true);
            centerTitleLbl.style.fontSize = 28;
            centerTitleLbl.style.color = AlpinePalette.Snow;
            centerTitleLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            centerBox.Add(centerTitleLbl);

            centerDescLbl = new Label("");
            centerDescLbl.style.fontSize = 14;
            centerDescLbl.style.color = AlpinePalette.Ice;
            centerDescLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            centerDescLbl.style.whiteSpace = WhiteSpace.Normal;
            centerDescLbl.style.marginTop = 3;
            centerBox.Add(centerDescLbl);

            centerStatusLbl = UiToolkitHost.UseBodyBold(new Label(""));
            centerStatusLbl.style.fontSize = 13;
            centerStatusLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            centerStatusLbl.style.marginTop = 6;
            centerBox.Add(centerStatusLbl);

            // Bottom-left device-aware keycap hints (matching 05_arac_secim.png).
            footerHints = new VisualElement { pickingMode = PickingMode.Ignore };
            footerHints.AddToClassList("footer-hints");
            root.Add(footerHints);
        }

        void RefreshWheelLayout()
        {
            headerTitleLbl.text = kind == WheelKind.Vehicle
                ? GameSettings.T("ARAÇ SEÇ", "SELECT VEHICLE")
                : GameSettings.T("UÇUŞ & EKİPMAN", "FLIGHT & GEAR");

            headerSubLbl.text = PadMode
                ? GameSettings.T("Sağ çubuk: seç  ·  LB'yi bırak: onayla", "Right stick: aim  ·  Release LB: confirm")
                : GameSettings.T("Fare: seç  ·  Aynı tuş: sıradaki", "Mouse: aim  ·  Same key: next");

            footerHints.Clear();
            var group = new VisualElement { pickingMode = PickingMode.Ignore };
            group.AddToClassList("hint-group");
            footerHints.Add(group);
            if (PadMode)
            {
                group.Add(UiToolkitHost.MakeHintItem(GameSettings.T("Sağ Çubuk", "Right Stick"), GameSettings.T("Seç", "Aim")));
                group.Add(UiToolkitHost.MakeHintItem(GameSettings.T("LB Bırak / A", "Release LB / A"), GameSettings.T("Onayla", "Confirm")));
                group.Add(UiToolkitHost.MakeHintItem("B", GameSettings.T("İptal", "Cancel")));
            }
            else
            {
                string key = kind == WheelKind.Vehicle ? "V" : "F";
                group.Add(UiToolkitHost.MakeHintItem(key, GameSettings.T("Sıradaki", "Next")));
                group.Add(UiToolkitHost.MakeHintItem(GameSettings.T("Enter / Tık", "Enter / Click"), GameSettings.T("Seç", "Confirm")));
                group.Add(UiToolkitHost.MakeHintItem("Esc", GameSettings.T("İptal", "Cancel")));
            }

            float center = WheelDim * 0.5f;
            float outerR = WheelDim * RadialWheelCanvasElement.OuterFraction;
            float innerR = WheelDim * RadialWheelCanvasElement.InnerFraction;
            float midR = (outerR + innerR) * 0.5f;
            int count = entries.Length;

            for (int i = 0; i < sliceLabelPool.Count; i++)
            {
                var slot = sliceLabelPool[i];
                if (i >= count)
                {
                    slot.box.style.display = DisplayStyle.None;
                    continue;
                }
                var entry = entries[i];
                float rad = RadialMath.CenterAngle(i, count) * Mathf.Deg2Rad;
                float px = center + Mathf.Sin(rad) * midR;
                float py = center - Mathf.Cos(rad) * midR + RadialWheelCanvasElement.LabelTop(entry.Key.Length > 0);

                slot.box.style.display = DisplayStyle.Flex;
                slot.box.style.left = px - LabelWide * 0.5f;
                slot.box.style.top = py;
                slot.name.text = entry.Name;
                slot.name.style.fontSize = entry.Name.Length > 13 ? 15 : 17;
                if (entry.Key.Length > 0)
                {
                    slot.cap.style.display = DisplayStyle.Flex;
                    slot.capTxt.text = entry.Key;
                }
                else
                {
                    slot.cap.style.display = DisplayStyle.None;
                }
            }
        }

        void ResolveParts()
        {
            if (!rider) rider = GetComponent<RiderMotor>();
            if (!reader) reader = GetComponent<KeyboardInputReader>();
            if (!village) village = GetComponent<InteractionSystem>();
            if (!lifts && Time.unscaledTime - lookedForLifts > 3f)
            {
                lookedForLifts = Time.unscaledTime;
                lifts = FindAnyObjectByType<LiftSystem>();
            }
        }

        static bool WindowOpen =>
            GameMenu.IsOpen || GameMenu.PhotoModeActive || MapView.IsOpen || PrototypeHud.HelpOpen || InteractionSystem.MenuOpen;

        /// <summary>F also boards lifts, sits down and uses places: the flight wheel leaves it alone then.</summary>
        bool FIsBusy()
        {
            if (rider.Sitting || rider.Carried) return true;
            if (village)
            {
                if (village.heli && (village.heli.Flying || village.heli.WantsF)) return true;
                if (village.Nearby || village.AtIce) return true;
            }
            if (lifts)
            {
                if (lifts.Riding || lifts.Waiting) return true;
                if (lifts.Prompt.Length > 0 && !rider.IsDriving && rider.Kind != MoveKind.Sled) return true;
            }
            return false;
        }

        void ReadFacts()
        {
            var body = rider.Body;
            var velocity = body ? body.linearVelocity : Vector3.zero;
            facts = new RiderFacts
            {
                Kind = rider.Kind,
                Grounded = rider.Grounded,
                Crashed = rider.Crashed,
                Carried = rider.Carried,
                Sitting = rider.Sitting,
                Indoor = body && IndoorArea.At(body.position) != null,
                WingOpen = rider.WingOpen,
                Wingsuit = rider.Wingsuit,
                HasStoredGear = rider.StoredGear != MoveKind.Walk,
                Speed = velocity.magnitude,
                FlatSpeed = new Vector2(velocity.x, velocity.z).magnitude
            };
        }

        void RefreshSlices()
        {
            for (int i = 0; i < entries.Length; i++)
            {
                reasons[i] = WheelRules.Check(entries[i].Item, facts);
                enabledFlags[i] = reasons[i] == null;
                activeNow[i] = WheelRules.IsActive(entries[i].Item, facts);
            }
        }

        int StartSlice()
        {
            WheelItem pick;
            if (kind == WheelKind.Vehicle)
            {
                pick = facts.Kind is MoveKind.Atv or MoveKind.Car or MoveKind.Snowmobile or MoveKind.Horse or MoveKind.Sled
                    ? WheelItemOf(facts.Kind) : LastVehicle;
            }
            else pick = facts.Wingsuit ? WheelItem.Wingsuit : facts.WingOpen ? WheelItem.Wing : LastFlight;
            int index = WheelCatalog.IndexOf(kind, pick);
            return index < 0 ? 0 : index;
        }

        static WheelItem WheelItemOf(MoveKind kind) => kind switch
        {
            MoveKind.Atv => WheelItem.Atv,
            MoveKind.Car => WheelItem.Car,
            MoveKind.Snowmobile => WheelItem.Snowmobile,
            MoveKind.Horse => WheelItem.Horse,
            MoveKind.Sled => WheelItem.Sledge,
            _ => WheelItem.None
        };

        // ----- every frame -----
        void Update()
        {
            ResolveParts();
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float now = Time.unscaledTime;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool ready = rider && rider.Body && reader;
            if (ready) active = this;

            if (model.IsOpen)
            {
                if (!ready || WindowOpen) Close(WindowOpen);
                else TickOpen(kb, pad, now, udt);
            }
            else if (ready && !WindowOpen && Time.timeScale > 0.01f)
            {
                TryOpen(kb, pad, now);
            }

            float targetOpen = IsOpen ? 1f : 0f;
            openAmount = GameSettings.ReduceMotion
                ? targetOpen
                : Mathf.MoveTowards(openAmount, targetOpen, udt / AnimSeconds);

            int count = entries.Length;
            float target = RadialMath.CenterAngle(model.Highlight, count);
            spin = GameSettings.ReduceMotion ? target : Mathf.LerpAngle(spin, target, 1f - Mathf.Exp(-20f * udt));

            UpdateVisuals(now);
        }

        void UpdateVisuals(float now)
        {
            if (root == null) return;
            if (openAmount <= 0.01f)
            {
                if (root.style.display != DisplayStyle.None) root.style.display = DisplayStyle.None;
                return;
            }

            if (root.style.display != DisplayStyle.Flex) root.style.display = DisplayStyle.Flex;
            float a = openAmount * openAmount * (3f - 2f * openAmount);
            root.style.opacity = a;
            float s = GameSettings.ReduceMotion ? 1f : Mathf.Lerp(0.88f, 1f, a);
            wheelContainer.style.scale = new Scale(new Vector3(s, s, 1f));

            float progress = model.AutoCommitProgress(now);
            wheelCanvas.SetWheelState(entries, model.Highlight, spin, enabledFlags, activeNow, progress);

            for (int i = 0; i < entries.Length && i < sliceLabelPool.Count; i++)
                sliceLabelPool[i].box.style.opacity = enabledFlags[i] ? 1f : 0.42f;

            var lit = entries[model.Highlight];
            string reason = reasons[model.Highlight];
            centerTitleLbl.text = lit.Name.ToUpper(UiKit.Turkish);
            centerDescLbl.text = lit.Description;
            if (reason != null)
            {
                centerStatusLbl.text = reason;
                centerStatusLbl.style.color = AlpinePalette.RedPiste;
                centerStatusLbl.style.display = DisplayStyle.Flex;
            }
            else if (activeNow[model.Highlight])
            {
                centerStatusLbl.text = GameSettings.T("Açık · tekrar seçince kapanır", "Active · pick again to exit");
                centerStatusLbl.style.color = AlpinePalette.Success;
                centerStatusLbl.style.display = DisplayStyle.Flex;
            }
            else
            {
                centerStatusLbl.style.display = DisplayStyle.None;
            }
        }

        void TryOpen(Keyboard kb, Gamepad pad, float now)
        {
            bool shoulder = pad != null && pad.leftShoulder.isPressed;
            bool padVehicle = shoulder && pad.dpad.up.wasPressedThisFrame;
            bool padFlight = shoulder && pad.dpad.down.wasPressedThisFrame;
            bool keyVehicle = kb != null && kb.vKey.wasPressedThisFrame;
            bool keyFlight = kb != null && kb.fKey.wasPressedThisFrame;
            if (!(padVehicle || padFlight || keyVehicle || keyFlight)) return;

            if (rider.Carried || rider.Sitting || rider.Crashed) return;
            if (village && village.heli && village.heli.Flying) return;
            bool flight = padFlight || (!padVehicle && keyFlight && !keyVehicle);
            if (flight && !padFlight && FIsBusy()) return;
            Open(flight ? WheelKind.Flight : WheelKind.Vehicle, padVehicle || padFlight, now);
        }

        void Open(WheelKind which, bool fromPad, float now)
        {
            if (!lease.Begin(Time.timeScale)) return;
            kind = which;
            entries = WheelCatalog.For(which);
            ReadFacts();
            RefreshSlices();
            model.Open(entries.Length, StartSlice(), now, fromPad);
            spin = RadialMath.CenterAngle(model.Highlight, entries.Length);
            IsOpen = true;
            PadMode = fromPad;
            prevCursorVisible = UnityEngine.Cursor.visible;
            prevCursorLock = UnityEngine.Cursor.lockState;
            if (!fromPad)
            {
                UnityEngine.Cursor.visible = true;
                UnityEngine.Cursor.lockState = CursorLockMode.None;
            }
            var mouse = Mouse.current;
            lastMouse = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            RefreshWheelLayout();
            UiAudio.Play(UiAudio.Cue.Click);
        }

        void TickOpen(Keyboard kb, Gamepad pad, float now, float udt)
        {
            if (rider.Carried || rider.Sitting || rider.Crashed || (village && village.heli && village.heli.Flying)
                || (kind == WheelKind.Flight && !PadMode && FIsBusy()))
            {
                Close(false);
                return;
            }
            Time.timeScale = lease.Step(Time.timeScale, TimeScaleLease.Slow, udt);
            if (!lease.Active)
            {
                Close(true);
                return;
            }
            ReadFacts();
            RefreshSlices();

            var mouse = Mouse.current;
            bool cancel = false, confirm = false;
            int clicked = -2;
            int prevHighlight = model.Highlight;

            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame) cancel = true;
                if (kb.spaceKey.wasPressedThisFrame || kb[Key.Enter].wasPressedThisFrame || kb[Key.NumpadEnter].wasPressedThisFrame) confirm = true;
                bool again = kind == WheelKind.Vehicle ? kb.vKey.wasPressedThisFrame : kb.fKey.wasPressedThisFrame;
                if (again) model.Press(now);
            }

            if (PadMode)
            {
                if (pad == null) cancel = true;
                else
                {
                    if (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame) cancel = true;
                    if (pad.buttonSouth.wasPressedThisFrame || !pad.leftShoulder.isPressed) confirm = true;
                    if (pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame) model.Step(1, now);
                    else if (pad.dpad.left.wasPressedThisFrame) model.Step(-1, now);
                    var aim = pad.rightStick.ReadValue();
                    int slice = RadialMath.SliceFromOffset(aim, entries.Length, PadAimDead);
                    if (slice >= 0) model.Hover(slice, now);
                }
            }

            if (mouse != null)
            {
                float pixels = Screen.height / UiKit.DesignHeight;
                var screenPoint = mouse.position.ReadValue();
                var offset = screenPoint - new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);     // y up
                if (!PadMode && (screenPoint - lastMouse).sqrMagnitude > 4f)
                    model.Hover(RadialMath.SliceFromOffset(offset, entries.Length, PointerDead * pixels), now);
                lastMouse = screenPoint;
                if (mouse.rightButton.wasPressedThisFrame) cancel = true;
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (offset.magnitude > Outer * 1.25f * pixels) cancel = true;
                    else clicked = RadialMath.SliceFromOffset(offset, entries.Length, PointerDead * pixels);
                }
            }

            if (model.Highlight != prevHighlight) UiAudio.Play(UiAudio.Cue.Hover);

            if (cancel)
            {
                UiAudio.Play(UiAudio.Cue.Back);
                Close(false);
                return;
            }
            if (clicked > -2) { Commit(model.ConfirmAt(clicked)); return; }
            if (confirm || model.AutoCommitDue(now)) Commit(model.Confirm());
        }

        void Commit(int index)
        {
            Close(false);
            if (index < 0 || index >= entries.Length) return;
            var entry = entries[index];
            string reason = reasons[index];
            if (reason != null)
            {
                UiAudio.Play(UiAudio.Cue.Back);
                string msg = entry.Name + ": " + reason;
                UiToast.Show(msg, ToastKind.Warning, 2.6f);
                if (village) village.Say(msg);
                return;
            }
            UiAudio.Play(UiAudio.Cue.Click);
            if (kind == WheelKind.Flight) LastFlight = entry.Item;
            else if (entry.Item != WheelItem.Skis) LastVehicle = entry.Item;
            reader.QueueWheelChoice(entry.Item);
        }

        /// <summary>Puts away the wheel. A menu that took over (yielded) keeps the cursor and the time.</summary>
        void Close(bool yielded)
        {
            model.Cancel();
            bool wasOpen = IsOpen;
            IsOpen = false;
            PadMode = false;
            if (wasOpen) ClosedFrame = Time.frameCount;
            if (lease.Active || wasOpen) Time.timeScale = lease.End(Time.timeScale);
            if (wasOpen && !yielded)
            {
                UnityEngine.Cursor.visible = prevCursorVisible;
                UnityEngine.Cursor.lockState = prevCursorLock;
            }
        }
    }
}
