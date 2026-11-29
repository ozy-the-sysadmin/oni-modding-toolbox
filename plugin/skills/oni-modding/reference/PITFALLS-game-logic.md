# Pitfalls: game logic, UI code and mod build quirks (entries 37-68, 94-118, 167-183, 201-203, 215-223, 252-255)

Build: U60-763325 (public_testing, buildid 26714353) for code reads; entries marked "measured" were seen on U60-763612.
Split out of PITFALLS.md on 2026-11-18 (section 6 moved here; only #62 gained a line; numbers are stable ids, so "PITFALLS.md #NN"
references resolve here). Entries 37-68 date from 2026-11-17, 94-118 from the test mod code reviews of 2026-11-17
(game code read, the workarounds compiled), 167-183 from the test mod feature work of 2026-11-18 (game code read; the
features built on them ran in game on 2026-11-18 unless a line says otherwise), 201-203 from the test mod robot features
of 2026-11-18 evening (code read), 215-223 from the test mod findings of 2026-11-19 (code read; #201 widened the same day
to Duplicants), 252-255 from the findings of test batches 10-12 (code read). Confidence: high unless a line says
otherwise.
Read this when: you write gameplay, UI or building code, before testing it.
Related: PITFALLS.md (crashes, loading, threads, saves, testing), PITFALLS-index.md, PITFALLS-seen-in-game.md (133-166, 184-200, 204-214, 224-234),
PITFALLS-performance-and-threads.md (69-91, 119-132, 258).

## 6. Game-logic gotchas (selected; details in the topical files)

37. Sim callbacks receive the nominal dt (0.2 for `Sim200ms`) regardless of speed; the sim advances at most 0.2
    game-seconds per frame, so below ~15 fps at speed 3 the game runs slower than 3x. Use `GameClock`, not
    `Time.time`, for gameplay timing. [code: AC/Game.cs SimEveryTick] (frame-loop-and-scheduler.md)
38. Without `simRenderLoadBalance = true` every instance of your type updates in the same sub-tick (a spike).
    Bucket ids use the short type name only: a mod class named like a vanilla class shares its bucket.
    [code: FP/SimAndRenderScheduler.cs]
39. Conduit updaters run once per game-second with `dt == 1`, after the flow step; `OutputConduitType` does not add a
    `ConduitDispenser` (input types do add `ConduitConsumer`). [code: AC/ConduitFlow.cs, AC/BuildingLoader.cs]
40. Setting `BuildingDef.LogicInputPorts` replaces the automatic logic "enable" port of powered buildings; add
    `LogicOperationalController.CreateSingleInputPortList` yourself. `GameHashes.LogicEvent` also fires for your own
    output ports and its payload is pooled. [code: AC/BuildingLoader.cs, AC/LogicPorts.cs]
41. A new `ChoreType` defaults to `interruptPriority = 0`; copy a peer's value. [code: AC/ChoreType.cs]
42. Element YAML entries whose `dlcId` is not `""` or `EXPANSION1_ID` are skipped; mod elements have no
    `SimHashes` enum name. [code: AC/ElementLoader.cs]
43. `DlcManager.IsContentSubscribed` reflects what is installed, not the save; use `Game.IsDlcActiveForCurrentSave`.
    [code: FP/DlcManager.cs, AC/Game.cs]
44. Effect durations are seconds (600 = one cycle); delta modifiers are per second. [code: AC/ModifierSet.cs]
45. Critter configs: call `EntityTemplates.AddCreatureBrain` before `ExtendEntityToFertileCreature`; baby configs
    need a later `[EntityConfigOrder]` than the adult. Crop plants need a base trait. [code: AC/EntityTemplates.cs]
49. **One exception in any state-machine enter/exit action freezes every state machine.** `StateMachine.Instance.error`
    is a static flag set by `Error()` and never reset; afterwards `GoTo` and `StopSM` return early for every SMI in the
    process. Guard SM callbacks you add with try/catch. [code: AC/StateMachine.cs Instance.Error, GoTo, StopSM]
50. Exceptions in `ISim*`/`IRender*` updates are not caught per entry by the scheduler. [code: FP/UpdateBucketWithUpdater.cs]
51. Bool event payloads arrive boxed (`Boxed<bool>`); use `Boxed<bool>.Unbox(data)`, not `(bool)data`. Pooled event
    payloads (`BoxingTrigger`, `LogicValueChanged`) are released after dispatch; do not keep them. [code: FP/Boxed.cs,
    AC/LogicPorts.cs]
52. `KPrefabID.AddTag(tag)` is not saved; use `AddTag(tag, serialize: true)` for persistent tags. [code: FP/KPrefabID.cs]
53. Prefabs are inactive: after `GameUtil.KInstantiate` call `SetActive(true)`. Never use bare `Object.Instantiate`
    for entities (skips instance id, tags and config hooks). [code: FP/Util.cs KInstantiate]
54. Research gating only works if the building id is in `Tech.unlockedItemIDs` before the building registers; add it in
    a `Db.Initialize` postfix, else the building is available from the start. A `ComplexRecipe` created after
    `ComplexRecipeManager.PostProcess` never appears. [code: AC/BuildingDef.cs PostProcess, AC/ComplexRecipeManager.cs]
55. `Components.Cmps<T>` removal is swap-remove: order is unstable and removing while iterating skips items.
    [code: AC/Components.cs]
56. State machines are rebuilt on every game load, so `InitializeStates` postfixes re-run; do not cache `State`
    objects statically. Do not remove or reorder entries of a vanilla state's transition list (unregistered by index).
    [code: AC/Game.cs, AC/StateMachine.cs]
57. U60 deprecates `EventSystem.IntraObjectHandler<T>` subscriptions in favour of a static `Action<object, object>`
    plus a context object (`Subscribe(hash, handler, this)`); old overloads still work but warn, and the
    `EventSystem.Unsubscribe<T>(int, IntraObjectHandler<T>, bool)` overload was renamed `Unsubscribe_2` (binary break
    for code calling `EventSystem` directly). Vanilla components switched style, so patches on their old static
    handler fields break. [code: FP/EventSystem.cs, FP/KMonoBehaviour.cs]
58. `WorkChore` defaults to `only_when_operational: true`: an unpowered or disabled building's chore is never worked.
    [code: AC/WorkChore.cs]
59. `mod_info.yaml` is required and must say `APIVersion: 2`, otherwise DLLs are not loaded.
    [code: AC/KMod/Mod.cs]
60. `Localization.RegisterForTranslation(typeof(MyMod.STRINGS))` rekeys LocStrings with the namespace prefix; the game's
    `STRINGS.BUILDINGS...` lookups then miss unless you also call `LocString.CreateLocStringKeys`. `StatusItem`
    constructors read strings and sprites immediately; create them after strings and Assets exist.
    [code: AC/Localization.cs, AC/LocString.cs, AC/StatusItem.cs] (strings-and-localisation.md)
61. With `using STRINGS; using TUNING;` the name `BUILDINGS` is ambiguous; qualify it. [code: AC/ManualGeneratorConfig.cs]
62. The game has its own global class `EventSystem` (Klei's event dispatcher). With `using UnityEngine.EventSystems;`
    the bare name still binds to Klei's; write `UnityEngine.EventSystems.EventSystem.current`. `EventSystem.current`
    is null while a `DragTool` drag is in progress (the tool disables it). Likewise `Action` is the game's input enum:
    write `System.Action` / `global::Action.NumActions`. [measured: compile errors in the test mod project, 2026-11-17;
    code: AC/DragTool.cs OnLeftClickDown] The same goes for `DateTime`: the game has a global `DateTime` type, so
    `DateTime.Now` does not compile in mod code (CS0117); write `System.DateTime.Now`. [measured: the harness mod build, 2026-11-18]
    And `World`: the bare name is the game's global `World` class, not `ProcGen.World`; a file-level
    `using World = ProcGen.World;` fails with CS0576, so put the alias inside the namespace block.
    [measured: the test mod's ClusterSetup build, 2026-11-18]
63. With Publicizer, a mod subclass overriding a protected virtual of a game class fails with CS0507 (the base
    looks public). Add `<DoNotPublicize Include="Assembly:Type.Member" />` for each overridden member (done in the
    the test mod project for `Reactable.InternalBegin/InternalEnd/InternalCleanup` and `KMonoBehaviour.OnSpawn/OnCleanUp`).
    [measured: the test mod build, 2026-11-17]
64. **A custom fetch precondition is not enough to keep Duplicants off a delivery.** `GlobalChoreProvider.UpdateFetches`
    builds the list of deliveries offered to Duplicants and keeps only the best of each kind (`Fetch.IsBetterThan`)
    before preconditions run; a delivery your precondition later rejects can win and hide a permitted one. The game's
    own `Automatable` is excluded before that step (line ~212) and is also honoured by the `FetchChore` constructor,
    so add `Automatable` to the destination building instead. Side effects: its `automationOnly` defaults to true, and
    `Storage.automatable` also stops Duplicants taking items out. [code: AC/GlobalChoreProvider.cs UpdateFetches,
    AC/FetchChore.cs ctor, AC/Automatable.cs, AC/Pickupable.cs CouldBePickedUpByMinion]
65. **`SolidConduitDispenser` (and `ConduitDispenser`) set an `output_conduit` Operational flag every tick**: the
    building becomes non-functional while nothing is connected to the port. Do not add one to a building that must
    keep working without the pipe; write a small updater with `solidConduitFlow.AddConduitUpdater` instead. Secondary
    ports (`ISecondaryOutput`) are not registered with the network automatically: call
    `Game.Instance.solidConduitSystem.AddToNetworks(cell, new FlowUtilityNetwork.NetworkItem(...), true)` yourself.
    [code: AC/SolidConduitDispenser.cs ConduitUpdate, AC/RailGunPayloadOpener.cs]
66. `DebugHandler.InstantBuildMode` is a plain static field read in about 100 places (research, skills, rocket checks,
    unlocks, achievements). Never leave it on to get "instant" behaviour; raise it around one call and restore it in a
    Harmony finalizer, as `DebugTool.DeconstructCell` does, or call the instant code path directly.
    [code: AC/DebugHandler.cs, AC/DebugTool.cs]
67. `SimDebugView` colour functions (`getColourFuncs`) run on `GlobalJobManager` worker threads, once per visible
    cell per frame. Read a precomputed array only; fill it on the main thread (for an overlay, in
    `OverlayModes.Mode.Update`). `OverlayMenu` entries must be `OverlayToggleInfo` (a plain `ToggleInfo` throws on a
    cast) with a non-null tooltip. `OverlayScreen.mode` throws after a level unload; use `GetMode()`.
    [code: AC/SimDebugView.cs UpdateData, AC/OverlayMenu.cs, AC/OverlayScreen.cs]
68. `ReactionMonitor`/`Reactable`: `Reactable.End` calls `InternalEnd` twice, so it must be repeatable; a new
    `Reactable` registers itself on its cell for every Duplicant (free its `partitionerEntry` for a private one); an
    exception in a reactable's `Update` is an exception in a state machine (#49). [code: AC/Reactable.cs]
94. **Nothing made of Unity objects can move while a save loads.** `App.LateUpdate` runs `SceneManager.LoadScene`
    synchronously and the colony then spawns without the main thread returning to Unity: no rendering, no input, no
    coroutines, for the whole load. A loading-screen mod can only set things up before the freeze, or draw from its
    own thread into its own OS window (Win32 allows a window per thread; macOS does not), using data copied out
    beforehand. World generation is the exception: it runs on worker threads and the screen stays live.
    [code: FP/App.cs LateUpdate, AC/LoadingOverlay.cs] (kanim-data-and-loading-screen.md)
95. **A building switched off by automation is not refuelled**: `ManualDeliveryKG.operationalRequirement` defaults to
    `Operational`, and `EnergyGenerator` only updates its delivery pause while operational. Do not "fix" this by
    forcing Operational flags; lower the requirement to `Functional`. [code: AC/ManualDeliveryKG.cs UpdateFetchList,
    AC/EnergyGenerator.cs] (storage-deliveries-and-requesters.md)
96. `Canvas` is ambiguous as soon as a mod has a type of that name and `using UnityEngine;` (same family as #62):
    avoid naming mod types after Unity or Klei globals, or qualify. Pointer code (`unsafe`, needs
    `<AllowUnsafeBlocks>`) that writes out of bounds kills the process with no crash screen and no log line; test
    such code in a small console project outside the game, with guard areas around the buffer.
    [measured: the test mod build and its canvas test, 2026-11-17]
97. Kanim atlas textures are not readable from script (`GetPixels` throws). To copy pixels, `Graphics.Blit` the
    texture to a temporary `RenderTexture`, make it active and `ReadPixels` the rectangle you need; rows come back
    bottom-up. Copy only the rectangles used: the high-resolution atlases can be 4096 square. [inferred from Unity's
    rules for imported textures; the technique is used by the test mod (loading screen, backwall icon), which ran in game
    on 2026-11-18]
98. **Worldgen settings load on a worker thread.** `Global.Awake` calls `WorldGen.LoadSettings(in_async_thread: true)`,
    which runs `SettingsCache.LoadFiles` inside `Task.Run`. A postfix on `LoadFiles` (the place to add world or story
    traits in code) runs off the main thread: no Unity calls, no `Db`. An exception escaping it is rethrown on the main
    thread by `WorldGen.ListenForLoadSettingsErrorRoutine` and crashes the game. Catch everything inside the postfix,
    and parse YAML with your own `YamlIO.ErrorHandler` (the default one logs with `Debug.LogErrorFormat`).
    [code: AC/Global.cs Awake, AC/ProcGenGame/WorldGen.cs LoadSettings, FP/Klei/YamlIO.cs] (worlds-clusters-dlc.md)
99. **A story trait needs both halves, registered under the same conditions.** A `Database.Story` whose worldgen
    `WorldTrait` is missing throws in the new-game screen (`StoryContentPanel.SpawnRows` dereferences
    `story.StoryTrait` unchecked); a placed trait without its `Story` throws in `StoryManager.InitialSaveSetup`. Add
    or skip both together (same DLC checks, same mod option), and give the trait a `<DESCRIPTION>_SHORT` string for
    the base-game asteroid tooltip. [code: AC/StoryContentPanel.cs, AC/StoryManager.cs, AC/AsteroidDescriptorPanel.cs]
    (worlds-clusters-dlc.md "Story traits")
100. **`HierarchyReferences.GetReference<T>(name)` calls `Debug.LogError` (#1) when the name is missing** or the
    component has another type; `TryGetReference<T>` returns null for a missing name but still logs an error for a
    wrong type; the non-generic `GetReference(name)` only warns. Use `TryGetReference` with the exact component type on
    prefabs you did not build. Same family: `AllResourcesScreen.SpawnCategoryRow` logs an error when a tag is added to
    `AllResourcesScreen.units` twice, so do not put foreign tags there. [code: AC/HierarchyReferences.cs,
    AC/AllResourcesScreen.cs]
101. **Some UI looks live but is not.** `ResourceCategoryScreen`, `ResourceCategoryHeader` and `ResourceEntry` still
    compile, but nothing creates the screen any more (a `ScreenPrefabs.ResourceCategoryScreen` field and
    `Game` calling `DestroyInstance` remain); patching them changes nothing. The live resource UI is
    `PinnedResourcesPanel` and `AllResourcesScreen`. `AllResourcesScreen` is a `ShowOptimizedKScreen`: hidden by
    `CanvasGroup.alpha = 0`, not by deactivation, so test `IsScreenActive()`, never `gameObject.activeSelf`.
    [code: AC/ScreenPrefabs.cs, AC/Game.cs, FP/ShowOptimizedKScreen.cs] (ui-hud-overlays-and-game-screens.md "Resource panels")
102. **`BuildingDef` fields that decide components are read once, when the prefabs are built.** `BuildingLoader` adds
    `Rotatable` to the complete, under-construction and preview prefabs only when `PermittedRotations !=
    Unrotatable`; port types likewise add `ConduitConsumer`, `RequireInputs` and endpoints. Changing the def later has
    no effect. Patch `XxxConfig.CreateBuildingDef` (postfix on `__result`) and make such a mod option restart-only.
    [code: AC/BuildingLoader.cs UpdateComponentRequirement] (buildings-placement-and-build-menu.md)
103. **`[SerializeField]` is not `[Serialize]`.** KSerialization saves only `[Serialize]` members; Unity's attribute only
    carries prefab values. `ManualDeliveryKG.paused` is `[SerializeField]`, so a `Pause(true, reason)` set by a mod is
    lost on load and must be recomputed on spawn (the player's `userPaused` is `[Serialize]`d). Pending switch toggles
    (`Toggleable.targets`) are not saved either. [code: AC/ManualDeliveryKG.cs, AC/Toggleable.cs]
104. **`Operational.GetFlag(flag)` returns false for a flag that was never set**, so false does not mean "switched
    off". Test `operational.Flags.TryGetValue(flag, out bool v) && !v`. [code: AC/Operational.cs GetFlag]
105. **Filter components on a storage building are not neutral.** `FlatTagFilterable.OnSpawn` calls
    `GetComponent<TreeFilterable>()` without a null check (it needs `TreeFilterable`, which needs `Storage`);
    `TreeFilterable.UpdateFilters` drops stored items whose prefab tag is no longer accepted
    (`dropIncorrectOnFilterChange` defaults true); `FlatTagFilterable.SelectTag` asserts the tag is in `tagOptions`
    (#70). [code: AC/FlatTagFilterable.cs, AC/TreeFilterable.cs]
106. **U60 `GameUtil` formatters ignore some arguments.** `GetFormattedCycles(seconds, formatString, forceCycles)`
    ignores `formatString` (it appends through `CyclesFormatter`); `GetFormattedThermalConductivity` and
    `GetFormattedSHC` always use `"0.000"`, so Insulite (TC 0.00001) prints as 0.000. Format the number yourself from
    `GetDisplayThermalConductivity` / `GetDisplaySHC` plus `GetThermalConductivitySuffix()` / `GetSHCSuffix()`.
    [code: AC/GameUtil.cs]
107. **`GameScheduler` callbacks do not run while paused.** It schedules against `GameClock` time;
    `ScheduleNextGameTick` and its `[Obsolete]` alias `ScheduleNextFrame` wait for unpause. For "next frame" UI work
    that must also happen while paused use `UIScheduler.Instance.ScheduleNextFrame` (unscaled time).
    [code: AC/GameScheduler.cs, AC/UIScheduler.cs]
108. **A wrangled critter cannot be fetched until its own brain runs.** `Baggable.SetWrangled` adds
    `GameTags.Creatures.Bagged`, but `FetchableMonitor.IsFetchable` rejects any `GameTags.Creature` without
    `GameTags.Creatures.Deliverable`, which only `BaggedStates.bagged`, `TrappedStates` and `IncubatingStates` toggle.
    Code that wants to deliver it at once must wait for the critter's next brain update or call
    `Game.BrainScheduler.PrioritizeBrain(brain)` on it (as `Trappable` does). [code: AC/Baggable.cs,
    AC/FetchableMonitor.cs, AC/BaggedStates.cs] (rooms-plants-critters.md)
109. **`Building.GetBottomLeftCell()` returns the origin cell**, `Grid.PosToCell(transform position)`: bottom middle for
    odd widths, not the bottom-left cell. Port and utility offsets are relative to that cell. [code: AC/Building.cs]
110. **A pipe input takes from whatever pipe lies in its port cell.** `ConduitConsumer` removes fluid from a pipe that
    only passes through the port cell on its way to other buildings, and with `capacityTag` set every tick that takes a
    wrong element deals 1 building damage whatever `wrongElementResult` is. `IsConnected` only tests that something
    occupies the pipe object layer at that cell and that the consumer's own building is complete, so a *planned* pipe
    counts as connected. When adding a port to an existing building (#109), expect it to drain through-pipes; stop it
    with `SetOnState(false)` / `isConsuming = false`, or keep the building non-operational. [code: AC/ConduitConsumer.cs,
    AC/Constructable.cs MarkArea] (storage-conduits-conveyor.md)
111. **Mounted buildings lose their foundation when the rotation goes away.** `RequiresFoundation` re-checks the
    foundation each time a building spawns (save loads included) for every def with `ContinuouslyCheckFoundation`
    (all rules but `Anywhere`, `Tile`, `Conduit`, `LogicBridge`, `WireBridge`), using the current `Rotatable`
    orientation or Neutral when there is none. Removing a mod that lets a building mount on walls or ceilings, or a mod
    option that stops making the def rotatable, leaves such buildings in place but non-functional with "Missing
    foundation" after a reload. Make that option restart-and-new-buildings-only, and say so. [code:
    AC/RequiresFoundation.cs, AC/BuildingTemplates.cs] (buildings-placement-and-build-menu.md)
112. **A modded story trait can fail worldgen for players who never chose it.** The new-game screen's random pick
    (on open and on shuffle) draws from every `Db` story, modded ones included, and any chosen trait that no world
    accepts fails generation ("Story trait failure"). Either make the trait placeable everywhere it can be offered or
    keep it out of `Cluster.unplacedStoryTraits` and offer it per world through `WorldGenSettings.SetStoryTraitCandidates`.
    Template filters on `AtStart` need `ignoreIfMissingTag: true`. [code: AC/StoryContentPanel.cs SelectRandomStories,
    AC/ProcGenGame/Cluster.cs] (worlds-clusters-dlc.md "Story traits")
113. **A suit dock waiting for a delivery refuses returned suits.** `SuitLocker.ConfigRequestSuit` moves the dock to
    `waitingforsuit`, a sibling of `empty`: the `ReturnSuitUrgent` / `ReturnSuitIdle` chores are cancelled and
    `CanDropOffSuit` is false, so a Duplicant passing the checkpoint has the suit unassigned and dropped ("Suit
    dropped"). A mod that keeps docks stocked must not enter `waitingforsuit`; leave the dock in `empty.configured` and
    run its own fetch chore built like `SuitLocker.CreateFetchChore`. Cancelling a fetch while it is carried makes the
    Duplicant drop the item. [code: AC/SuitLocker.cs, AC/SuitMarker.cs, AC/FetchAreaChore.cs]
    (storage-deliveries-and-requesters.md "Suit docks and checkpoints")
114. **Returning "no chore" from a patch leaves the Duplicant parked.** When `FindNextChore` returns false,
    `Brain.UpdateChores` does nothing and nothing re-queues the brain: a Duplicant brain jumps the queue only through
    `ChoreDriver.EndChore` (or being attacked), and otherwise waits its round-robin turn, about one Duplicant per
    rendered frame. A patch that makes a Duplicant wait must call `Game.BrainScheduler.PrioritizeBrain(brain)` when the
    wait ends, and must time out in rendered frames, not `GameClock` seconds. [code: AC/Brain.cs, AC/BrainScheduler.cs,
    AC/ChoreDriver.cs] (duplicants-brains-chores.md)
115. **A fetch pinned to one item skips the fetchability checks.** With a `Pickupable` in `context.data`,
    `FetchChore` only runs `FetchManager.IsFetchablePickup`, which does not test entombed, unreachable, equipped,
    `StoredPrivate`, `ReservedByCreature` or a creature's `Deliverable` tag (those come from `FetchableMonitor`, which
    decides what enters `FetchManager`'s lists). Check them before pinning. [code: AC/FetchManager.cs,
    AC/FetchableMonitor.cs] (duplicants-brains-chores.md)
116. **The material selector's effects pane is not rebuilt per building in the details panel.**
    `MaterialSelector.SetEffects` runs only when the selected toggle changes; the build menu destroys toggles between
    buildings, but "Change material" in the details panel reuses them, so building-specific lines added there show the
    previous building's values. [code: AC/MaterialSelector.cs, AC/DetailsScreenMaterialPanel.cs]
    Measured in game 2026-11-18: the details panel's material panel shows no effects pane at all (#140), so a player
    never sees the stale text there; it matters only to code reading the selector. (buildings-placement-and-build-menu.md
    "Material selector texts")
117. **Skill points refunded by a reset do not pass through the "point gained" path.**
    `MinionResume.ResetSkillLevels` only calls `UnmasterSkill`; free points rise without `OnSkillPointGained`, its
    `Game` event or the notification. A mod that acts on gained points must also handle resets. [code:
    AC/MinionResume.cs] (attributes-traits-skills-effects.md)
118. **A notification tooltip function can get a null list.** `NotificationAlertBar` calls it with `null` as the
    notification list; `NotificationScreen` calls only the first notification's function of a same-title group, with
    the whole group. Guard against null and do not assume the list holds only "your" notification. [code:
    AC/NotificationAlertBar.cs, AC/NotificationScreen.cs] (ui-screens-and-side-screens.md "Notifications")

## 6f. Found in code for the test mod (2026-11-18)

Game code read in U60-763325 (signatures checked in 763612 where noted in the topical files); each the test mod feature
built on these ran in game on 2026-11-18 (U60-763612), so the workarounds are exercised, not only compiled.

167. **Rerolling a Printing Pod card can open the crash screen.** After `GenerateCharacter` (Duplicant and care package
     cards) the card's select button gets a plain "select" handler even when another card is already chosen; clicking it
     then reaches `CharacterSelectionController.AddDeliverable`'s `Debug.LogError("Tried to add minions beyond the
     allowed limit")` (#1). Only reachable when a mod adds rerolling at the pod; call the card's
     `OnCharacterSelectionLimitReached()` after the reroll. Also: the card's reroll button and its interest/model filters
     always call `Reshuffle(is_starter: true)`, so a reroll at the pod rolls a colony-start Duplicant unless patched.
     [code: AC/CharacterContainer.cs, AC/CharacterSelectionController.cs] (ui-hud-overlays-and-game-screens.md
     "Duplicant selection screens")
168. **A selected care package stays selected, with its old contents, after a reroll.** `CarePackageContainer.Reshuffle`
     and its limit handlers test `controller.IsSelected(info)` (a `CarePackageInfo`), while the controller stores
     `carePackageInstanceData`; deselect the card before rerolling. Its `reshuffleButton` is never wired by the game.
     [code: AC/CarePackageContainer.cs]
169. **The overlay legend freezes its layout after the first fill.** `OverlayLegend.ConfigureUIHeight()` (private)
     measures the content once and then disables the content's `VerticalLayoutGroup`, so anything added later, or that
     changes height, needs `ConfigureUIHeight()` again. `ClearLegend` destroys only the filter menu and `activeDiagrams`:
     children a mod added survive a legend change; remove them in a `SetLegend` postfix. [code: AC/OverlayLegend.cs:438]
170. **`FetchManager.IsFetchablePickup(pickup, chore, destination)` does not always get the chore's destination.** The
     `FetchChore` precondition passes `context.consumerState.storage`, the Duplicant's own storage. A prefix that filters
     by destination must read `chore.destination`. Extra loose items a `FetchAreaChore` gathers within 9x9 are only
     tag-checked, not passed through it. [code: AC/FetchChore.cs:81,132, AC/FetchAreaChore.cs]
     (duplicants-brains-chores.md "Food choice")
171. **The pickup comparers serve every fetch.** `FetchManager.pickups` (one list per Duplicant, rebuilt by
     `UpdatePickups`) and its comparers `PickupComparerIncludingPriority` / `PickupComparerNoPriority` (public static
     `CompareInst` fields in private nested classes) are used by eating and by every storing or cooking fetch of that
     Duplicant: changing their order (e.g. "oldest food first") changes all of them. Filter by `chore.choreType` or by
     the caller instead. [code: AC/FetchManager.cs]
172. **`DigTool.PlaceDig(cell)` called from code can silently place nothing.** It reads the Dig tool's current filter
     toggles (`TILES`, `NATURALBACKWALL`) and refuses cells with a `Constructable` on any object layer; the priority is
     set afterwards by the caller. To place a tile dig independent of the tool: instantiate prefab "DigPlacer", set
     `digTypeFlags = 1`, `SetActive(true)`, `Grid.Objects[cell, (int)ObjectLayer.DigPlacer] = go`, then set the position
     and priority. [code: AC/DigTool.cs:45-66, AC/Diggable.cs] (native-sim-grid-elements.md "Falling solids")
173. **`KCanvasScaler` on your own canvas throws if `ScreenResize.Instance` is null.** Its `OnPrefabInit` subscribes to
     `ScreenResize.Instance.OnResize` without a null check, and only to the `ScreenResize` alive at that moment: on a
     `DontDestroyOnLoad` canvas re-apply `SetUserScale(GetUserScale())` after a screen-size change yourself.
     [code: AC/KCanvasScaler.cs:48] (ui-hud-overlays-and-game-screens.md "A HUD element of your own")
174. **Starmap placement rules are read by index from the cached cluster layout.** `Cluster.AssignClusterLocations`
     takes `SettingsCache.clusterLayouts.clusterCache[Id].worldPlacements[i]` for `worlds[i]`, while the worlds come from
     the mixed (`WorldgenMixing.DoWorldMixing`) copy. Adding, removing or reordering asteroids in the copy alone pairs
     worlds with the wrong rules (or runs past the list); change the cached layout around that call (and restore it) or
     patch the method. [code: AC/ProcGenGame/Cluster.cs:385-444] (worlds-clusters-dlc.md "Cluster composition")
175. **Fixed world traits are not saved with the world.** The worldgen save (`ClusterLayoutSave.World`) keeps name,
     traits, story traits, seasons and subworlds, but not `fixedTraits` (sunlight, cosmic radiation, northern lights,
     impactor fragments); `WorldContainer.SetWorldDetails(WorldGen)` (new colony only) re-reads them from
     `SettingsCache` by world name. A mod that changes fixed traits for one generation must re-apply them in a prefix
     there. [code: AC/WorldContainer.cs SetWorldDetails, AC/ProcGenGame/Cluster.cs Load]
176. **The settings coordinate (seed code) cannot carry a mod's choices.** It is `prefix-seed-settings-stories-mixing`;
     `ColonyDestinationSelectScreen.CoordinateChanged` rejects codes with fewer than 4 or more than 6 dash-separated
     parts, so an extra segment makes the code unusable in an unmodded game. Say in the UI that mod choices are not in
     the code. [code: AC/ColonyDestinationSelectScreen.cs:322]
177. **Two buildings that share a kanim share their icon.** `BuildingDef.GetUISprite` reads the first anim file's `ui`
     symbol through `Def.knownUISprites`, keyed by (kanim, anim name, centred); and lookups by GameObject, Tag or name
     (`Def.GetUISprite(object, ...)`) take `KBatchedAnimController.AnimFiles[0]` and never call
     `BuildingDef.GetUISprite`. Patching one path leaves the other showing the shared picture.
     [code: AC/Def.cs, AC/BuildingDef.cs] (buildings-placement-and-build-menu.md "Build-menu icons")
178. **`Cmps<T>.OnAdd`/`OnRemove` under Publicizer, and `Cmps.Register`.** With Publicizer the events are ambiguous with
     their backing fields (CS0229, same family as #10); and `Register(onAdd, onRemove)` replays every existing item to
     the whole `OnAdd` multicast, so other subscribers get duplicates. Subscribe by reflection
     (`add_OnAdd`/`remove_OnAdd`) and walk `Items` yourself; `Cmps.Clear` (on `App.OnPreLoadScene`) nulls both events, so
     subscribe again per game. [code: AC/Components.cs; measured: the test mod build, 2026-11-18] (entity-model.md)
     The game itself trips over the replay: each `RemoteWorkerDock` registers its own `considerProvider` on
     `Components.RemoteDockWorkTargets`, so a later dock (and every dock on each load) makes earlier docks add their
     targets again; a dock listed its Rock Crusher twice after a second dock was built and after a reload. Handlers
     passed to `Register` must tolerate repeats. [measured: test batch 7, U60-763612]
     (robots-bionics-and-remote-work.md)
179. **A PLib text field deactivated while being edited swallows every key.** `PTextField.OnTextChanged` fires only at
     the end of an edit; its `PTextFieldEvents` (a `KScreen`) sets `editing = true` (sort key 99, keys consumed) and
     clears it from a coroutine that stops when the object is deactivated mid-edit. Destroy such a field instead of
     hiding it; for per-keystroke filtering add a listener to the built `TMP_InputField.onValueChanged`.
     [code: PLib `UI/PTextFieldEvents.cs`, the test mod's copy] (community-libraries.md)
180. **The base-game destination screen counts the story header from the end.** `AsteroidDescriptorPanel`'s stories
     overload of `SetTraitDescriptors` puts `storyTraitHeader` at `childCount - stories.Count - 1`, so extra rows a mod
     adds to the panel must be inserted before the trait rows, never appended. [code: AC/AsteroidDescriptorPanel.cs]
181. **A dragged utility line is built disconnected where another object holds its object layer.**
     `BaseUtilityBuildTool.CheckValidPathPiece` marks any cell whose `Grid.Objects[cell, def.ObjectLayer]` holds a
     non-`KAnimGraphTileVisualizer` object as invalid, and `UtilityBuildTool.ApplyPathToConduitSystem` skips the links
     into it. Separately, `Constructable` re-checks `IsValidBuildLocation` on an existing site and raises "Invalid
     building location" even after placement passed `IsAreaClear`. Patch both when two buildings are meant to share a
     cell. [code: AC/BaseUtilityBuildTool.cs, AC/UtilityBuildTool.cs, AC/BuildingDef.cs, AC/Constructable.cs]
     (buildings-placement-and-build-menu.md "Object layers and replacement")
182. **Write object layers through `Grid.Objects[cell, layer] = x`, not `Grid.ObjectLayers[layer]`.** Only the indexer
     triggers the partitioner event on `objectLayers[layer]` that listeners depend on (a `Navigator` in a tube drops out
     to Floor when its cell gets a null there). [code: AC/Grid.cs:451-464, AC/Navigator.cs]
183. **Deconstructing a tile-layer building clears its `ObjectLayer` slot without checking who is in it.**
     `Deconstructable.OnCompleteWork`, for buildings with a `SimCellOccupier` and a `TileLayer`, nulls
     `Grid.Objects[cell, Def.ObjectLayer]` whenever the `TileLayer` slot holds itself. A mod that lets another object
     share that slot must put it back. [code: AC/Deconstructable.cs:183-196]
201. **A Duplicant's or robot's first `Storage` is emptied on every chore start.** `MinionModifiers.OnBeginChore`,
     `RobotAi.Instance.OnBeginChore` and `RoverModifiers.OnBeginChore` (all on `GameHashes.BeginChore`) call
     `GetComponent<Storage>().DropAll()`; `RationalAi.dead` and `RobotAi.dead` drop it too, and robot carry storages have
     `dropOnLoad`. So an interrupted delivery is dropped where the interrupting chore begins (not by a
     `DropUnusedInventory` chore: `DropUnusedInventoryMonitor` is never instantiated in U60). The event fires after
     `chore.Begin`, so the new chore's first states still see the items. Anything a mod parks on a robot must live in a
     storage of its own (and see #203); to keep a Duplicant's load, prefix `MinionModifiers.OnBeginChore`.
     [code: AC/MinionModifiers.cs:62,112, AC/RobotAi.cs:30-35,106, AC/ChoreDriver.cs BeginChore]
     (duplicants-brains-chores.md "Carried items", robots-bionics-and-remote-work.md)
202. **`MinionResume.HasPerk` is an exact id match; higher dig perks do not imply lower ones.** Booster_Dig2 grants
     `CanDigAbyssalite` and `CanDigDiamondAndObsidan` (+ `CanDigCorium` in Spaced Out) but not `CanDigVeryFirm`, so a
     Bionic with only Dig2 cannot dig hardness 50-149. [code: AC/BionicUpgradeComponentConfig.cs:237-247,
     AC/Database/SkillPerks.cs:255-258]
203. **Items in a `Storage` a mod adds to an existing entity are lost when the mod is removed.** `SaveLoadRoot.LoadInternal`
     matches components of one type by ordinal and skips the block of an extra one, items included (the extra component
     itself is harmless). If the items must survive, move them into the vanilla storage's `items` list while the save body
     is written (`SaveLoader.PrepSaveFile` prefix to `Game.Save(BinaryWriter)` finalizer, #242; on a robot, `dropOnLoad`
     then drops them beside it on a mod-less load). [code: AC/SaveLoadRoot.cs:230-296; seen: the test mod's RobotBoosters,
     batch 15] (save-load-and-serialization.md "Hooking the save body")

## 6g. Found in code for the test mod (2026-11-19)

215. **`[SkipSaveFileSerialization]` is not inherited.** `SaveLoadRoot` tests `GetType().IsDefined(typeof(
     SkipSaveFileSerialization), inherit: false)`, so the attribute on an abstract base does nothing for its subclasses:
     each concrete class needs it, or the component is written into the save. [code: AC/SaveLoadRoot.cs:119,136]
     (save-load-and-serialization.md)
216. **A positive attribute multiplier makes a negative value smaller in magnitude.** `GetTotalValue` = `sum(flat) +
     |sum(flat)| * sum(multipliers)`: on rot -0.5/s, +0.15 gives -0.425 (slower rot), -0.15 gives -0.575. Also
     `AttributeInstance.Add` has no duplicate check, so adding a modifier twice counts it twice. [code:
     AC/Klei.AI/AttributeInstance.cs] (attributes-traits-skills-effects.md)
217. **`ElementConverter.SetWorkSpeedMultiplier(0)` makes the converter "have enough" with an empty storage.**
     `HasEnoughMassToStartConverting` multiplies the needed mass by `GetSpeedMultiplier()`, so a building gated on its
     converter turns operational with no input. Skip the private `ConvertMass` instead. [code: AC/ElementConverter.cs]
     (robots-bionics-and-remote-work.md)
218. **Two lookups log an error (crash screen, #1) instead of returning null:** `Pathfinding.GetNavGrid(id)` for an
     unknown id (search `Pathfinding.Instance.NavGrids`), and `KAnimFileData.GetAnim(string)` when the file's batch group
     is not loaded (check `KAnimBatchManager.Instance().GetBatchGroupData(data.animBatchTag)` first). [code:
     AC/Pathfinding.cs, AC/KAnimFileData.cs] (navigation-and-pathing.md)
219. **`LogicPorts.SendSignal` fires `LogicEvent` even when the value is unchanged** (`LogicEventSender.SetValue` calls
     its callback unconditionally); a building that polls and re-sends every tick spams its own handlers. Compare with
     `GetOutputValue` first, which throws before `CreatePhysicalPorts` has run. [code: AC/LogicEventSender.cs,
     AC/LogicPorts.cs] (power-and-automation.md)
220. **`Assets.RegisterOnAddPrefab` from a mod's load does not survive a return to the menu.** `Assets.ClearOnAddPrefab()`
     runs in `Game.OnDestroy`; postfix `Assets.AddPrefab` instead. [code: AC/Assets.cs:543]
     (storage-conduits-conveyor.md)
221. **A receptacle that is not operational never receives its item.** `SingleEntityReceptacle.CreateFetchChore` keeps
     the `FetchChore` default `Operational.State.Operational`, so an unpowered or logic-disabled Incubator never gets its
     egg. [code: AC/FetchChore.cs
     ctor, AC/SingleEntityReceptacle.cs] (storage-deliveries-and-requesters.md)
222. **A `FetchChore` with `overrideTarget` but no driver hides other errands.** It still enters
     `GlobalChoreProvider.UpdateFetches` and can win the tag-set de-duplication, so equivalent fetches vanish for other
     Duplicants. Do not use `overrideTarget` as a parked reservation. [code: AC/GlobalChoreProvider.cs UpdateFetches]
     (duplicants-brains-chores.md)
223. **`GameUtil.GetFormattedPercent` rounds to whole percents at 1 % and above** (`StandardPercentageFloatFormatter`,
     "##0"): 1.25 shows as "1%". Format fractions yourself. [code: AC/KleiFormatters/StandardPercentageFloatFormatter.cs]

## 6h. Found in code for test batches 10-12 (2026-11-19)

252. **`IsScheduledTime` passes for robots** (no schedule block: `?? true`), and on red alert: add `IsMinion` to errands
     for Duplicants only. [code: AC/ChorePreconditions.cs] (attributes-traits-skills-effects.md "Schedules")
253. **A schedule group is recognised by its allowed types, not its id**: a new group with an existing group's types is
     drawn and announced as that group; give a new shift its own `ScheduleBlockType`. [code: AC/Schedule.cs Tick,
     AC/ScheduleBlockButton.cs] (attributes-traits-skills-effects.md "Adding a shift")
254. **Reading an achievement can change it.** `ColonyAchievementTracker.IsAchievementUnlocked` runs `UpdateAchievement`,
     and `failed` is sticky and saved, so a momentary `Fail()` (`NoFarmables`) fails it for good: read
     `achievements[id].success/failed`. [code: AC/ColonyAchievementTracker.cs] (ui-hud-overlays-and-game-screens.md)
255. **A non-looping nav transition whose anim the walker lacks never ends** (it completes on AnimQueueComplete only):
     the object stays put in the start nav type. [code: AC/TransitionDriver.cs] (navigation-and-pathing.md "Transitions")

## 6i. Found in code for the test mod Blueprints (2026-11-20, U60-763796)

270. **The game's global namespace has types named `DateTime` and `Blueprints`.** In a mod file with `using System;`,
     plain `DateTime` resolves to the game's `DateTime` class (global-namespace members win over using-imports), so
     `DateTime?` compiles with warning CS8632 and `DateTime.UtcNow` fails; write `System.DateTime`. A mod namespace ending
     in `.Blueprints` cannot be reached as `Blueprints.X` from another namespace: qualify it fully.
     [code: AC/DateTime.cs; the test mod build 2026-11-20]
271. **`Grid.Objects[cell, layer]` holds buildings at their port cells, not only on their footprint.** `BuildingDef.MarkArea`
     writes a building's conduit input/output and secondary ports on the `*ConduitConnection` layer
     (`Grid.GetObjectLayerForConduitType`), its power ports on `WireConnectors` (29), a wire bridge at its two link cells
     on `WireConnectors`, a logic bridge at its port cells on `LogicGate`; conduit, wire and logic bridges are not
     written on their footprint at all. A per-cell scan must de-duplicate by instance and classify by `Building.Def`, not
     by the layer it found the object on. [code: AC/BuildingDef.cs MarkArea, AC/Grid.cs GetObjectLayerForConduitType]
     (buildings-placement-and-build-menu.md "Reading a layout from the grid")
272. **Tiles are on `ObjectLayer.Building`.** `CreateFoundationTileDef` only sets `TileLayer = FoundationTile` and
     `IsFoundation`; `FilteredDragTool.GetFilterLayerFromObjectLayer(def.ObjectLayer)` therefore says "Buildings" for a
     tile. Classify tiles by `def.IsFoundation` (doors set `TileLayer = FoundationTile` without it). [code:
     AC/BuildingTemplates.cs, AC/FilteredDragTool.cs]
273. **`KleiVersion.ChangeList` is a `const`:** a mod compiled against one build carries that build's number. Read it at
     run time by reflection (`typeof(KleiVersion).GetField("ChangeList").GetValue(null)`). [code: FP/KleiVersion.cs]
274. **A field-like `event` in a mod clashes with its backing field when the mod is publicized** (the test mod test
     harness publicizes the test mod): CS0229 "ambiguity" in the test build. Give events explicit `add`/`remove` accessors over
     a differently named delegate field (same cause as PITFALLS #10). [the test mod test build 2026-11-20]
275. **`BuildingDef` placement checks with `source_go == null` skip every port test.** `ArePowerPortsInValidPositions`,
     `AreConduitPortsInValidPositions`, `AreLogicPortsInValidPositions`, `IsValidWireBridgeLocation` and
     `IsValidHighWattBridgeLocation` return true at once for a null source, so `TryPlace(null, ...)` (what
     `BaseUtilityBuildTool.BuildPath`, `Reconstructable` and `LaunchPad` pass) places a building whose power or pipe port
     overlaps another's; `BuildTool` passes its preview object and is refused. Code placing buildings without a preview
     must check the port cells itself (any object on `WireConnectors` / the conduit's `*ConduitConnection` layer at the
     rotated port offset = overlap). Two rules dereference the source and throw with null: `Gantry` layer
     (`source_go.GetDef<MakeBaseSolid.Def>()`) and `BelowRocketCeiling` (`source_go.GetComponent<Building>()`).
     [code: AC/BuildingDef.cs:686-711, 1223-1231, 1442-1637]
276. **A building or site made by `TryPlace`/`Build` has not spawned when the call returns.** `KMonoBehaviour.Spawn`
     (and so `OnSpawn`) runs from Unity's `Start`, the next frame; `OnPrefabInit` ran already. So a rotatable site marks
     `Grid.Objects` only next frame (`Constructable.OnSpawn` calls `MarkArea` when it has a `Rotatable`), and
     `Constructable.FinishConstruction` calls `IReconstructableState.LoadReconstructableState` on a building whose
     components have not spawned. `KAnimGraphTileVisualizer.Connections` set right after the call is what `OnSpawn` then
     hands to the network manager (`SetConnections`), which is how the utility tool gives each new segment its joins.
     Apply Copy-Settings-style values only after `isSpawned`. [code: FP/KMonoBehaviour.cs:110-137,
     AC/Constructable.cs:231-307, 338-362, AC/KAnimGraphTileVisualizer.cs:55-62]
277. **`DigTool.PlaceDig(cell)` obeys the Dig tool's current filter toggles.** It digs a solid cell only when the Dig
     tool's "Tiles" filter is on and a natural backwall only when that filter is on, reading `DigTool.Instance`; code
     that wants a plain dig order must not call it. The order itself is the "DigPlacer" prefab with `digTypeFlags = 1`,
     written to `Grid.Objects[cell, DigPlacer]`, refused on a cell holding any `Constructable`; its priority is set by
     the caller (`MarkCellDigAction`). [code: AC/DigTool.cs:45-89, AC/Klei.Input/MarkCellDigAction.cs]
278. **A tool's leaving is seen without overriding it.** `InterfaceTool.OnActivateTool/OnDeactivateTool` are protected
     virtuals, which a publicized mod cannot override safely (#136). `PlayerController.DeactivateTool(InterfaceTool)`
     (private) runs for every tool switch, Escape and right-click included (ToolMenu sends a non-default tool to
     `SelectTool.Instance.Activate()`), before the next tool's `OnActivateTool`: a prefix there that checks
     `__instance.ActiveTool == myTool` has the vanilla ordering (hide the priority screen before the next tool shows its
     own). A tool not in `ToolMenu` can be appended to `PlayerController.tools` at any time; nothing caches the array.
     [code: AC/PlayerController.cs:159-194, AC/ToolMenu.cs:756-816]
279. **A serialized `ConduitPortInfo` field left null on a prefab is not null on the instances.** The game's serializer
     (Unity's rules, reproduced by Moono) never keeps a field of a `[Serializable]` class null when a prefab is
     instantiated: it creates a default object (`conduitType` Invalid, offset 0,0). A component that marks "no such port"
     with null then reports a port at the building's origin and claims that conduit-connection layer cell. Test the
     `conduitType`, not null (the test mod's SuitTrashOutput: every Atmo/Lead Suit Dock claimed a liquid port under its origin).
     [measured: the test mod test session 1, 2026-11-22; code: AC/ConduitPortInfo.cs]
280. **`Storage.AddOre`/`AddLiquid` of a new element in a building with several storages can leave the item unmarkable for
     sweeping.** The new object is stored before it spawns; the storage-change handler marks it (`MarkForClear`), then its
     own `Clearable.OnSpawn` runs a frame later and reads `transform.parent.GetComponent<Storage>()`, the building's
     *first* storage. If that one has `allowClearable = false` (Sweepy's Dock: bot-material storage first, sweep storage
     second) it sets `isMarkedForClear = false` but keeps `clearHandle`, and `MarkForClear` then refuses the item for
     good (`!clearHandle.IsValid()`). Items that already exist when stored (Sweepy's unload) are not affected. In tests,
     spawn loose and `Store` a frame later.
     [measured: the test mod test session 1; code: AC/Clearable.cs OnSpawn 64-84, MarkForClear 122-134, Storage.AddOre 483-509]

## 6j. From the retired research project's reports (added 2026-11-26)

281. **Destroying a vine mother leaves branches whose death path throws.** `VineBranch` uses
     `OnTargetLost(mother, death_state)`; when a mod destroys the `VineMother` (area clear, template stamp) the branch's
     death path throws (`KObjectManager.GetOrCreateObject(null)`), which sets the static state-machine error flag (#69):
     every state machine is frozen for the rest of the launch and saves made afterwards keep the frozen states. The game's
     own `StampTool` clear has the same hole. When clearing an area, also destroy every `VineBranch`/`PlantBranch` whose
     mother or trunk is in the area or already gone. [code: AC/VineBranch.cs:131, 763796; measured:
     reports/g0b-design.md §1.3, U60-763325]
282. **Two `Game.StartDelayedSave` calls in one frame throw an NRE** (`SaveActive` subscribes its `DoCallBack` to
     `onAnimComplete` twice). Queue your own save request instead of calling it again. [seen: reports/phase2a-test1.md
     §4A, 744825]
283. **`TemplateLoader.Stamp` destroys what stands in the template's cells, Duplicants included.** Phase 1 calls
     `ClearPickups`, then `ClearEntities<Crop>`, `<Health>`, `<Geyser>` over the cells. Details and what a template does
     not carry: worlds-clusters-dlc.md "Stamping templates". [code: AC/TemplateLoader.cs:85-92, 763796]
284. **Leaving a colony from mod or test code while the game runs unpaused can stall it for good.** `Game.StopBE` throws
     on a `SaveLoadRoot` destroyed in that frame's update. Measured 3 in 6 and 1 in 3 scripted quits under Moono, 0 in 9
     through the pause menu. Pause first, then `LoadingOverlay.Load(() => PauseScreen.TriggerQuitGame())`. Details:
     debugging-and-testing.md "Leaving a colony from code"; save-load-and-serialization.md "Leaving a colony".
     [measured: reports/moono-upstream-pr-check.md, reports/sessionAC-moono-consolidate.md, 2026-11-20/25]

293. **Disease growth rules reach the native sim before a loaded colony's settings exist, and Db persists across
     loads.** `SimMessages.CreateDiseaseTable` (per disease: strength, temperature/pressure ranges, radiation kill rate,
     one `ElemGrowthInfo` per element; not exposure or tag rules) is sent from `SaveLoader.OnSpawn` and `SaveLoader.Load`
     before `Game.Load` deserializes `CustomGameSettings`. The sim keeps no rules in the save and accepts a re-send at
     any time, keeping every cell's germs. **Do:** to make rules depend on a per-colony setting, postfix `Game.Load`:
     restore your Db snapshot, apply, re-send the table, on every load (a previous colony's changed Db is otherwise sent
     to the next one). Measured Slimelung-in-oxygen half-life after a `Game.Load` re-send of 6000: 6026 s; plain reload:
     1201 s. Details: native-sim-grid-elements.md "Germs in the native sim". [code: AC/SaveLoader.cs:250,418,443,
     AC/SimMessages.cs CreateDiseaseTable, 763796; measured 2026-11-27]
294. **Germs of a removed mod's disease vanish cleanly; the sim maps cell germs by disease id.** Cells, pipes, items and
     buildings carrying an unknown disease load as no germ (255, 0); a known disease at a different index follows its
     id. The unchecked `Db.Get().Diseases[Grid.DiseaseIdx[i]]` paths (`PrimaryElement` OnSerializing, template `Cell`,
     hover, overlay) are therefore not reached with a bad index. Duplicants log `Missing modifier: <id>` (a warning).
     Register a mod disease in a `Database.Diseases` constructor postfix and never add, remove or swap Db entries
     later (a swapped stats-only entry made `MinionModifiers.OnPrefabInit` throw). [measured 2026-11-27, U60-763796,
     mod removed, mod without the germ, germ at a shifted index]

## Sources

- U60 decompile classes named in each entry; the test mod's build errors and feature
  findings of 2026-11-17 and 2026-11-18.
