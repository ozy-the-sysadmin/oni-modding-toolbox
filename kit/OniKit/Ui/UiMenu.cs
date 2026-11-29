using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>One entry of a context menu. A null label is a separator.</summary>
    internal sealed class UiMenuItem
    {
        public string Label;
        public Sprite Icon;
        public string Key;
        public bool Danger;
        public bool Disabled;
        public string Tooltip;

        /// <summary>Null: no mark; true/false: a check mark when true (a sort order).</summary>
        public bool? Checked;

        /// <summary>Null: no mark; true/false: a radio dot, filled when true (one of several modes).</summary>
        public bool? Radio;

        /// <summary>A heading over the next items, not clickable.</summary>
        public bool Header;

        /// <summary>Opens a submenu beside its row: <see cref="OnClick"/> fills it through <see cref="UiMenu.OpenSubmenu"/>.</summary>
        public bool Submenu;
        public System.Action OnClick;

        /// <summary>In place of <see cref="OnClick"/> for an action whose result cannot be seen (copy): runs, and on true the
        /// row briefly shows ✓ <see cref="ConfirmLabel"/> before the menu closes; on false the menu closes at once.</summary>
        public System.Func<bool> Confirm;
        public string ConfirmLabel;

        public static readonly UiMenuItem Separator = new UiMenuItem();

        public static UiMenuItem Of(string label, System.Action onClick, Sprite icon = null, string key = null, bool danger = false)
        {
            return new UiMenuItem { Label = label, OnClick = onClick, Icon = icon, Key = key, Danger = danger };
        }

        public static UiMenuItem Title(string label) => new UiMenuItem { Label = label, Header = true };
    }

    /// <summary>
    /// Context menus: at the cursor (flipped to stay inside), or dropping from a button; an icon or mark column, key hints,
    /// one submenu level. A transparent catcher behind closes it on any click outside; Esc is the owner's.
    /// Coordinates are those of its space (x right, y down from the top-left): a <see cref="UiStage"/> or the layer itself.
    /// </summary>
    internal sealed class UiMenu : MonoBehaviour
    {
        private const float ItemHeight = 22f;
        private const float HeaderHeight = 20f;
        private const float SeparatorHeight = 7f;
        private const float Pad = 3f;
        private const float TextX = 25f;
        private const float ConfirmSeconds = 0.8f;
        private RectTransform space;
        private bool staged;
        private readonly List<RectTransform> panels = new List<RectTransform>();
        private System.Action onClosed;
        private int openSerial;

        /// <summary>Items of the top panel, for tests.</summary>
        public readonly List<UiMenuItem> Items = new List<UiMenuItem>();

        public bool IsOpen => panels.Count > 0;

        /// <param name="staged">The menu lives in its own <see cref="UiStage"/> (a window drawn on a stage); else in the
        /// coordinates of <paramref name="parent"/>.</param>
        public static UiMenu Create(RectTransform parent, bool staged)
        {
            RectTransform rt = UiKit.Fill(parent, "Menu");
            UiKit.Image(rt, Color.clear, null, true);
            UiMenu menu = rt.gameObject.AddComponent<UiMenu>();
            rt.gameObject.AddComponent<UiPointer>().Down = e => menu.Close();
            menu.staged = staged;
            menu.space = staged ? UiStage.Create(rt, "Stage") : rt;
            rt.gameObject.SetActive(false);
            return menu;
        }

        public void Refit()
        {
            if (staged)
            {
                UiStage.Fit(space);
            }
        }

        /// <summary>A screen point in the menu's coordinates.</summary>
        public Vector2 Point(Vector2 screen, Camera cam) => UiStage.FromScreen(space, screen, cam);

        /// <summary>Opens with its top-left at <paramref name="point"/>, flipped at the edges.</summary>
        public void ShowAt(Vector2 point, List<UiMenuItem> items, System.Action closed = null)
        {
            Open(closed);
            PlaceAt(BuildPanel(items), point.x, point.y, true);
        }

        /// <summary>Drops from a button, right-aligned to it (or left-aligned); above it when there is no room below.</summary>
        public void ShowBelow(RectTransform anchor, List<UiMenuItem> items, System.Action closed = null, bool alignLeft = false)
        {
            Open(closed);
            RectTransform panel = BuildPanel(items);
            Rect r = UiStage.RectOf(space, anchor);
            Vector2 size = panel.sizeDelta;
            float y = r.yMax + 2f;
            if (y + size.y > Height - 4f)
            {
                y = r.yMin - size.y - 2f;
            }
            PlaceAt(panel, alignLeft ? r.xMin : r.xMax - size.x, y, false);
        }

        /// <summary>Opens a submenu beside a row of the top panel (one level).</summary>
        public void OpenSubmenu(RectTransform besideRow, List<UiMenuItem> items)
        {
            while (panels.Count > 1)
            {
                UiKit.Destroy(panels[panels.Count - 1]);
                panels.RemoveAt(panels.Count - 1);
            }
            RectTransform panel = BuildPanel(items);
            Rect r = UiStage.RectOf(space, besideRow);
            PlaceAt(panel, r.xMax - 2f, r.yMin, true);
        }

        /// <summary>The top panel's clickable row of this index (anchors a submenu).</summary>
        public RectTransform LastRow(int index)
        {
            if (panels.Count == 0)
            {
                return null;
            }
            Transform inner = panels[0].Find("Inner");
            int found = -1;
            for (int i = 0; inner != null && i < inner.childCount; i++)
            {
                if (inner.GetChild(i).name == "Item" && ++found == index)
                {
                    return inner.GetChild(i) as RectTransform;
                }
            }
            return null;
        }

        /// <summary>Runs the top panel's item with this label (tests).</summary>
        public bool Choose(string label)
        {
            UiMenuItem item = Items.Find(i => i.Label == label && !i.Header);
            if (item == null || item.Disabled)
            {
                return false;
            }
            Choose(item, null);
            return true;
        }

        public void Close()
        {
            if (panels.Count == 0 && !gameObject.activeSelf)
            {
                return;
            }
            foreach (RectTransform panel in panels)
            {
                UiKit.Destroy(panel);
            }
            panels.Clear();
            Items.Clear();
            gameObject.SetActive(false);
            System.Action closed = onClosed;
            onClosed = null;
            closed?.Invoke();
            KScreenManager.Instance?.RefreshStack();
        }

        private float Width => space.rect.width;

        private float Height => space.rect.height;

        private void Open(System.Action closed)
        {
            Close();
            openSerial++;
            onClosed = closed;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            KScreenManager.Instance?.RefreshStack();
        }

        private void PlaceAt(RectTransform panel, float x, float y, bool flip)
        {
            Vector2 size = panel.sizeDelta;
            if (flip)
            {
                if (x + size.x > Width - 4f)
                {
                    x -= size.x;
                }
                if (y + size.y > Height - 4f)
                {
                    y -= size.y;
                }
            }
            x = Mathf.Max(4f, Mathf.Min(Width - 4f - size.x, x));
            y = Mathf.Max(4f, Mathf.Min(Height - 4f - size.y, y));
            UiKit.Place(panel, x, y, size.x, size.y);
        }

        private RectTransform BuildPanel(List<UiMenuItem> items)
        {
            if (panels.Count == 0)
            {
                Items.Clear();
                Items.AddRange(items);
            }
            RectTransform panel = UiKit.Rect(space, "MenuPanel");
            UiKit.Panel(panel, UiPalette.Border, true);
            RectTransform inner = UiKit.Fill(panel, "Inner", 1f, 1f, 1f, 1f);
            UiKit.Panel(inner, UiPalette.MenuBack, true);
            float maxLabel = 0f;
            float maxKey = 0f;
            foreach (UiMenuItem item in items)
            {
                if (item.Label == null || item.Header)
                {
                    continue;
                }
                maxLabel = Mathf.Max(maxLabel, UiText.Width(item.Label, LabelStyle(item)));
                if (!string.IsNullOrEmpty(item.Key) || item.Submenu)
                {
                    maxKey = Mathf.Max(maxKey, UiText.Width(KeyText(item), KeyStyle));
                }
            }
            float width = Mathf.Max(140f, TextX + maxLabel + (maxKey > 0f ? 14f + maxKey : 0f) + 12f);
            float rowW = width - 2f * Pad - 2f;
            float y = Pad;
            foreach (UiMenuItem item in items)
            {
                if (item.Label == null)
                {
                    UiKit.Rule(inner, "Separator", 2f, y + 3f, width - 6f, 1f, UiPalette.Separator);
                    y += SeparatorHeight;
                    continue;
                }
                if (item.Header)
                {
                    LocText head = UiKit.Text(inner, "Header", item.Label.ToUpperInvariant(), UiText.Body(10, UiPalette.Caption, true));
                    UiKit.Place(head.rectTransform, 10f, y, width - 20f, HeaderHeight);
                    y += HeaderHeight;
                    continue;
                }
                RectTransform row = UiKit.Rect(inner, "Item");
                UiKit.Place(row, Pad, y, rowW, ItemHeight);
                UiButton button = row.gameObject.AddComponent<UiButton>();
                button.Background = UiKit.Panel(row, Color.clear, true);
                button.Kind = UiButtonKind.Flat;
                UiMenuItem captured = item;
                button.OnClick = () => Choose(captured, row);
                Mark(row, item);
                LocText label = UiKit.Text(row, "Label", item.Label, LabelStyle(item));
                UiKit.Place(label.rectTransform, TextX - Pad, 0f, maxLabel + 2f, ItemHeight);
                button.Label = label;
                if (!string.IsNullOrEmpty(item.Key) || item.Submenu)
                {
                    LocText key = UiKit.Text(row, "Key", KeyText(item), KeyStyle, TextAlignmentOptions.Right);
                    UiKit.Place(key.rectTransform, rowW - 8f - maxKey, 0f, maxKey, ItemHeight);
                }
                button.Disabled = item.Disabled;
                UiKit.Tip(row.gameObject, item.Tooltip);
                y += ItemHeight;
            }
            panel.sizeDelta = new Vector2(width, y + Pad + 2f);
            panels.Add(panel);
            return panel;
        }

        private static TextStyleSetting LabelStyle(UiMenuItem item) => UiText.Body(12, item.Danger ? UiPalette.DangerText : UiPalette.Text);

        private static TextStyleSetting KeyStyle => UiText.Body(11, UiPalette.Faint);

        private static string KeyText(UiMenuItem item) => item.Submenu ? "›" : item.Key;

        /// <summary>The row's left column: its icon, a check mark or a radio dot.</summary>
        private static void Mark(RectTransform row, UiMenuItem item)
        {
            const float size = 12f;
            float top = (ItemHeight - size) / 2f;
            if (item.Icon != null)
            {
                UiKit.Icon(row, "Icon", item.Icon, UiPalette.Soft, 7f, top, size);
            }
            else if (item.Checked == true)
            {
                UiKit.Icon(row, "Check", UiGlyphs.Check, UiPalette.PinkActive, 7f, top, size);
            }
            else if (item.Radio.HasValue)
            {
                RectTransform dot = UiKit.Rect(row, "Radio");
                UiKit.Place(dot, 7.5f, (ItemHeight - 11f) / 2f, 11f, 11f);
                UiKit.Image(dot, UiPalette.Dim, UiGlyphs.Ring);
                if (item.Radio.Value)
                {
                    RectTransform fill = UiKit.Rect(dot, "On");
                    UiKit.Place(fill, 3f, 3f, 5f, 5f);
                    UiKit.Image(fill, UiPalette.Fill, UiGlyphs.Dot);
                }
            }
        }

        private void Choose(UiMenuItem item, RectTransform row)
        {
            try
            {
                if (item.Submenu)
                {
                    item.OnClick?.Invoke();
                    return;
                }
                if (item.Confirm != null)
                {
                    if (item.Confirm() && row != null && gameObject.activeSelf)
                    {
                        ShowConfirmed(row, item.ConfirmLabel ?? item.Label);
                    }
                    else
                    {
                        Close();
                    }
                    return;
                }
                Close();
                item.OnClick?.Invoke();
            }
            catch (Exception e)
            {
                Log.WarnOnce("Ui.Menu", e);
            }
        }

        /// <summary>The chosen row turns into "✓ Copied" for a moment, then the menu closes (unless it closed or was
        /// replaced meanwhile). Same row, same size: nothing else moves.</summary>
        private void ShowConfirmed(RectTransform row, string label)
        {
            if (row.TryGetComponent(out UiButton button))
            {
                button.OnClick = null;
            }
            for (int i = row.childCount - 1; i >= 0; i--)
            {
                Transform child = row.GetChild(i);
                if (child.name == "Icon" || child.name == "Check" || child.name == "Radio" || child.name == "Key")
                {
                    child.gameObject.SetActive(false);
                }
                else if (child.name == "Label" && child.TryGetComponent(out LocText text))
                {
                    UiKit.SetText(text, label);
                    text.color = UiPalette.Ok;
                }
            }
            UiKit.Icon(row, "Confirmed", UiGlyphs.Check, UiPalette.Ok, 7f, (ItemHeight - 12f) / 2f, 12f);
            StartCoroutine(CloseSoon(openSerial));
        }

        private IEnumerator CloseSoon(int serial)
        {
            float until = Time.unscaledTime + ConfirmSeconds;
            while (Time.unscaledTime < until)
            {
                yield return null;
            }
            if (serial == openSerial)
            {
                Close();
            }
        }
    }
}
