using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniKit.Ui
{
    /// <summary>
    /// A clipped vertical scroll area with a visible scrollbar (track and thumb) whenever its content is taller than the
    /// view, and no per-frame work: the wheel and the thumb move the content, nothing runs between events (unlike
    /// ScrollRect's LateUpdate). The owner fills <see cref="Content"/> (top-left placement, y down, as wide as the view)
    /// and sets <see cref="ContentHeight"/>.
    /// </summary>
    internal sealed class UiScroll : MonoBehaviour, IScrollHandler
    {
        private const float WheelStep = 40f;
        private const float MinThumb = 20f;
        public const float BarWidth = 8f;
        public RectTransform Viewport;
        public RectTransform Content;
        private RectTransform track;
        private RectTransform thumb;
        private float contentHeight;
        private float offset;
        private float dragStartOffset;
        private float dragStartY;

        /// <summary>Raised after the offset changed (a list re-binds its pooled rows).</summary>
        public System.Action Scrolled;

        public bool Overflowing { get; private set; }

        public float Offset => offset;

        public float ViewHeight => Viewport.rect.height;

        /// <summary>A scroll area over the whole of <paramref name="parent"/>.</summary>
        public static UiScroll Create(Transform parent, string name)
        {
            return Build(UiKit.Fill(parent, name));
        }

        /// <summary>A scroll area placed in <paramref name="parent"/> (see <see cref="Resize"/>).</summary>
        public static UiScroll Create(Transform parent, string name, float x, float y, float w, float h)
        {
            RectTransform viewport = UiKit.Rect(parent, name);
            UiKit.Place(viewport, x, y, w, h);
            return Build(viewport);
        }

        private static UiScroll Build(RectTransform viewport)
        {
            UiKit.Image(viewport, Color.clear, null, true);
            viewport.gameObject.AddComponent<RectMask2D>();
            UiScroll scroll = viewport.gameObject.AddComponent<UiScroll>();
            scroll.Viewport = viewport;
            RectTransform content = UiKit.Rect(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.offsetMin = new Vector2(0f, -10f);
            content.offsetMax = Vector2.zero;
            scroll.Content = content;
            RectTransform track = UiKit.Rect(viewport, "Track");
            track.anchorMin = new Vector2(1f, 0f);
            track.anchorMax = new Vector2(1f, 1f);
            track.pivot = new Vector2(1f, 1f);
            track.offsetMin = new Vector2(-BarWidth, 0f);
            track.offsetMax = Vector2.zero;
            UiKit.Image(track, UiPalette.ScrollTrack, UiGlyphs.Pill, true);
            scroll.track = track;
            RectTransform thumb = UiKit.Rect(track, "Thumb");
            UiKit.Image(thumb, UiPalette.ScrollThumb, UiGlyphs.Pill, true);
            scroll.thumb = thumb;
            UiPointer drag = thumb.gameObject.AddComponent<UiPointer>();
            drag.BeginDrag = e =>
            {
                scroll.dragStartOffset = scroll.offset;
                scroll.dragStartY = e.position.y;
            };
            drag.Dragging = scroll.DragThumb;
            drag.EndDrag = e => { };
            track.gameObject.SetActive(false);
            return scroll;
        }

        /// <summary>Moves and sizes a placed scroll area.</summary>
        public void Resize(float x, float y, float w, float h)
        {
            UiKit.Place(Viewport, x, y, w, h);
            SetOffset(offset);
        }

        public float ContentHeight
        {
            get => contentHeight;
            set
            {
                contentHeight = value;
                Content.sizeDelta = new Vector2(Content.sizeDelta.x, value);
                SetOffset(offset);
            }
        }

        public void SetOffset(float value)
        {
            float view = ViewHeight;
            float max = Mathf.Max(0f, contentHeight - view);
            offset = Mathf.Clamp(value, 0f, max);
            Content.anchoredPosition = new Vector2(0f, offset);
            Overflowing = max > 0.5f;
            if (track.gameObject.activeSelf != Overflowing)
            {
                track.gameObject.SetActive(Overflowing);
            }
            if (Overflowing)
            {
                float h = ThumbHeight(view);
                thumb.anchorMin = new Vector2(0f, 1f);
                thumb.anchorMax = new Vector2(1f, 1f);
                thumb.pivot = new Vector2(0.5f, 1f);
                thumb.anchoredPosition = new Vector2(0f, -(view - h) * (offset / max));
                thumb.sizeDelta = new Vector2(0f, h);
            }
            Scrolled?.Invoke();
        }

        /// <summary>Scrolls just enough to show the band [top, bottom] of the content.</summary>
        public void Reveal(float top, float bottom)
        {
            if (top < offset)
            {
                SetOffset(top);
            }
            else if (bottom > offset + ViewHeight)
            {
                SetOffset(bottom - ViewHeight);
            }
        }

        private float ThumbHeight(float view) => Mathf.Max(MinThumb, view * view / Mathf.Max(view, contentHeight));

        private void DragThumb(PointerEventData e)
        {
            float view = ViewHeight;
            float max = Mathf.Max(0f, contentHeight - view);
            float free = Mathf.Max(1f, view - ThumbHeight(view));
            float scale = Mathf.Max(0.01f, thumb.lossyScale.y);
            SetOffset(dragStartOffset + (dragStartY - e.position.y) / scale / free * max);
        }

        public void OnScroll(PointerEventData e)
        {
            SetOffset(offset - e.scrollDelta.y * WheelStep);
        }
    }
}
