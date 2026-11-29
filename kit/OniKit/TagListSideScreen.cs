using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OniKit
{
    /// <summary>
    /// A Config-tab side screen with one checkbox row per tag, built on a copy of the game's FlatTagFilterSideScreen
    /// prefab (the row list of the Missile Launcher and oxidizer tanks), so rows, icons and checkboxes are the game's
    /// own. One instance serves as both the prefab and the instance of its SideScreenRef.
    /// </summary>
    internal abstract class TagListSideScreen : SideScreenContent
    {
        // Names in the Config tab body (DetailsScreen prefab, U60): the "no configuration" screen and its text block.
        private const string NoConfigReference = "NoConfigMessage";
        private const string NoConfigBlockName = "Container";
        private const float BlockSpacing = 4f;

        private GameObject rowPrefab;
        private LocText headerText;
        private LocText fallbackHeader;

        protected GameObject listContainer;
        protected GameObject emptyContainer;
        protected LocText emptyLabel;

        /// <summary>The rows made so far, by tag, in list order.</summary>
        protected readonly List<KeyValuePair<Tag, GameObject>> rows = new List<KeyValuePair<Tag, GameObject>>();

        /// <summary>
        /// Adds a <typeparamref name="T"/> screen to the details panel; call from a postfix on DetailsScreen.OnPrefabInit.
        /// Returns null, after a warning saying <paramref name="loses"/>, when the game's screen has changed shape.
        /// With <paramref name="explanation"/> the header is a text block above the list (<see cref="BuildHeader"/>);
        /// without, the copy keeps its own one-line title bar, for a list placed below another screen of the tab.
        /// </summary>
        protected static T Clone<T>(DetailsScreen details, string owner, string loses, bool explanation = true) where T : TagListSideScreen
        {
            List<DetailsScreen.SideScreenRef> refs = details.sideScreens;
            if (refs == null)
            {
                return null;
            }
            FlatTagFilterSideScreen template = null;
            foreach (DetailsScreen.SideScreenRef entry in refs)
            {
                if (entry != null && entry.screenPrefab != null && entry.screenPrefab.GetType() == typeof(FlatTagFilterSideScreen))
                {
                    template = (FlatTagFilterSideScreen)entry.screenPrefab;
                    break;
                }
            }
            DetailsScreen.SidescreenTab tab = details.GetTabOfType(DetailsScreen.SidescreenTabTypes.Config);
            if (template == null || tab == null || tab.bodyInstance == null)
            {
                Log.Warn(owner + ": the game's tag filter side screen was not found; " + loses + ".");
                return null;
            }

            // Clone under an inactive parent so the vanilla script never wakes up, swap it for ours, then
            // move the clone into the Config tab, inactive until the details panel shows it.
            GameObject holder = new GameObject("OniKitCloneHolder");
            holder.SetActive(false);
            GameObject clone = Object.Instantiate(template.gameObject, holder.transform, false);
            clone.name = typeof(T).Name;
            FlatTagFilterSideScreen old = clone.GetComponent<FlatTagFilterSideScreen>();
            T screen = clone.AddComponent<T>();
            screen.rowPrefab = old.rowPrefab;
            screen.listContainer = old.listContainer;
            screen.emptyContainer = old.noDiscoveredTagsContainer;
            screen.emptyLabel = old.noDiscoveredTagsLabel;
            screen.ContentContainer = old.ContentContainer;
            LocText headerLabel = old.headerLabel;
            Object.DestroyImmediate(old);
            clone.SetActive(false);
            if (explanation)
            {
                screen.BuildHeader(tab, headerLabel, owner);
            }
            else
            {
                screen.fallbackHeader = headerLabel;
            }
            clone.transform.SetParent(tab.bodyInstance.transform, false);
            Object.Destroy(holder);

            if (screen.rowPrefab == null || screen.listContainer == null)
            {
                Log.Warn(owner + ": the tag filter side screen has changed shape; " + loses + ".");
                Object.Destroy(clone);
                return null;
            }
            refs.Add(new DetailsScreen.SideScreenRef
            {
                name = typeof(T).Name,
                screenPrefab = screen,
                screenInstance = screen,
                offset = Vector2.zero,
                tab = DetailsScreen.SidescreenTabTypes.Config,
            });
            return screen;
        }

        /// <summary>
        /// The copied prefab starts with its own maroon header bar (TitleBox: a fixed 24 px box whose label is
        /// stretched over it and centred, so it holds one line only). The Config tab already draws the screen's
        /// title (GetTitle) in its own bar just above, so the copy's bar is hidden and the header text goes in a
        /// copy of the tab's "no configuration" text block: the game's white panel with dark body text, which
        /// wraps and takes its own height in the screen's vertical layout.
        /// </summary>
        private void BuildHeader(DetailsScreen.SidescreenTab tab, LocText headerLabel, string owner)
        {
            GameObject root = gameObject;
            GameObject titleBox = headerLabel != null && headerLabel.transform.parent != null
                && headerLabel.transform.parent.gameObject != root ? headerLabel.transform.parent.gameObject : null;

            HierarchyReferences bodyRefs = tab.bodyInstance.GetComponent<HierarchyReferences>();
            Component noConfig = bodyRefs != null && bodyRefs.HasReference(NoConfigReference) ? bodyRefs.GetReference(NoConfigReference) : null;
            Transform template = noConfig != null ? noConfig.transform.Find(NoConfigBlockName) : null;
            if (template == null || template.GetComponentInChildren<LocText>(true) == null || ContentContainer == null)
            {
                // Without the game's text block, the copy's bar stays and shows the short header.
                Log.Warn(owner + ": the side screen text block was not found; the list shows a short header instead.");
                fallbackHeader = headerLabel;
                return;
            }

            // The root is inactive here, so the copy's LocText wakes up later, after its key is cleared.
            GameObject block = Object.Instantiate(template.gameObject, root.transform, false);
            block.name = "Explanation";
            block.SetActive(true);
            block.transform.SetSiblingIndex(ContentContainer.transform.GetSiblingIndex());
            // Full width whatever the text's natural width; height comes from the block's own layout group.
            block.AddOrGet<LayoutElement>().flexibleWidth = 1f;
            headerText = block.GetComponentInChildren<LocText>(true);

            if (titleBox != null)
            {
                titleBox.SetActive(false);
            }
            // A small gap between the text block and the list, as the game's own text screen has.
            VerticalLayoutGroup layout = root.GetComponent<VerticalLayoutGroup>();
            if (layout != null)
            {
                layout.spacing = BlockSpacing;
            }
        }

        /// <summary>Shows <paramref name="full"/> in the text block, or <paramref name="brief"/> (one line) when the block could not be made.</summary>
        protected void SetHeader(string full, string brief)
        {
            SetFixedText(headerText != null ? headerText : fallbackHeader, headerText != null ? full : brief);
        }

        /// <summary>Makes the row for <paramref name="tag"/> with its icon; a click calls <see cref="OnRowClicked"/>.</summary>
        protected HierarchyReferences AddRow(Tag tag, bool forceActive)
        {
            var sprite = Def.GetUISprite(tag);
            return AddRow(tag, forceActive, sprite.first, sprite.second);
        }

        /// <summary>Makes the row for <paramref name="tag"/> with the icon given; a click calls <see cref="OnRowClicked"/>.</summary>
        protected HierarchyReferences AddRow(Tag tag, bool forceActive, Sprite sprite, Color color)
        {
            GameObject row = Util.KInstantiateUI(rowPrefab, listContainer, forceActive);
            row.name = tag.Name;
            HierarchyReferences refs = row.GetComponent<HierarchyReferences>();
            Image icon = refs.GetReference<Image>("Icon");
            icon.sprite = sprite;
            icon.color = color;
            refs.GetReference<MultiToggle>("Toggle").onClick = () => OnRowClicked(tag);
            rows.Add(new KeyValuePair<Tag, GameObject>(tag, row));
            return refs;
        }

        protected void ClearRows()
        {
            foreach (KeyValuePair<Tag, GameObject> row in rows)
            {
                Util.KDestroyGameObject(row.Value);
            }
            rows.Clear();
        }

        protected abstract void OnRowClicked(Tag tag);

        /// <summary>
        /// Sets a label's text and clears its string key: rows may be made before they wake up, and a
        /// LocText's Awake replaces the text with its key's string.
        /// </summary>
        protected static void SetFixedText(LocText label, string text)
        {
            if (label != null)
            {
                label.key = "";
                label.SetText(text);
            }
        }
    }
}
