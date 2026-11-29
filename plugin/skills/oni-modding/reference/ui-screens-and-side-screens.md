# UI: screens, details panel, side screens, status items, notifications

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; the test mod sections (side-screen reuse, tools, resource panels, skills screen, tutorial warnings) added the same day from code; notification tooltip grouping added after the test mod review fixes (code read). 2026-11-18: overlays, range display, resource panels, skills screen, threshold sensors and draw depth moved to ui-hud-overlays-and-game-screens.md; side-screen panel layout and titles (prefab dump), widget and notification traps seen in game, and user-menu icon names added; the test mod features built on this file ran in game on U60-763612. 2026-11-18 evening: confirm dialog without Cancel, the Blueprint tab, inactive filter rows (the test mod's BatchStyles and batch 7, measured). 2026-11-19: notification grouping, click, expiry and sound, renaming from the title bar (the test mod's PipPlantNotice and RenameAsteroids, code read, batches 11b-12 in game). Confidence: high (class shapes and call paths), medium-high (custom side screens: built from verified internals and PLib source; the test mod's ran in game).
Read this when: you add a side screen, a status item, a notification, a dialog, a user-menu button or text to the details panel, or you need to know why UI costs frame time. For the HUD, overlays, resource panels, skills screen, Duplicant cards and the new-game screen: ui-hud-overlays-and-game-screens.md.
Related: ui-hud-overlays-and-game-screens.md, strings-and-localisation.md (all UI text, LocText keys), entity-model.md (KMonoBehaviour, events/GameHashes), state-machines.md (status items on states), buildings-placement-and-build-menu.md (plan screen / build menu, `ModUtil.AddBuildingToPlanScreen`, icons), community-libraries.md (PLib UI and Options), performance-and-threading.md, save-load-and-serialization.md.

## Summary

- All UI is uGUI + TextMeshPro on Unity's main thread. Screens derive from `KScreen` (FP); `Activate()` pushes onto `KScreenManager`'s stack, `Deactivate()` pops **and destroys the GameObject** [code: FP/KScreen.cs].
- Easiest custom side screen: implement a vanilla interface on your component and the vanilla screen appears: `ISingleSliderControl`, `IIntSliderControl`, `IDualSliderControl`, `ICheckboxControl`, `IUserControlledCapacity`, `IThresholdSwitch` (component or SMI) [code: AC/*SideScreen.cs IsValidForTarget].
- Custom side screen: subclass `SideScreenContent`, add a `DetailsScreen.SideScreenRef` to the private `DetailsScreen.sideScreens` list in a postfix on `DetailsScreen.OnPrefabInit` (PLib: `PUIUtils.AddSideScreenContent<T>()`). `IsValidForTarget` is called on the **prefab** object, not on the instance [code: AC/DetailsScreen.cs Refresh].
- Status item: create once (`new StatusItem(id, "BUILDING", icon, IconType, NotificationType, allowMultiples, OverlayModes.None.ID)`), after its strings exist; show with `KSelectable.AddStatusItem` / `SetStatusItem(category, ...)` / `ToggleStatusItem`; remove with the returned `Guid` or the item [code: AC/StatusItem.cs, AC/KSelectable.cs].
- Notification: `gameObject.AddOrGet<Notifier>().Add(new Notification(title, NotificationType.Bad, tooltipFunc))`; or call `statusItem.AddNotification()` so the status item raises one while shown [code: AC/Notifier.cs, AC/StatusItemGroup.cs]. Notifications are not saved (`Notifier` is `[SkipSaveFileSerialization]`).
- Modal dialog: `GameScreenManager.Instance.StartScreen(ScreenPrefabs.Instance.ConfirmDialogScreen.gameObject, GameScreenManager.Instance.ssOverlayCanvas.gameObject)` then `PopupConfirmDialog(text, onConfirm, onCancel, ...)`. `KModalScreen` pauses the game while shown (`pause = true` default) [code: AC/SaveLoader.cs Save (same idiom), AC/KModalScreen.cs]. With `on_cancel: null` the dialog has **no Cancel button** (`cancelButton.SetActive(on_cancel != null)`); pass an empty action to offer one [code: AC/ConfirmDialogScreen.cs:91; measured: test batch 7].
- Details panel tabs for skins: the Blueprint tab (`SidescreenTabTypes.Blueprints`, body `CosmeticsPanel`) shows for any `BuildingFacade` or `MinionIdentity` target; its height is `min(454, panel height + 128 (+36 with the search bar))` (`DetailsScreen.RefreshSideScreenTabs`) [reported: BatchStyles findings]. Skins and U60's Copy Blueprint drag tool: buildings-placement-and-build-menu.md "Building skins".
- User-menu buttons (the round buttons on the details panel): subscribe to `GameHashes.RefreshUserMenu` (493375141) and call `Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo(icon, text, onClick, tooltipText: tip), sortOrder)` [code: AC/AutoDisinfectable.cs OnRefreshUserMenu, AC/UserMenu.cs].
- Cost: the selected object's details tab refreshes **every frame** (`DetailScreenTab.Update` -> `Refresh`), paused or not. On U60 the storage rows are written with `LocText.SetContent(ReadOnlySpan<char>)` -> `TMP_Text.SetCharArray`, which has **no equality check**: every label re-meshes and dirties layout every frame even when its text is unchanged (the old `text` setter returned early on equal strings). Set texts only when they change [code: AC/DetailScreenTab.cs, AC/LocText.cs SetContent; TMP behaviour from reports/u60-panels.md §1, not in the decompile] [measured: reports/test10-panels-jet.md, U60].
- Hidden side screens stay alive; if your side screen implements `IRenderEveryTick`/`ISim*`, it keeps running after the panel closes. Guard with `isActiveAndEnabled` [code comment: src/PerfMod/Features/Fixes/SideScreenSleepFeature.cs, for TimerSideScreen and LogicBitSelectorSideScreen]. To skip the game's own hidden screens exactly, test `gameObject.activeInHierarchy` instead (`isActiveAndEnabled` also skips a disabled component whose screen is still drawn) and run one catch-up update from an `OnEnable` on every path that shows the screen (catching up only after `SetTarget` let a tab switch show one stale frame). Their `RenderEveryTick` runs from `StateMachineUpdater` in `Game.LateUpdate` [read: 763796 decompile, the retired project's Moono `fast-side-screens` port, 2026-11-21].

## Screen framework

| Type | File | Key members |
|---|---|---|
| `KScreen : KMonoBehaviour, IInputHandler, IPointer*Handler, I*DragHandler` | `FP/KScreen.cs` | `Activate()`, `Deactivate()` (destroys), `Show(bool)` (SetActive + `OnShow`), virtual `OnActivate/OnDeactivate/OnShow/OnKeyDown/OnKeyUp/ScreenUpdate/GetSortKey/IsModal`, `activateOnSpawn`, `ConsumeMouseScroll`, `isEditing` (text entry: consumes all keys) |
| Sort keys | `FP/KScreen.cs` consts | `MODAL_SCREEN_SORT_KEY 100`, `EDITING_SCREEN_SORT_KEY 50`, `LOCKER_SORT_KEY 40`, `PAUSE_MENU_SORT_KEY 30`, `FULLSCREEN_SCREEN_SORT_KEY 20`, default 0 |
| `KScreenManager` | `FP/KScreenManager.cs` | `Instance`, screen stack sorted by `GetSortKey()`; key events go top-down to active screens until consumed; `StartScreen(prefab, parent)` = `AddChild` + `Activate`; `InstantiateScreen` (no activate); static `AddChild(parent, prefab)` |
| `GameScreenManager` | `FP/GameScreenManager.cs` | `Instance`; canvases `ssOverlayCanvas`, `ssHoverTextCanvas`, `ssCameraCanvas`, `worldSpaceCanvas`, `screenshotModeCanvas`; `StartScreen(prefab, parent=null, UIRenderTarget)` |
| `KModalScreen : KScreen` | `AC/KModalScreen.cs` | Adds a 160-alpha black raycast background, sort key 100, `activateOnSpawn = true`, pauses via `SpeedControlScreen.Instance.Pause/Unpause` when `pause`; Escape (or right click if `canBackoutWithRightClick`) calls `Deactivate()`; consumes all keys |
| `ScreenPrefabs` | `AC/ScreenPrefabs.cs` | `Instance`; prefab references to reuse: `ConfirmDialogScreen`, `CustomizableDialogScreen`, `InfoDialogScreen`, `SpriteListDialogScreen`, `FileNameDialog`, `TagFilterScreen`, `ResearchScreen`, `LoadScreen`, `OptionsScreen`, `modsMenu`, `CollapsableContentPanel`, `DescriptionLabel`, `ControlsScreen`, `ToolTipScreen`, ... |
| `ManagementMenu : KIconToggleMenu` | `AC/ManagementMenu.cs` | Top-right full-screen menus: `OpenResearch`, `OpenSkills`, `OpenVitals`, `OpenConsumables`, `OpenPriorities`, `OpenSchedule`, `OpenStarmap`/`OpenClusterMap`, `ToggleCodex`, `OpenCodexToEntry(id)`, `CloseAll`, `IsFullscreenUIActive()` |
| `PauseScreen` | `AC/PauseScreen.cs` | Pause menu; buttons built from a `ButtonInfo[]` in `OnPrefabInit` (adding a button: not investigated) |
| `Util.KInstantiateUI` | `FP/Util.cs` | `KInstantiateUI(GameObject original, GameObject parent = null, bool force_active = false)` and generic `<T>`; use for UI clones |

Front end vs in game: in the main menu there is no `GameScreenManager`; the game parents dialogs to `FrontEndManager.Instance.gameObject` there [code: AC/LoadScreen.cs DoLoad].

- `ShowOptimizedKScreen : KScreen` (FP) hides by `CanvasGroup.alpha = 0` (plus `interactable`, `blocksRaycasts`, its `GraphicRaycaster`) instead of deactivating; its `IsScreenActive()` is `canvasGroup.alpha > 0`. `AllResourcesScreen` is one; test `IsScreenActive()`, not `activeSelf` (PITFALLS.md #101) [code: FP/ShowOptimizedKScreen.cs].
- `ConsumeMouseScroll` works only through `KScreen.OnKeyDown` (it consumes ZoomIn/ZoomOut while `mouseOver`), so the screen must be pushed with `Activate()`; `KScreenManager` skips pushed screens that are not `isActiveAndEnabled`. A plain `KScreen` component with `ConsumeMouseScroll = true`, activated on a panel frame, is enough to stop wheel zoom over that panel. `TreeFilterableSideScreen.OnKeyDown` overrides it without calling base [code: FP/KScreen.cs, FP/KScreenManager.cs; used by the test mod (FilterableCompost, SweepByType), which ran in game 2026-11-18].

## Details panel (DetailsScreen) and side screens

`DetailsScreen : KTabMenu` (`AC/DetailsScreen.cs`), singleton `DetailsScreen.Instance`. On selection (`OnSelectObject` -> `Refresh(GameObject)`):
1. Updates title and the main tabs (`DetailTabHeader.RefreshTabDisplayForTarget`). Main tabs are `TargetPanel`/`DetailScreenTab` subclasses: `SimpleInfoScreen` (Status), `AdditionalDetailsPanel`, etc. [code: AC/DetailsScreen.cs, AC/TargetPanel.cs, AC/DetailScreenTab.cs].
2. For each `SideScreenRef` in `sideScreens` (fields `name`, `screenPrefab : SideScreenContent`, `offset` (unused), `tab : SidescreenTabTypes`, `screenInstance`): if `screenPrefab.IsValidForTarget(target)` is false the instance (if any) is deactivated; otherwise the instance is created on first use with `Util.KInstantiateUI<SideScreenContent>(prefab, tab.bodyInstance)`, then `SetTarget(target)` and `Show()` [code: AC/DetailsScreen.cs Refresh].
3. Valid screens are sorted by `GetSideScreenSortOrder()` **descending** (higher = higher up) and re-parented in that order.
4. Side screen tabs `SidescreenTabTypes { Config, Errands, Material, Blueprints }`; `GetTabOfType(type)` (public) returns the `SidescreenTab` whose `bodyInstance` hosts the screens. A tab with no valid screen shows its "no config" message.

`SideScreenContent : KScreen` (`AC/SideScreenContent.cs`): `abstract bool IsValidForTarget(GameObject)`, `virtual SetTarget(GameObject)`, `virtual ClearTarget()`, `virtual int GetSideScreenSortOrder()` (0), `virtual string GetTitle()` (= `Strings.Get(titleKey)`), fields `titleKey` (protected, serialized), `ContentContainer`, `CheckShouldShowTopTitle`.

Secondary side screen (the flyout to the left, e.g. filters): `DetailsScreen.Instance.SetSecondarySideScreen(KScreen prefab, string title)` / `ClearSecondarySideScreen()` [code: AC/DetailsScreen.cs].

More `DetailsScreen` facts [code: AC/DetailsScreen.cs]:
- `OnPrefabInit` runs `InitiateSidescreenTabs()` before returning, so the tabs' `bodyInstance`s exist in a postfix (what the custom side-screen recipe below relies on).
- `Refresh` calls `SetTarget` **before** `Show()`, so a new side screen fills its widgets before they wake; a cloned `LocText` with a non-empty `key` then overwrites the text in `Awake`. Clear `LocText.key` on widgets you retext.
- `DetailsScreen.Instance.Refresh(go)` re-runs `SetTarget` on every valid side screen; call it to resync a side screen after changing its target from elsewhere (as `OperationalControlledSwitch.RefreshSideScreen` does).

### Interfaces that drive vanilla side screens

| Interface (`AC/<name>.cs`) | Vanilla screen | Shown when |
|---|---|---|
| `ISingleSliderControl : ISliderControl` | `SingleSliderSideScreen` | component or SMI implements it, `GetSliderMin(0) != GetSliderMax(0)`, and the prefab is not one of the fuel generators / dead reactor |
| `IIntSliderControl : ISliderControl` | `IntSliderSideScreen` | component or SMI |
| `IDualSliderControl : ISliderControl` | `DualSliderSideScreen` | component |
| `IMultiSliderControl` | `MultiSliderSideScreen` | `SidescreenEnabled()` true |
| `ICheckboxControl` | `SingleCheckboxSideScreen` | component or SMI |
| `IUserControlledCapacity` | `CapacityControlSideScreen` | component or SMI, `ControlEnabled()` true |
| `IThresholdSwitch` | `ThresholdSwitchSideScreen` | component |
| `IPlayerControlledToggle` | `PlayerControlledToggleSideScreen` | component; hidden for an `OperationalControlledSwitch` (Power Shutoff) whose logic port is wired |
| `FlatTagFilterable` (component, not an interface) | `FlatTagFilterSideScreen` | component (see "Reusing vanilla side-screen prefabs") |

`ISliderControl` members: `SliderTitleKey`, `SliderUnits`, `SliderDecimalPlaces(int)`, `GetSliderMin/Max/Value(int)`, `SetSliderValue(float, int)`, `GetSliderTooltipKey(int)`, `GetSliderTooltip(int)`. `ICheckboxControl`: `CheckboxTitleKey`, `CheckboxLabel`, `CheckboxTooltip`, `GetCheckboxValue()`, `SetCheckboxValue(bool)`. `IUserControlledCapacity`: `UserMaxCapacity {get;set;}`, `AmountStored`, `MinCapacity`, `MaxCapacity`, `WholeValues`, `CapacityUnits` (LocString), and `ControlEnabled()` which is a **default interface method** returning true; a mod built for net48 should implement it explicitly [inferred: DIM support depends on the compiler target]. `IThresholdSwitch` has 18 members (threshold, ranges, layout type, formatting); copy a vanilla implementer such as a sensor [code: AC/IThresholdSwitch.cs].

`*TitleKey` members are string-table keys (passed to `Strings.Get`), not display text.

`IPlayerControlledToggle` members: `SideScreenTitleKey`, `ToggleRequested {get;set;}`, `ToggledByPlayer()`, `ToggledOn()`, `GetSelectable()`. The screen flips the switch at once while the game runs; while paused it sets `ToggleRequested` and a Main-category "toggle pending" status item, and the building applies the request in its own `Sim33ms` and clears the item with `SetStatusItem(StatusItemCategories.Main, null)`. Power Switch, Signal Switch and Power Shutoff use it (power-and-automation.md "Switches") [code: AC/IPlayerControlledToggle.cs, AC/PlayerControlledToggleSideScreen.cs].

```csharp
public class MyRate : KMonoBehaviour, ISingleSliderControl {
    [Serialize] public float rate = 1f;
    public string SliderTitleKey => "STRINGS.UI.UISIDESCREENS.MYMOD.RATE_TITLE";   // add with Strings.Add
    public string SliderUnits => " kg/s";
    public int SliderDecimalPlaces(int i) => 1;
    public float GetSliderMin(int i) => 0f;
    public float GetSliderMax(int i) => 10f;
    public float GetSliderValue(int i) => rate;
    public void SetSliderValue(float v, int i) => rate = v;
    public string GetSliderTooltipKey(int i) => "STRINGS.UI.UISIDESCREENS.MYMOD.RATE_TOOLTIP";
    public string GetSliderTooltip(int i) => Strings.Get(GetSliderTooltipKey(i));
}
```

### Recipe: a custom side screen

```csharp
[HarmonyPatch(typeof(DetailsScreen), "OnPrefabInit")]
static class DetailsScreen_OnPrefabInit_Patch {
    static void Postfix() => PeterHan.PLib.UI.PUIUtils.AddSideScreenContent<MySideScreen>();
}

public class MySideScreen : SideScreenContent {
    private MyComp target;
    protected override void OnPrefabInit() { base.OnPrefabInit(); titleKey = "STRINGS.UI.UISIDESCREENS.MYMOD.TITLE"; /* build UI here (PLib PPanel etc.) */ }
    public override bool IsValidForTarget(GameObject go) => go.GetComponent<MyComp>() != null;   // runs on the prefab: no instance state
    public override void SetTarget(GameObject go) { target = go.GetComponent<MyComp>(); RefreshUI(); }
    public override void ClearTarget() { target = null; }
    public override int GetSideScreenSortOrder() => 0;
    private void RefreshUI() { /* set texts only if changed */ }
}
```

What `PUIUtils.AddSideScreenContent<T>(GameObject uiPrefab = null)` does [code: src/PerfMod/ThirdParty/PLib/UI/PUIUtils.cs, MIT]: takes the Config tab's `bodyInstance` (`GetTabOfType(0)`), creates a child GameObject named after `T` with a vertical layout group, `AddComponent<T>()`, optionally parents `uiPrefab` and sets it as `ContentContainer`, then appends a new `SideScreenRef` whose `screenPrefab` **and** `screenInstance` are that same component (so `IsValidForTarget` and the instance are one object). `AddSideScreenContentWithOrdering<T>(targetClassName, insertBefore)` inserts next to an existing screen type. Without PLib, do the same with reflection on the private field `DetailsScreen.sideScreens` (`List<DetailsScreen.SideScreenRef>`).

Prefab-reuse alternative: clone an existing screen's prefab (`Util.KInstantiateUI(ref.screenPrefab.gameObject, parent)`), destroy its `SideScreenContent`, add yours and reuse its widgets (look them up by `HierarchyReferences` or child names). This depends on prefab layout that can change between builds [inferred].

### Reusing vanilla side-screen prefabs

Read from U60 code for the test mod (FilterableCompost, SweepByType); both features ran in game on 2026-11-18 (U60-763612). Seen there: a filter screen cloned outside the details panel needs its own white body and a stretched list (PITFALLS #141); the prefab layout is in "Side-screen panel layout" below.
- `FlatTagFilterSideScreen` (prefab in `DetailsScreen.sideScreens`) has serialized `rowPrefab`, `listContainer`, `headerLabel`, `noDiscoveredTagsContainer`, `noDiscoveredTagsLabel`; each row has `HierarchyReferences` "Label" (`LocText`), "Icon" (`Image`), "Toggle" (`MultiToggle`, states 0/1). Reusable by cloning the prefab under an inactive parent and swapping the script. Its component, `FlatTagFilterable`, needs a `TreeFilterable` (PITFALLS.md #105) [code: AC/FlatTagFilterSideScreen.cs, AC/FlatTagFilterable.cs].
- `TreeFilterableSideScreen` (the storage filter tree): rows (`TreeFilterableSideScreenRow`) and items (`TreeFilterableSideScreenElement`) read state through their parent screen (`IsTagAllowed`, `GetElementTagAcceptedState`, `CurrentSearchValue`, `IsStorage`/`GetAmountInStorage`) and write through `parent.AddTag`/`RemoveTag`; the screen reads `targetFilterable` (a `TreeFilterable`, which `[MyCmpReq]`s a `Storage`). To drive the tree for something that is not a storage, copy the prefab (`DetailsScreen.Instance.sideScreens[i].screenPrefab`, exact type `TreeFilterableSideScreen`) and, for that one instance, prefix `IsTagAllowed`, `GetElementTagAcceptedState`, `AddTag`, `RemoveTag`, `RefreshNoElementsDiscovered` (reads `targetFilterable.noDiscoveredTagsString` when there are no rows) and `SetTarget`. With its private `target` set to any non-null object, the screen's own `OnCmpEnable` (rows are cleared in `OnCmpDisable`) and its `DiscoveredResources.OnDiscover` handler call `SetTarget` again, so a `SetTarget` redirect is the single rebuild point [code: AC/TreeFilterableSideScreen.cs, TreeFilterableSideScreenRow.cs, TreeFilterableSideScreenElement.cs].
- In that tree, `STORAGEFILTERS.SPECIAL_STORAGE` rows (Clothes, Egg, Sublimating) get `standardCommodity = false` and are ignored by the "All" checkbox, whose label `UI.UISIDESCREENS.TREEFILTERABLESIDESCREEN.ALLBUTTON` is "All Standard"; `OnSpawn` writes the storage tooltip on `allCheckBox.transform.parent.parent`. A row expands itself in `OnCmpEnable` when its state is not Off, using whatever `rowElements` it had from the pool, before `SetElement` refills it; call `SetArrowToggleState` after `SetElement` to control expansion [code: AC/TreeFilterableSideScreen.cs, AC/TreeFilterableSideScreenRow.cs, AC/TUNING/STORAGEFILTERS.cs].
- `KMonoBehaviour.OnDisable` skips `OnCmpDisable` while `isLoadingScene`, so a copied screen torn down with the colony does not run its disable code against `DiscoveredResources.Instance == null` [code: FP/KMonoBehaviour.cs].
- `DiscoveredResources.TryGetDiscoveredResourcesFromTag(category, out HashSet<Tag>)` avoids the new empty set `GetDiscoveredResourcesFromTag` allocates for an unknown category. Categories are `GameTags.AllCategories` (calorie, unit, material, building-material, and `OtherEntityTags` = BagableCreature, SwimmingCreature, MiscPickupable); an element chunk's category is its `Element.materialCategory` and its item tag the element tag. `TagNameComparer` sorts tags by `ProperNameStripLink()`. Subscribing to `DiscoveredResources.OnDiscover` with Publicizer needs a `DoNotPublicize` entry (PITFALLS.md #10) [code: AC/DiscoveredResources.cs, AC/GameTags.cs, AC/TagNameComparer.cs].

### Side-screen panel layout and titles

Read offline from the game's prefabs (`OxygenNotIncluded_Data\sharedassets2.assets`, UnityPy 1.25 with type trees
generated from `Managed\*.dll`; the `MonoScript`s live in `globalgamemanagers.assets`, so resolve `m_Script` path ids
against that file) for the test mod's FilterableCompost, U60-763325 [measured: prefab dump, 2026-11-18; code:
AC/DetailsScreen.cs (incl. nested `SidescreenTab`), AC/FlatTagFilterSideScreen.cs].
- Side-screen panel (`SideScreen`, child of `DetailsScreen`): `SidescreenTabHeader/Title` is the fixed "Options" bar
  (`UI.UISIDESCREENS.TABS.HEADER`), then `TabRow`. `Body` (vertical layout group) -> `OriginalTabBody`, cloned per tab as
  "<Type> Tab - body instance": VLG padding top 24, child control width/height, **child force expand width/height**;
  `HierarchyReferences` Title, TitleLabel, NoConfigMessage. Side screens are instantiated directly under the body
  instance (not under `ScreensParent`).
- The tab's `Title` (LayoutElement `ignoreLayout`, anchored top-stretch, height 24, maroon `KImage` (0.53, 0.27, 0.40))
  with `TitleLabel` (LocText 14 pt white, header style) shows the `GetTitle()` of the tab's first screen after sorting
  by `GetSideScreenSortOrder` (descending), written by `SidescreenTab.SetTitle`; `CheckShouldShowTopTitle`
  (`Func<bool>`, null = show) hides it and `SetTitleVisibility` sets the body padding to 24 or 0. Only the first screen
  of a tab is titled: a later screen without its own title bar (e.g. `SingleSliderSideScreen`) shows as a bare control
  (PITFALLS #158, which gives the fix: clone `CapacityControlSideScreen`'s `TitleBox`). A screen whose `GetTitle` is the
  first one can surprise you (`AutomatableSideScreen` on a Coal Generator, PITFALLS #145).
- `ScreensParent/NoConfigSideScreen` (the NoConfigMessage reference): VLG spacing 4, `ContentSizeFitter` vertical
  preferred; children `TitleBox` (inactive) and `Container`, the game's explanatory text block (VLG padding 8/8/4/4,
  spacing 4; `BG` white sliced image with `ignoreLayout`; `Label` LocText 12 pt dark body style, wrapping on, key
  `NOCONFIG.LABEL`). Cloning `Container` (and clearing `LocText.key`) is a cheap way to get a native paragraph in a side
  screen.
- `FlatTagFilterSideScreen` prefab: root VLG (no padding or spacing, child control on, no force expand). `TitleBox`:
  LayoutElement min width 280 / **min height 24 only**, `BG` maroon (0.50, 0.24, 0.37), `Label` (= `headerLabel`) white
  14 pt, overflow on: it holds **one line**; longer text spills above and below (over the tab's own Title bar).
  `Content` (= `ContentContainer`): VLG spacing 8; `ContentScrollRect` (`KScrollRect` + Mask, LayoutElement min
  280 x **192**: a fixed 192 px list viewport); `Scrollbar` (`ignoreLayout`, anchored right of Content, so anything added
  inside Content runs beside it); `ListContainer` (scroll content, `ignoreLayout`, top-stretch, VLG padding right 18 /
  top 4, spacing 2, `ContentSizeFitter` vertical); `NoDiscoveredTags` placed by hand at (6, -6) in the viewport (no
  layout group there); `RowPrefab` (inactive; HLG padding 8/8, height 36, dark label, 24x24 icon and toggle; the screen
  activates rows in its refresh, so a copy must instantiate with `KInstantiateUI(rowPrefab, parent, force_active: true)`
  or activate them, else the rows stay invisible: PITFALLS #193, measured in batch 7). Vanilla
  use: tab title = the building's name (`GetTitle` returns `tagFilterable.gameObject.GetProperName()`), `TitleBox` = a
  short header such as "Accepted Oxidizers".
- `SingleSliderSideScreen` shows for any component or SMI implementing `ISingleSliderControl` when `GetSliderMin(0) !=
  GetSliderMax(0)` (plus a few generator exclusions): returning equal bounds is a clean way to hide it. Its title and
  label come from `Strings.Get(SliderTitleKey)` [code: AC/SingleSliderSideScreen.cs; used by the test mod's WasteNot].

### Renaming from the title bar

[code: AC/DetailsScreen.cs UpdateTitle, OnNameChanged; AC/EditableTitleBar.cs; read for the test mod's RenameAsteroids, which ran
in game]
- `DetailsScreen.UpdateTitle` shows the pencil (`EditableTitleBar.SetUserEditable(true)`) only for `MinionIdentity`,
  `UserNameable`, `CommandModule` and `ClustercraftExteriorDoor`; `DetailsScreen.OnNameChanged` applies the name (a
  Harmony postfix on it also runs when it returns early).
- `EditableTitleBar.OnEndEdit(string)` (private) runs `UI.StripLinkFormatting` and `Localization.FilterDirtyWords`, then
  **ignores an empty string** (no event, title unchanged); it strips no other rich-text tags and sets no length limit.
  The field is a `KInputTextField` (`characterLimit` available), but `TMP_InputField.text = x` from code ignores
  `characterLimit`: only typing obeys it [seen: batch 11b]. What an asteroid name is: worlds-clusters-dlc.md
  "Asteroid names".

## Details panel text (Status tab)

`SimpleInfoScreen : DetailScreenTab, ISim4000ms, ISim1000ms` (`AC/SimpleInfoScreen.cs`) holds `CollapsibleDetailContentPanel` sections (`statusItemPanel`, `infoPanel`, `stressPanel`, `movePanel`, `fertilityPanel`, `requirementsPanel`, `effectsPanel`, world panels, storage `StoragePanel`, ...). `Refresh()` runs every frame (from `DetailScreenTab.Update`) and redraws status items, stress, storage, move, fertility, requirements/effects, info, vitals, rocket; world panels refresh at `Sim4000ms`, process conditions at `Sim1000ms` [code: AC/SimpleInfoScreen.cs Refresh, Sim1000ms, Sim4000ms].

`CollapsibleDetailContentPanel` (`AC/CollapsibleDetailContentPanel.cs`) is an immediate-mode label list: `SetTitle`, `SetLabel(id, text, tooltip)`, `SetLabelWithButton(...)`, `SetCollapsableLabel(...)` create-or-reuse a row by `id` and mark it used; `Commit()` hides rows not set since the last commit and hides the whole panel if none. To add text: postfix the relevant `Refresh*Panel` (private static methods taking `(CollapsibleDetailContentPanel targetPanel, GameObject targetEntity)`) and call `SetLabel` before its `Commit` (a postfix runs after `Commit`, so call `SetLabel` + `Commit()` again) [inferred from Commit semantics]. Building descriptors (the requirements/effects lists) come from `IGameObjectEffectDescriptor.GetDescriptors` on components, which is usually the cleaner hook [inferred; see db-configs-and-buildings.md].

Measured cost (744825): a storage bin with 1,000 items expanded ran at 5.2 fps vs 25-27 fps with nothing selected; LayoutRebuilder 61.9 ms/frame and 6,010 TMP rebuilds/frame [measured: test2-builds-2-3.md §5, 744825]. Causes: per-frame refresh, `TMP_Text.SetText` always repopulates and dirties layout (the `text` setter returns early on equal strings), layout passes visit inactive pooled rows, and closing the panel with left click/Escape leaves `SimpleInfoScreen` subscribed to the last target's storage events [report: build3-panels-and-verify.md §A.1, 744825]. U60 rewrote the storage section (see Changed in U60); the per-frame refresh remains.

Storage section on U60 [code: AC/SimpleInfoScreen.cs OnSelectTarget, RefreshStoragePanel; reports/u60-panels.md §1]
[measured: reports/test10-panels-jet.md "Session A", U60]:
- `OnSelectTarget` subscribes `TriggerRefreshStorage` to `OnStorageChange` (-1697596308) and `UpdateStorageInfo`
  (-1197125120); **each event runs a full `RefreshStoragePanel` with no coalescing**, on top of the per-frame refresh.
  A 700-item drain gave 700 refreshes and a 5,253 ms frame (coalesced: one refresh, 427 ms).
- Each refresh calls `GetComponentsInChildren<IStorage>()`, allocates an `ItemCategory` per prefab and closures per
  row, rebuilds every row of an expanded group, and keeps one row GameObject per item (pooled, never destroyed; no
  windowing). Text is formatted into pooled `char[]` buffers (2-4 allocations per row left, from 8-12 on 744825),
  then written through `SetCharArray` (no equality check, above).
- Measured, nothing selected 20.2 fps: 300 items expanded 8.5-9.6 fps (every frame >100 ms); 1,000 items 4.5 fps
  (speed falls to 0.91x). The game's own refresh is 4.5-4.8 ms at 300 rows and 15.6 ms at 1,000; the rest is TMP
  re-mesh and layout. U60 vanilla is no better than 744825 (10.4 / 5.2 fps).
- `RocketSimpleInfoPanel` also refreshes every frame; `StarmapHexCellInventoryInfoPanel` (new) and
  `SpacePOISimpleInfoPanel` refresh at `Sim4000ms` (so not while paused). The POI panel's rows and fields are in
  rockets-and-cluster-map.md "Space POIs".
- Long lists, two fixes that kept the drawn frame identical: (a) coalesce event-driven refreshes: each event only marks
  the panel dirty and one refresh runs in `Canvas.preWillRenderCanvases` (after all Update/LateUpdate, before uGUI
  layout); valid because `RefreshStoragePanel` is idempotent (700 refreshes, 1.6 s -> 1). (b) Virtual rows: keep only the
  visible rows plus one viewport above and below active between two spacers; a spacer for k hidden rows is `k·h +
  (k-1)·s` high (s = the `VerticalLayoutGroup` spacing; measure h on a laid-out row, not the prefab). Spreading text
  updates over frames does not help: uGUI re-lays out every active row on any frame with a change (1,000 active rows ~11
  ms per frame). `AddOrGetAvailableContentRow` moves each row to label index + 1, so the list shows storage order
  reversed. [report: reports/build9-preview-and-lists.md §3-4, build3-panels-and-verify.md §A.1, 744825]
- Inactive pooled rows still cost layout: `LayoutRebuilder.PerformLayoutCalculation` calls `GetComponents(ILayoutElement)`
  and `TryGetComponent(ILayoutGroup)` on every child and recurses into any child with a layout group, active or not.
  Parking unused rows under one inactive holder without layout components stops the recursion. Reparenting from an
  `OnDisable` path is refused by Unity ("Cannot change GameObject hierarchy while activating or deactivating the
  parent"): defer the move to `Canvas.preWillRenderCanvases`. [code: UnityEngine.UI.dll IL, 744825]
- Text set in code can be undone by the style: `SetTextStyleSetting.ApplyStyle` overwrites `textWrappingMode`, `fontSize`,
  `color`, `font` and `fontStyle` from the LocText's `TextStyleSetting`; wrapping set in code and a dimmed colour were lost
  when the LocText or its window was enabled again. Set them after every enable/refresh, or give the LocText a style that
  already has them. TMP shows nothing for a line that does not fit its box when overflow is ellipsis (a 13 px line in a
  17-unit box rendered blank), and the game font has no ▸ glyph (use + / –). [code: FP/SetTextStyleSetting.cs ApplyStyle,
  763796; seen: reports/mod-perf-port.md, U60-764025]

## Status items

`StatusItem : Resource` (`AC/StatusItem.cs`).
- Constructors: `StatusItem(id, prefix, icon, IconType, NotificationType, bool allow_multiples, HashedString render_overlay, bool showWorldIcon = true, int status_overlays = 129022, Func<string,object,string> resolve_string_callback = null)` reads `STRINGS.<prefix>.STATUSITEMS.<ID upper>.NAME` and `.TOOLTIP` **at construction**; `StatusItem(id, name, tooltip, icon, ...)` takes literal texts.
- `IconType { Info, Exclamation, Custom }` (Info/Exclamation force the icon to `dash` / `status_item_exclamation`); `NotificationType { Bad=1, Good=2, BadMinor=3, Neutral=4, Tutorial=5, Messages=6, DuplicantThreatening=7, Event=8, MessageImportant=9, Custom=10 }` (`AC/NotificationType.cs`).
- `render_overlay`: overlay in which the world icon shows (`OverlayModes.None.ID` = normal view); `status_overlays` bit mask of `StatusItemOverlays` (default `ALL_OVERLAYS` 129022).
- Dynamic text: `resolveStringCallback` / `resolveTooltipCallback` (`Func<string, object, string>`: template string and the `data` passed to `AddStatusItem`), e.g. replace `{0}` or a named token. Called only when data != null unless `resolveStringCallback_shouldStillCallIfDataIsNull` [code: AC/StatusItem.cs ResolveString].
- `AddNotification(sound=null, text=null, tooltip=null)` makes the item raise a notification while active (texts default to `.NOTIFICATION_NAME`/`.NOTIFICATION_TOOLTIP` under the prefix).
- Game sets: `Db.Get().BuildingStatusItems`, `MiscStatusItems`, `CreatureStatusItems`, `RobotStatusItems` (fields of `Db`), `DuplicantStatusItems` (field of the `EntityModifierSet` base) (`AC/Database/*StatusItems.cs`); categories `Db.Get().StatusItemCategories` (`Main`, `Role`, `Power`, `Toilet`, `Research`, `Hitpoints`, `Suffocation`, `WoundEffects`, `EntityReceptacle`, `PreservationState`, `OperatingEnergy`, `AccessControl`, `RequiredRoom`, `Yield`, `Heat`, `Stored`, `Ownable`, ...) [code: AC/Database/StatusItemCategories.cs].

`KSelectable` (`AC/KSelectable.cs`) API: `Guid AddStatusItem(StatusItem, object data = null)`, `Guid SetStatusItem(StatusItemCategory, StatusItem, object data = null)` (one item per category, replaces), `Guid ReplaceStatusItem(Guid, StatusItem, object data)`, `Guid ToggleStatusItem(StatusItem, bool on, object data = null)` and `(StatusItem, Guid, bool show, object data)`, `RemoveStatusItem(StatusItem | Guid, bool immediate = false)`, `HasStatusItem`, `GetStatusItem(category)`, `GetStatusItemGroup()`.

```csharp
public static class MyStatusItems {
    public static StatusItem Working;
    public static void Init() {   // after Strings.Add for STRINGS.BUILDING.STATUSITEMS.MYWORKING.*, e.g. postfix on Db.Initialize
        Working = new StatusItem("MyWorking", "BUILDING", "", StatusItem.IconType.Info,
            NotificationType.Neutral, false, OverlayModes.None.ID);
        Working.resolveStringCallback = (str, data) => str.Replace("{Rate}", ((MyComp)data).rate.ToString("0.0"));
    }
}
// in MyComp: guid = GetComponent<KSelectable>().ToggleStatusItem(MyStatusItems.Working, guid, isWorking, this);
```

Adding your item to `Db.Get().BuildingStatusItems` (`ResourceSet.Add`) is optional; nothing requires registration for display [inferred: `KSelectable` takes the object directly]. Status items on state machine states (`ToggleStatusItem` on a state) are covered in state-machines.md.

## Notifications

- `Notification` (`AC/Notification.cs`): `Notification(string title, NotificationType type, Func<List<Notification>, object, string> tooltip = null, object tooltip_data = null, bool expires = true, float delay = 0f, ClickCallback custom_click_callback = null, object custom_click_data = null, Transform click_focus = null, bool volume_attenuation = true, bool clear_on_click = false, bool show_dismiss_button = false)`. Fields `playSound`, `customNotificationID`, `clearOnClick`, `showDismissButton`.
- `Notifier` (`AC/Notifier.cs`, `[SkipSaveFileSerialization]`): `Add(Notification, string suffix = "")` sets the notifier name to "* <selectable name><suffix>", click focus to the object, and hands it to `NotificationManager.Instance`; ignored when `DisableNotifications` or `DebugHandler.NotificationsDisabled` or no `KScreenManager`. `Remove(Notification)`.
- Status-item notifications are created by `StatusItemGroup` when the item is added (`new Notification(item.notificationText, item.notificationType, OnToolTip, item, expires: false, ...)`, `gameObject.AddOrGet<Notifier>().Add(...)`) and removed with the item [code: AC/StatusItemGroup.cs]. Notifications are not saved; re-raise them after load if needed [inferred from SkipSaveFileSerialization].
- Tooltip function receives all notifications merged into one entry (same title) and the tooltip data. Precisely: `NotificationScreen` groups notifications by `titleText` and installs the tooltip of the **first** notification of a group, calling `notification.ToolTip(entry.notifications, notification.tooltipData)` with the whole group, so only the first one's function and data are used. `NotificationAlertBar` calls `notification.ToolTip(null, notification.tooltipData)`, so the function must accept a null list (PITFALLS.md #118). [code: AC/NotificationScreen.cs, AC/NotificationAlertBar.cs]
- Grouping, click, expiry, sound [code: AC/NotificationScreen.cs, AC/Notifier.cs, AC/NotificationManager.cs; read for
  the test mod's PipPlantNotice, which ran in game]:
  - `NotificationScreen` groups by `titleText` (`entriesByMessage`, label "Title (n)"). A click takes
    `Entry.NextClickedNotification` = `notifications[clickIdx++ % Count]`; with `clear_on_click: true` the visited one
    is removed, so repeated clicks still visit each member once (seen: the count drops by one per click).
  - Default click (no custom callback, `clickFocus` set): `GameUtil.FocusCameraOnWorld(clickFocus.GetMyWorldId(), pos)`
    (switches asteroid, adds the camera "return" button) then `SelectTool.Instance.Select`. A destroyed `clickFocus`
    falls back to the Notifier's object, else nothing happens. Seen: for an object on another asteroid the camera moves
    there but nothing is selected (PITFALLS #234).
  - Expiry: `expires && KTime.Instance.UnscaledGameTime - notification.Time > NotificationScreen.lifetime` (15 s on this
    build); `UnscaledGameTime` advances with real time only while unpaused, not scaled by speed. `Notifier.Add` sets
    `Time` after queueing, so `notification.Time += wanted - lifetime` right after `Add` gives any lifetime. A
    notification whose Notifier was destroyed is removed at expiry. Seen with that shift to 60 s: gone after 60.0 s
    unpaused, still there after 8 s paused; `playSound = false` set on the notification held (batch 13).
  - Sound: a new entry dings (`PlayDingSound`) if `playSound` and the screen spawned more than 5 s ago; `Good`,
    `Neutral`, `BadMinor`, `Tutorial` use "Notification". Joining an existing group re-dings only for `Bad` and
    `DuplicantThreatening`; `volume_attenuation` lowers repeats within 10 s. `Good` and `Neutral` look identical.
    `Notification.Idx` is always 0, so order within a type is insertion order.
  - `Notifier.Add` does not null-check `NotificationManager.Instance` (only `KScreenManager.Instance`): code that can
    post during colony teardown (a state's Exit handler) must check it or `Game.IsQuitting()` (PITFALLS #256).
- A state's `ToggleNotification` and a status item's notification are posted once, on entry (`Notifier.Add`); code
  that suppresses them must keep the blocked `Notification` objects to post later and take down ones already shown
  (`NotificationManager.notifications` / `pendingNotifications`, private). `BuildingHP`'s damage bar is likewise shown
  only on entry of `damaged` / `healthy.imperfect` (PITFALLS #150) [measured: the test mod's MuteAlerts, 2026-11-18].
- Colony warnings that are not diagnostics: `Tutorial.warningItems` (built in `Tutorial.OnSpawn`) holds "Long Commutes", no oxygen generator, insufficient oxygen, unrefrigerated food and no medical cots. `Tutorial.Render1000ms` polls each item's `requirementSatisfied()`: true calls `notification.Clear()`, false re-adds the notification every `minTimeToNotify` seconds. So patching the check to return true also clears an alert already showing, within a second. They ignore the "hide tutorials" setting (`Tutorial.ShouldShowTutorials` gates only `TutorialMessage`s). "Long Commutes" (`STRINGS.UI.ENDOFDAYREPORT.TRAVELTIMEWARNING.WARNING_TITLE`, `NotificationType.BadMinor`, click opens the cycle report) checks the private `Tutorial.LongTravelTimes()` (true = fine): fine with fewer than 3 reports; otherwise the `ReportType.TravelTime` `entry.Net` of the last 3 reports, divided by `600 * contextEntries.Count`, must be <= 0.4 (hard-coded; `TUNING.DUPLICANTSTATS.TRAVEL_TIME_WARNING_THRESHOLD` is not read). Its `minTimeToNotify` is 1 s and `expires` is true. Nothing about warning items is saved: `lastNotifyTime` is not serialised, the items are rebuilt on every `OnSpawn`, and they are not `TutorialMessages`, so the saved `tutorialMessagesSeen` never lists them; the base game has no setting that turns them off. Travel time itself is booked by `ChoreDriver`'s `haschore` update whenever the navigator is moving [code: AC/Tutorial.cs:260-269, 475-492, 610-625; AC/ChoreDriver.cs:178-181, re-checked on U60-763796; the test mod's NoLongCommutes ran in game on 763612].

## Widgets

| Widget | File | Notes |
|---|---|---|
| `KButton : KMonoBehaviour` | `FP/KButton.cs` | events `onClick`, `onDoubleClick`, `onBtnClick(KKeyCode)`, `onPointerEnter/Exit/Down/Up`; `ClearOnClick()`, `SignalClick` |
| `KToggle : UnityEngine.UI.Toggle` | `FP/KToggle.cs` | `new event Action<bool> onValueChanged`, `onClick`, `onDoubleClick`, `Click()`, `ClearAllCallbacks()` |
| `MultiToggle : KMonoBehaviour` | `AC/MultiToggle.cs` | N visual states; `ChangeState(int)`, `NextState()`, delegates `onClick`, `onDoubleClick` (`Func<bool>`), `onEnter`, `onExit`, `onHold`, `onStopHold` (fields, assign with `+=` or `=`) |
| `KSlider` | `FP/KSlider.cs` | implements `IScrollHandler`: the mouse wheel changes the value, so in a scroll view the wheel edits whatever slider passes under the cursor; re-implement `IScrollHandler` in a subclass and forward to the parent `ScrollRect` (PITFALLS #134) |
| `ToolTip : KMonoBehaviour` | `FP/ToolTip.cs` | defaults to one unwrapped line (`SizingSetting = DynamicWidthNoWrap`): set `MaxWidthWrapContent` and `WrapWidth` (480 at 2560x1440) for long text (PITFALLS #135); `UseFixedStringKey` re-reads `FixedStringKey` on every show and overwrites `SetSimpleTooltip` (PITFALLS #159). `toolTip` (string property), `SetSimpleTooltip(string)` (clears, then adds one string), `OnToolTip` (`Func<string>`, evaluated on hover), `OnComplexToolTip`, `AddMultiStringTooltip(text, TextStyleSetting)`, `ClearMultiStringTooltip`, `multiStringCount` / `GetMultiString(i)` (cheap "unchanged?" check before resetting), `refreshWhileHovering`, `SizingSetting`, `WrapWidth`; shown by `ToolTipScreen`. A postfix after a vanilla `SetSimpleTooltip` can append with `AddMultiStringTooltip(s, PluginAssets.Instance.defaultTextStyleSetting)` |
| `HierarchyReferences : KMonoBehaviour` | `AC/HierarchyReferences.cs` | named widget references on prefab rows; `GetReference<T>(name)` logs an error (crash screen) when missing, `TryGetReference<T>` returns null, `HasReference` (PITFALLS.md #100) |
| `LocText : TMPro.TextMeshProUGUI` | `AC/LocText.cs` | `key` (string-table key resolved in `Awake` and on font swap), `text` setter / `SetText` run `FilterInput` (`ParseText` for `{Hotkey/...}` and `(ClickType/...)`, then link styling if `AllowLinks`), `SetContent(ReadOnlySpan<char>)` (U60), `AllowLinks`, `SetLinkOverrideAction`, `textStyleSetting` |
| `CollapsibleDetailContentPanel` | `AC/CollapsibleDetailContentPanel.cs` | see above |
| `UserMenu` | `AC/UserMenu.cs` | `Game.Instance.userMenu.AddButton(go, ButtonInfo, float sort_order = 1f)`, `AddSlider`, `Refresh(go)`; `KIconButtonMenu.ButtonInfo(iconName, text, on_click, shortcutKey, on_refresh, on_create, texture, tooltipText, is_interactable)` |

When cloning UI from prefabs, `LocText.Awake` overwrites `text` from `key` if `key` is non-empty: clear `key` on clones you retext [code: AC/LocText.cs Awake].

## Overlays, range display, resource panels, skills screen, threshold sensors, draw depth (moved)

Moved on 2026-11-18 to ui-hud-overlays-and-game-screens.md (sections "Overlays", "Range display", "Draw depth",
"Resource panels", "Skills screen", "Threshold sensors"), together with the new HUD, Materials overlay, Duplicant
selection and new-game screen sections.

## Mod options screen (UI side)

PLib Options (MIT), as the performance mod does it [code: src/PerfMod/PerfMod.cs, src/PerfMod/Settings/OptionsScreen.cs; report: build10-options-and-release.md §2]:
- In `OnLoad`: `PUtil.InitLibrary(false); new POptions().RegisterOptions(this, typeof(MyOptions));`. PLib patches `ModsScreen.BuildDisplay` to add an "Options" button to the mod's row in the Mods screen, and `Localization.Initialize`, `KMod.Mod.PostLoad`, `Debug.LogFormat`, two `TMP_InputField` methods (applied once per process by the newest PLib copy) [report: build10-options-and-release.md §3.2].
- Options class: `[ConfigFile(string FileName = "config.json", bool IndentOutput = false, bool SharedConfigLocation = false)]`, optional `[RestartRequired]` (PLib offers restart after OK), properties with `[Option(titleKeyOrText, tooltipKeyOrText, category)]`, `[Limit(min, max)]`; supported types include bool, int, float, string, enums, and `LocText`-typed read-only properties as text blocks. PLib looks up titles/tooltips in the string table first, so string keys work (the performance mod registers them with `Strings.Add` each time the screen opens).
- Reading at run time: `POptions.ReadSettings<T>()` or your own JSON loader; the file sits in the mod folder, or in
  `mods\config\<assembly name>\` with `SharedConfigLocation: true` (community-libraries.md).
- Applying options without a restart: implement `IOptions` on the options class; in `OnOptionsChanged()` assign
  `Instance = this` (the `SingletonOptions<T>` setter is protected) and push the values into the running game
  [code: ThirdParty/PLib/Options/IOptions.cs, SingletonOptions.cs]. Used by the test mod project
  (`<mod repo>`), which ran in game on 2026-11-18. On U60 a PLib mod gets no Options button at
  all unless PLib's start-up is completed by hand (PITFALLS #133, community-libraries.md), and PLib option tooltips
  need wrapping (PITFALLS #135).

## Hover cards and click selection

Added 2026-11-17 from reading the U60 code for the test mod project; the test mod's DebrisCard (which uses the card placement below) and the harness's hover reads ran in game on 2026-11-18.

- Each tool has a `HoverTextConfiguration` component; the select tool's is `SelectToolHoverTextCard`. Every frame
  `InterfaceTool.LateUpdate` fills a `hits` list with `GetSelectablesUnderCursor` and calls
  `UpdateHoverElements(hits)` (or `UpdateHoverElements(null)` when the tool does not populate hits)
  [code: AC/InterfaceTool.cs LateUpdate, GetSelectablesUnderCursor].
- `SelectToolHoverTextCard.UpdateHoverElements` is one method of about 740 lines: `HoverTextScreen.Instance.BeginDrawing()`,
  overlay-specific cards, one card per hovered `KSelectable` (title, status items, temperature or germs depending on
  the overlay), the card of the cell's element, then `hoverTextDrawer.EndDrawing()`. It returns before `BeginDrawing`
  when the cell is invalid. It also sets `recentNumberOfDisplayedSelectables` and `currentSelectedSelectableIndex`,
  which `SelectTool.Select` reads only to choose the click sound [code: AC/SelectToolHoverTextCard.cs, AC/SelectTool.cs Select].
- An object is left out of the cards when `ShouldShowSelectableInCurrentOverlay` (private, per-overlay filters in
  `modeFilters`) is false, when an overlay is active and its `gameObject.layer & maskOverlay` is non-zero, or when the
  cell is not visible or not on the active world [code: AC/SelectToolHoverTextCard.cs].
- `HoverTextDrawer` (`HoverTextScreen.Instance.drawer`) is an immediate-mode drawer over pooled widgets:
  `BeginShadowBar(selected)` / `EndShadowBar()` delimit one card, `DrawText(text, style)`, `DrawIcon(sprite)`,
  `NewLine()`, `AddIndent()`. It only flows downwards from `rootPos`; `currentPos`, `rootPos`, `shadowStartPos`,
  `maxShadowX` and `firstShadowBar` are private fields (reachable with Publicizer), so a card can be placed beside
  another by moving `rootPos`/`currentPos` and restoring them [code: AC/HoverTextDrawer.cs] [placement trick used by the test mod
  DebrisCard, ran in game 2026-11-18].
- Loose items show mass and temperature in their card through two ordinary status items, ids `OreMass` and
  `OreTemp` (`Db.Get().MiscStatusItems`), not through special card code [code: AC/Database/MiscStatusItems.cs].
- Click cycling: `SelectTool.OnLeftClickDown` calls `GetObjectUnderCursor(cycleSelection: true, ..., selected)`,
  which collects everything under the cursor into the private `intersections` list, sorts by position z then
  instance id, and returns the entry after the current selection. `SelectTool.Select(new, skipSound)` returns early
  when asked to select the object it selected last [code: AC/InterfaceTool.cs GetObjectUnderCursor, SortSelectables;
  AC/SelectTool.cs].
- Filtered pick: the protected `InterfaceTool.GetObjectUnderCursor<T>(bool cycleSelection, Func<T, bool> condition,
  Component previous_selection)`. Status-item world icons (`statusItemRenderer.GetIntersections`) and `hoverOverride`
  are added without the condition, so re-check the result [code: AC/InterfaceTool.cs].

## Tools: drag tools, filters, hover card title

Read from U60 code for the test mod (SweepByType); the mod's own tool ran in game on 2026-11-18 (its filter checkboxes needed a light background on the tool menu's dark colour). In game, `key?k=K` through virtual input did not select the Sweep tool while a real key press did (harness note, not explained).
- `ClearTool` (Sweep, `UI.TOOLS.MARKFORSTORAGE`) is a plain `DragTool`, not a `FilteredDragTool`.
  `OnDragTool(int cell, int distFromOrigin)` walks `Grid.Objects[cell, (int)ObjectLayer.Pickupables]` and the
  `Pickupable.objectLayerListItem` chain, skips `GameTags.BaseMinion` and `!Clearable.isClearable`, then calls
  `Clearable.MarkForClear()` and `Prioritizable.SetMasterPriority(ToolMenu.Instance.PriorityScreen.GetLastSelectedPriority())`.
  It shows the priority screen on activate and has no `ToolParameterMenu` entries [code: AC/ClearTool.cs].
- `ToolParameterMenu` is a flat list: `PopulateMenu(ToggleData[])` labels each row from the string key
  `STRINGS.UI.TOOLS.FILTERLAYERS.<name>.NAME` / `.TOOLTIP`; `MultiToggle` states 0 off, 1 on (exclusive), 2 disabled,
  3 on (inclusive). `ClearMenu()` destroys only the widgets it created and hides `content`. Rows with free text,
  nesting or scrolling need your own panel (or registered strings) [code: AC/ToolParameterMenu.cs].
- `FilteredDragTool` keeps the player's filter across activations (`userSelectedFilters`) and swaps in an
  overlay-driven filter while a matching overlay is open [code: AC/FilteredDragTool.cs].
- Hover card title: `HoverTextConfiguration.ToolName`, set in `ConfigureTitle` only when empty, so assigning `ToolName`
  sticks until something resets it. The Harvest tool shows its filter as
  `string.Format(UI.TOOLS.CAPITALS, name + string.Format(UI.TOOLS.FILTER_HOVERCARD_HEADER, label))`. The tool's card is
  the private `InterfaceTool.hoverTextConfiguration` [code: AC/HoverTextConfiguration.cs, AC/HarvestToolHoverTextCard.cs].
- `EventSystem.current` is null during a drag (PITFALLS.md #62).

## A tool-row button, a DragTool of your own, and code-built windows

Added 2026-11-20 from reading the U60-763796 code for the test mod Blueprints (stage B, the UI). **Compiled only, not run in
game**: treat as code-read until a batch confirms it.
- **Tool row layout.** `ToolMenu.OnSpawn` builds the basic row with `InstantiateCollectionsUI`: one `prefabToolRow`
  instance holding a large set (Dig, Cancel, Deconstruct, Prioritize), a small set (two rows) and a sandbox set. So
  `basicTools[0].toggle.transform.parent.parent` is the row; a mod button can be a clone of `toolIconLargePrefab`
  (children `FG` Image, optional `Text`, components `KToggle`, `ToolTip`) appended as the row's last child. Tooltip as
  the game builds it: `ClearMultiStringTooltip()`, `AddMultiStringTooltip(name, TooltipHeader)`,
  `AddMultiStringTooltip(text, ToggleToolTipTextStyleSetting)` (both private fields) [code: AC/ToolMenu.cs].
  `KToggle.onClick` is an event that clashes with its backing field under the Publicizer (as `KButton.onClick`, PITFALLS
  #10); adding an own `IPointerClickHandler` on the same object works because `ExecuteEvents.Execute` calls every handler
  component on the object.
- **Tool changes are announced:** `InterfaceTool.ActivateTool` triggers event `1174281782` on `Game.Instance` with the
  tool; subscribe once to keep a button's on-state in step [code: AC/InterfaceTool.cs].
- **Hotkeys:** Shift+B is `Action.SandboxBrush` ("Sandbox" context) and B is `CopyBuilding`/`BuildMenuKeyB`
  [code: AC/Global.cs bindings]. Key events only exist for bound actions; an unbound key never reaches `OnKeyDown`.
- **A DragTool of your own:** add a prototype in a prefix on `PlayerController.OnPrefabInit` (an inactive GameObject
  under the controller with your `DragTool` subclass, appended to `tools`); `OnPrefabInit` then clones every entry with
  `Util.KInstantiate`, so only serialized fields survive. Copy from a vanilla drag tool prefab in `tools` (DigTool,
  CancelTool...): `areaVisualizer`, `areaVisualizerTextPrefab`, `areaColour`, `boxCursor` (DragTool, `[SerializeField]`),
  `cursor`, `cursorOffset`, `visualizer`, `visualizerLayer` (InterfaceTool), and the `HoverTextConfiguration` styles
  (`ToolTitleTextStyle`, `Styles_*`, `HoverTextStyleSettings`; `ToolName`/`ActionName` are serialized too). Activate it
  with `PlayerController.Instance.ActivateTool(tool)`; Escape and right-click go back to `SelectTool` through
  `ToolMenu.OnKeyDown/OnKeyUp` (`!IsUsingDefaultTool()`) [code: AC/PlayerController.cs, AC/DragTool.cs, AC/ToolMenu.cs].
- **Publicizer trap (compile error CS0507):** with Assembly-CSharp publicized, the game's *protected virtual* tool hooks
  (`OnPrefabInit`, `OnActivateTool`, `OnDeactivateTool`, `OnDragComplete`, `HoverTextConfiguration.ConfigureTitle`) are
  public in the reference and cannot be overridden as protected; the test mod's csproj only un-publicizes a few KMonoBehaviour
  / KScreen members (a shared file). Work around with the public virtuals (`OnLeftClickUp` — read `Dragging` and
  `downPos` before calling base, which runs `OnDragComplete` —, `OnMouseMove`, `UpdateHoverElements`) and find the live
  clone by scanning `PlayerController.Instance.tools`.
- **Pointer over UI blocks world clicks:** `PlayerController.OnKeyDown` raycasts the EventSystem and gives the click to
  the tool only when nothing is hit, so any `raycastTarget` graphic on a window protects the world under it
  [code: AC/PlayerController.cs].
- **Escape before the tool menu:** key events go down the `KScreenManager` stack by `GetSortKey()` (ToolMenu 5). A
  screen that returns a higher key while it owns Escape (a menu, a dialog, a drag) and calls
  `KScreenManager.Instance.RefreshStack()` when that changes gets Escape first. PLib's `PTextFieldEvents` (a KScreen per
  text field) already returns 99 while editing and consumes every key.
- **Keeping a window away from the test mod's DraggableUI:** DraggableUI moves the `KScreen` found by
  `GetComponentInParent` from what is clicked. Put the window's input `KScreen` on an empty *sibling/child* object, not on
  an ancestor of the visuals; wheel consumption then has to test the pointer against the window's rect itself (KScreen's
  own `mouseOver` only works for pointer events that bubble to it).
- **Kanim frame composition (placed pose, revision 13 of the Blueprints spec):** a frame element's quad is the symbol
  frame's `bboxMin/bboxMax` (y down, symbol units) through the element `Matrix2x3`, with `uvMin` at `bboxMin` (uv y
  already flipped by the parser). The controller then applies flip, scale `animScale` = **0.005** (200 anim units per
  cell; `KBatchedAnimController.animScale`) with y negated, rotation about `Pivot`, and `position + Offset`
  (`GetTransformMatrix`). Element 0 is drawn on top. Textures: `KBatchGroupData.GetTexure(symbolFrame.buildImageIdx)` of
  the build's batch group; frame elements from the anim's batch group (`animBatchTag`). Guard `symbol.frameLookup`
  (null makes `GetFrameIdx` call `Debug.LogErrorFormat`) [code: FP/KGlobalAnimParser.cs, FP/KAnim.cs,
  AC/KBatchedAnimController.cs, FP/KBatchGroupData.cs]. Drawing them with `GL.QUADS` into a RenderTexture using a copy
  of `Graphic.defaultGraphicMaterial` is the approach the test mod uses (not yet seen in game).

## Where alerts become visible, and adding a user-menu button without a component

Added 2026-11-17 from reading the U60 code for the test mod project; used by the test mod's MuteAlerts and MaterialFinder, which ran in game on 2026-11-18 (notifications are posted once, on state entry: PITFALLS #150).

- A notification is posted by `Notifier.Add(notification, suffix)`, which registers it with `NotificationManager`;
  `Notifier.Remove` and `NotificationManager.RemoveNotification` tolerate a notification that was never registered
  [code: AC/Notifier.cs, AC/NotificationManager.cs].
- `StatusItemGroup.AddStatusItem` does three separate things: posts a notification when `item.shouldNotify`,
  registers the floating world icon with `Game.Instance.AddStatusItem(transform, item)` when `item.ShouldShowIcon()`
  (icon type Custom and `showShowWorldIcon`), and adds the entry to the group. The icon can therefore be suppressed
  without removing the status item. `StatusItemRenderer.Remove` and `SetOffset` return quietly for a transform that
  has no icon registered [code: AC/StatusItemGroup.cs, AC/Game.cs, AC/StatusItemRenderer.cs].
- A building's damage bar is created by `BuildingHP.SMInstance.ShowProgressBar(bool show)`; `UpdateMeter` calls it
  with `true` whenever the bar is missing [code: AC/BuildingHP.cs].
- The selected object's buttons: `UserMenuScreen.Refresh(go)` clears its list, calls
  `Game.Instance.userMenu.AppendToScreen(go, this)` (which triggers `GameHashes.RefreshUserMenu` 493375141 on the
  object and passes the collected buttons to `screen.AddButtons`), then `SetButtons`. A postfix on
  `UserMenu.AppendToScreen` can call `screen.AddButtons(...)` to add a button for any object without subscribing a
  handler on every instance; `UserMenu.AddButton` cannot be used there (its list has already been handed over), so the
  button's own click handler must call `Game.Instance.userMenu.Refresh(go)` [code: AC/UserMenuScreen.cs, AC/UserMenu.cs].
- User-menu icons come only from `KIconButtonMenu.icons` (a serialized sprite array matched by `sprite.name`);
  `ButtonInfo.onCreate` is not called by `RefreshButtons`. Icon names the game uses: `action_attack`,
  `action_bottler_delivery`, `action_building_disabled`, `action_cancel`, `action_capture`, `action_carve`,
  `action_clearance`, `action_compost`, `action_control`, `action_deconstruct`, `action_disinfect`,
  `action_empty_contents`, `action_follow_cam`, `action_harvest`, `action_mirror`, `action_move_to_storage`,
  `action_navigable_regions`, `action_power`, `action_repair`, `action_rocket_restriction_controlled` /
  `_uncontrolled`, `action_speed_up`, `action_switch_toggle`, `action_uproot` [code: AC/KIconButtonMenu.cs, callers of
  `ButtonInfo`; read for the test mod's MaterialFinder].

## Changed in U60

Compared signatures of `DetailsScreen`, `SimpleInfoScreen`, `CollapsibleDetailContentPanel`, `KModalScreen`, `StatusItem`, `KSelectable`, `Notification`, `SideScreenContent`, `ToolTip`, `LocText` with `AC@744825`:
- `DetailsScreen.SelectSideScreenTab(SidescreenTabTypes)` is now public; new `GetSideScreen(int)`, `SideScreensCount`, `ShowDetailTab(string)`, `DelayedEndEditing`/`OnEndEditing` [code: AC/DetailsScreen.cs].
- `SimpleInfoScreen` storage section rewritten: `ForgeNameAndTooltipForStoredItem`, `GetIconsForItemName`, `GetIconsLegendForItem`, `GetTrimmedString` removed; replaced by `BuildDisplayStrings(... ref KleiStringBuilder ...)`, `AppendIcons`, `AppendIconsLegend`, `CollectIconTags`, a static icon table. Mods that patched the removed methods break [code: AC/SimpleInfoScreen.cs; report: u60-port-1.md §2.2].
- `CollapsibleDetailContentPanel.SetLabelWithButton` and `SetCollapsableLabel` gained `ReadOnlySpan<char>` overloads; the string overloads are marked `[Obsolete("Use the ReadOnlySpan<char> overload.")]` [code: AC/CollapsibleDetailContentPanel.cs].
- New pooled `KleiStringBuilder` (FP) used by the UI for allocation-free text [code: FP/KleiStringBuilder.cs, absent in 744825].
- `LocText.ParseText(string) -> string` became `bool ParseText(string, out string)` with a `ParseTextWillModify` fast path; `SetContent(ReadOnlySpan<char>)` added [code: AC/LocText.cs].
- `KSelectable.ApplyHighlight` and two `ToolTip` private helpers added; no public API change in `StatusItem`, `Notification`, `SideScreenContent`, `KModalScreen`.

## Not investigated

- A new `ManagementMenu` entry; adding a new main details tab. (Pause-menu buttons: ui-hud-overlays-and-game-screens.md
  "Pause menu".)
- Full custom overlay registration (legend, filters, menu button).
- `AdditionalDetailsPanel` contents and hooks; `showInHoverCardOnly`; hover cards of tools other than the select tool
  beyond the title (`HoverTextConfiguration.ToolName`, above).
- `PlanScreen`/`BuildMenu` internals beyond `ModUtil.AddBuildingToPlanScreen(HashedString category, string building_id, ...)` (see buildings-placement-and-build-menu.md).
- Controller/gamepad navigation details in `KScreen.OnKeyDown`.
- `Messenger`/`Message` (the letter-style messages) vs `Notification`.

## Sources

- U60: `FP/KScreen.cs`, `FP/KScreenManager.cs`, `FP/GameScreenManager.cs`, `FP/KButton.cs`, `FP/KToggle.cs`, `FP/ToolTip.cs`, `FP/Util.cs`, `FP/KMonoBehaviour.cs` (Subscribe overloads), `AC/KModalScreen.cs`, `AC/ScreenPrefabs.cs`, `AC/ManagementMenu.cs`, `AC/PauseScreen.cs`, `AC/DetailsScreen.cs`, `AC/TargetPanel.cs`, `AC/DetailScreenTab.cs`, `AC/SideScreenContent.cs`, `AC/SingleSliderSideScreen.cs`, `AC/CapacityControlSideScreen.cs`, `AC/IntSliderSideScreen.cs`, `AC/DualSliderSideScreen.cs`, `AC/MultiSliderSideScreen.cs`, `AC/SingleCheckboxSideScreen.cs`, `AC/ThresholdSwitchSideScreen.cs`, `AC/ISliderControl.cs` (+ Single/Int/Dual), `AC/ICheckboxControl.cs`, `AC/IUserControlledCapacity.cs`, `AC/IThresholdSwitch.cs`, `AC/SimpleInfoScreen.cs`, `AC/CollapsibleDetailContentPanel.cs`, `AC/StatusItem.cs`, `AC/StatusItemGroup.cs`, `AC/KSelectable.cs`, `AC/Database/StatusItems.cs`, `AC/Database/BuildingStatusItems.cs`, `AC/Database/StatusItemCategories.cs`, `AC/Db.cs`, `AC/Notification.cs`, `AC/Notifier.cs`, `AC/NotificationType.cs`, `AC/MultiToggle.cs`, `AC/LocText.cs`, `AC/OverlayScreen.cs`, `AC/OverlayModes.cs`, `AC/UserMenu.cs`, `AC/KIconButtonMenu.cs`, `AC/AutoDisinfectable.cs`, `AC/ConfirmDialogScreen.cs`, `AC/ModUtil.cs`, `AC/LoadScreen.cs`.
- 744825: same UI files (signature comparison), `LocText.cs`.
- The test mod findings 2026-11-17 (code read; the features ran in game on 2026-11-18): `FP/ShowOptimizedKScreen.cs`, `AC/HierarchyReferences.cs`, `AC/PinnedResourcesPanel.cs`, `AC/AllResourcesScreen.cs`, `AC/WorldInventory.cs`, `AC/DiscoveredResources.cs`, `AC/TreeFilterableSideScreen*.cs`, `AC/FlatTagFilterSideScreen.cs`, `AC/IPlayerControlledToggle.cs`, `AC/PlayerControlledToggleSideScreen.cs`, `AC/InterfaceTool.cs`, `AC/ClearTool.cs`, `AC/ToolParameterMenu.cs`, `AC/FilteredDragTool.cs`, `AC/HoverTextConfiguration.cs`, `AC/Tutorial.cs`, `AC/SkillsScreen.cs`, `AC/SkillWidget.cs`, `AC/SkillMinionWidget.cs`.
- Project: `src/PerfMod/ThirdParty/PLib/UI/PUIUtils.cs`, `UIDetours.cs` (PLib, MIT); `src/PerfMod/Features/Fixes/SideScreenSleepFeature.cs`; `src/PerfMod/Settings/OptionsScreen.cs`; `src/PerfMod/PerfMod.cs`; reports `build3-panels-and-verify.md` §A.1, `test2-builds-2-3.md` §5, `build9-preview-and-lists.md` §3, `build10-options-and-release.md` §2-3, `u60-port-1.md` §2.2.
