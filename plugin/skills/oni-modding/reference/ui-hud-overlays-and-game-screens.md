# UI: HUD, overlays, management screens, Duplicant selection and the new-game screen

Build: U60-763325 (public_testing, buildid 26714353) for code; in-game observations on U60-763612 at 2560x1440. Split out
of ui-screens-and-side-screens.md on 2026-11-18: "Overlays", "Range display", "Resource panels", "Skills screen",
"Threshold sensors" and "Draw depth" moved here (code read 2026-11-17 for the test mod); a HUD element of your own, the
Materials overlay and legend, management-menu screens, the Duplicant selection screens and the new-game destination
screen added 2026-11-18 from the test mod feature work (code read; every feature named ran in game on 2026-11-18).
2026-11-18 evening: Rooms legend order, the destination screen's story list and the PLib dialog wheel (test batches
6-7 and leftovers batch, measured). 2026-11-19: research queue and Research screen, Printing Pod timing (the test mod
ResearchQueue and PrintRefund findings, code read; both ran in game in batch 10); later that day the pause menu, colony
achievements, HUD clearances and the tech tree files (the test mod's PerfMonitor and AchievementTracker, batches 11b-12).
Confidence: high (code paths), medium (layout numbers, measured at one resolution).
Read this when: you draw something of your own over the HUD, add a pause-menu button, read colony achievements, add or
change an overlay or its legend, touch the resource panels, skills screen, research queue or other management screens,
Printing Pod timing, change the Duplicant cards (start screen, Printing Pod), the new-game destination screen, a
threshold sensor's limits, or draw depth.
Related: ui-screens-and-side-screens.md (screen framework, details panel, side screens, status items, notifications,
widgets, tools), attributes-traits-skills-effects.md "Duplicant generation", worlds-clusters-dlc.md,
buildings-placement-and-build-menu.md, PITFALLS-game-logic.md #67, #101, #167-169, #173, #176, #180,
PITFALLS-seen-in-game.md #149, #154, #155, #159-161, #194, #196.

## Summary

- A canvas of your own is not hidden by screenshot mode and not scaled by the interface-scale option unless you make
  it so: test `DebugHandler.HideUI`, and add a `KCanvasScaler` (PITFALLS #173).
- The game has no player-facing FPS display; `PerformanceMonitor.FPS` (debug tools) skips paused frames.
- Overlays are `OverlayModes.Mode` classes; cell colours come from `SimDebugView.getColourFuncs` on worker threads;
  objects are highlighted per frame through `highlightConditions`. The legend measures itself once (PITFALLS #169).
- Duplicant cards: `CharacterSelectionController` (start screen, Printing Pod) builds `CharacterContainer`s and
  `CarePackageContainer`s; rerolls at the pod need care (PITFALLS #167, #168).
- The new-game destination screen reads every world trait through `ColonyDestinationAsteroidBeltData.GetWorldTraits`,
  which shares `SettingsCache.GetRandomTraits` with world generation (worlds-clusters-dlc.md).

## A HUD element of your own

Read for the test mod's FpsCounter, which ran in game on 2026-11-18 (removed from the test mod on 2026-11-19; the frame-rate
counter now belongs to the performance mod, `PerfModFpsCounter`; the facts below are the game's) [code: FP/PerformanceMonitor.cs, AC/DevToolPerformanceInfo.cs,
AC/DebugHandler.cs UpdateUI, AC/PlayerController.cs, AC/MainMenu.cs, AC/GraphicsOptionsScreen.cs, AC/KCanvasScaler.cs,
AC/FrontEndManager.cs, AC/Global.cs, AC/LoadingOverlay.cs, FP/Constants.cs, AC/ColonyDiagnostic.cs].
- Frame rate: the only readout is one line in the ImGui developer tools (`DevToolPerformanceInfo.RenderTo`, "{ms} ms
  ({fps} fps)", debug mode only). It reads `Global.Instance.GetComponent<PerformanceMonitor>().FPS`, an average of
  `Time.unscaledDeltaTime` over the last 150 frames that **skips frames while `Time.timeScale == 0`** (paused).
  `PerformanceMonitor` also counts frames above/below 30 fps; `Game` resets it and `SaveLoader` logs "Average frame
  time" from it. A counter that must also read while paused needs its own average.
- Screenshot mode: in a colony `DebugHandler.ToggleScreenshotMode` (Action `ToggleScreenshotMode`, ALT+S; `DebugToggleUI`
  ALT+F1 in debug mode) and timelapse captures set the static `DebugHandler.HideUI`; the HUD is hidden by setting the
  `CanvasGroup.alpha` of `GameScreenManager`'s `ssHoverTextCanvas`, `ssCameraCanvas`, `ssOverlayCanvas` and
  `worldSpaceCanvas` to 0 (and `screenshotModeCanvas` to 1). A canvas of your own is not hidden: test
  `DebugHandler.HideUI`. On the main menu ALT+F1 is separate: `MainMenu.m_screenshotMode` (private) sets
  `MainMenu.uiCanvas.alpha`.
- Interface scale: `GraphicsOptionsScreen` applies a UI-scale change with `FindObjectsByType<KCanvasScaler>(
  FindObjectsInactive.Include, ...)` and `SetUserScale` on each, so a `KCanvasScaler` (after a `CanvasScaler` with
  `ConstantPixelSize`; it is `[MyCmpReq]`) gives your canvas the player's scale, live. Add it only when
  `ScreenResize.Instance != null`, and on a `DontDestroyOnLoad` canvas re-apply `SetUserScale(GetUserScale())` after a
  screen-size change (PITFALLS #173). The game's own recipe for a front-end canvas is
  `FrontEndManager.ConfigureAsKleiCanvas` (ScreenSpaceOverlay, sortingOrder 10, `CanvasScaler` ConstantPixelSize,
  `KCanvasScaler`). Sorting orders seen: 10 (front-end canvases), 30 (AchievementWidget), 99 (DragMe), 32767
  (KCrashReporter, UnityMouseCatcherUI).
- `Global.Instance.globalCanvas` is the first scene's "Canvas", made `DontDestroyOnLoad`; the game parents confirm
  dialogs to it outside a colony.
- `LoadingOverlay.instance` (private static) is the "Loading..." modal, parented to `ssOverlayCanvas` in a colony or to
  `/SceneInitializerFE/FrontEndManager` outside one; `instance != null && instance.isActiveAndEnabled` says a load is
  showing (what can run during the load: kanim-data-and-loading-screen.md).
- Colours: `Constants.WARNING_COLOR` (yellow), `NEGATIVE_COLOR` (red), `POSITIVE_COLOR` (green), `NEUTRAL_COLOR` (grey),
  with `*_STR` hex forms, are the colony diagnostics' colours; they are not tied to the colour-blind palette
  (`GlobalAssets.Instance.colorSet`).
- HUD layout in a Spaced Out colony at 2560x1440, UI scale 1.33 [measured: a benchmark screenshot of the
  research project, session H, 2026-11-18]: top-left the cycle clock and figures bar to about x = 700 px; top-right the
  management buttons from about x = 1420 px with the overlay row under them, then the Planetoid / Diagnostics /
  Resources column down the right edge; bottom-left the build menu to about x = 960 px; bottom-right the tools from about
  x = 1970 px with the "Development Build" watermark in the corner. The bottom centre and top centre are free at 1080p and
  above; at 720p (scale 0.86) both gaps are under about 100-280 px [inferred from the scale; other resolutions were not
  run].
- Input: a HUD element that must never take a click needs no raycast target (`Graphic.raycastTarget = false` on every
  graphic, or a `CanvasGroup` with `blocksRaycasts = false`) (the frame-rate counter, then the test mod's FpsCounter, set `raycastTarget = false` on its graphics; ran in game).
- The reverse, a panel of your own that must take the mouse: a canvas with a `GraphicRaycaster` that is not a `KScreen`
  blocks clicks (`InterfaceTool` and `PlayerController` test `IsPointerOverGameObject`), but not the mouse wheel, middle
  drag or right drag: the camera zooms and pans under it. Make the panel a `KScreen` in the screen stack
  (`ConsumeMouseScroll`) so it consumes them and Escape follows the stack. [measured under Moono: a performance window,
  2026-11-21, reports/moono-perf-window.md]
- More from that window's acceptance pass (under Moono, 2026-11-21): outside the screen stack, Escape opens the pause
  menu **under** the panel; a private overlay canvas with a high sorting order draws over game modals (Options, pause
  menu, Save dialog) undimmed, yet under the MOD EVENTS dialog's raycast background it takes no clicks: hide or block
  your panel while a modal is up. A panel whose height changes with its data (a 1- or 2-line verdict) moves the widgets
  below it between press and release, and the click is lost: keep line counts fixed. **Clicks answered in the same
  frame:** the first version queued a click for the next once-a-second rebuild (0-2 s to react); rebuilding in the
  panel's `LateUpdate` (after the EventSystem, before canvases lay out) until no click is left put the result in the same
  frame's picture (0 frames on 15 clicks, vsync on and off). Do not reuse buttons by build order: a click stored on a
  slot fires later on whatever widget takes that slot.
- Measured at 2560x1440 (batch 11b): the management buttons (Vitals, Consumables, ...) end about 47 canvas units (52 px)
  below the top edge, so a top-centre HUD needs y >= 60 units (at 40 it overlapped VITALS by 28x8 px).
  `TopLeftControlScreen.secondaryRow` (under the colony name) holds `sandboxToggle` and `kleiItemDropButton`
  (`MultiToggle`s); a mod button can join it in an `OnActivate` postfix, but `kleiItemDropButton` reports 28x28 units at
  `OnActivate` and 30x30 after layout, so size from it later. PLib dialogs in a colony (Escape, mouse wheel):
  community-libraries.md "PLib on U60".

## Pause menu

- Buttons (U60, Spaced Out): Resume, Save, Save As, Load, Options, Colony Summary, Supply Closet, Main Menu, Quit to
  Desktop; `STRINGS.UI.FRONTEND.PAUSE_SCREEN.QUIT` is "Main Menu" [seen: batch 11b].
- `PauseScreen.ConfigureButtonInfos` (private) rebuilds `buttons` (`IList<KButtonMenu.ButtonInfo>`) in `OnPrefabInit`
  and on every `OnShow`, before `RefreshButtons`: a postfix that inserts `new KButtonMenu.ButtonInfo(text,
  Action.NumActions, onClick)` adds a button [code: AC/PauseScreen.cs; used by the performance monitor, ran in game while it was in the test mod; the performance mod's
  "Performance Monitor" pause-menu button since 2026-11-19].
- Quitting or loading through the pause menu happens while paused; a scene change started while the game runs can stall
  the game for good (save-load-and-serialization.md "Leaving a colony").

## Colony achievements

[code: AC/Database/ColonyAchievements.cs, AC/ColonyAchievementTracker.cs, AC/ColonyAchievementStatus.cs,
AC/Database/*Requirement*.cs, AC/RetiredColonyInfoScreen.cs, AC/AchievementWidget.cs; read for the test mod
AchievementTracker, which ran in game (batches 11b-12)]
- `Database.ColonyAchievements` builds the list once. Spaced Out picks variants at Db build (`IsExpansion1Active()`:
  ReachedDistantPlanet and ReachedSpace differ; FirstTeleport, SoftLaunch, GMOOK, MineTheGap, LandedOnAllWorlds,
  RadicalTrip, SweeterThanHoney, SurviveInARocket, RunAReactor, CollectedArtifacts exist only there). DLC2-5 ones
  (ActivatedGeothermalPlant, EfficientData, AllTheCircuits, AsteroidDestroyed, AsteroidSurvived, MinnowRecruited) are
  added when the DLC is **subscribed**, so they exist, and are evaluated, in saves that do not use the DLC.
- `ColonyAchievementTracker` (on the SaveGame object, `SaveGame.Instance.ColonyAchievementTracker`): `Dictionary<string,
  ColonyAchievementStatus> achievements` (every Db id, added in `OnSpawn`), saved by hand (`ISaveLoadableDetails`: id,
  success byte, failed byte). `RenderEveryTick` updates **one achievement per rendered frame**, round-robin (about 45
  entries: each re-checked every ~0.75 s at 60 fps); `GameHashes` 395452326 on `Game` forces a full
  `CheckAchievements`. Done or failed entries are never re-checked.
- `ColonyAchievementStatus.UpdateAchievement`: `success` = AND of `Success()`, `failed |= Fail()` for every requirement.
  `failed` is sticky and saved, so a requirement whose `Fail()` is momentary (`NoFarmables.Fail = !Success()`) fails the
  achievement for good the first time it is seen; AsteroidSurvived's `NoDuplicantsCanDie` fails at the first death in
  any colony with DLC4 installed (the summary hides it). `success && !failed` -> platform unlock, display, an
  `AchievementEarnedMessage` or the victory sequence.
- **Reading is not free:** `ColonyAchievementTracker.IsAchievementUnlocked` calls `UpdateAchievement` on an unearned
  entry; a display reads `achievements[id].success` / `.failed` (PITFALLS #254). Cheap to read: those two flags and
  `GetProgress`. Expensive `Success()`: `RevealAsteriod` (every cell of the start world), `BuildOutsideStartBiome`
  (every building x every overworld polygon), `AutomateABuilding` (every logic network), `TuneUpGenerator` (every daily
  report); each is the only requirement of its achievement, so take "met" from the status. Side effects in `Success()`:
  `BuildOutsideStartBiome`, `MonumentBuilt`, `ReachedSpace` unlock codex entries (idempotent); several cache counts read
  later by `GetProgress`.
- `Fail()` overrides (the only ways an achievement becomes impossible): `BeforeCycleNumber` (cycle > 100),
  `CalorieSurplus` (unused), `NoFarmables`, `ProduceXEngeryWithoutUsingYList` (key in
  `Game.savedInfo.powerCreatedbyGeneratorType`), `DefeatPrehistoricAsteroid`, `SurvivedPrehistoricAsteroidImpact`,
  `NoDuplicantsCanDie`. Requirements whose progress `AchievementWidget` draws itself (empty or vague `GetProgress`):
  `CritterTypesWithTraits`, `DupesCompleteChoreInExoSuitForCycles`, `DupesVsSolidTransferArmFetch`,
  `ProduceXEngeryWithoutUsingYList`, `MinimumMorale`, `SurviveARocketWithMinimumMorale`; `CoolBuildingToXKelvin` prints
  `float.MaxValue` until a building reports.
- Platform unlock is skipped with `DebugHandler.InstantBuildMode`, `sandboxEnabled` or `Game.Instance.debugWasUsed`
  (the in-colony success is still recorded; the summary's "platform unlocks" banner uses the same test). A HUD list
  built on the same test (the test mod) switched its header and banner with the sandbox toggle, both ways [seen: batch 13].
- The game's display: pause menu -> Colony Summary (`RetiredColonyInfoScreen`, rows from `achievementsPrefab` /
  `victoryAchievementsPrefab`, `AchievementWidget` with `HierarchyReferences` icon, iconBG, iconBorder, nameLabel,
  descriptionLabel, dlc_overlay; `statusSuccessIcon` / `statusFailureIcon` readable from the prefab). Listed when
  `IsCorrectDlcSubscribed && IsCorrectDlcActiveForCurrentSave` and, in a colony, `IsValidForSave()` (cluster tag).
  Icon: `Assets.GetSprite(a.icon)`, else `a.Name`, else "check". Colours: gold (1, 0.635, 0.286) earned, grey 0.69
  otherwise, alpha 0.5 failed. The tooltips call them Initiatives.

## Overlays

`OverlayScreen` (`AC/OverlayScreen.cs`, `OverlayScreen.Instance`): `ToggleOverlay(HashedString mode, bool allowSound = true)`, `GetMode()`, `OnOverlayChanged` (`Action<HashedString>`). Modes are `OverlayModes.<Name>` classes with `static readonly HashedString ID` (`None` = `HashedString.Invalid`, `Oxygen`, `Power`, `Temperature`, `ThermalConductivity`, `Light`, `LiquidConduits`, `GasConduits`, `Decor`, `Disease`, `Crop`, `Harvest`, `Priorities`, `HeatFlow`, `Rooms`, `Suit`, `Logic`, `SolidConveyor`, `TileMode`, `Radiation`, `Sound`, `PathProber`) deriving from `OverlayModes.Mode` (`ViewMode()`, `Enable/Update/Disable`, `GetCustomLegendData`, filters) [code: AC/OverlayModes.cs]. Modes are registered in the private `OverlayScreen.RegisterModes`/`RegisterMode` into a private `modeInfos` dictionary; adding a new overlay needs reflection plus a menu button and legend.

Adding an overlay (written in the test mod project 2026-11-17 for a "where can a Pip plant" overlay; ran in game on 2026-11-18, checked by screenshots):

- Mode: a class deriving from `OverlayModes.Mode` with its own `ID`; register it in a postfix of `OverlayScreen.RegisterModes` through the private `RegisterMode`.
- Cell colours: add a function for the mode's id to `SimDebugView.getColourFuncs` (in a `SimDebugView.OnPrefabInit` postfix). It runs on worker threads, once per visible cell per frame: read a precomputed array only, and fill that array on the main thread in the mode's `Update` (PITFALLS.md #67).
- Menu button: an `OverlayMenu.OverlayToggleInfo` (not a plain `ToggleInfo`) with a non-null tooltip, added to `overlayToggleInfos` in an `OverlayMenu.InitializeToggles` postfix.
- Legend: an `OverlayLegend.OverlayInfo` (`mode`, `infoUnits` = colour swatches and names) added to `OverlayLegend.overlayInfoList` in an `OverlayLegend.OnSpawn` postfix; check it is not already there.
- Status items: `StatusItem.overlayBitfieldMap[modeId]` must have an entry for the new id (`StatusItemOverlays.None` shows none); the game looks every mode up in it.
- `OverlayScreen.mode` throws after a level unload; use `GetMode()`.
- The Rooms overlay legend is built from `Db.Get().RoomTypes` (`OverlayModes.Rooms.GetCustomLegendData`), sorted by
  `RoomType.sortKey` with `List<T>.Sort`: unstable for equal keys, and placed by key across categories (PITFALLS #194)
  [code: AC/OverlayModes.cs:1867; measured: test batches 6-7].

### Range display (the highlighted cells around a building)

`RangeVisualizer` (`AC/RangeVisualizer.cs`) on the selected object, or on the build tool's preview object, is drawn every frame by the camera effect `RangeVisualizerEffect`; there are no per-cell objects. Fields: `OriginOffset`, `RangeMin`/`RangeMax` (the box, in cells relative to the object), `TexSize` (64 x 64: the box must fit), `TestLineOfSight` (default true), `BlockingCb` (`Func<int, bool>`, default `Grid.IsSolidCell`), `BlockingTileVisible`, `BlockingVisibleCb`. With `TestLineOfSight = false`, `BlockingCb(cell)` alone decides whether a cell of the box is hidden, so any shape can be drawn. It is called for every cell of the box every frame: keep it to a set lookup. A mod can add the component when an object is selected (`SelectTool.Select` postfix) or previewed (`BuildTool.OnActivateTool` postfix) and remove it afterwards. [code: AC/RangeVisualizer.cs; used by the test mod's BuildingRanges, ran in game 2026-11-18]

### Materials overlay internals (TileMode)

Read in U60-763325 and checked in the installed 763612 (ilspycmd) for `TileMode`, `OverlayLegend` and
`SimDebugView.GetTileColour`; the test mod's MaterialFinder, built on them, ran in game on 2026-11-18 [code: AC/OverlayModes.cs
TileMode, AC/SimDebugView.cs, AC/OverlayLegend.cs].
- Cells: `SimDebugView.getColourFuncs[TileMode.ID] = GetTileColour` (private static `Color GetTileColour(SimDebugView
  instance, int cell)`): `Grid.Element[cell].substance.uiColour` if the element has any tag in
  `Game.Instance.tileOverlayFilters`, else grey 0.33. Built tiles show through this, because a built tile's cell element
  is its material. Called on worker threads (`UpdateSimViewWorkItem.Run`), every frame, only for cells where
  `Grid.IsActiveWorld(cell)` (PITFALLS #67). A Harmony prefix on it works: the dictionary holds a delegate to the
  patched method.
- Objects: every frame `TileMode.Update` visits `GameScenePartitioner.Instance.pickupablesLayer` and
  `.completeBuildings` in the visible extents and calls the private `AddPrimaryElement(PrimaryElement, Extents,
  bool isFogOfWarEnabled)`, which skips objects already in `layerTargets` (a `HybridListHashSet<PrimaryElement>`) and
  objects whose element has no tag in `tileOverlayFilters`. Targets are re-highlighted every frame by
  `UpdateHighlight(..., highlightConditions, BringToFrontLayerSetting.Conditional, targetLayer)`; destroyed or
  off-screen targets are reset and dropped there; `Disable` resets every target (`DisableHighlightTypeOverlay`:
  highlight colour clear, layer 0).
- `highlightConditions` is a private non-readonly `ColorHighlightCondition[]` (one entry: colour = the element's
  `uiColour`, condition = `KBatchedAnimController.IsVisible()`). With `Conditional`, a target whose condition is false
  goes back to layer 0 with no highlight colour, i.e. the overlay's greyed look. Replacing the array in a `TileMode`
  constructor postfix (wrapping the vanilla delegates) changes what the overlay highlights with no per-frame tinting of
  your own, and the game restores everything on exit.
- Legend: TileMode's legend is the generated kind (`legendFilters`: the category `ToolParameterMenu`, instantiated under
  `OverlayLegend.diagramsParent.transform.parent` and `SetAsFirstSibling`). The legend measures itself once and then
  disables its layout group: call `ConfigureUIHeight()` again after adding or resizing anything, and remove your own
  children in a `SetLegend(OverlayModes.Mode mode, bool refreshing = false)` postfix (PITFALLS #169).
- `OverlayModes.ModeUtil.GetHighlightScale()` is the overlays' shared pulse (0.5..1, a sine of `Time.unscaledTime * 4`),
  used for the hovered pipe network.
- `FilteredDragTool` swaps in an overlay filter only for Power, Liquid/Gas conduits, Solid conveyor and Logic: the
  Deconstruct tool is unrestricted in the Materials overlay. `CameraController.CameraGoTo(pos, speed, playSound)` zooms
  to orthographic size 10; `GameUtil.FocusCameraOnWorld` does a star wipe and adds a "return" button.

## Draw depth (scene layers)

- Depth is the z of the object's position: `Grid.GetLayerZ(layer) = -HalfCellSizeInMeters - CellSizeInMeters * (int)layer * LayerMultiplier`.
  Order from back to front includes `Backwall` 1, `Gas` 2, gas/liquid/solid conduits and bridges 3 to 9, `Wires` 10,
  `WireBridges` 11-12, `LogicWires` 13, `LogicGates` 14-15, `InteriorWall` 16, `GasFront` 17, `BuildingBack` 18,
  `Building` 19 [code: AC/Grid.cs SceneLayer, GetLayerZ].
- A completed building is put at `Grid.GetLayerZ(Def.SceneLayer)` in `BuildingComplete.OnPrefabInit` and again in
  `OnSpawn` (`Grid.CellToPosCBC(cell, Def.SceneLayer)`), so a mod that moves a building in depth must do it after
  `OnSpawn` [code: AC/BuildingComplete.cs].
- Sprite batches are keyed by the controller's z (`BatchKey` uses `controller.GetZ()`), so any z works, not only the
  enum's steps. After changing z, `KBatchedAnimController.ValidateRegistration()` (private) re-registers the
  controller; `SetSceneLayer(layer)` does both for an enum layer [code: FP/BatchKey.cs, AC/KBatchedAnimController.cs].
- The gas tint is one plane drawn twice, at `Gas` and at `GasFront` [code: AC/TerrainBG.cs]. Seen in game: Drywall moved in
  front of the pipe layers (the test mod's DrywallHidesPipes) loses most of the gas tint over it, since only the `GasFront`
  pass still covers it (PITFALLS #155; accepted by the owner).
- Buildings never set `KBatchedAnimController.sceneLayer` (the field keeps its default); their depth is only the
  transform z from `BuildingComplete.OnSpawn`. `SetSceneLayer(layer)` after `OnSpawn` moves one; the test mod draws a tube
  behind the ladder it crosses this way (buildings-placement-and-build-menu.md "Object layers and replacement").
  [code: AC/KBatchedAnimController.cs, AC/BuildingComplete.cs]

## Resource panels (pinned resources, All Resources)

Read from U60 code for the test mod (CritterInventory); the mod's rows ran in game on 2026-11-18 (rows vs a census, pins, births and deaths, world switch); `WorldInventory.GetPickupables` lists only reachable items (PITFALLS #137) [code: AC/PinnedResourcesPanel.cs, AC/AllResourcesScreen.cs, AC/WorldInventory.cs].
- Live UI: `PinnedResourcesPanel` (right edge: pinned, "notify" and newly discovered items; `IRender1000ms`, refreshes only while its header toggle is expanded) and its "See all" window `AllResourcesScreen` (`ShowOptimizedKScreen`; `ISim1000ms` -> `RefreshRows` only while shown, `ISim4000ms` -> charts). `ResourceCategoryScreen` is dead code (PITFALLS.md #101).
- Rows are keyed by `Tag`. Categories come from `GameTags.MaterialCategories`, `CalorieCategories`, `UnitCategories` (`AllResourcesScreen.allowDisplayCategories`); their members from `DiscoveredResources.GetDiscoveredResourcesFromTag`. Amounts: `WorldInventory.GetAmount(tag, includeRelatedWorlds: false)` / `GetTotalAmount`; kcal through `WorldResourceAmountTracker<RationTracker>`. Unit per tag: `AllResourcesScreen.units` (`Dictionary<Tag, MeasureUnit>`); `PinnedResourcesPanel.RefreshLine` returns early for a tag not in it.
- Pins and notify flags are per world: `WorldInventory.pinnedResources` / `notifyResources` (`HashSet<Tag>`, saved with the world). The pinned panel shows a row for every tag in them, whatever the tag.
- Clicks: a pinned row calls `worldInventory.CreatePickupablesList(tag)` then `SelectTool.Instance.SelectAndFocus(pos, KSelectable)` with an index that increments per click; an All Resources row toggles the pin (the row's `MultiToggle` shares the PinToggle's `onClick`).
- Row prefabs (`HierarchyReferences` names): pinned `linePrefab`: Icon, NameLabel, ValueLabel, PinToggle, NotifyToggle, NewLabel. All Resources `resourceLinePrefab`: Icon, NameLabel, PinToggle, NotificationToggle, AvailableLabel, ReservedLabel, TotalLabel, Chart (SparkLayer); `categoryLinePrefab`: NameLabel, the same labels and Chart, and `FoldOutPanel` whose `container` holds the child rows.
- Ordering: `PinnedResourcesPanel.SortRows` puts rows last with `SetAsLastSibling`, then `clearNewButton` and `seeAllButton`; the container is a `QuickLayout` that re-lays children only when the active-child count changes, so call `rowContainerLayout.ForceUpdate()` after reordering. `AllResourcesScreen.SpawnRows` re-sorts category rows by name each time it runs (on discovery and on `ActiveWorldChanged`). Both panels subscribe `Populate` to `GameHashes.ActiveWorldChanged` (1983128072) on `Game.Instance`.
- `Def.GetUISprite(Tag)` on a critter prefab picks the `<symbolPrefix>ui` anim symbol, so morphs get their own icon. Counting critters for such rows: rooms-plants-critters.md "Enumerating critters".

## Skills screen

Read from U60 code for the test mod (SkillQueue); the mod's patches ran in game on 2026-11-18 (shift-click through the real `SkillWidget` handlers, point gain, Skill Scrubber reset; PITFALLS #142) [code: AC/SkillsScreen.cs, AC/SkillWidget.cs, AC/SkillMinionWidget.cs, AC/ManagementMenu.cs].
- `SkillsScreen.GetMinionIdentity(IAssignableIdentity, out MinionIdentity, out StoredMinionIdentity)` resolves a row (a `MinionAssignablesProxy` or a `MinionIdentity`) to the live or stored Duplicant. The instance is the private `ManagementMenu.Instance.skillsScreen`.
- `SkillsScreen.RefreshAll()` refreshes every widget; setting the private `dirty = true` makes `Update` do it next frame while the screen is shown. The screen hides skill widgets whose `requiredDuplicantModel` differs from the selected Duplicant's model.
- `SkillWidget.Refresh(string)` and `SkillMinionWidget.Refresh` rebuild their tooltip with `SetSimpleTooltip` first, so a postfix can append lines without duplicating them.
- `SkillWidget.OnPointerDown` only plays "HUD_Click" or "Negative"; `OnPointerClick` (left button) learns the skill. Shift is read with legacy `Input.GetKey(KeyCode.LeftShift/RightShift)`, as the game's `DevPanel` does. Learning rules: attributes-traits-skills-effects.md "Skills and perks".

## Management-menu screens and the screen stack

- Close a ManagementMenu screen (Skills, Research, ...) with `ManagementMenu.Instance.CloseAll()`, never
  `KModalScreen.Deactivate` (which destroys it while the menu keeps the reference; PITFALLS #149) [measured: 2026-11-18].
- `KScreenManager.screenStack` does not hold every visible screen: `WorldSelector` is never in it, `DetailsScreen` only
  while something is selected. Several screens share one layout-group ancestor (`TopRight`: world selector, overlay
  menu, diagnostics, resources; `BottomPanelRight`: details panel and tool menu), so a mod that moves panels must key
  them by the moved object's path under its canvas, not by screen type (PITFALLS #154) [measured: the test mod's DraggableUI,
  2026-11-18].

## Research queue and the Research screen

Read in U60-763325 for the test mod's ResearchQueue, which ran in game (batch 10) [code: AC/Research.cs, AC/ResearchScreen.cs,
AC/ResearchEntry.cs, AC/ResearchScreenSideBar.cs]. How techs gate buildings: db-configs-and-buildings.md "Research".
- The trees are TextAssets `TechTree_Generated` / `TechTree_Expansion1_Generated` (graphml) in
  `OxygenNotIncluded_Data/resources.assets`, readable as text. Tier = longest prerequisite chain + 1 (`Techs.GetTier`),
  cost from `TECH_TIERS[tier]`. A Tech created in code with no node is removed by `Techs.Load`: `HighPressureForging`
  (Diamond Press) is not in the base-game tree. [measured: the tree files; code: AC/Database/Techs.cs]
- `Research.Instance` keeps `private List<TechInstance> queuedTech`: the target plus its incomplete prerequisites
  (`AddTechToQueue`, recursive over `Tech.requiredTech`), sorted by `Tech.tier` in `SetActiveResearch`.
  `activeResearch = queuedTech[0]`, `GetTargetResearch()` = the last entry. Only the target id is saved
  (`saveData.targetResearchId`); `OnDeserialized` rebuilds the queue with `SetActiveResearch(target)`.
- `SetActiveResearch(tech, clearQueue)` rebuilds the queue only when it is empty (or `clearQueue`), otherwise it only
  re-sorts; `SetActiveResearch(null)` clears it. Every call fires `ActiveResearchChanged` (-1914338957) on each research
  center and on the Research object, with `queuedTech` itself as data.
- `CheckBuyResearch` (after points are added, and inside `SetActiveResearch`) buys `activeResearch` and calls public
  `GetNextTech()`: removes `queuedTech[0]`, then `SetActiveResearch(last)` or `SetActiveResearch(null)`. The queue is
  empty after `GetNextTech` exactly when the target is done, a good "target complete" hook; it can recurse.
- `CancelResearch(tech)` always calls `SetActiveResearch(null)` first: cancelling any queued tech, even a prerequisite,
  clears the whole queue. `CompleteQueue()` (debug instant research) loops while `queuedTech.Count > 0`, so a mod that
  refills the queue in `GetNextTech` makes it complete everything queued. `Tech.IsComplete()` is a linear search.
- The screen (`ManagementMenu.researchScreen`, private) is created at colony load and hidden with `canvasGroup.alpha =
  0` (`IsScreenActive()` reads the alpha); it receives events while hidden. Entries: `ResearchScreen.entryMap`
  (`Dictionary<Tech, ResearchEntry>`); a click is a `KToggle.onClick` rewired by `ResearchEntry.QueueStateChanged(bool)`
  (selected and incomplete -> `OnResearchCanceled`, unselected and incomplete -> `OnResearchClicked`, which calls
  `SetActiveResearch(targetTech, clearQueue: true)`; complete -> nothing).
- The screen never deselects on `OnActiveResearchChanged`; it only selects the new queue. Deselection walks the old
  queue (`ResearchScreen.CancelResearch()`) or the old target's whole `requiredTech` tree (private `SetActiveResearch`,
  `currentResearch` field). A mod that keeps more entries selected must re-apply `QueueStateChanged` to every entry.
- The entry tooltip is on `researchName` (a LocText child), set once in `SetTech`; `ToolTip.toolTip` is setter-only:
  read with `GetMultiString(0)` / `GetStyleSetting(0)`, add lines with `AddMultiStringTooltip`. The side bar's project
  list (`ResearchScreenSideBar.projectTechs`, `MultiToggle` state 0 available, 1 queued, 2 complete) is refreshed by
  private `RefreshWidgets()`, only from its `OnSpawn` and `OnShow`.

## Printing Pod timing (`Immigration`)

[code: AC/Immigration.cs, AC/Telepad.cs, AC/ImmigrantScreen.cs; prefab values read from the 763612 asset files; read for
The test mod's PrintRefund, which ran in game (batch 10)]
- One `Immigration` singleton (`Immigration.Instance`, on the Game prefab) holds the single print countdown for every
  Printing Pod on every world: `float[] spawnInterval`, `int[] spawnTable` (Unity-serialized on the prefab),
  `[Serialize] float timeBeforeSpawn`, `bImmigrantAvailable`, `spawnIdx`. Prefab values: `spawnInterval = [1500, 1800]`
  s, `spawnTable = [1, 1]`: the first offer comes after 2.5 cycles, every later one 3 cycles after the previous was
  accepted or rejected. No code writes `spawnInterval`; no difficulty setting changes it.
- `Sim200ms` counts down only while at least one `Telepad` is operational, clamps at 0, then sets
  `bImmigrantAvailable`. `EndImmigration()` clears it, `spawnIdx++`, and resets `timeBeforeSpawn` to
  `spawnInterval[min(spawnIdx, len-1)]`. Accept (`Telepad.OnAcceptDelivery`) and reject (`Telepad.RejectAll`) both call
  it. `Telepad.Update`'s "Duplicants left" branch (`GetTimeRemaining() < -120`) is dead code (the countdown is clamped).
- Reject All path: `ImmigrantScreen.OnRejectAll` (shows `rejectConfirmationScreen`) -> `OnRejectionConfirmed` ->
  `ClearRejectedShuffleState` -> `telepad.RejectAll` -> `EndImmigration`. The Printerceptor
  (`HijackedHeadquarters` intercept) also calls `ClearRejectedShuffleState` and then `EndImmigration` a second time
  (`spawnIdx` advances by 2), and the dev tool's "Shuffle Options" goes through `OnRejectionConfirmed`: patch
  `OnRejectionConfirmed` to catch only the player's reject. The Telepad side screen's "View Duplicants" button is
  interactable only while an offer exists. The confirmation body is a `LocText` with key
  `STRINGS.UI.IMMIGRANTSCREEN.CONFIRMATIONBODY`; at 2560x1440 its rect (364.5 x 56.9 px) holds exactly three 19-px
  lines, two used by the game's text, and a fourth runs under the "Reject All" button [seen: batch 10].
- `GameUtil.GetFormattedCycles(seconds)` gives "N.N cycles" above 100 s and a seconds string below;
  `GameUtil.GetFormattedPercent` rounds to whole percents at 1 % and above (1.25 shows "1%"; PITFALLS #223).

## Duplicant selection screens (colony start, Printing Pod)

Read in U60-763325 (identical signatures in 763612) for the test mod's DupeGeneration, which ran in game on 2026-11-18
[code: AC/CharacterSelectionController.cs, AC/CharacterContainer.cs, AC/ImmigrantScreen.cs, AC/MinionSelectScreen.cs,
AC/CarePackageContainer.cs]. The data behind a card: attributes-traits-skills-effects.md "Duplicant generation".
- `CharacterSelectionController.InitializeContainers` (virtual, not overridden) creates the cards only when `containers`
  is empty: start screen 3 Duplicants; Printing Pod with care packages enabled (`CustomGameSettings` CarePackages ==
  "Enabled") `Random.Range(0, 101) <= 70 ? 1 : 2` packages and `4 - packages` Duplicants, else 3 Duplicants. Care
  package cards get a random sibling index. The pod's cards persist between openings until accepted (`OnProceed`) or
  rejected (`ClearRejectedShuffleState`); `ImmigrantScreen.Initialize(Telepad)` runs at every opening and calls
  `SetReshufflingState(false)` on each Duplicant card.
- `CharacterContainer`: the reroll button and the interest/model filters always call `Reshuffle(is_starter: true)`
  (PITFALLS #167). `SetReshufflingState(bool)` shows or hides the reroll button, interest filter and model filter (the
  last only with DLC3). `SetMinion(stats)` redraws but also deselects the card and resets its outfit; to redraw without
  side effects destroy `animController`, then `SetAnimator()`, `SetInfoText()`, `StartCoroutine(SetAttributes())`.
  `OnNameChanged` writes the name into the shared `Personality` resource. The static `containers` keeps every card ever
  spawned (destroyed ones compare `== null`).
- After `GenerateCharacter` the select button gets a plain handler even when another card is chosen (crash route,
  PITFALLS #167); `CarePackageContainer` tests selection against the wrong object (PITFALLS #168) and its
  `reshuffleButton` is never wired.
- Sort keys: `KModalScreen` 100, `CharacterContainer` 50; a PLib `PDialog` over these screens needs `SortKey > 100`
  (PLib's own options dialog uses 150). `Assets.GetSprite("icon_gear")` is a game sprite (MinionTodoSideScreen).
  Card colours: `Constants.WARNING_COLOR` / `POSITIVE_COLOR` / `NEGATIVE_COLOR`.
- Seen in game (2026-11-18, 2560x1440): showing the reroll row at the pod covers the title "Select a Blueprint" (#160);
  the pod screen is still inactive in `InitializeContainers`, so `GetComponentInParent<Canvas>(true)` is needed (#161);
  six full-size pod cards need about 2060 px and fit (#161); the care-package reroll button's tooltip is overwritten by
  `ToolTip.UseFixedStringKey` unless cleared (#159).

## New-game destination screen

Read in U60-763325 for the test mod's ClusterSetup, which ran in game on 2026-11-18 (batch 5) [code:
AC/ColonyDestinationSelectScreen.cs, AC/DestinationSelectPanel.cs, AC/ColonyDestinationAsteroidBeltData.cs,
AC/AsteroidDescriptorPanel.cs, AC/DestinationAsteroid2.cs]. What the traits mean for generation: worlds-clusters-dlc.md.
- Every trait the screen shows (asteroid rows, selected-asteroid panel, whole-cluster panel, base-game panel) goes
  through `ColonyDestinationAsteroidBeltData.GetWorldTraits`, which calls `SettingsCache.GetRandomTraits` with the seed
  and the world's index in the mutated layout, the same call world generation makes.
- `ColonyDestinationAsteroidBeltData` caches its descriptor lists; `DestinationSelectPanel.SelectCluster` calls
  `ReInitialize` (clears them), and `ColonyDestinationSelectScreen.RefreshRowsAndDescriptions()` (public) calls
  `SelectCluster`. In Spaced Out it then calls `AsteroidDescriptorPanel.RefreshAsteroidLines`, which ends in
  `SelectWholeClusterDetails`: the selected asteroid is lost (`SelectAsteroidInCluster(World, data, panel)`, private,
  re-selects). It keeps its own `startWorld` (set once in the constructor) for sprite, name and traits;
  `RemixClusterLayout` lists the other worlds from the mutated layout, skipping `startWorldIndex`.
- `DestinationSelectPanel.asteroidData` (private) holds one `ColonyDestinationAsteroidBeltData` per cluster of the chosen
  category, keyed by cluster id; `destinationMapPanel` is a `[MyCmpReq]` private field of the screen.
- `AsteroidDescriptorPanel.SetTraitDescriptors(List<IList<AsteroidDescriptor>>, bool, List<Tuple<string,Sprite>>)` is the
  overload every trait list ends in; trait rows are direct children of the panel (one set) or of category widgets
  (several sets). Insert extra rows before the trait rows (PITFALLS #180).
- The big asteroid picture (`DestinationAsteroid2.SetAsteroid`) returns early for the same cluster, and assigning
  `AnimFiles` to its already-playing `KBatchedAnimController` does nothing: use `SwapAnims` [measured: 2026-11-18].
- `MinionSelectScreen.SetDefaultMinionsRoutine` reads the cached cluster (`startingMinions`, `IsAquaticStartWorld`).
- The seed code cannot carry a mod's choices (PITFALLS #176).
- Story Traits rows of the trait panels come from `StoryContentPanel.GetActiveStories()`; `ReInitialize(seed)` runs on
  every seed or cluster change, the hook for re-checking mod settings per seed (worlds-clusters-dlc.md).
- A PLib dialog's scroll pane needs a raycast background or the mouse wheel stops over gaps (PITFALLS #196; fixed in
  the test mod's Customize Cluster dialog, leftovers batch).

## Threshold sensors: where the limit is enforced

All threshold sensors (`IThresholdSwitch`) share `ThresholdSwitchSideScreen`. A value is limited in two places:
`numberInput.maxValue = thresholdSwitch.GetRangeMaxInputField()` in `SetTarget`, and a clamp to `RangeMin`/`RangeMax`
in the private `UpdateThresholdValue`, which every input path (slider, number field, +/- buttons) goes through. The
slider's range comes separately from `GetRanges`. The sensors' `Threshold` setters store what they are given
[code: AC/ThresholdSwitchSideScreen.cs; setters read for pressure, mass, critter count, germ and wattage sensors only].

## Sources

- U60 decompile classes named in each section; for the moved sections see their own code tags.
- The test mod findings 2026-11-17 (PipPlantOverlay, BuildingRanges, CritterInventory, SkillQueue, SensorLimits,
  DrywallHidesPipes) and 2026-11-18 (FpsCounter, MaterialFinder, DupeGeneration, ClusterSetup); the test mod in-game tests
  2026-11-18 (`<mod repo>\tools\README.md`); 2026-11-19 findings (ResearchQueue, PrintRefund,
  AchievementTracker, PerfMonitor) and batches 10-12 (`tools\tests\B11bUi.cs`, `B12Ui.cs`).
