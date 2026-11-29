# Buildings: placement, object layers, build menu, icons and materials

Build: U60-763325 (public_testing, buildid 26714353) for code; in-game observations on U60-763612. Split out of
db-configs-and-buildings.md on 2026-11-18: "Rotation and mounting on any side", "Build menu (plan screen)" and "Material
selector texts" moved here unchanged (code read 2026-11-17 for the test mod); object layers and replacement, placement checks,
build-menu icons and "what a building is made of" added 2026-11-18 from the test mod feature work (code read; the features
built on them, TubeCrossings, BuildableBackwall's icon, MaterialFinder, BetterAirFilters, MaterialProperties, ran in game
on 2026-11-18). 2026-11-18 evening: replacement construction and construction-site status (the test mod leftovers batch,
measured on U60-763612), building skins and U60's Copy Blueprint tool (the test mod's BatchStyles, ran in game), the tech-tier
rule that keeps robots off advanced construction sites (measured). Confidence: high (code paths), medium where a line
says inferred.
Read this when: a building must sit where vanilla forbids it (another building's cell, a wall, a ceiling), you add a
building to the build menu or give it an icon, you change material-selector text, or you need what a building is made of.
Related: db-configs-and-buildings.md (configs, `BuildingDef`, registration), navigation-and-pathing.md (ladders and
tubes for movement), ui-hud-overlays-and-game-screens.md "Draw depth", PITFALLS-game-logic.md #102, #109, #111, #177,
#181-183, #275-278, PITFALLS-seen-in-game.md #138, #148, #162.

## Summary

- Each building claims `Grid.Objects[cell, Def.ObjectLayer]` for its cells (one object per layer per cell); tiles,
  ladders and tubes also claim a `TileLayer`. Replacement (building a tile over a ladder, a better ladder over a ladder)
  is the `ReplacementLayer` / `ReplacementCandidateLayers` / `ReplacementTags` machinery. [code: AC/BuildingDef.cs,
  AC/BuildingTemplates.cs]
- Placement is checked twice: `IsValidPlaceLocation` when the player places, `IsValidBuildLocation` again on the
  construction site; a mod that relaxes one must relax the other (PITFALLS #148, #181).
- Build-menu icons come from the first anim file's `ui` symbol; the build menu sizes them by pixels per unit (PITFALLS
  #138, #177).
- What a finished building is made of: `Deconstructable.constructionElements`, read up to `Def.Mass.Length`.

## Object layers and replacement

[code: AC/BuildingTemplates.cs CreateLadderDef, CreateFoundationTileDef; AC/TravelTubeConfig.cs; AC/ObjectLayer.cs;
AC/BaseUtilityBuildTool.cs; AC/BuildingDef.cs IsValidBuildLocation; AC/Ladder.cs; AC/Deconstructable.cs; read for
The test mod's TubeCrossings; checked against the installed 763612]
- Transit Tube (`TravelTube`): `ObjectLayer.Building`, `TileLayer = TravelTubeTile`, `ReplacementLayer =
  ReplacementTravelTube`, `SceneLayer = BuildingFront`, `BuildLocationRule.NotInTiles`. `ObjectLayer.TravelTube` exists in
  the enum but nothing uses it.
- Ladder, Plastic Ladder (`LadderFast`) and Fire Pole all come from `BuildingTemplates.CreateLadderDef`:
  `ObjectLayer.Building`, `TileLayer = LadderTile`, `ReplacementLayer = ReplacementLadder`, `ReplacementTags =
  {GameTags.Ladders}`, `EquivalentReplacementLayers = {ReplacementTile}`, scene layer `Building`. `LadderBed` (Spaced
  Out) is a 2x2 bed with a `Ladder` component; `LadderPOI` is a prop, not a building. Every foundation tile
  (`CreateFoundationTileDef`, `TravelTubeWallBridge` included) can replace a ladder (`ReplacementCandidateLayers` holds
  `LadderTile`).
- So a tube and a ladder are kept apart only because both want `Grid.Objects[cell, Building]`. Lookups by layer: the
  tube network (`UtilityNetworkManager.tileLayer`), `KAnimGraphTileVisualizer` (tube connections), `TravelTubeEntrance`
  and `BaseUtilityBuildTool.BuildPath` use `TravelTubeTile`; ladders are looked up on `Building` by
  `BipedTransitionLayer` (ladder speed multipliers), `LadderDiseaseTransitionLayer`, `LadderSoundEvent`, `Climacophobic`,
  `Constructable.OnNearbyBuildingLayerChanged` and `AnimTileable` (art tiling). Navigation reads `Grid.HasLadder` /
  `HasPole` / `HasTube` (navigation-and-pathing.md); `Ladder.OnCleanUp` clears `HasLadder` only when
  `Grid.Objects[cell, LadderTile]` is empty.
- Making two buildings share a cell needs three patches: the placement checks (`IsValidPlaceLocation`, and
  `IsValidBuildLocation`, which `Constructable` re-runs on the site and turns into "Invalid building location"), the
  utility drag (`BaseUtilityBuildTool.CheckValidPathPiece` treats any non-`KAnimGraphTileVisualizer` object on the def's
  `ObjectLayer` as invalid and the line is built disconnected there, PITFALLS #181), and deconstruction
  (`Deconstructable.OnCompleteWork` nulls the `ObjectLayer` slot of a `SimCellOccupier` tile-layer building without
  checking who holds it, PITFALLS #183). Write slots through `Grid.Objects[cell, layer]` so partitioner listeners hear
  it (PITFALLS #182).
- Depth: buildings never set `KBatchedAnimController.sceneLayer`; their depth is only the transform z from
  `Grid.CellToPosCBC(cell, Def.SceneLayer)` in `BuildingComplete.OnSpawn`. `SetSceneLayer(layer)` moves one (the test mod
  draws a crossing tube behind the ladder this way; ui-hud-overlays-and-game-screens.md "Draw depth").
- No player layout blueprint/stamp tool exists in 763325 apart from cosmetic "Blueprints" (permits, with U60's Copy
  Blueprint drag tool, "Building skins" below) and the sandbox/debug `StampTool` (templates).

## Replacement construction and construction sites

[code: AC/BuildTool.cs TryBuild (~380-411), AC/BuildingDef.cs, AC/Constructable.cs, AC/FetchListStatusItemUpdater.cs;
read for the test mod's TubeCrossings; in-game lines measured on U60-763612, 2026-11-18]
- Non-instant placement (`BuildTool.TryBuild`): first `def.TryPlace` (`IsValidPlaceLocation` -> area clear on
  `ObjectLayer`). Only if that fails and `def.ReplacementLayer != NumLayers`: `def.GetReplacementCandidate(cell)` (with no
  `ReplacementCandidateLayers`, simply `Grid.ObjectLayers[TileLayer][cell]`), `IsReplacementLayerOccupied`
  (`ReplacementLayer` plus `EquivalentReplacementLayers`), candidate `Def.Replaceable` and `def.CanReplace`
  (`ReplacementTags`), and "different def or different element"; then `TryReplaceTile` (`IsValidPlaceLocation` with
  `replace_tile: true`; sets `Constructable.IsReplacementTile` on the prefab around the instantiate) and
  `Grid.Objects[cell, ReplacementLayer] = site`.
- A replacement site marks only `ReplacementLayer` (`ReplacementLadder` for ladders), never the building layer; its
  re-check is `IsValidBuildLocation(..., replace_tile: IsReplacementTile)` (ladders are `BuildLocationRule.Anywhere`).
- On completion (`Constructable.OnCompleteWork`): `GetReplacementCandidate(cell)` again; a candidate that is not a
  `SimCellOccupier` is deleted and `FinishConstruction` waits for its cleanup (the old part's `Building.OnCleanUp`
  unmarks its layer); then `UnmarkArea(ReplacementLayer)` and `def.Build` marks the building layer. [reported: the test mod
  leftovers findings; the steps match `Constructable.cs` ~631-696]
- Measured: with TubeCrossings on, Ladder -> Plastic Ladder and Fire Pole -> Ladder replacements inside a tube crossing
  were completed by Duplicants (16 and 31 game s after the material lay next to them, priority 9); tube object,
  connections and tube navigation unchanged. An earlier "never completes" result was a test artefact.
- Measured (U60-764025 under Moono, 2026-11-25, the test mod `TileReplaceCheck.cs`): a Tile ordered over a finished
  Ladder, Plastic Ladder and Fire Pole is accepted by the build tool and built by a Duplicant; the ladder is gone from
  `LadderTile`, `Grid.HasLadder`/`HasPole` are cleared, the Ladder/Pole nav entries go and Floor nav appears on top, the
  ladder's full mass drops as debris (Wood 100 kg, Polypropylene 50 kg, Copper 100 kg). The reverse (ladder over a tile)
  stays not vanilla.
- Measured, same session: Tile / Insulated Tile built over the middle Airflow Tile of a row of 5 (by a Duplicant, and with
  instant build), with the cell at x = 16k-1, x = 16k and y = 16k (render-chunk borders), and again after save and load:
  the mesh `BlockTileRenderer` last drew matches `GetConnectionBits` on every tile (connected to both neighbours). No
  "isolated tile" rendering defect in U60.
- Instant-build replacement over a `SimCellOccupier` tile (`BuildTool.InstantBuildReplace`, debug or sandbox instant
  build) leaves `Grid.Foundation[cell] = false` under the new tile until the next load: the old tile is removed with
  `Object.Destroy`, not as a replacement, so its `BuildingComplete.OnCleanUp` (`!WasReplaced()`) clears the flag after
  the new tile's `def.Build` set it. Rendering is unaffected; the normal (Duplicant-built) path keeps the flag.
- A site's facade becomes the building's: `Constructable` passes `GetComponent<BuildingFacade>().CurrentFacade` to
  `Def.Build` [code: AC/Constructable.cs:268].
- "Insufficient Resources" on a site is `BuildingStatusItems.MaterialsUnavailable`, set by `FetchListStatusItemUpdater`
  when the world inventory (`WorldInventory.GetAmount(tag, includeRelatedWorlds: true)`, fed by reachable pickupables)
  is below the remaining need. It says nothing about the site itself; "Awaiting Delivery" (`WaitingForMaterials`) is the
  normal waiting state. [code: AC/FetchListStatusItemUpdater.cs:118-151]
- **Sites above tech tier 2 are Duplicant-only.** `Constructable.OnPrefabInit` sets `requireMinionToWork = true` when
  `Db.Get().TechItems.GetTechTierForItem(def.PrefabID) > 2`, and `WorkChore` then adds `ChorePreconditions.IsMinion`.
  Robots never build such sites whatever skill-perk check passes (Conveyor Rail is one). Measured: a Rover granted
  ConveyorBuild failed the rail's build chore on `IsMinion`; with that precondition removed it built the rail in 4 s.
  [code: AC/Constructable.cs:321-325, AC/WorkChore.cs:134-136; measured: test batch 7, U60-763612]
  (robots-bionics-and-remote-work.md).

## Placement checks

- `BuildingDef.IsValidPlaceLocation` alone accepts cells where the finished building then reports "Missing Tile";
  also require `IsValidBuildLocation` (PITFALLS #148) [measured: the test mod's harness `Kit.FindPlaceableCell`, 2026-11-18].
- `CheckBaseFoundation` accepts a foundation building under construction below (Changed in U60,
  db-configs-and-buildings.md); foundations are re-checked on every spawn (below, PITFALLS #111).

## Rotation and mounting on any side

Read from U60 code for the test mod (BetterAirFilters); the wall/ceiling-mounted Deodorizer ran in game on 2026-11-18
(rotations, wiring, delivery and a polluted-oxygen run checked by the harness test `AirFilterTest.cs`)
[code: AC/BuildingDef.cs IsValidBuildLocation, CheckBaseFoundation; AC/Rotatable.cs; AC/BuildingLoader.cs].
- `BuildLocationRule.OnFoundationRotatable` with `PermittedRotations.R360` is the game's "mount on floor, wall or
  ceiling" setup (`LogicDuplicantSensor`, `AutoMiner`, `SmallElectrobankDischarger`, Staterpillar connectors).
  `CheckBaseFoundation` checks the cells at `(i, -1)` under the building (`(i, height)` only for `OnCeiling`) and rotates
  each with `Rotatable.GetRotatedCellOffset(offset, orientation)` (`R90 => (y, -x)`, `R180 => (-x, -y)`,
  `R270 => (-y, x)`), so the foundation is: Neutral floor, R90 left wall, R180 ceiling, R270 right wall. A foundation
  cell counts if `Grid.Solid` or it holds a `BuildingUnderConstruction` whose def `IsFoundation`. The failure tooltip is
  `UI.TOOLTIPS.HELP_BUILDLOCATION_FLOOR` (same as `OnFloor`); `KleiPermitDioramaVis` already handles the rule, so skin
  previews do not break.
- `BuildingLoader` adds `Rotatable` to the complete, under-construction and preview prefabs only when
  `PermittedRotations != Unrotatable`: change it in a `CreateBuildingDef` postfix, never later (PITFALLS.md #102).
- `Rotatable` serialises only `orientation`. For odd widths the visual pivot is `(0, 0.5)` (cell centre), so a 1x1
  building rotates in place. Removing the mod drops the unknown `Rotatable` entry on load and the building stays in its
  cell, upright.
- **Foundations are re-checked on every spawn, loads included** (corrected: an earlier version of this file said there
  was no re-check). `RequiresFoundation.Add` (a default KComponent, run when the building spawns) reads
  `def.BuildLocationRule` and the current `Rotatable` orientation (Neutral when there is no `Rotatable`) whenever
  `def.ContinuouslyCheckFoundation`; `BuildingTemplates.CreateBuildingDef` sets that true for every rule except
  `Anywhere`, `Tile`, `Conduit`, `LogicBridge` and `WireBridge`. It then watches the foundation cells and runs
  `BuildingDef.CheckFoundation`. A failure does not move or destroy the building: it clears the Functional flag
  `solid_foundation` (`backwall_foundation` for `OnBackWall`) and shows `MissingFoundation`. So a wall- or
  ceiling-mounted building becomes non-functional after a reload if the mod is removed, or if a mod option stops making
  the def rotatable (no `Rotatable`, Neutral orientation, floor cells checked). With Neutral orientation
  `OnFoundationRotatable` checks exactly the `OnFloor` cells, with the same message (PITFALLS.md #111).
  [code: AC/RequiresFoundation.cs Add, OnFoundationChanged; AC/BuildingTemplates.cs; AC/BuildingDef.cs CheckFoundation]
- Build tool rotation entry points: `BuildTool.CanRotate()` and `GetPermittedRotations()` (both read by
  `BuildToolRotateButtonUI`), `TryRotate()` (rotate key and the button) and `SetToolOrientation(Orientation)` (from
  `PlanScreen.CopyBuildingOrder(Building)`). The "Press O to rotate" hover line in `BuildToolHoverTextCard` tests
  `currentDef.BuildingComplete.GetComponent<Rotatable>() != null` directly, so patching the tool methods does not hide
  it; only the prefab's components decide it. [code: AC/BuildTool.cs, AC/BuildToolRotateButtonUI.cs,
  AC/BuildToolHoverTextCard.cs, AC/PlanScreen.cs]
- Example: `AirFilterConfig` (Deodorizer, 1x1, `OnFloor`) puts its power port, `ElementConsumer` sample cell,
  `ElementConverter` outputs and `ElementDropper` all at the origin cell, so rotating it changes no behaviour.
  [code: AC/AirFilterConfig.cs]

## Build menu (plan screen)

`ModUtil.AddBuildingToPlanScreen(HashedString category, string building_id, string subcategoryID = "uncategorized",
string relativeBuildingId = null, ModUtil.BuildingOrdering ordering = After)` (`AC/ModUtil.cs`; overloads with fewer
args). It finds `TUNING.BUILDINGS.PLANORDER` entry with that category and inserts `(id, subcategory)` into its
`buildingAndSubcategoryData`, after/before `relativeBuildingId` if found (else appended with a warning). Unknown category:
warning, nothing added. Categories (U60 `PLANORDER`): `Base`, `Oxygen`, `Power`, `Food`, `Farm`, `Plumbing`, `HVAC`,
`Refining`, `Furniture`, `Equipment`, `Utilities`, `Automation`, `Conveyance`, `Rocketry`, `HEP`. Subcategory ids:
`TUNING.BUILDINGS.PlanSubcategoryName` enum names (`ladders`, `tiles`, `doors`, `storage`, `producers`, `generators`,
...); vanilla mapping in `TUNING.BUILDINGS.PLANSUBCATEGORYSORTING`.

`GeneratedBuildings.LoadGeneratedBuildings` removes `PLANORDER` entries whose id has no `BuildingDef` after all
buildings registered, and auto-adds ids that were put into the legacy `PlanInfo.data` list only (with a warning). So
adding the entry before or after building registration both work; it must happen before the plan screen UI is built
[inferred]. `AddBuildingToHotkeyBuildMenu` is `[Obsolete]`. [code: AC/GeneratedBuildings.cs; AC/ModUtil.cs]

A building that must exist but stay out of sight (a feature that is off): a `BuildingDef` whose id is in no tech's
`unlockedItemIDs` gets no `TechItem` (`TechItems.AddTechItem` returns null when `GetTechFromItemID` finds none), and
`TechItems.IsTechItemComplete` / `Techs.IsTechItemComplete` return true for an unknown id. It counts as researched, is
listed nowhere in the research tree, and saved construction orders of it still load (the def is registered); keeping it
out of the build menu needs only `ShowInBuildMenu = false` and no `ModUtil.AddBuildingToPlanScreen`. [code:
AC/Database/TechItems.cs:151-190; used by the test mod for the all-options-off fixes]

## Material selector texts

Read from U60 code for the test mod (MaterialProperties); the mod's added lines ran in game on 2026-11-18. Seen there: the
"Resource Effects" pane appears only while the mouse is over the build panels, and the details panel's "Change
material" has no such pane, only the button tooltips (PITFALLS #140); long lines must stay short in the build menu's
narrow pane [code: AC/MaterialSelector.cs, AC/MaterialSelectionPanel.cs, AC/GameUtil.cs, AC/AdditionalDetailsPanel.cs].
- One `MaterialSelector` per recipe ingredient (three, instantiated by `MaterialSelectionPanel.OnPrefabInit`).
- Material button tooltips: `MaterialSelector.ConfigureMaterialTooltips()` (from `ConfigureScreen`, each time the menu
  shows a building) sets `ToolTip.toolTip = GameUtil.GetMaterialTooltips(Tag)`. That Tag overload has no other caller,
  so it is a safe patch point for the buttons only. Format: `ProperName()`, then `"\n    • " + MODIFIER_FORMAT` lines
  for attribute modifiers (overheat, decor), then `GetSignificantMaterialPropertyTooltips`, which ends with `"\n"`.
- "Resource Effects" pane under the buttons: private `MaterialSelector.SetEffects(Tag)` builds a pooled
  `List<Descriptor>` whose first entry is the header `ELEMENTS.MATERIAL_MODIFIERS.EFFECTS_HEADER`, then calls
  `GameUtil.CollectMaterialDescriptors(Tag, List<Descriptor>)`; the pane shows only if `Count > 1`, and is rebuilt only
  when the selection changes (`OnSelectMaterial`). The Tag overload is called only there; the `Element` overload is also
  used by `DetailsScreenMaterialPanel` and `SelectedRecipeQueueScreen`.
- Building-specific text in that pane goes stale in the details panel. `OnSelectMaterial` calls `SetEffects` only when
  the chosen toggle differs from `selectedToggle`. The build menu destroys all toggles between buildings
  (`ProductInfoScreen.ClearProduct` -> `MaterialSelectionPanel.ClearMaterialToggles`), so it always rebuilds. The
  details panel's "Change material" (`DetailsScreenMaterialPanel.RefreshMaterialSelectionPanel`) calls
  `ConfigureScreen` on the same panel without clearing; `MaterialSelector.ConfigureScreen` keeps toggles still valid
  for the new recipe, so selecting the same material on another building leaves the previous building's text
  (PITFALLS.md #116). Refresh the pane yourself (e.g. a postfix on `ConfigureScreen`) if your text depends on the
  building. Measured in game since (2026-11-18): the details panel's material panel has no effects pane at all
  (`DescriptorsPanel == null`, PITFALLS #140), so the stale text can only reach code that reads the selector's state,
  not the screen; the button tooltips are rebuilt per building. [code: AC/MaterialSelector.cs OnSelectMaterial, ConfigureScreen; AC/DetailsScreenMaterialPanel.cs;
  AC/ProductInfoScreen.cs]
- Vanilla shows overheat/decor modifiers and only qualitative thermal lines
  (`CollectSignificantMaterialPropertyDescriptors`): "High Thermal Conductivity" if TC > 10, "Insulator" if TC < 1,
  "Thermally Reactive" if SHC <= 0.2, "Slow Heating" if SHC >= 1, "Excellent Radiation Shield" if radiation is enabled
  and absorption >= 0.8. No numbers.
- The building being placed: private `MaterialSelector.activeRecipe` -> `Recipe.GetBuildingDef()` (uses
  `Assets.GetPrefab`, which logs if missing). Effective conductivity of a built building is
  `element.thermalConductivity * BuildingDef.ThermalConductivity` (as `AdditionalDetailsPanel` computes it).
- Strings: `STRINGS.UI.ELEMENTAL.{THERMALCONDUCTIVITY, SHC, MELTINGPOINT, VAPOURIZATIONPOINT, FREEZEPOINT, DEWPOINT,
  OVERHEATPOINT}.NAME/TOOLTIP`. The TC and SHC tooltips use named placeholders `{THERMAL_CONDUCTIVITY}`,
  `{SPECIFIC_HEAT_CAPACITY}`, `{TEMPERATURE_UNIT}` filled with `string.Replace`, not `string.Format`. Vanilla
  `AdditionalDetailsPanel` fills `{THERMAL_CONDUCTIVITY}` with the whole "Thermal Conductivity: x" line plus suffix;
  fill it with the number only.
- Unit helpers: `GameUtil.GetDisplayThermalConductivity` / `GetDisplaySHC` convert to the player's unit (divide by 1.8
  in Fahrenheit); `GetThermalConductivitySuffix()` / `GetSHCSuffix()`; `GameUtil.temperatureUnit` is a public static
  field. The `GetFormatted*` versions round to "0.000" (PITFALLS.md #106). `BuildingDef.Name` is link-formatted; strip it
  with `STRINGS.UI.StripLinkFormatting` for tooltips.

## Build-menu icons

[code: AC/Def.cs, AC/BuildingDef.cs GetUISprite (~1876, ~1933), AC/PlanBuildingToggle.cs (~74-87), AC/DetailsScreen.cs
UpdatePortrait, AC/CodexEntryGenerator.cs GenerateSingleBuildingEntry, AC/BuildingLoader.cs; read for the test mod
BuildableBackwallIcon, which ran in game]
- `BuildingDef.GetUISprite(animName = "ui", centered = false)` = `Def.GetUISpriteFromMultiObjectAnim(AnimFiles[0], ...)`,
  cached in `Def.knownUISprites` keyed by (KAnimFile, anim name, centred): two buildings sharing a kanim share the icon
  (PITFALLS #177). Callers: `PlanBuildingToggle.Config` (build menu, cached on the toggle), `PlanScreen`,
  `BuildMenuBuildingsScreen`, `DetailsScreen.UpdatePortrait` (any object with a `Building`, construction sites
  included), the codex entry (page image and entry icon) and the research tree (`BuildingDef.PostProcess` registers
  the method group as the TechItem's sprite delegate).
- Lookups by GameObject, Tag or string go through `Def.GetUISprite(object, string, bool)`, which takes
  `KBatchedAnimController.AnimFiles[0]` directly. To give a building its own icon without its own kanim: prefix
  `BuildingDef.GetUISprite` (match `__instance.PrefabID`) and postfix `Def.GetUISprite(object, ...)` (match the
  GameObject's `KPrefabID.PrefabTag`: `<id>`, `<id>UnderConstruction`, `<id>Preview`).
- Size: the build menu calls `SetNativeSize` and divides by 4, so the sprite's pixels per unit decide the drawn size;
  vanilla icons are native 225-284; a 128 px sprite at 62 ppu fitted (PITFALLS #138) [measured: 2026-11-18].
- Picture sources a mod may reuse: the natural backwall is drawn with the element's own terrain material (no separate
  backwall texture; native-sim-grid-elements.md "Natural backwall"), whose `_MainTex` is a 1024 (some 2048) DXT1
  texture (`sand_stone`, `sedimentary_rock`, `granite`, ...) that is not script-readable (copy by `Graphics.Blit` to a
  `RenderTexture`, PITFALLS #97). Sandstone's layers read as brickwork at icon size [measured: the test mod, 2026-11-18].
  Asset names `biomeIcon*` and `vista_icon_*` also exist [measured: asset name scan; not inspected visually].

## Plan-screen subcategories

- `PlanBuildingToggle.Config` logs the warning "Building X has not been added to plan screen subcategory organization
  in BuildingTuning.cs" when `TUNING.BUILDINGS.PLANSUBCATEGORYSORTING` (static `Dictionary<string,string>`, building id
  -> subcategory name such as `tiles`) has no entry for the building. `ModUtil.AddBuildingToPlanScreen` fills only
  `PLANORDER`: add the dictionary entry yourself (ContainsKey check, before the plan screen is built, e.g. in the
  `GeneratedBuildings.LoadGeneratedBuildings` prefix). Drywall (`ExteriorWall`) is in `tiles`. [code:
  AC/PlanBuildingToggle.cs:80-87, AC/TUNING/BUILDINGS.cs, AC/ModUtil.cs]

## Building skins (facades) and Copy Blueprint

[code: AC/BuildingFacade.cs, AC/CopyCosmeticsTool.cs, AC/CosmeticsPanel.cs, AC/DetailsScreen.cs, AC/Constructable.cs,
AC/BuildingLoader.cs; read for the test mod's BatchStyles, which ran in game on U60-763612]
- `BuildingFacade` is on the complete, under-construction and preview prefabs. `[Serialize] string currentFacade`; null,
  `""` or `"DEFAULT_FACADE"` means the default look. `ApplyBuildingFacade(BuildingFacadeResource, shouldTryAnimate =
  false)` / `ApplyDefaultFacade(shouldTryAnimate)` swap the anims at once (building and same-batch-group children,
  name, `AnimTileable` refresh); `shouldTryAnimate: true` adds the animate-in and a click sound per building.
  `ApplyDefaultFacade` leaves an `Artable` with a non-default stage alone. `OnSpawn` re-applies the saved id.
- The details panel's Blueprint tab (`SidescreenTabTypes.Blueprints`) shows for any target with `MinionIdentity` or
  `BuildingFacade`, construction sites included; its body is `CosmeticsPanel`. Clicking a skin applies it to the
  selected building at once; `FacadeSelectionPanel` lists only `Def.AvailableFacades` whose permit `IsUnlocked()`.
- **New in U60: Copy Blueprint.** `CopyCosmeticsTool` (a `DragTool`, started by the tab's copy button,
  `UI.USERMENUACTIONS.COPY_COSMETICS_SETTINGS`) drags the source's facade onto objects at
  `Grid.Objects[cell, Def.ObjectLayer]` that have a `BuildingFacade` and the same `Def.Tag` (construction sites
  included, they mark the same layer), and Duplicant outfits onto Duplicants. Copy Settings
  (`CopyBuildingSettings`) does not copy facades. A mod adding "apply to all" should not duplicate this tool.
- Build menu: `BuildTool.Activate(def, elements, facadeID)`; `PlanScreen.LastSelectedBuildingFacade` remembers the last
  placed skin. [reported: BatchStyles findings]
- All saved objects of one prefab without a scan: `SaveLoader.Instance.saveManager.GetLists()`
  (`Dictionary<Tag, List<SaveLoadRoot>>` keyed by prefab tag): `def.Tag` gives finished buildings,
  `def.PrefabID + "UnderConstruction"` the sites. There is no `Components` list of construction sites.
  [code: AC/SaveManager.cs:122]

## What a building is made of

[code: AC/BuildingDef.cs Build, AC/Deconstructable.cs, AC/BuildingComplete.cs; read for the test mod's MaterialFinder, which ran
in game]
- `Deconstructable.constructionElements` (`Tag[]`) is set by `BuildingDef.Build` from the chosen ingredients, after
  `Create` and before the building's `OnSpawn` (`BuildingComplete.OnSpawn` already reads entries 1.. for attribute
  modifiers). Empty -> `Deconstructable.OnPrefabInit` fills it with the primary element. Deconstruction returns
  `Building.Def.Mass[i]` per ingredient (`SpawnItemsFromConstruction`), so it stops at `Def.Mass.Length`: buildings
  placed by world generation can list more elements than masses (a POI Bunker Tile: Steel + Sedimentary Rock; PITFALLS
  #162) [measured: 2026-11-18].
- A built tile's cell element is the tile's material, so cell-based views (the Materials overlay) show built tiles
  without looking at the building (ui-hud-overlays-and-game-screens.md "Materials overlay").
- Every complete building is in `Components.BuildingCompletes` (added in `BuildingComplete.OnSpawn`, removed in
  `OnCleanUp`); no game code subscribes to its events (entity-model.md, PITFALLS #178 for subscribing). Counting
  "buildings" from it needs a rule: `BuildingDef.IsTilePiece` (`TileLayer` set) is true for ladders, fire poles,
  farm/hydroponic tiles and doors, so doors need a `Door` check to count. ModTest.sav: 64,345 entries, 10,136
  buildings once tile pieces, wires and the like are left out (11,056 ladders, 6,318 refined wires, 4,283 insulated
  tiles, 4,215 rails, ...) [seen: batch 12].
- `Deconstructable.OnCompleteWork` triggers `GameHashes.DeconstructComplete` (-702296337) before spawning the materials
  and deleting the object; the building's `Storage` drops its contents on `QueueDestroyObject`.
  `ForceDestroyAndGetMaterials` skips the event. [code: AC/Deconstructable.cs]

## Reading a layout from the grid (blueprints)

[code: U60-763796 decompile, read 2026-11-20 for the test mod Blueprints stage A; compiled, not yet run in game]
- **Finding every building in a box:** read `Grid.Objects[cell, layer]` for the box's cells on Building, FoundationTile,
  Backwall, Gantry, LadderTile, TravelTubeTile, the three `*Conduit` and `*ConduitConnection` layers, Wire,
  WireConnectors, LogicWire and LogicGate; de-duplicate by instance and classify by `Building.Def`. The layer an object
  is found on says little: buildings sit on `*ConduitConnection`/`WireConnectors` at their port cells, conduit and wire
  bridges only at their end cells (`MarkArea` skips the footprint for `BuildLocationRule` Conduit, WireBridge and
  LogicBridge), tiles on `Building` (PITFALLS #271, #272). A construction site is on the same layers
  (`Constructable.MarkArea`; `TileLayer` only when free), a replacement site on `ReplacementLayer` instead.
- **Player layers from a def:** `IsFoundation` -> Tiles; `ObjectLayer` Backwall -> Background Buildings;
  `Liquid/Gas/SolidConduit(+Connection)` -> the pipe/rail layers; `Wire`/`WireConnectors` -> Power Wires;
  `LogicWire`/`LogicGate` (gates and the wire and ribbon bridges) -> Automation; `Building`/`Gantry` -> Buildings
  (ladders, doors, tubes, the tube wall crossing is a foundation tile). `FilteredDragTool` maps by `ObjectLayer` only.
- **Utility masks:** `KAnimGraphTileVisualizer.Connections` (L1 R2 U4 D8) on pipes, rails, wires, automation wires and
  tubes, sites included. The anim it plays is `UtilityNetworkManager.GetVisualizerString(mask)`: the letters L, R, U, D
  in that order, "None" for 0, plus "_place" on a site when the kanim has it (`KAnimGraphTileVisualizer.Refresh`).
- **Bridge ends:** wire and logic bridges carry a `UtilityNetworkLink` (`link1`, `link2`, both (-1,0)/(1,0) unrotated);
  conduit bridges (`ConduitBridge`, `SolidConduitBridge`) use the def's `UtilityInputOffset`/`UtilityOutputOffset`.
  Wire limits: `Wire.MaxWattageRating`, `WireUtilityNetworkLink.maxWattageRating`, `Wire.GetMaxWattageAsFloat`.
- **Ports of a def** (for mirroring or power): `InputConduitType`/`UtilityInputOffset`, `OutputConduitType`/
  `UtilityOutputOffset`, `ISecondaryInput`/`ISecondaryOutput` on the BuildingComplete prefab, `RequiresPowerInput`/
  `PowerInputOffset`, `RequiresPowerOutput`/`PowerOutputOffset`, `LogicInputPorts`/`LogicOutputPorts` (def) and
  `LogicPorts.inputPortInfo`/`outputPortInfo` (prefab), `UseHighEnergyParticleInput/OutputPort`. A Power Transformer is
  a `Generator` subclass with a `Battery` whose capacity is `GeneratorWattageRating`.
- **Orientation as drawn:** `Rotatable.GetVisualizerRotation` is -90 x orientation only for `PermittedRotations` R90 and
  R360; FlipH sets `FlipX`, FlipV `FlipY`; pivot (-0.5, 0.5) and offset (0.5, 0) for even widths, (0, 0.5) and 0 for odd
  (`Rotatable.SetSize`); FlipH negates both x values, FlipV sets the offset's y to 1. Buildings are placed at
  `Grid.CellToPosCBC(cell, Def.SceneLayer)`.
- **Block tiles:** `BlockTileRenderer` picks, per cell, the first atlas item whose required neighbour bits are present and
  forbidden ones absent (two 8-digit binary fields before the 4-character extension of the item name; bits UpLeft 0x80
  ... DownRight 1, same def only); the quad grows 0.25 cell on sides without a neighbour and the UVs shrink 1/32 on sides
  with one; unbuilt tiles use `BlockTilePlaceAtlas`. `AnimTileable` buildings (drywall, ladders) hide the
  `cap_left/right/top/bottom` symbols (and their `_fg`, `_place` variants) next to a neighbour with the same tag.
- **Materials a recipe accepts:** each `MaterialCategory[i]` is split on '&' (any of the parts); an element matches when
  `element.tag == t || element.HasTag(t)`, and for `GameTags.MaterialBuildingElements` (wood, fibre, gasket) the prefabs
  with that tag (`MaterialSelectionPanel.Filter`). Stock as the build menu counts it:
  `activeWorld.worldInventory.GetAmount(tag, includeRelatedWorlds: true)`.
- **Facades:** `Db.GetBuildingFacades().TryGet(id)` (namespace `Database`), owned when `PermitResource.IsUnlocked()`
  (Universal rarity is always unlocked); the anim is `Assets.TryGetAnim(facade.AnimFile)`.
- **Capture metadata:** start world `ClusterManager.Instance.GetStartWorld().worldType`, named with `Strings.Get`; cycle as
  shown `GameClock.Instance.GetCycle() + 1`; build `LaunchInitializer.BuildPrefix()` + the `KleiVersion.ChangeList` read by
  reflection (PITFALLS #273); player `DistributionPlatform.Inst.LocalUser.Name` when `DistributionPlatform.Initialized`.
- **Pipe contents:** `Game.Instance.gas/liquidConduitFlow.GetContents(cell)` (element, mass, temperature);
  `solidConduitFlow.GetContents(cell).pickupableHandle` -> `GetPickupable`. `ConduitFlow.GetContents` itself logs an
  error for contents with mass and no temperature (game data, not the caller).
- **Library folder:** `Util.RootFolder()` is `Documents\Klei\OxygenNotIncluded` on Windows through
  `Environment.GetFolderPath(MyDocuments)`, so it follows a redirected Documents folder; elsewhere it is
  `Application.persistentDataPath`. The game's Newtonsoft.Json is version 7 (no `JsonLoadSettings`; `JsonTextReader.MaxDepth`
  works). `System.IO.Compression.DeflateStream` needs MonoPosixHelper, which the Windows install ships
  (`MonoBleedingEdge\EmbedRuntime`); the game itself compresses saves with Ionic.Zlib.

## Placing a layout as build orders (blueprints)

[code: U60-763796 decompile, read 2026-11-20 for the test mod Blueprints stage C; compiled, not yet run in game]
- **The game's own calls, per kind of part.** New site: `def.TryPlace(src, Grid.CellToPosCBC(cell, SceneLayer.Building),
  orientation, elements, facadeID, restrictToActiveWorld)` (`BuildTool.TryBuild` passes its preview object; the utility
  tool, `Reconstructable` and `LaunchPad` pass null, PITFALLS #275). `TryPlace` checks only `IsValidPlaceLocation`
  (layer clear, world, rule-specific tests), never the foundation: a site in mid-air is made and shows "Invalid building
  location" until its floor exists. Replacement: only when `TryPlace` failed and `ReplacementLayer != NumLayers`,
  `GetReplacementCandidate`, no `IsReplacementLayerOccupied` cell, candidate `Def.Replaceable && def.CanReplace`, and a
  different def or primary element, then `TryReplaceTile` and `Grid.Objects[cell, ReplacementLayer] = site`
  (`BuildTool.cs:376-411`). Priority: `Prioritizable.SetMasterPriority` right after the call (the build tools use
  `PlanScreen.GetBuildingPriority()`, drag tools `ToolMenu.Instance.PriorityScreen.GetLastSelectedPriority()`).
- **Utilities** (`BaseUtilityBuildTool.BuildPath`, :439-552): a cell whose `Grid.Objects[cell, def.TileLayer]` already
  holds a utility is not placed again; a finished one gets `UpdateConnections(old | new)`. A new segment is
  `TryPlace(null, ...)` and then `KAnimGraphTileVisualizer.Connections = mask` before it spawns; its `OnSpawn` hands the
  mask to the network manager (`SetConnections`, :55-62), and `FinishConstruction` copies the site's mask to the finished
  segment (Constructable.cs:288-293). So any mask can be given to a new segment, joined or not to its neighbours;
  nothing joins by itself. `UtilityConnections`: Left 1, Right 2, Up 4 (+y), Down 8.
- **Instant build** (`DebugHandler.InstantBuildMode`, or sandbox with the tool's Instant Build on): `IsValidBuildLocation`
  and `IsValidPlaceLocation`, plants uprooted (`Uprootable.CompleteWork(null)`) for the Building layer or the natural
  backwall dug (`SimMessages.Dig(cell, -1, true, true)`) for Backwall, then `def.Build(cell, orientation, null, elements,
  min(def.Temperature, ElementLoader.GetMinMeltingPointAmongElements(elements) - 10), facadeID, false, time)`
  (BuildTool.cs:345-375). A tile built this way is solid only once the sim answers, so a building standing on it fails
  `IsValidBuildLocation` in the same frame (`CheckBaseFoundation` reads `Grid.Solid`, or a `BuildingUnderConstruction`
  foundation, which an instant tile is not).
- **Sites dig for themselves.** `Constructable.PlaceDiggables` (from `OnSpawn`, :676) makes a "DigPlacer" in every
  solid natural footprint cell (and natural backwall under a backwall site) and uproots plants; neutronium cancels the
  site. Replacement sites never dig. Other cells need a dig order of your own (PITFALLS #277).
- **Cancel = the game's Cancel tool**: `go.Trigger((int)GameHashes.Cancel)` (2127324410). Sites delete through
  `Cancellable` (added by `BuildingLoader` when `def.Cancellable`), dig orders through `CancellableDig`; `Constructable`
  clears its material needs on the same event (subscribed in `OnSpawn`).
- **Can this def be built here now** (`PlanScreen.GetBuildableStateForDef`, :1024-1057): `def.IsAvailable()`, research
  (`TechItems.IsTechItemComplete`, skipped in debug instant build and sandbox), `GameTags.Telepad` with a printer in the
  world, `RocketInteriorBuilding` outside a rocket / `NotRocketInteriorBuilding` inside one (`ClusterUtil
  .ActiveWorldIsRocketInterior()`), `UniquePerWorld` with one in the world (`BuildingInventory
  .BuildingCountForWorld_BAD_PERF`), materials. Missing materials never stop a placement: the site waits.
- **Settings carried by a site: `Constructable.reconstructableState`** (`[Serialize] Dictionary<string,string>`,
  Constructable.cs:66-67). Written in vanilla only by `Reconstructable.TryCommenceReconstruct` (:79-90). Read only in
  `FinishConstruction` (:268-275): each `IReconstructableState` of the new building gets the whole dictionary. Vanilla
  implementers: `Filterable` (`"Filterable.selectedTag"` -> `SelectedTag = new Tag(value)`, no validation) and `Grave`
  (`"Grave.dupeName"`, then `state["Grave.anim"]` without a check: a dictionary with the first key and not the second
  throws inside `FinishConstruction`). Other keys are ignored. The new building has not spawned when it is read
  (PITFALLS #276).
- **Tool plumbing.** Escape and right-click with any non-default tool are ToolMenu's (`SelectTool.Instance.Activate()`);
  a tool shows the priority row with `ToolMenu.Instance.PriorityScreen.Show()` in its activation and hides it in its
  deactivation; number keys 1-9/0 set priority (`DragTool.HandlePriortyKeysDown`). Default keys: O is
  `Action.RotateBuilding` (the build tool's rotate/flip), F is `ManageConsumables` (opens a screen), Ctrl+F `Find`,
  Shift+F sandbox flood, Alt+Z debug; Ctrl+Z is unbound (Global.cs:50-247). A new tool can be appended to
  `PlayerController.tools` when first needed (PITFALLS #278); copy `cursor` and the `HoverTextConfiguration` styles
  from `BuildTool` so the card looks native (`HoverTextStyleSettings[1]` is the red warning style the build card uses).

## Sources

- Decompile (U60-763325): `AC/BuildingDef.cs`, `AC/BuildingTemplates.cs`, `AC/BuildingLoader.cs`, `AC/Rotatable.cs`,
  `AC/RequiresFoundation.cs`, `AC/BuildTool.cs`, `AC/BuildToolRotateButtonUI.cs`, `AC/BuildToolHoverTextCard.cs`,
  `AC/PlanScreen.cs`, `AC/PlanBuildingToggle.cs`, `AC/ModUtil.cs`, `AC/GeneratedBuildings.cs`, `AC/TUNING/BUILDINGS.cs`,
  `AC/MaterialSelector.cs`, `AC/MaterialSelectionPanel.cs`, `AC/DetailsScreenMaterialPanel.cs`, `AC/ProductInfoScreen.cs`,
  `AC/GameUtil.cs`, `AC/AdditionalDetailsPanel.cs`, `AC/Def.cs`, `AC/DetailsScreen.cs`, `AC/CodexEntryGenerator.cs`,
  `AC/TravelTubeConfig.cs`, `AC/ObjectLayer.cs`, `AC/Ladder.cs`, `AC/BaseUtilityBuildTool.cs`, `AC/UtilityBuildTool.cs`,
  `AC/Constructable.cs`, `AC/Deconstructable.cs`, `AC/BuildingComplete.cs`, `AC/GroundRenderer.cs`, `AC/AirFilterConfig.cs`.
- The test mod findings 2026-11-17 (BetterAirFilters, MaterialProperties) and 2026-11-18 (TubeCrossings, BackwallIcon,
  MaterialFinder); the test mod in-game tests 2026-11-18. Evening additions: `AC/BuildingFacade.cs`, `AC/CopyCosmeticsTool.cs`,
  `AC/CosmeticsPanel.cs`, `AC/FetchListStatusItemUpdater.cs`, `AC/WorkChore.cs`, `AC/SaveManager.cs`; the test mod
  leftovers, BatchStyles and batch 7 findings. 2026-11-19: `AC/Database/TechItems.cs`, `AC/Database/Techs.cs` (options
  audit fixes), BuildableVacillator findings, test batch 12. 2026-11-20 (U60-763796): `AC/Rendering/BlockTileRenderer.cs`,
  `AC/AnimTileable.cs`, `AC/KAnimGraphTileVisualizer.cs`, `AC/UtilityNetworkManager.cs`, `AC/UtilityNetworkLink.cs`,
  `AC/MaterialSelectionPanel.cs`, `AC/Database/PermitResource.cs`, `AC/ConduitFlow.cs`, `AC/SolidConduitFlow.cs`,
  `FP/Util.cs`, `FP/DistributionPlatform.cs` for the test mod Blueprints.
