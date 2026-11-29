# Pitfalls seen running mods in game (entries 133-166, 184-200, 204-214, 224-244)

Build: **U60-763612** (public_testing); 227 (cause) and 239-244 on the released build **U60-763796** (batches 14-15,
2026-11-19, the performance mod 0.13.1 loaded). Everything here was observed while running the test mod's features in the
real game on 2026-11-18 (seven test batches plus a leftovers batch, 2560x1440, the harness in
`<mod repo>\tools\`; entries 188-200 from the evening batches 6-7 and the leftovers batch;
204-214 from batches 8-9 on 2026-11-19), or,
where a line says so, in a standalone repro. Split out of PITFALLS.md section 8 on 2026-11-18 and regrouped by topic;
numbers are stable ids, so "PITFALLS.md #NN" references resolve here. Confidence: high (seen), unless a line says why a
cause is only inferred.
Read this when: you write UI, building, chore or worldgen code and want the traps that only showed in game.
Related: PITFALLS.md, PITFALLS-index.md, PITFALLS-game-logic.md (37-68, 94-118, 167-183, 201-203, 215-223, 252-255, read in code),
PITFALLS-performance-and-threads.md, debugging-and-testing.md "Testing aids".

## Mod platform and libraries

133. **PLib mods get no Options button on U60: PLib's shared components are never instantiated.** The PLib registry
     (owned by whichever PLib mod loads first) instantiates POptions, PBuildingManager, PVersionCheck, PLocalization...
     from a Harmony prefix on `KMod.Mod.PostLoad`. The prefix is installed (`Harmony.GetPatchInfo` lists it) but does
     not run when `Manager.Load` calls `PostLoad`; calling `Mod.PostLoad` directly does run it. Seen: `instantiated=False`
     at the main menu, no Options button on any PLib mod. Cause inferred, not proven: `Mod.PostLoad` is a three-line
     method (`DLLLoader.PostLoadDLLs` when DLL content is loaded), most likely inlined into `Manager.Load`, which was
     compiled before the patch (project-setup-and-harmony.md, inlining past patches). Fix used in the test mod
     (`Core\PLibBootstrapFix.cs`): a prefix on `KMod.DLLLoader.PostLoadDLLs` (and a fallback in `OnAllModsLoaded`) that
     finds the `PRegistryComponent` on `Global.Instance.gameObject` and invokes its private static `ApplyLatest` once
     (it is idempotent). This also starts the other PLib components of every PLib mod (Airlock Door's buildings, version
     check). [measured: 2026-11-18; code: AC/KMod/Manager.cs:696, AC/KMod/Mod.cs:809] (community-libraries.md)
136. **Publicized assemblies: event + backing field ambiguity and protected overrides.** Same as #10 and #63 (CS0229 on
     `DiscoveredResources.Instance.OnDiscover +=`, CS0507 on `OnCmpEnable`); without a `DoNotPublicize` entry, override
     with `public` and subscribe through `typeof(T).GetEvent(name).AddEventHandler`. [measured: the test mod build]
157. **A caught `StackOverflowException` kills the game natively.** Mono turns a main-thread stack overflow into a
     managed exception; if a `catch (Exception)` catches it (a patch's try/catch, a harness's request loop), Mono's
     guard-page restore (`_resetstkoflw`, entered with a misaligned stack) faults a moment later: Windows "Application
     Error", `ntdll.dll` fault offset `0x40672` (`movaps` in `RtlDosApplyFileIsolationRedirection_Ustr`, exception
     parameter address `-1`), no Unity crash folder, nothing in Player.log. So any unbounded recursion on the main thread
     looks like a random native crash, not an exception. Seen with a harness helper that called itself instead of its
     sibling; a deliberate recursion inside try/catch in a test gave the same dump. Measured with the performance mod's JIT flags and
     the Steam overlay active (both on the stack path); not checked without them. The minidump Windows writes to
     `%LOCALAPPDATA%\CrashDumps` names the stack (debugging-and-testing.md "Testing aids").
     [measured: 2026-11-18, 763612, 7 dumps]
196. **A PLib `PScrollPane` without a background colour does not scroll over the gaps between its rows.** The wheel
     event goes to the topmost raycast graphic under the cursor and bubbles up (`ExecuteHierarchy`); a pane with no
     graphic of its own lets the raycast hit the dialog background (an ancestor), so the wheel "stops" whenever a gap is
     under the cursor. Fix: a transparent `Image` (`Color.clear`, `raycastTarget` on) on the pane (measured: no scroll ->
     full scroll in the test mod's cluster dialog). (community-libraries.md)
211. **An in-session load (`LoadScreen`) does not run `OnCleanUp` on the old colony's `KMonoBehaviour`s.** A mod's static
     list of its own components kept the destroyed entries and threw NRE on the next use. Clear static registries when a
     save loads and skip entries that compare `== null`. [seen: batch 9, harness load through `LoadScreen.DoLoad`]
     (save-load-and-serialization.md) Not only in-session loads: `KMonoBehaviour.OnDestroy` skips `OnCleanUp` on every
     scene change (main menu too); clear statics in `OnForcedCleanUp` or on `App.OnPreLoadScene` (save-load-and-
     serialization.md "Leaving a colony") [code: FP/KMonoBehaviour.cs:90-108].

## UI

134. **`KSlider` changes its value on the mouse wheel** (it implements `IScrollHandler`), so in a scroll view the wheel
     edits whatever slider passes under the cursor. Re-implement `IScrollHandler` in a subclass and forward to the parent
     `ScrollRect`. [measured: 2026-11-18]
135. **`ToolTip` defaults to one unwrapped line** (`SizingSetting = DynamicWidthNoWrap`): a long description runs across
     the whole screen. Set `SizingSetting = MaxWidthWrapContent` and `WrapWidth` (480 reads well at 2560x1440).
     PLib's option tooltips have the same default (patched in the test mod's PLib copy, `PUIElements.cs`). [measured: 2026-11-18]
138. **Build-menu icons are sized by `SetNativeSize` / 4**: native size = sprite pixels / pixelsPerUnit * 100. The
     game's icons are native 225-284 (Tile: 142 px at 50 ppu, Drywall: 112 px at 49.8). A 128 px sprite at 128 ppu came
     out a third of its neighbours' size; at 50 ppu it ran into the two-line name below; 62 ppu (native 206) matched,
     with room for the name, as Plastic Ladder's icon has. [measured: the test mod's BuildableBackwallIcon, 2026-11-18]
139. **`Mathf.SmoothStep(from, to, t)` interpolates between from and to**; it is not GLSL `smoothstep(edge0, edge1, x)`.
140. **The build menu's material "Resource Effects" pane is shown only while the mouse is over the build panels**
     (`ProductInfoScreen.CheckMouseOver` -> `ToggleExpandedInfo`); the change-material panel has no such pane at all
     (`DescriptorsPanel == null`), only the button tooltips. [measured: 2026-11-18; code: AC/ProductInfoScreen.cs]
141. **A FlatTagFilter/TreeFilterable side screen cloned outside the details panel** loses the panel's white body (its
     rows have dark text) and its list `Content` is sized by a horizontal `ContentSizeFitter` wider than the mask and
     centred, so the checkbox column is cut off: give it a white background and stretch `Content` to the mask.
     Inside the panel, `FlatTagFilterSideScreen`'s `TitleBox` holds one 24 px line; longer text spills over the tab's
     own title bar (ui-screens-and-side-screens.md "Side-screen panel layout").
145. **`AutomatableSideScreen` never sets its own `target` field** (only `targetAutomatable`). Its title "Automatable
     Storage" shows as the Config tab title whenever it is the first side screen of the building (a Coal Generator),
     not on fabricators (whose recipe screen comes first; see #158). Its first `SetTarget` can run before its `OnSpawn`,
     which then overwrites the checkbox tooltip; reapply custom wording in an `OnSpawn` postfix as well.
149. **Closing a ManagementMenu screen (Skills, Research...) with `KModalScreen.Deactivate` destroys it** while the
     menu keeps the reference; the next toggle throws NRE in `KScreen.Show` and the All Resources screen then opens
     half-built ("_title" values). Use `ManagementMenu.Instance.CloseAll()`.
154. **`KScreenManager.screenStack` does not hold every visible screen**: `WorldSelector` is never in it, and
     `DetailsScreen` only while something is selected. Several screens share one layout-group ancestor (`TopRight`:
     world selector, overlay menu, diagnostics, resources; `BottomPanelRight`: details panel and tool menu), so
     remembering a moved panel by screen type fails; key it by the moved object's path under its canvas.
158. **The details panel titles only the first side screen of each tab** (`DetailsScreen.RefreshTitle` /
     `SidescreenTab.SetTitle` use the `GetTitle()` of the top screen after sorting by `GetSideScreenSortOrder`,
     descending; `CheckShouldShowTopTitle` can hide it). Screens whose prefab has its own title bar
     (`CapacityControlSideScreen/TitleBox`, TreeFilterable) show one anyway, but `SingleSliderSideScreen` has none. Under
     a food storage's filter and capacity screens a mod's `ISingleSliderControl` showed as a bare "0 %" bar. Clone
     `CapacityControlSideScreen`'s `TitleBox` (from `DetailsScreen.Instance.sideScreens[].screenPrefab`) into the slider
     screen, clear the `LocText.key`, and give its `LayoutElement` `flexibleWidth = 1` (the screen's layout sizes
     children to their minimum width).
159. **`ToolTip.UseFixedStringKey` re-reads `FixedStringKey` every time the tip shows**, overwriting `SetSimpleTooltip`
     (the pod's care-package reroll button says "Reroll for a different Duplicant"). Clear the flag first.
160. **The Printing Pod's title "Select a Blueprint" sits under the cards' reroll row**: with the row shown (it is hidden
     at the pod in the base game) only one letter of the title peeks out between two cards.
161. **`GetComponentInParent<Canvas>()` skips inactive objects**: in `CharacterSelectionController.InitializeContainers`
     the pod screen is still inactive, so it returned null; use `GetComponentInParent<Canvas>(true)`. Six pod cards at full
     size need about 2060 px at 2560x1440 (card 300 units, spacing 8, padding 12, canvas scale 1.11): they fit.
193. **Side-screen row prefabs are often inactive.** `FlatTagFilterSideScreen`'s `rowPrefab` is inactive and the screen
     activates rows in its own refresh (`SetActive` per discovered tag); a copy that instantiates rows with
     `Util.KInstantiateUI(rowPrefab, parent)` gets invisible rows. Pass `force_active: true` (or activate them).
     [measured: batch 7; code: AC/FlatTagFilterSideScreen.cs:75-95]
194. **The Rooms overlay legend and the codex order room types by `sortKey` with an unstable sort.** `OverlayModes.Rooms`
     uses `List<T>.Sort`, so equal keys come out in no fixed order (key 2 put a mod room before Washroom, also 2), and a
     mod type is placed by key across categories (key 20 lands after Nature Reserve, not beside its category). No
     integer lies between Washroom (2) and Barracks (3): give a mod type a unique key and accept where it lands.
     [measured: batches 6-7; code: AC/OverlayModes.cs:1867] (rooms-plants-critters.md)

## Buildings, items and chores

137. **`WorldInventory.GetPickupables(tag)` lists only fetchable (reachable) items** (`FetchableMonitor` registers them);
     in a big colony most loose stacks were missing. Walk `Components.Pickupables` for "every loose stack".
142. **`MinionResume.ResetSkillLevels` (Skill Scrubber) unlearns prerequisites too**: a list of "skills to learn next"
     whose earlier entries were already learned and dropped is unlearnable after a reset. Re-insert missing
     `priorSkills` before spending points.
143. **`Durability.ConvertToWornObject` creates the worn item and only its `OnPrefabInit` runs inside the call**;
     `OnSpawn` (and with it the `pickupablesLayer` partitioner entry) comes on a later frame, so a `GatherEntries` at the
     spot right after the call does not find it. Catch it in a `RepairableEquipment.OnPrefabInit` postfix while the
     conversion runs. The suit's contents come out through `Storage.DropAll(Vector3, ..., collect_dropped_items)`.
144. **`ConduitConsumer` only takes from the pipe while the building meets `OperatingRequirement`** (Operational by
     default, `alwaysConsume` false). A Super Computer with nothing left to research is never operational
     (`researchSelected` flag), so its pipe never drains; `IsSatisfied` still reads true when the port has liquid.
146. **A seed/egg order of a `SingleEntityReceptacle` is a `FetchChore` to the plot's storage**, so an `Automatable` on
     a farm plot makes planting automation-only too (the FetchChore constructor adds `IsAllowedByAutomation` for the
     destination's Automatable, and `GlobalChoreProvider.UpdateFetches` drops automation-only fetches for Duplicants).
     Exempt it by clearing `fetchChore.automatable` and removing that precondition after `CreateFetchChore`.
148. **`BuildingDef.IsValidPlaceLocation` alone accepts cells where the finished building then reports "Missing Tile"**;
     also require `IsValidBuildLocation`.
150. **A state's `ToggleNotification` / a status item's notification is posted once, on entry** (`Notifier.Add`). Code that
     suppresses notifications must keep the blocked `Notification` objects to post them again later, and must also take
     down the ones already on screen (`NotificationManager.notifications` / `pendingNotifications`, both private);
     the owner's exit calls `Notifier.Remove`, which is the place to forget them. Same for `BuildingHP`'s damage bar:
     `damaged` and `healthy.imperfect` call `ShowProgressBar(true)` only on entry.
151. **The Liquid Tepidizer heats only its own cells** (`StructureTemperatureComponents.ExhaustHeat(extents)`); the
     radius-2 non-solid cells (`GameUtil.GetNonSolidCells`) are what `SpaceHeater.MonitorHeating` reads to decide
     "not enough liquid" / "too hot".
152. **The Mop tool only marks a liquid cell with a solid cell below and at most `MopTool.maxMopAmt` (150 kg)**; a
     shortcut that consumes the cell directly must apply the same test or it bottles whole cells of a lake.
153. **An autosave's coroutine starts only when the save indicator's "working_pre" animation ends**
     (`Game.activatePreCB`, set by `SaveActive`), and then cancels any press that is not yet a drag (0.3 s / 6 px).
     In tests, replace `activatePreCB` with a delegate that keeps the callback to start the coroutine at a chosen frame.
     the performance mod (the owner's multicore mod) replaces `Game.DelayedSave` for autosaves with the same preamble.
156. **`ElementLoader...SpawnResource` / a second item spawned on a cell merges into an existing pile of the same
     element** (temperatures averaged, germs summed); to get several separate piles in a test use non-stacking items
     (e.g. Atmo Suits). Also: `Substance.SpawnResource(pos, ...)` without `prevent_merge` absorbs the new mass into a
     chunk of that element on the cell **even one passed to `Util.KDestroyGameObject` earlier in the same frame**
     (destruction is deferred), so the new mass vanishes with it; pass `prevent_merge: true` or wait a frame.
     [measured: batch 6; code: AC/Substance.cs:130-134]
189. **A filter set from code on a storage spawned the same frame loses undiscovered elements**
     (`TreeFilterable.OnSpawn` -> `RemoveIncorrectAcceptedTags` keeps only `DiscoveredResources` tags), and the bin
     requests nothing. `DiscoveredResources.Instance.Discover(tag, category)` first, or filter after spawn.
     [measured: batch 6; code: AC/TreeFilterable.cs:201-207] (storage-conduits-conveyor.md)
190. **A `FilteredStorage` request never shrinks while it exists**: `OnStorageChanged` re-evaluates only when there is
     no fetch list, so storing items by hand or with `Storage.Store` leaves the full request open (a bin filled to
     990/1000 kg kept its 1000 kg request) until a fetch completes or the filter/capacity changes. Re-trigger it with
     the filter change path if your code fills a bin. [measured: batch 6; code: AC/FilteredStorage.cs:120-127] (storage-deliveries-and-requesters.md)
195. **`Assignable.Assign` of a Bionic booster silently does nothing** unless the booster's assign preconditions pass:
     `OnlyOnBionics`, `HasAvailableSlots` (or the Bionic is the selected object) and the base world check (same world
     or parent world). Check `CanAssignTo` first. [measured: batch 7; code: AC/BionicUpgradeComponent.cs:59-60,
     AC/Assignable.cs:132] (robots-bionics-and-remote-work.md)
199. **Construction sites above tech tier 2 are Duplicant-only** (`Constructable.OnPrefabInit` sets
     `requireMinionToWork`, `WorkChore` adds `IsMinion`): granting a robot the skill perk is not enough. A Rover with
     ConveyorBuild failed the Conveyor Rail's chore on `IsMinion`; without that precondition it built the rail.
     [measured: batch 7; code: AC/Constructable.cs:321-325] (buildings-placement-and-build-menu.md)
204. **Conveyor Loaders and Receptacles are automation-only until the player ticks Allow Manual Use.**
     `Automatable.automationOnly` is `[Serialize] private bool automationOnly = true`; `GlobalChoreProvider.UpdateFetches`
     drops the loader's request for Duplicants before any precondition runs, so a precondition snapshot shows it neither
     failing nor passing (it looked like an unexplained "request never taken" for two test batches). Call
     `SetAutomationOnly(false)` in a test that wants Duplicant deliveries. [measured: batch 8; code: AC/Automatable.cs,
     AC/FetchChore.cs:397-401] (duplicants-brains-chores.md)
205. **The Exosuit Durability perk does nothing when a suit is docked.** On the dock path `Equipment.Unequip` calls
     `slot.Unassign()` first, which fires the unequip event that charges durability, and only then moves `TimeEquipped`
     forward for the perk: 0.9000 with and without the perk after one cycle. A prefix on `Equipment.Unequip` runs in time.
     [measured: batch 9; code: AC/Equipment.cs:132-145] (attributes-traits-skills-effects.md)
206. **`Durability.GetDurability()` on a worn suit grows with wear** (`durability - worn * rate` with a negative rate:
     1.1 after one cycle). Read durability only on an unequipped suit. [seen: batch 9; code: AC/Durability.cs:128-135]
207. **A Remote Worker home at a dock without oil never becomes available again.** `WorkerOilRefiller.OnWorkTick`
     completes only when the robot's 20 kg tank is full, whatever the dock holds, so it sits in
     `uncontrolled.working.fill_oil` (seen: 280 s with no job). Vanilla is safe because a dry dock is not operational; a
     mod that runs the dock dry must end the refill itself. [seen: batch 9; code: AC/RemoteWorkerDock.cs:237-253]
     (robots-bionics-and-remote-work.md)
208. **Workables written for Duplicants break with a robot worker.** `Workable.GetAnim` starts a multitool controller for
     Harvestable/Uprootable on any worker; on the Remote Worker (no `SnapOn`) `StandardWorker.StartWork` logs an error and
     rethrows, the worker stays `Idle` with the workable set and ticks it forever (`WorkTimeRemaining` reached -1270 s).
     `PlantFiberProducer.OnHarvest` and `SeedProducer.CropPicked` throw NRE on a non-Duplicant `completed_by`. After the
     exception, new Remote Workers in the same session never started their state machine (not explained; gone after a
     restart). Strip the multitool step and guard the harvest handlers for robots. [seen: batch 9; code: AC/Workable.cs
     GetAnim, AC/StandardWorker.cs:232-239] (robots-bionics-and-remote-work.md)
209. **Waiving a building's output pipe needs more than `RequireOutputs`.** `ConduitDispenser.ConduitUpdate` sets its own
     Functional flag `output_conduit` (= pipe present) on every conduit tick, separate from `output_connected` /
     `pipesHaveRoom`; set `ConduitDispenser.operational = null` (it then neither touches the flag nor dispenses) as well
     as overriding `RequireOutputs`. [seen: batch 9; code: AC/ConduitDispenser.cs:115-130] (storage-conduits-conveyor.md)
210. **An empty Flower Pot is not decor.** `FlowerVase` without a plant has no `GameTags.Decoration`, so a room criterion
     on decor items fails; a finished sculpture has it. [seen: batch 9] (rooms-plants-critters.md)
162. **Buildings placed by world generation can list more `Deconstructable.constructionElements` than their recipe has
     masses** (a POI Bunker Tile: Steel + Sedimentary Rock, `Def.Mass` one entry; Gravitas walls likewise).
     Deconstruction only returns elements up to `Def.Mass.Length`; anything counting "what a building is made of" must
     stop there too (buildings-placement-and-build-menu.md "What a building is made of").

224. **A building that reuses an entity's Workable must not leave the game's `WorkChore<Workable>` in place.** A
     `WorkChore<T>` keeps the target GameObject and resolves `GetComponent<T>()` later, and `GetComponent<Workable>()`
     returns the FIRST Workable: on a building that is `Deconstructable` (or `Repairable`), not the reused one.
     `GeneShuffler.ActivateChore` does exactly that (fine on the ruin, which has no other Workable): on a buildable
     Neural Vacillator the assigned Duplicant showed "Deconstructing Neural Vacillator" forever (its work time had been
     set to infinity through the same lookup) and the machine was never used. Fix used in the test mod: a prefix that makes the
     errand as `WorkChore<GeneShuffler>` for the building only. [seen: batch 11, 2026-11-19]
225. **An empty Flower Pot and a blank Sculpture are not "decor items" for rooms.** `PlantablePlot` removes
     `GameTags.Decoration` while empty and `Artable` while unpainted, so `RoomConstraints.DECORATIVE_ITEM` fails;
     a Crown Moulding (no art, no plot) keeps the tag. Instant-built test rooms need a real decor item. [seen + code: batch 11]
226. **A queued high-priority emote is usually taken when a delivery's walk ends, not mid-walk, and that ends the
     delivery during "storing".** With the emote only queued, 4 of 7 runs (NoDrop OFF, as with it on in batch 10) ended the
     `FetchAreaChore` at the bin with `ChoreDriver.SignalStop` while storing (`DeliverFail` logged with the load in
     hand); the bin's `FetchList2` object was the same before and after (no re-issued request); EfficientSupply's bin
     top-up at 0 changed nothing. Vanilla behaviour, not a mod effect. The Manual Generator's Generate Power errand exists
     only for a generator nobody is running (`EnergySim200ms`), so a test of "one Duplicant per wheel" needs a free wheel.
     [seen: batch 11]
229. **While a Duplicant works a Workable, its main status is the Workable's worker status, not the chore type's.**
     `StandardChoreBase.Begin` sets the chore type's status item (e.g. a custom "Exercising"), then `Workable.OnStartWork`
     replaces it in the same Main category (Manual Generator: "Generating power"); the chore's own text shows only while
     walking there. [seen + code: batch 11]
## World, navigation and rendering

155. **Drywall moved in front of the pipe layers loses most of the gas tint over it**: gas is drawn twice
     (`TerrainBG`: planes at `SceneLayer.Gas` (2) and `GasFront` (17)); only the front pass still covers it. (Accepted
     by the owner for the test mod's DrywallHidesPipes.)
163. **A Transit Tube Access's stored charge only counts for navigation after `UpdateCharge()`** (it calls
     `Grid.SetTubeEntranceReservationCapacity`) and a nav-grid refresh of its cell; setting `availableJoules` alone left the
     tube unreachable. Entry is `Floor -> Tube` at offset (0, 2) from the access's origin cell.
164. **A Duplicant in a tube whose next cell is removed drops out to the nearest Floor/Ladder** (escape transition);
     this held for a tube cell removed from a ladder crossing too. Removing the cell the Duplicant is already leaving
     has no effect on it. (Mechanism: #182.)
166. **Dupes climbing a ladder alternate between about 0.4 s and 0.8 s per cell** within one climb, with no building
     involved (seen on a plain ladder as much as through a tube crossing): compare climb times only within one climb
     or over many.
186. **Shrinking a starmap's radius can fail every seed.** Each asteroid keeps at least `buffer` free rings around every
     asteroid placed before it, and the last-resort pass still keeps 2; with the start on the centre hex (standard
     clusters) no other asteroid can land on rings 1-2. Scaling a layout's rings down (radius 12 -> 9 put the teleporter
     asteroid's `allowedRings` 3-3 on 2-2) failed generation for every seed ("not all seeds germinate").
     [measured: seed V-SNDST-C-717171; code: AC/ProcGenGame/Cluster.cs:385-444] (worlds-clusters-dlc.md "Starmap
     placement")
187. **A small starmap silently loses points of interest.** A POI that finds no hex only logs `Debug.LogWarning("There
     is no room for a Space POI ...")`: radius 9 with 10 asteroids kept 13 of ~30 POIs and no artifact POI. The
     unmodified clusters already miss 2-6 POI rolls per seed at their own radius. [measured: 2026-11-18; code:
     AC/ProcGenGame/Cluster.cs AssignClusterLocations]
188. **Worldgen template objects do not exist until their cells are revealed.** POI rooms (Gravitas tiles, drywall,
     Security Door) spawn when `Grid.Reveal` takes a cell's `Spawnable` from 0 to > 0; a scan of `Grid.Objects` over
     unrevealed cells reports them empty. To find free space, reveal first, wait a frame or two, then check (a 62x11
     area reported empty held a locked Gravitas room). [measured: batch 6]
200. **`Game.Instance.travelTubeSystem.GetNetworkForCell(cell)` returned null for every tube cell**, plain ones too; it
     is no "tube still connected" check. Use `GetConnections(cell, false)` and `NavTable.IsValid(cell, NavType.Tube)`.
     [measured: leftovers batch] (navigation-and-pathing.md)

227. **Remote Worker on a ladder grid: it shuttles between the bottom ladder cell and the one above, for good.** With the
     RobotNavGrid-derived grid (every floor/ladder move kept, `climb_up_2_1` played as `floor_floor_2_1`), a robot sent
     to a crusher one floor up went down the shaft and then alternated every frame between the bottom ladder cell and the
     cell above in a looping `Ladder->Ladder 0,1` move (nav type Ladder, path length constant, floor valid at the bottom
     cell), never stepping off; no non-looping move stalled and no path failed, so a transition watchdog never fired.
     Same symptom in batches 10 and 11. **Cause (batch 14): the item faller.** The robot has a `Pickupable` and no
     `Health`, so `Pickupable.OnSpawn` leaves `handleFallerComponents` true and `FallerComponents` adds gravity on every
     cell change where the cell under its feet is not solid - every ladder cell. Gravity pulled it down the shaft and
     then fought the looping climb at the bottom (trace: 155 `AddGravity` calls from `FallerComponents.OnSolidChanged`
     in 60 s, path and transition constant). Fix: set `handleFallerComponents = false` in `Navigator.OnPrefabInit` and
     do falling yourself (the test mod: on `NavGrid.OnNavGridUpdateComplete`, `GameComps.Gravities.Add` when neither a ladder
     nor a floor holds the robot). Any non-Health object put on a ladder-capable grid has this trap. With the fix the robot
     climbed one floor up and two down, survived a mid-ladder save/load and ladders removed under it; the test mod's climbing
     is on again (robots-bionics-and-remote-work.md "Remote work"). [seen + code: batches 10-14]
## Native windows over the game (loading screen)

Measured in a standalone repro (a window whose UI thread sleeps, an overlay window on a second thread, real input from
`SendInput`), then used by the test mod's loading screen, which ran in game (OS screen captures, a Duplicant dragged during a
load) [measured: 2026-11-18].

184. **Never give an overlay window an owner or parent on the game's thread.** A cross-thread owner/parent makes Windows
     attach the two threads' input queues (`GetGUIThreadInfo` on the overlay thread then reports the game window as its
     active/focus window). Input is then handed out strictly in order: once one input message waits for the frozen game
     thread, the overlay gets no mouse input until the game pumps again. During a load that happens at once: any key
     press (the game window has the keyboard focus), and every mouse move, because Unity registers raw input on its
     window (a `WM_INPUT` per move). With raw input registered, an owned overlay received no click during a 7 s block;
     every click arrived when the block ended. Use an unowned `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`
     popup (kanim-data-and-loading-screen.md "Loading blocks the main thread").
185. **A hidden layered window that answers `WM_PAINT` with `ValidateRect` gets `WM_PAINT` again at once, forever**, so
     a `while (PeekMessage(...))` loop never ends. Use `BeginPaint`/`EndPaint`, and bound the messages handled per frame.

## Test harness only

147. **Finished utilities built with `BuildingDef.Build` are not joined** to their neighbours, and setting
     `UtilityNetworkManager.SetConnections` by hand produced a broken flow graph (`ConduitFlow.BuildNetworkTask`
     ArgumentOutOfRangeException). Drag them with `UtilityBuildTool` and instant build instead (the test mod's harness
     `Kit.DragUtility`).
165. **`DragTool`-driven `BuildTool` activated from code without the build menu throws NRE in `PostProcessBuild`** for
     non-instant builds (`PlanScreen` priority lookup); the construction site is placed before it.
191. **Instant-built "plastic" buildings default to Solid Visco-Gel** (`BuildingDef.DefaultElements()`), which melts at
     once at 293 K: an instant-built Remote Worker Dock vanished in 0.4 s and dropped its storage. Pass Polypropylene.
     [measured: batch 7]
192. **A test lab carved near the top of an asteroid vents its air.** Cells in a `SubWorld.ZoneType.Space` zone without
     a backwall are open to space; build `ExteriorWall` behind every cell. Small sealed rooms and a grounded rocket
     interior (no air) also run out of oxygen within minutes; seven test Duplicants suffocated before this was found.
     [measured: batch 7]
197. **`EventSystem` is ambiguous in test or mod code**: the game has a global type `EventSystem`; write
     `UnityEngine.EventSystems.EventSystem.current`. [measured: leftovers batch]
198. **A Bionic Duplicant out of power runs `BeOffline` and takes no errands**: a delivery or work test that picks "any
     Duplicant" can wait forever. Pick a standard one (`Db.Get().Amounts.Calories.Lookup(minion) != null`).
     [measured: batch 6]
212. **Killing a Remote Worker Dock from code while its robot lives** makes `RemoteWorkerSM.States.CanReachDepot` throw
     NRE every tick (thousands per minute; the game shows "Error Occurred"). Deconstruct the dock, or kill the robot
     first. [seen: batch 9]
213. **A worker driven by hand while paused never completes.** `StandardWorker.Work` in `PendingCompletion` waits for the
     post anim or 10 s of `Time.time` (real time); call `CompleteWork()` yourself. [seen: batch 9; code:
     AC/StandardWorker.cs]
214. **Measurement traps:** a Conveyor Receptacle merges arriving packets into one stack (up to 100 kg), so "remove one
     item" drains up to 100 kg at a time (use `Pickupable.Take(20f)` for a fixed rate); a Duplicant at a high Athletics
     level gains 0 Athletics experience (use low-level ones for experience ratios); the test mod's DrywallHidesPipes hides
     rails behind drywall, so a test lab walled in drywall shows no rail. [measured: batches 8-9]

228. **Harness traps (batch 11).** Activating `BuildTool` from test code and then calling its `DeactivateTool()` leaves
     `PlayerController`'s active tool on it: every mouse move throws NRE in `BuildTool.UpdateVis` (crash screen); switch
     with `PlayerController.Instance.ActivateTool(SelectTool.Instance)`. `StorageLocker` drops every stored item that no
     longer matches when its filter is cleared (`TreeFilterable.UpdateFilters(empty)`): 50 t of sandstone hit the floor.
     `Assignable.Assign` made a few frames after teleporting the Duplicant did not stick while the same call alone did
     (cause not found). Output of `probe.ps1 test` piped through PowerShell lines was cut short: redirect with `*> file`.
244. **Harness traps (batches 14-15).** A `static readonly` switch cannot be flipped by reflection once its class is
     initialised: Mono may compile it as a constant into methods JITted afterwards (a test had to set the state it
     guarded instead). `Screen.SetResolution` from a test persists the window size into the player's settings (registry)
     at quit, so resolution tests change the owner's setup. A Duplicant in the same room as a remote-work target works it
     himself (Fabricate) instead of the robot: seal the operator's room. Test saves can disappear from `save_files`: two
     were found moved into `cloud_save_files\<steam id>\<colony>\` (cause unknown); check before a session.
     [seen: batches 14-15]
230. **A SaveLoadRoot destroyed after a scene change started stalls the game for good.** `KMonoBehaviour.OnDestroy`
     skips `OnCleanUp` while `isLoadingScene` is true, so the root never leaves `SaveLoader.Instance.saveManager`;
     `Game.StopBE` (in `App.OnPreLoadScene`) throws NRE on it, `App.LateUpdate` never clears `isLoading`, and every frame
     repeats UnloadUnusedAssets + GC + StopBE (plus `GameScheduler.Update` NREs): ~1 FPS "loading" with no way out.
     Seen when quitting ModTest.sav to the main menu with the in-game performance monitor open (then the test mod's
     PerfMonitor, now in the performance mod) (not with it closed, not on a
     small colony); the object involved was not identified. [seen + code: batch 11b, 2026-11-19]
     **Cause found (batch 12): a vanilla race, not the monitor.** `Object.Destroy` requested earlier in the same frame (seen:
     `CellChangeMonitor.RenderEveryTick` -> `Pickupable.OnCellChange` -> `TryAbsorb` -> `Absorb` -> `Util.KDestroyGameObject`
     of a Crude Oil chunk, in `Game.Update`) is carried out between the Update phase and `App.LateUpdate`; when
     `App.LoadScene` was called in between (from a test pumped in Update), `isLoadingScene` is already true, so the chunk's
     SaveLoadRoot skips OnCleanUp and stays registered. Reproduced with the monitor closed (1 Crude Oil chunk) and with it
     already closed by its own `App.LoadScene` prefix (Sulfur, Niobium, Crude Oil). Needs the game running (unpaused) at the
     moment of the quit; the pause-menu route (paused, `LoadingOverlay`) quit cleanly every time. Destroys made by
     `Game.StopBE` itself are carried out after `App.LateUpdate` in the same frame (after `isLoading` went false).
     [seen: batch 12, `tools\tests\B12Diag.cs`]
231. **ProfilerRecorder "PlayerLoop" reads 0 on U60's development player** when read with `CopyTo(reset)` right after
     `Initialization.ProfilerStartFrame`, while every phase marker reports; use the span between two such reads as the
     frame total. The owner's install has vSync on (60 Hz), which holds fps at 60 and widens frame intervals (it does not snap them to
     33/50 ms below 60 fps: performance-and-threading.md); set `QualitySettings.vSyncCount = 0` (in memory, not saved)
     while measuring. [seen: batch 11b; corrected 2026-11-26 from reports/vsync-measurement.md]
232. **The performance mod stands its optimisations down for the session when another mod patches the same methods** (logs "stand
     down for this game session: ... is patched by <owner>"). Any timing patch added at run time by another mod (seen with
     the in-game performance monitor while it was part of the test mod; it moved into the performance mod on 2026-11-19, whose check exempts
     its id) therefore switches some the performance mod features off until restart. `TMP_InputField.text` set from code ignores
     `characterLimit`. [seen: batch 11b] the performance mod's check is `Harmony.GetPatchInfo(m).Owners` minus its own id: ANY patch
     type by any other owner counts; it runs once per game session on a feature's first patched call and again after each
     scene change. Methods it guards that the test mod's monitor targeted: Game.Update, Game.SimEveryTick, ConduitFlow /
     SolidConduitFlow / ConduitDiseaseManager.Sim200ms, FetchManager.UpdatePickups, StateMachineUpdater.AdvanceOneSimSubTick,
     BrainScheduler.BrainGroup.RenderEveryTick, AnimEventManager.Update (guarded but not patched by the performance mod). [code: the performance mod
     src, Runtime\PatchTargets.cs, Features\Fixes\FixFeature.cs; batch 12] There is no allow-list per owner or per patch
     shape: the performance mod's IL fingerprints approve the **game's original IL** per build (read with
     `GetOriginalInstructions`), not other mods' patches. Exempt: the performance mod's own id, its monitor's id and (dev builds) ids
     containing "McProbe". Guarded methods a gameplay mod is likely to touch: `Rottable.Instance.RefreshModifiers`, `Rot`,
     `Rottable.RefrigerationLevel`/`AtmosphereQuality`/`IsInActiveFridge`/`SetStatusItems`,
     `AttributeInstance.ClearModifiers`/`Add`, `KPrefabID.AddTag`/`RemoveTag` (RotSkip); `SuitEquipper`, `SuitMarker`,
     `SuitLocker` (suit caches); `Workable.GetOffsets`/`GetCell`, `Pickupable.GetCell`, `MinionGroupProber`
     (reachability); `Navigator.TakeResult`/`UpdateProbe`, `PathFinder`, `PathGrid`, `Brain.UpdateBrain` (pathing);
     `SaveLoader.Save(BinaryWriter)`, `SaveManager.Save`/`Write` (held and compiled autosave, #242);
     `Game.DelayedSave`, `SaveLoader.Save(string,bool,bool)` (background save). `ChoreConsumer.FindNextChore` is no
     longer guarded (only a retired the performance mod feature was). Instead of patching a guarded method, hook a neighbour the performance mod
     does not guard (#241, #242): batch 15 ran the test mod with the performance mod 0.13.1 with no stand-down line. [code: the performance mod src
     2026-11-19, Runtime\PatchTargets.cs; seen: batch 15]
233. **An [ERROR] whose stack names a method another mod patched makes the game disable that mod in mods.json.** Loading a
     save written by a test (`SaveLoader.Save` ~10 s after a load, paused) logged `PuftAlpha Exception in ChoreDriver ...
     StateMachineSerializer.Restore ... ReadKleiString IndexOutOfRange`; the log then said "the performance mod's patched_method
     StateMachineUpdater.Render matched in the stack trace, adding to referenced mods list" and mods.json had the performance mod's
     `enabledForDlc` emptied (restored by hand). That colony then threw ~90,000 exceptions (BreathabilityDiagnostic,
     ConversationTypes) and showed the crash screen. Cause of the bad state data not found. [seen: batch 12]
234. **A notification click on a plant on another asteroid moves the camera there but leaves nothing selected** (vanilla
     `NotificationScreen.OnClick`: `GameUtil.FocusCameraOnWorld` then `SelectTool.Select`; the world switch drops the
     selection — inferred, not traced); on the active asteroid the plant is selected. [seen: batch 12, PipPlantNotice]
235. **`HashedString.ToString()` is the hex hash ("0xF1C038C7"), not the name.** Passing it to a name lookup such as
     `KAnimFileData.GetAnim(string)` never matches. Keep animation names as `string` constants. [code: HashedString.cs; seen:
     batch 13, RemoteWork's "robot has a working loop" check always failed]
236. **`anim_construction_default_kanim` holds no `working_pre/loop/pst`** (only pickup/place/dig/build anims). A worker that
     plays a plain workable's default work anims itself (no multitool) needs a file that has them, e.g.
     `anim_interacts_planttender_kanim` (exactly those three) or `anim_use_machine_kanim`. The vanilla Remote Worker's files
     (body_comp_default, anim_idles_default, anim_loco_new, anim_interacts_remote_work_dock) have none. [seen: batch 13]
237. **A prefix on `StandardWorker.StartWork(StartWorkInfo)` sees the previous workable from `GetWorkable()`**: the method
     stores `startWorkInfo` in its first line. Read the argument instead (`start_work_info.workable`, or `__args[0]`).
     [code: StandardWorker.cs; seen: batch 13]
238. **`KSelectable.OnCleanUp` nulls its status item group**; a sibling component whose OnCleanUp runs after it and calls
     `selectable.GetStatusItem(...)` throws NRE. Check `GetStatusItemGroup() != null`. [code: KSelectable.cs; seen: batch 13,
     AutoSuitDelivery dock destroyed with a request open]
239. **Food chilled in a fridge counts as refrigerated after it leaves.** `Rottable.RefrigerationLevel` uses the lower of the
     cell's and the item's temperature, so a stack taken out (or a fridge deconstructed) keeps the Refrigerated rate (-0.5/s
     with normal air) until it warms above 4 C. A test of "rate once outside" must warm the item first. [code: Rottable.cs; seen:
     batch 15]
240. **A save-time swap bracketed by `SaveLoader.PrepSaveFile` (prefix) and `Game.Save(BinaryWriter)` (finalizer) stays open
     for ~55 rendered frames under the performance mod's held autosave**, but with `Time.timeScale == 0` and the game clock frozen in all of
     them (no chore changed). Manual saves go through the game's own path with the performance mod 0.13.1 (only autosaves are held/compiled).
     [seen: batch 15, the test mod's GymSchedule/RobotBoosters]
241. **A modifier added once to a food item's Rot delta is gone within a second.** `Rottable.Instance.RefreshModifiers`
     (once per game second from the Rot FastUpdate, and on entering Preserved) clears the Rot delta attribute and re-adds
     only the game's modifiers. Patching that refresh is no way out with the performance mod loaded: it guards the method and its
     callees (RotSkip, #232). **Do:** add an `OnDirty` listener on the attribute instance that re-adds the modifier when
     it is missing (`Add`/`Remove`/`ClearModifiers` invoke `OnDirty` synchronously); the performance mod then gives only that item the
     game's refresh. Attach per item on the storage's `OnStorageChange` and again from `items` after a load (no storage
     events on load). [code: AC/Rottable.cs, AC/Klei.AI/AttributeInstance.cs; seen: batch 15, the test mod Pantry, rates as
     expected, no stand-down] (attributes-traits-skills-effects.md "Attributes", storage-conduits-conveyor.md "Events to
     subscribe to")
242. **A patch on `SaveLoader.Save(BinaryWriter)` is skipped by a mod that re-implements the save body, and switches
     the performance mod's fast autosave off.** the performance mod's sliced/compiled autosave walker copies the body (`PrepSaveFile()` first,
     `Game.Instance.Save(writer)` last) without calling the original, and treats any foreign patch on the method as a
     reason to take the game's path for every autosave. **Do:** bracket save-time swaps with a prefix on
     `SaveLoader.PrepSaveFile()` and a finalizer on `Game.Save(BinaryWriter)` (no other callers in the game), and make the
     prefix undo an unfinished earlier bracket (a failed save, or the performance mod's fallback that calls `PrepSaveFile` a second time).
     [code: AC/SaveLoader.cs, the performance mod src 2026-11-19; seen: batch 15, `mismatches=0`, no stand-down]
     (save-load-and-serialization.md "Hooking the save body")
243. **`OnStorageChange` does not always carry the item you think.** A stack merged on arrival reports the absorbed
     incoming item (being destroyed), not the stack that holds the mass; a split (`Pickupable.Take`) reports the original,
     and the split part is a fresh prefab instance with none of your runtime state; items stored during a load raise no
     event at all (`block_events`). A removal reports the item after it left `items`. [code: AC/Storage.cs Store,
     AC/EntitySplitter.cs, AC/Pickupable.cs OnCleanUp; seen: batch 15] (storage-conduits-conveyor.md "Events to subscribe
     to")

## Sources

- The test mod in-game test batches 1-7 and the leftovers batch (2026-11-18): `<mod repo>\tools\README.md`
  and the tests in `tools\tests\` (`LeftoversTest.cs`, `B6Test.cs`, `B7Test.cs`, `B7NoMod.cs` for 188-200); feature
  findings files of the same day; U60 decompile for the code names cited. 204-214: batches 8-9 (2026-11-19, U60-763612). 224-229: batch 11a (2026-11-19), `tools\tests\B11Test.cs`, `B11NoMod.cs`, `B11Diag3.cs`. 230-232: batch 11b (2026-11-19), `tools\tests\B11bPerf.cs`, `B11bUi.cs`. 235-238: batch 13 (2026-11-19), `tools\tests\B9Test.cs` (rw:nextharvest, rw:suitdock), `B13Diag.cs`. 227 (cause), 244: batch 14 (`tools\tests\B14Test.cs`, `B14Base.cs`). 239-243: batch 15 (`tools\tests\B15Test.cs`, `B15NoMod.cs`) and a read of the performance mod's guard code (2026-11-19).
