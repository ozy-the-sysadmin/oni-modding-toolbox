# Pitfalls index (entries kept outside PITFALLS.md)

Build: as each entry's file says (U60-763325 code, U60-763612 in game). Split out of PITFALLS.md on 2026-11-19, when its
index tables took it past the ~400-line mark; rows unchanged. Numbers are stable ids: a "PITFALLS.md #NN" reference
resolves through these tables to the file named in each heading.
Read this when: you want the one-line list of every pitfall outside PITFALLS.md, or a "PITFALLS.md #NN" reference is not
in PITFALLS.md itself.
Related: PITFALLS.md (sections 1-5 and 7 in full, the summary), PITFALLS-game-logic.md, PITFALLS-performance-and-threads.md,
PITFALLS-seen-in-game.md.

## 6. Game logic, UI code and build quirks (37-68, 94-118, 167-183, 201-203, 215-223, 252-255, 270-284, 293-294): PITFALLS-game-logic.md

Read in the game's code (U60-763325); the test mod features built on 94-118 and 167-183 ran in game on 2026-11-18.

| # | Pitfall |
|---|---|
| 37 | Sim callbacks get the nominal dt; the sim advances at most 0.2 game-s per frame |
| 38 | Without `simRenderLoadBalance` every instance updates in the same sub-tick; buckets keyed by short type name |
| 39 | Conduit updaters run once per game-second after the flow step; output types add no dispenser |
| 40 | Setting `LogicInputPorts` replaces the automatic enable port; `LogicEvent` fires for your own outputs |
| 41 | A new `ChoreType` defaults to interrupt priority 0 |
| 42 | Element YAML with another `dlcId` is skipped; mod elements have no `SimHashes` name |
| 43 | `IsContentSubscribed` is the install, not the save |
| 44 | Effect durations are seconds; deltas are per second |
| 45 | Critter brain before fertility; baby configs later; crops need a base trait |
| 49 | One exception in a state-machine action freezes every state machine |
| 50 | `ISim*`/`IRender*` exceptions are not caught per entry |
| 51 | Bool payloads arrive boxed; pooled payloads are released after dispatch |
| 52 | `KPrefabID.AddTag` is not saved without `serialize: true` |
| 53 | Prefabs are inactive; never bare `Object.Instantiate` an entity |
| 54 | Research gating needs the id in `unlockedItemIDs` first; late `ComplexRecipe`s never appear |
| 55 | `Cmps<T>` removal is swap-remove |
| 56 | State machines are rebuilt per load; do not cache `State` objects or reorder transitions |
| 57 | U60 event-handler style and `Unsubscribe_2` |
| 58 | `WorkChore` defaults to operational-only |
| 59 | `mod_info.yaml` with `APIVersion: 2` is required |
| 60 | `RegisterForTranslation` rekeys LocStrings; status items read strings at construction |
| 61 | `BUILDINGS` is ambiguous with `using STRINGS; using TUNING;` |
| 62 | Klei globals shadow names: `EventSystem`, `Action`, `DateTime`, `World` |
| 63 | Publicizer and protected overrides (CS0507) |
| 64 | A custom fetch precondition is not enough to keep Duplicants off a delivery; use `Automatable` |
| 65 | Dispensers make a building non-functional while unconnected; secondary ports are not registered |
| 66 | `DebugHandler.InstantBuildMode` is read in ~100 places; raise it around one call only |
| 67 | `SimDebugView` colour functions run on workers; `OverlayToggleInfo`; `OverlayScreen.mode` after unload |
| 68 | `Reactable.End` calls `InternalEnd` twice; reactables register per cell |
| 94 | Nothing made of Unity objects can move while a save loads |
| 95 | A building switched off by automation is not refuelled |
| 96 | `Canvas` ambiguity; out-of-bounds pointer writes kill the process silently |
| 97 | Kanim atlases are not script-readable |
| 98 | Worldgen settings load on a worker thread |
| 99 | A story trait needs both halves, registered under the same conditions |
| 100 | `HierarchyReferences.GetReference<T>` logs an error for a missing name |
| 101 | Some UI looks live but is not (`ResourceCategoryScreen`); `ShowOptimizedKScreen` hides by alpha |
| 102 | `BuildingDef` fields that decide components are read once |
| 103 | `[SerializeField]` is not `[Serialize]` |
| 104 | `Operational.GetFlag` is false for a flag never set |
| 105 | Filter components on a storage building are not neutral |
| 106 | U60 `GameUtil` formatters ignore some arguments |
| 107 | `GameScheduler` callbacks do not run while paused |
| 108 | A wrangled critter cannot be fetched until its own brain runs |
| 109 | `Building.GetBottomLeftCell()` returns the origin cell |
| 110 | A pipe input takes from whatever pipe lies in its port cell |
| 111 | Mounted buildings lose their foundation when the rotation goes away |
| 112 | A modded story trait can fail worldgen for players who never chose it |
| 113 | A suit dock waiting for a delivery refuses returned suits |
| 114 | Returning "no chore" from a patch leaves the Duplicant parked |
| 115 | A fetch pinned to one item skips the fetchability checks |
| 116 | The material selector's effects pane is not rebuilt per building in the details panel |
| 117 | Skill points refunded by a reset do not pass through the "point gained" path |
| 118 | A notification tooltip function can get a null list |
| 167 | Rerolling a Printing Pod card can open the crash screen; pod rerolls roll starters |
| 168 | A selected care package stays selected after a reroll |
| 169 | The overlay legend freezes its layout after the first fill |
| 170 | `IsFetchablePickup` gets the Duplicant's storage, not the chore's destination |
| 171 | The pickup comparers serve every fetch of a Duplicant |
| 172 | `DigTool.PlaceDig` from code depends on the Dig tool's filters |
| 173 | `KCanvasScaler` on your own canvas needs `ScreenResize.Instance` |
| 174 | Starmap placement rules are read by index from the cached cluster layout |
| 175 | Fixed world traits are not saved with the world |
| 176 | The seed code cannot carry a mod's choices |
| 177 | Two buildings that share a kanim share their icon |
| 178 | `Cmps<T>.OnAdd` under Publicizer, and `Cmps.Register` replays |
| 179 | A PLib text field deactivated mid-edit swallows every key |
| 180 | The base-game destination screen counts the story header from the end |
| 181 | A dragged utility line is built disconnected where another object holds its layer |
| 182 | Write object layers through `Grid.Objects[...]`, not `Grid.ObjectLayers` |
| 183 | Deconstructing a tile-layer building clears its `ObjectLayer` slot unchecked |
| 201 | A Duplicant's or robot's first `Storage` is emptied on every chore start |
| 202 | `MinionResume.HasPerk` is an exact id match (Dig2 does not imply VeryFirm) |
| 203 | Items in a `Storage` a mod adds to an entity are lost when the mod is removed |
| 215 | `[SkipSaveFileSerialization]` is not inherited |
| 216 | A positive attribute multiplier shrinks a negative value; `AttributeInstance.Add` does not de-duplicate |
| 217 | `ElementConverter.SetWorkSpeedMultiplier(0)` makes an empty converter "have enough" |
| 218 | `Pathfinding.GetNavGrid` and `KAnimFileData.GetAnim(string)` log errors instead of returning null |
| 219 | `LogicPorts.SendSignal` fires `LogicEvent` even when the value is unchanged |
| 220 | `Assets.RegisterOnAddPrefab` from a mod's load is cleared on return to the menu |
| 221 | A receptacle that is not operational never receives its item |
| 222 | A `FetchChore` with `overrideTarget` but no driver hides other errands |
| 223 | `GameUtil.GetFormattedPercent` rounds to whole percents |
| 252 | `IsScheduledTime` passes for robots (no schedule block) and on red alert |
| 253 | A schedule group is recognised by its allowed types, not its id |
| 254 | Reading an achievement through `IsAchievementUnlocked` updates it; `failed` is sticky |
| 255 | A non-looping nav transition whose anim the walker lacks never ends |
| 270 | The game's global `DateTime` and `Blueprints` types shadow `System.DateTime` and mod namespaces |
| 271 | `Grid.Objects` holds buildings at their port cells; bridges are not on their footprint |
| 272 | Tiles are on `ObjectLayer.Building`; classify them by `IsFoundation` |
| 273 | `KleiVersion.ChangeList` is a const compiled into the mod; read it by reflection |
| 274 | A field-like event clashes with its backing field in publicized builds |
| 275 | `TryPlace(null, ...)` skips every port-overlap test; Gantry/BelowRocketCeiling throw with a null source |
| 276 | Objects made by `TryPlace`/`Build` spawn next frame; `LoadReconstructableState` runs before spawn |
| 277 | `DigTool.PlaceDig` obeys the Dig tool's current filter toggles |
| 278 | See a tool's leaving with a `PlayerController.DeactivateTool` prefix, not an override |
| 279 | A null serialized `ConduitPortInfo` on a prefab becomes a default port (origin cell) on instances: test `conduitType` |
| 280 | `Storage.AddOre`/`AddLiquid` into a multi-storage building can leave an item never markable for sweeping |
| 281 | Destroying a vine mother leaves branches whose death path throws and freezes every state machine |
| 282 | Two `Game.StartDelayedSave` calls in one frame throw an NRE |
| 283 | `TemplateLoader.Stamp` destroys what stands in the template's cells, Duplicants included |
| 284 | Leaving a colony from code while unpaused can stall the game for good; pause first |
| 293 | Disease growth rules reach the sim before a loaded colony's settings; re-send the table from a `Game.Load` postfix |
| 294 | A removed mod's germs load as none (sim maps cell germs by disease id); register diseases only at Db init |

## 6b-6h. Performance, threading and patching (69-91, 119-132, 258-269, 285-292): PITFALLS-performance-and-threads.md

69, 70 and 82 matter to every mod.

| # | Pitfall |
|---|---|
| 69 | The state-machine error flag survives loads and gets saved into colonies |
| 70 | Asserts and `LogError` pause the game, not just log |
| 71 | `OffsetTracker` has invalidation holes |
| 72 | IL fingerprints of patched methods can lie |
| 73 | Constructors are not methods to a resolver |
| 74 | Reloading a save inside a running session leaks memory |
| 75 | Xbox Game Bar widget processes pile up across game launches |
| 76 | Harmony on small methods and toggling |
| 77 | Hook the overload the game actually calls |
| 78 | A mod whose patch fails at load is disabled and the game restarts to the main menu |
| 79 | Storage UI cost scales with items, every frame, and per event |
| 80 | Duplicant decisions get slow on big colonies |
| 81 | A patch on a generic method hits every reference-type instantiation |
| 82 | Errors on non-main threads never reach the crash screen |
| 83 | One `JobManager` work-item exception is re-logged forever |
| 84 | Game code behaves differently off the main thread, without an error |
| 85 | Static call graphs miss delegates stored in fields |
| 86 | `Dictionary` caches of Unity getters do not pay on Unity 6 Mono |
| 87 | Most updaters ignore `dt`; calling them less often changes results |
| 88 | Merging sub-ticks changes travel times |
| 89 | Probe and hook overhead distorts what you measure |
| 90 | Estimates are not measurements |
| 91 | Do not P/Invoke `mono_jit_parse_options` with unchecked option names, and set it before code is compiled |
| 119 | Two mods that transpile the same method can break each other's site checks |
| 120 | An in-session reload can loop forever on a destroyed save root |
| 121 | Backups restored by test scripts go stale when the game updates |
| 122 | Vanilla is not deterministic from the same save, even with fixed `deltaTime` and seeded RNG |
| 123 | Exact culling and LOD can cost more than they save |
| 124 | Mono JIT flags set by two mods overwrite each other, and every call resets `float32` |
| 125 | Not every Mono optimisation flag is faster, and two are unsafe |
| 126 | Process-start Mono settings do not reach the game the way you expect |
| 127 | The release Unity player does not make off-thread Unity calls safe; it only stops checking |
| 128 | `DebuggableAttribute(DisableOptimizations)` means nothing to Mono and everything to CoreCLR |
| 129 | `mods.json`: `"enabled": false` does not disable a mod, and a hand-written entry needs the game's `version` value |
| 130 | Static reach misses generic types closed at run time and virtual calls made from BCL code |
| 131 | A decision count that leaves out a class is not a floor |
| 132 | Offline host workloads can get the sign of a JIT-flag change wrong; decide flag sets in game |
| 258 | A timing patch on another mod's methods changes what you measure and can switch that mod off |
| 259 | Identical launches differ by up to ~18-22 % in fps; only alternated launches in one session count |
| 260 | Wall ms per game-second cannot rank variants that hold the game speed |
| 261 | In-launch feature toggling and launch-level comparison disagreed (cause: the speed-3 amplification, #289) |
| 262 | Other work on the machine skews a session; other agents' rebuilds replace the build you approved |
| 263 | The release player ignores `MONO_ARGUMENTS` without a word; `MONO_INLINELIMIT` still works |
| 264 | `MONO_ARGUMENTS` holds exactly one option on the development player |
| 265 | A rebuilt Mono with the LLVM JIT can exit silently with code 1 (invalid IR); LLVM modules leak |
| 266 | A debug-to-release IL change breaks strict per-method fingerprints everywhere |
| 267 | Installing an in-game monitor in one frame freezes the game; panel layout lands outside its timer |
| 268 | A presentation skip decided per object costs more than it saves (upload cost is per dirty batch) |
| 269 | Benchmarking only fully zoomed out misleads (the game loads at ortho 10) |
| 285 | `ConversationManager.Sim200ms` is O(dupes²) over the cluster; grouping by world is not exact |
| 286 | Never read the core count (`SystemInfo.processorCount`) in a constructor or field initialiser |
| 287 | Incremental GC cannot be switched off from managed code, and the switch is one-way |
| 288 | The first full collection after a load is 2-4 s |
| 289 | At speed 3 a main-thread saving moves the frame ~4× its size; own-row shares undervalue features |
| 290 | Per-build fingerprint tables stand everything down on a hotfix; token lists miss operator-only edits |
| 291 | Pinning the main thread to the best core makes the game slower |
| 292 | Benchmark sessions are broken silently by background windows, the mod-differences dialog and Steam updates |

## 8. Seen running mods in game (133-166, 184-200, 204-214, 224-244): PITFALLS-seen-in-game.md

Observed on U60-763612 while running the test mod in game on 2026-11-18 and 2026-11-19 (184-185 in a standalone Win32 repro);
239-244 and the cause in 227 on U60-763796 (batches 14-15, 2026-11-19).

| # | Pitfall |
|---|---|
| 133 | PLib mods get no Options button on U60 (PLib's bootstrap prefix on `Mod.PostLoad` never runs) |
| 134 | `KSlider` changes its value on the mouse wheel |
| 135 | `ToolTip` defaults to one unwrapped line |
| 136 | Publicizer: event/field ambiguity and protected overrides (same as #10, #63) |
| 137 | `WorldInventory.GetPickupables` lists only reachable items |
| 138 | Build-menu icons are sized by `SetNativeSize` / 4 (pixels per unit matter) |
| 139 | `Mathf.SmoothStep` is not GLSL `smoothstep` |
| 140 | The build menu's Resource Effects pane shows only on mouse-over; the change-material panel has none |
| 141 | A filter side screen cloned outside the details panel loses its body and cuts its list |
| 142 | Skill Scrubber unlearns prerequisites too |
| 143 | `Durability.ConvertToWornObject` spawns the worn item on a later frame |
| 144 | `ConduitConsumer` only takes from the pipe while the building is operational |
| 145 | `AutomatableSideScreen` title and tooltip quirks |
| 146 | An `Automatable` on a farm plot makes planting automation-only |
| 147 | Utilities built with `BuildingDef.Build` are not joined (test harness) |
| 148 | `IsValidPlaceLocation` alone accepts "Missing Tile" cells |
| 149 | Close ManagementMenu screens with `CloseAll`, not `Deactivate` |
| 150 | Notifications and damage bars are posted once, on state entry |
| 151 | The Liquid Tepidizer heats only its own cells |
| 152 | The Mop tool's limits (solid below, 150 kg) |
| 153 | Autosave timing: the coroutine starts when the indicator animation ends |
| 154 | `KScreenManager.screenStack` does not hold every visible screen |
| 155 | Drywall in front of the pipe layers loses most of the gas tint |
| 156 | A second item spawned on a cell merges into the pile |
| 157 | A caught `StackOverflowException` kills the game natively |
| 158 | The details panel titles only the first side screen of each tab |
| 159 | `ToolTip.UseFixedStringKey` overwrites `SetSimpleTooltip` |
| 160 | The Printing Pod's title sits under the reroll row |
| 161 | `GetComponentInParent<Canvas>()` skips inactive objects |
| 162 | World-generated buildings can list more construction elements than masses |
| 163 | A Transit Tube Access's charge counts only after `UpdateCharge()` |
| 164 | A Duplicant in a tube whose next cell is removed drops out |
| 165 | `BuildTool` from code throws NRE in `PostProcessBuild` (test harness) |
| 166 | Ladder climbs alternate 0.4 s / 0.8 s per cell |
| 184 | Never give an overlay window an owner on the game's thread |
| 185 | A hidden layered window loops on `WM_PAINT` with `ValidateRect` |
| 186 | Shrinking a starmap's radius can fail every seed |
| 187 | A small starmap silently loses points of interest |
| 188 | Worldgen template objects do not exist until their cells are revealed |
| 189 | A filter set on a just-spawned storage loses undiscovered elements |
| 190 | A `FilteredStorage` request never shrinks while it exists |
| 191 | Instant-built "plastic" buildings default to Solid Visco-Gel and melt (test harness) |
| 192 | A test lab near the top of an asteroid vents its air (Space zone, no backwall) |
| 193 | Side-screen row prefabs are inactive (`KInstantiateUI(..., force_active: true)`) |
| 194 | Room types sort by `sortKey` with an unstable sort (legend, codex) |
| 195 | `Assignable.Assign` of a Bionic booster silently does nothing |
| 196 | A PLib `PScrollPane` without a background does not scroll over gaps |
| 197 | `EventSystem` is ambiguous in mod/test code |
| 198 | A Bionic Duplicant out of power takes no errands (pick a standard one in tests) |
| 199 | Construction sites above tech tier 2 are Duplicant-only (`IsMinion`) |
| 200 | `travelTubeSystem.GetNetworkForCell` returns null for tube cells |
| 204 | Conveyor Loaders and Receptacles are automation-only until Allow Manual Use is ticked |
| 205 | The Exosuit Durability perk does nothing when a suit is docked |
| 206 | `Durability.GetDurability()` on a worn suit grows with wear |
| 207 | A Remote Worker home at a dry dock never becomes available again |
| 208 | Workables written for Duplicants break with a robot worker (multitool, harvest handlers) |
| 209 | Waiving an output pipe needs `ConduitDispenser`'s own flag too |
| 210 | An empty Flower Pot is not decor |
| 211 | An in-session load does not run `OnCleanUp` on the old colony's components |
| 212 | Killing a Remote Worker Dock from code while its robot lives floods NREs (test harness) |
| 213 | A worker driven by hand while paused never completes (test harness) |
| 214 | Measurement traps: receptacle stacks, high-level Athletics, drywall over rails (test harness) |
| 224 | A building reusing an entity's Workable must not keep the game's `WorkChore<Workable>` (Neural Vacillator) |
| 225 | An empty Flower Pot and a blank Sculpture are not room decor items |
| 226 | A queued high-priority emote is taken when a delivery's walk ends and ends it during storing |
| 227 | Remote Worker on a ladder grid shuttles between two ladder cells (cause: item faller gravity, no `Health`) |
| 228 | Harness traps of batch 11 (BuildTool left active, filter clear drops items, late Assign, cut output) |
| 229 | While working, a Duplicant's main status is the Workable's, not the chore type's |
| 230 | A SaveLoadRoot destroyed after a scene change started stalls the game for good (vanilla quit race) |
| 231 | ProfilerRecorder "PlayerLoop" reads 0 on the development player; turn vSync off while measuring |
| 232 | The performance mod stands its optimisations down when another mod patches its methods; `TMP_InputField.text` ignores `characterLimit` |
| 233 | An [ERROR] naming another mod's patched method makes the game disable that mod in mods.json |
| 234 | A notification click on a plant on another asteroid selects nothing |
| 235 | `HashedString.ToString()` is the hex hash, not the name (anim lookups never match) |
| 236 | `anim_construction_default_kanim` has no `working_*` anims; `anim_interacts_planttender_kanim` has them |
| 237 | A prefix on `StandardWorker.StartWork` sees the previous workable from `GetWorkable()` |
| 238 | `KSelectable.OnCleanUp` nulls its status item group before sibling components clean up |
| 239 | Food chilled in a fridge counts as refrigerated after it leaves |
| 240 | A `PrepSaveFile`-to-`Game.Save` bracket stays open ~55 frames under the performance mod's held autosave (game clock frozen) |
| 241 | A modifier added once to a food item's Rot delta is wiped within a second; use an `OnDirty` listener |
| 242 | A patch on `SaveLoader.Save(BinaryWriter)` is skipped by the performance mod's save walker and switches its fast autosave off |
| 243 | `OnStorageChange` reports the absorbed item on a merge, the original on a split, nothing on load |
| 244 | Harness traps of batches 14-15 (`static readonly` folding, `SetResolution` persists, saves moved to cloud folder) |
