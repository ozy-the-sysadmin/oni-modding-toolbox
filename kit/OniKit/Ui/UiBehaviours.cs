using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniKit.Ui
{
    /// <summary>Pointer events of one UI object as delegates. Needs a raycast graphic on the object or a child.</summary>
    internal sealed class UiPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
        IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public System.Action<PointerEventData> Enter;
        public System.Action<PointerEventData> Exit;
        public System.Action<PointerEventData> Down;
        public System.Action<PointerEventData> Click;
        public System.Action<PointerEventData> BeginDrag;
        public System.Action<PointerEventData> Dragging;
        public System.Action<PointerEventData> EndDrag;
        public System.Action<PointerEventData> Scroll;

        /// <summary>The pointer came over (true) or left (false), also when the object is hidden under it.</summary>
        public System.Action<bool> Hovered;

        /// <summary>A left click, with the game's click sound.</summary>
        public System.Action Clicked;

        public bool Over { get; private set; }

        public void OnPointerEnter(PointerEventData e)
        {
            Over = true;
            Run(Enter, e);
            Hover(true);
        }

        public void OnPointerExit(PointerEventData e)
        {
            Over = false;
            Run(Exit, e);
            Hover(false);
        }

        private void OnDisable()
        {
            if (Over)
            {
                Over = false;
                Hover(false);
            }
        }

        public void OnPointerDown(PointerEventData e) => Run(Down, e);

        public void OnPointerUp(PointerEventData e)
        {
            // Implemented so the down/up pair stays on this object (uGUI sends click to the up target).
        }

        public void OnPointerClick(PointerEventData e)
        {
            Run(Click, e);
            if (Clicked != null && e.button == PointerEventData.InputButton.Left)
            {
                UiKit.Click();
                Run(_ => Clicked(), e);
            }
        }

        private void Hover(bool over)
        {
            if (Hovered != null)
            {
                Run(_ => Hovered(over), null);
            }
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (BeginDrag == null)
            {
                // Let a parent (a scrolling list) take the drag.
                Forward(e, ExecuteEvents.beginDragHandler);
                return;
            }
            Run(BeginDrag, e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (Dragging == null)
            {
                Forward(e, ExecuteEvents.dragHandler);
                return;
            }
            Run(Dragging, e);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (EndDrag == null)
            {
                Forward(e, ExecuteEvents.endDragHandler);
                return;
            }
            Run(EndDrag, e);
        }

        public void OnScroll(PointerEventData e)
        {
            if (Scroll == null)
            {
                Forward(e, ExecuteEvents.scrollHandler);
                return;
            }
            Run(Scroll, e);
        }

        private void Forward<T>(PointerEventData e, ExecuteEvents.EventFunction<T> handler) where T : IEventSystemHandler
        {
            if (transform.parent != null)
            {
                ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, e, handler);
            }
        }

        private static void Run(System.Action<PointerEventData> action, PointerEventData e)
        {
            if (action == null)
            {
                return;
            }
            try
            {
                action(e);
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.Pointer", ex);
            }
        }
    }

    /// <summary>
    /// Hold-to-repeat for a stepper: one step on press, then after 0.38 s one every 0.07 s while held; <see cref="Released"/>
    /// when the press ends after at least one step. Stays enabled (a disabled behaviour gets no pointer events);
    /// <c>Update</c> returns at once unless the button is held.
    /// </summary>
    internal sealed class UiRepeat : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private const float Delay = 0.38f;
        private const float Interval = 0.07f;
        public Func<bool> Step;
        public Func<bool> CanStep;
        public System.Action Released;
        private float next;
        private bool held;
        private bool stepped;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || (CanStep != null && !CanStep()))
            {
                return;
            }
            UiKit.Click();
            if (Fire())
            {
                stepped = true;
                held = true;
                next = Time.unscaledTime + Delay;
            }
        }

        public void OnPointerUp(PointerEventData e) => End();

        public void OnPointerExit(PointerEventData e) => End();

        private void OnDisable() => End();

        private void End()
        {
            held = false;
            if (!stepped)
            {
                return;
            }
            stepped = false;
            try
            {
                Released?.Invoke();
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.RepeatRelease", ex);
            }
        }

        private void Update()
        {
            if (!held || Time.unscaledTime < next)
            {
                return;
            }
            next = Time.unscaledTime + Interval;
            if (!Fire())
            {
                held = false;
            }
        }

        private bool Fire()
        {
            try
            {
                return Step != null && Step();
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Ui.Repeat", ex);
                return false;
            }
        }

        /// <summary>Test entry: one step, as a short press.</summary>
        public bool Press()
        {
            if ((CanStep != null && !CanStep()) || !Fire())
            {
                return false;
            }
            stepped = true;
            End();
            return true;
        }
    }

    /// <summary>Calls back when its rect changes size (the screen was resized or the UI scale changed).</summary>
    internal sealed class UiResize : UIBehaviour
    {
        public System.Action Changed;

        protected override void OnRectTransformDimensionsChange()
        {
            try
            {
                Changed?.Invoke();
            }
            catch (Exception e)
            {
                Log.WarnOnce("Ui.Resize", e);
            }
        }
    }

    /// <summary>
    /// The "changed values flash": a graphic turns pink and fades back to its resting colour over 1.1 s after an
    /// action changed what it shows. Runs only while fading (the component disables itself), so idle rows cost nothing.
    /// </summary>
    internal sealed class UiFlash : MonoBehaviour
    {
        private const float Duration = 1.1f;
        private static readonly Color Pink = UiPalette.WithAlpha(UiPalette.PinkActive, 0.38f);
        private Graphic graphic;
        private Color from;
        private Color rest;
        private float start;

        /// <summary>Flashes <paramref name="g"/>: from pink (or <paramref name="peak"/>) back to <paramref name="restColour"/>.</summary>
        public static void Play(Graphic g, Color restColour, Color? peak = null)
        {
            if (g == null)
            {
                return;
            }
            if (!g.TryGetComponent(out UiFlash f))
            {
                f = g.gameObject.AddComponent<UiFlash>();
            }
            f.graphic = g;
            f.rest = restColour;
            f.from = peak ?? Pink;
            f.start = Time.unscaledTime;
            g.color = f.from;
            f.enabled = true;
        }

        private void Update()
        {
            float t = (Time.unscaledTime - start) / Duration;
            if (graphic == null || t >= 1f)
            {
                if (graphic != null)
                {
                    graphic.color = rest;
                }
                enabled = false;
                return;
            }
            // ease-out
            float k = 1f - (1f - t) * (1f - t);
            graphic.color = Color.Lerp(from, rest, k);
        }
    }

    /// <summary>
    /// An Image that fits the sprite's drawn area, not its rect, into its box: the game's attribute sprites ("mod_*") are
    /// 256 x 216 with the art in the middle half, so at row size they read as specks. Draws the sprite's own tight mesh,
    /// scaled so its bounds fit the box (aspect kept) and centred; rebuilt only when the sprite, colour or size changes.
    /// </summary>
    internal sealed class UiIcon : Image
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            Sprite s = overrideSprite;
            Bounds b = s != null ? s.bounds : default;
            if (s == null || b.size.x <= 0f || b.size.y <= 0f)
            {
                base.OnPopulateMesh(vh);
                return;
            }
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float k = Mathf.Min(r.width / b.size.x, r.height / b.size.y);
            Vector2 c = r.center;
            Vector2[] v = s.vertices;
            Vector2[] uv = s.uv;
            ushort[] tri = s.triangles;
            Color32 col = color;
            for (int i = 0; i < v.Length; i++)
            {
                vh.AddVert(new Vector3(c.x + (v[i].x - b.center.x) * k, c.y + (v[i].y - b.center.y) * k), col, uv[i]);
            }
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                vh.AddTriangle(tri[i], tri[i + 1], tri[i + 2]);
            }
        }
    }
}
