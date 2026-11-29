using PeterHan.PLib.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniKit
{
    /// <summary>
    /// A numbered badge in the game's pink accent (PLib's inactive pink button colour) on a corner of a UI element:
    /// the position of an entry in the Research and Skill queues.
    /// </summary>
    internal static class QueueBadge
    {
        /// <summary>
        /// Shows the badge called <paramref name="name"/> on <paramref name="parent"/> with <paramref name="number"/>,
        /// creating it on first use, or hides it when number is 0. Returns the badge while it is shown, else null.
        /// </summary>
        public static RectTransform Set(Transform parent, string name, int number, Vector2 anchor, Vector2 pivot,
            float size, float fontSize)
        {
            Transform badge = parent.Find(name);
            if (number <= 0)
            {
                if (badge != null)
                {
                    badge.gameObject.SetActive(false);
                }
                return null;
            }
            if (badge == null)
            {
                badge = Create(parent, name, anchor, pivot, size, fontSize);
            }
            badge.gameObject.SetActive(true);
            badge.SetAsLastSibling();
            LocText label = badge.GetComponentInChildren<LocText>();
            if (label != null)
            {
                label.SetText(number.ToString());
            }
            return (RectTransform)badge;
        }

        private static Transform Create(Transform parent, string name, Vector2 anchor, Vector2 pivot, float size, float fontSize)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(size, size);
            // Placed by its anchors even if the parent has a layout group.
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            Image background = go.AddComponent<Image>();
            background.sprite = PUITuning.Images.ButtonBorder;
            background.type = Image.Type.Sliced;
            background.color = PUITuning.Colors.ButtonPinkStyle.inactiveColor;
            // Hover and clicks go to the element underneath, which owns the tooltip.
            background.raycastTarget = false;

            GameObject textObject = new GameObject("Text", typeof(RectTransform));
            textObject.layer = go.layer;
            RectTransform textRect = (RectTransform)textObject.transform;
            textRect.SetParent(rect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            LocText label = PUIElements.AddLocText(textObject, PUITuning.Fonts.UILightStyle);
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = fontSize;
            label.raycastTarget = false;
            return rect;
        }
    }
}
