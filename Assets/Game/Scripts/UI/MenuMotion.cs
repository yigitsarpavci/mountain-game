using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mountain
{
    /// <summary>
    /// Easing helpers and unscaled-time transition motion for Unity UI menus (which run while
    /// Time.timeScale == 0). No per-frame allocations.
    /// </summary>
    public static class MenuEase
    {
        public static float OutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        /// <summary>The object's CanvasGroup, added if missing. (A plain "GetComponent ?? Add" fails in the editor,
        /// where a missing component comes back as a fake null that "??" does not see.)</summary>
        public static CanvasGroup GroupOf(GameObject go) =>
            go.TryGetComponent<CanvasGroup>(out var group) ? group : go.AddComponent<CanvasGroup>();

        public static float SmoothFactor(float speed, float unscaledDeltaTime) =>
            1f - Mathf.Exp(-speed * Mathf.Clamp(unscaledDeltaTime, 0f, 0.05f));
    }

    /// <summary>
    /// Short unscaled-time fade and slide played when a menu page opens or switches tabs.
    /// </summary>
    public sealed class MenuTransition : MonoBehaviour
    {
        CanvasGroup group;
        RectTransform rect;
        Vector2 basePosition, startOffset;
        float elapsed, duration = 0.2f;
        bool playing;

        void Awake()
        {
            rect = (RectTransform)transform;
            group = MenuEase.GroupOf(gameObject);
        }

        public void Play(Vector2 targetPosition, Vector2 fromOffset, float seconds = 0.2f)
        {
            if (!rect) rect = (RectTransform)transform;
            if (!group) group = MenuEase.GroupOf(gameObject);
            basePosition = targetPosition;
            startOffset = fromOffset;
            duration = Mathf.Max(0.05f, seconds);
            elapsed = 0f;
            playing = true;
            group.alpha = 0f;
            rect.anchoredPosition = basePosition + startOffset;
        }

        public void Snap(Vector2 targetPosition)
        {
            if (!rect) rect = (RectTransform)transform;
            if (!group) group = MenuEase.GroupOf(gameObject);
            basePosition = targetPosition;
            playing = false;
            group.alpha = 1f;
            rect.anchoredPosition = basePosition;
        }

        void Update()
        {
            if (!playing) return;
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float u = Mathf.Clamp01(elapsed / duration);
            float ease = MenuEase.OutCubic(u);
            group.alpha = ease;
            rect.anchoredPosition = basePosition + startOffset * (1f - ease);
            if (u >= 1f)
            {
                playing = false;
                group.alpha = 1f;
                rect.anchoredPosition = basePosition;
            }
        }
    }

    /// <summary>
    /// Smoothly fades a backdrop CanvasGroup in when a menu opens.
    /// </summary>
    public sealed class BackdropFade : MonoBehaviour
    {
        CanvasGroup group;
        float elapsed, duration = 0.18f;
        bool playing;

        void Awake() => group = MenuEase.GroupOf(gameObject);

        public void FadeIn(float seconds = 0.18f)
        {
            if (!group) group = MenuEase.GroupOf(gameObject);
            duration = Mathf.Max(0.05f, seconds);
            elapsed = 0f;
            playing = true;
            group.alpha = 0f;
        }

        void Update()
        {
            if (!playing) return;
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float u = Mathf.Clamp01(elapsed / duration);
            group.alpha = MenuEase.OutCubic(u);
            if (u >= 1f) { playing = false; group.alpha = 1f; }
        }
    }

    /// <summary>
    /// Modern sports-menu item feedback: smooth left/bottom accent bar reveal, horizontal slide,
    /// subtle scale lift, and background/label tinting on hover, keyboard/gamepad selection, or press.
    /// Runs on unscaled time with zero allocations.
    /// </summary>
    public sealed class MenuItemMotion : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        public Image background, rim, accentBar;
        public RectTransform content, accentRect;
        public Text label;

        public Color normalBg, highlightBg, pressedBg;
        public Color normalRim, highlightRim;
        public Color normalText = Color.white, highlightText = Color.white;
        public Color accentColor = new(1f, 0.66f, 0.24f, 1f);

        public float slideX = 12f;
        public float hoverScale = 1.018f;
        public float pressScale = 0.985f;
        public bool horizontalBar;      // false: vertical bar scales on Y; true: horizontal bar scales on X
        public bool active;             // e.g. active tab or active segmented option
        public bool selectOnHover = true;

        bool hovered, selected, pressed, initialized;
        float focus, pressAmt;
        Vector2 contentBase;

        public void RefreshVisualImmediate()
        {
            CaptureBase();
            focus = TargetFocus();
            pressAmt = 0f;
            Apply(focus, pressAmt);
        }

        void CaptureBase()
        {
            if (initialized) return;
            initialized = true;
            if (content) contentBase = content.anchoredPosition;
        }

        void OnEnable()
        {
            CaptureBase();
            hovered = false;
            pressed = false;
            var current = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            selected = current == gameObject;
            focus = TargetFocus();
            pressAmt = 0f;
            Apply(focus, pressAmt);
        }

        float TargetFocus() => (hovered || selected) ? 1f : 0f;

        void Update()
        {
            float targetF = TargetFocus();
            float targetP = pressed ? 1f : 0f;
            if (Mathf.Approximately(focus, targetF) && Mathf.Approximately(pressAmt, targetP)) return;

            float k = MenuEase.SmoothFactor(18f, Time.unscaledDeltaTime);
            focus = Mathf.Abs(focus - targetF) < 0.002f ? targetF : Mathf.Lerp(focus, targetF, k);
            pressAmt = Mathf.Abs(pressAmt - targetP) < 0.002f ? targetP : Mathf.Lerp(pressAmt, targetP, k);
            Apply(focus, pressAmt);
        }

        void Apply(float f, float p)
        {
            float barAmt = active ? 1f : f;

            if (background)
            {
                var baseCol = Color.Lerp(normalBg, highlightBg, f);
                background.color = p > 0.001f ? Color.Lerp(baseCol, pressedBg, p) : baseCol;
            }
            if (rim)
            {
                rim.color = Color.Lerp(normalRim, highlightRim, f);
            }
            if (accentBar)
            {
                var c = accentColor;
                c.a *= barAmt;
                accentBar.color = c;
            }
            if (accentRect)
            {
                float barScale = Mathf.Lerp(0.15f, 1f, barAmt);
                accentRect.localScale = horizontalBar ? new Vector3(barScale, 1f, 1f) : new Vector3(1f, barScale, 1f);
            }
            if (content)
            {
                content.anchoredPosition = new Vector2(contentBase.x + slideX * f, contentBase.y);
                float s = Mathf.Lerp(1f, hoverScale, f);
                if (p > 0.001f) s = Mathf.Lerp(s, pressScale, p);
                content.localScale = new Vector3(s, s, 1f);
            }
            if (label)
            {
                label.color = Color.Lerp(normalText, highlightText, f);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            if (selectOnHover && EventSystem.current)
            {
                var cur = EventSystem.current.currentSelectedGameObject;
                // Do not steal focus while typing in an InputField.
                if (!cur || !cur.GetComponent<InputField>())
                    EventSystem.current.SetSelectedGameObject(gameObject);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            pressed = false;
        }

        public void OnSelect(BaseEventData eventData) => selected = true;
        public void OnDeselect(BaseEventData eventData) { selected = false; pressed = false; }
        public void OnPointerDown(PointerEventData eventData) => pressed = true;
        public void OnPointerUp(PointerEventData eventData) => pressed = false;
    }

    /// <summary>
    /// Highlights a settings row card and its left accent bar whenever any child control
    /// (slider or option button) is hovered or selected by keyboard/gamepad.
    /// </summary>
    public sealed class RowFocusVisual : MonoBehaviour
    {
        public Image background, accentBar;
        public Color normalBg, highlightBg, accentColor;
        int activeCount;
        float blend;

        public void NotifyFocus(bool entered)
        {
            activeCount = Mathf.Max(0, activeCount + (entered ? 1 : -1));
        }

        void OnEnable()
        {
            activeCount = 0;
            blend = 0f;
            Apply(0f);
        }

        void Update()
        {
            float target = activeCount > 0 ? 1f : 0f;
            if (Mathf.Approximately(blend, target)) return;
            float k = MenuEase.SmoothFactor(16f, Time.unscaledDeltaTime);
            blend = Mathf.Abs(blend - target) < 0.002f ? target : Mathf.Lerp(blend, target, k);
            Apply(blend);
        }

        void Apply(float t)
        {
            if (background) background.color = Color.Lerp(normalBg, highlightBg, t);
            if (accentBar)
            {
                var c = accentColor;
                c.a *= t;
                accentBar.color = c;
            }
        }
    }

    /// <summary>Forwards pointer/selection focus events from a child control to its parent RowFocusVisual.</summary>
    public sealed class RowFocusRelay : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public RowFocusVisual target;
        bool hovered, selected;

        void OnDisable()
        {
            if (hovered && target) target.NotifyFocus(false);
            if (selected && target) target.NotifyFocus(false);
            hovered = selected = false;
        }

        public void OnPointerEnter(PointerEventData e) { if (!hovered) { hovered = true; target?.NotifyFocus(true); } }
        public void OnPointerExit(PointerEventData e) { if (hovered) { hovered = false; target?.NotifyFocus(false); } }
        public void OnSelect(BaseEventData e) { if (!selected) { selected = true; target?.NotifyFocus(true); } }
        public void OnDeselect(BaseEventData e) { if (selected) { selected = false; target?.NotifyFocus(false); } }
    }
}
