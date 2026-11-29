# Kanim rendering, visibility chunks, cameras and zoom

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17. Updated 2026-11-17 night from reports up to test14-caches-subtick.md; late night from test15-combined-zoom.md (presentation cuts measured, combined fps table) and partial-threading-candidates.md. 2026-11-26: research-project pointers removed (report names in evidence tags refer to its reports, not kept; numbers are in this note); code line re-checked in the 763796 decompile (`<refs>\game-src-u60-763796\`); in-game frame recording cost and a texture-vs-mesh graph cost added.
Confidence: high (code paths, read in the decompile); medium (cost split per item, partly estimated in the reports and labelled so).
Read this when: your mod adds many animated objects, touches anim playback or the camera, wants to cut rendering cost
(especially zoomed out), or must know which presentation work is safe to skip without changing gameplay.
Related: kanim-data-and-loading-screen.md (parsed kanim data, how a quad is built, Duplicant looks; not repeated here),
performance-and-threading.md (frame model, budgets), frame-loop-and-scheduler.md, ui-screens-and-side-screens.md,
state-machines.md (`OnAnimQueueComplete`).

## Summary

- Kanim objects are drawn by `KAnimBatchManager`, not by Unity renderers. Controllers are grouped into batches per
  **32x32-cell chunk** (`KAnimBatchManager.CHUNK_SIZE = 32`), batch group and material; each batch is one mesh plus a
  per-instance data texture. [code: FP/KAnimBatchManager.cs CHUNK_SIZE, Register, CellXYToChunkXY]
- The "visible" unit is the chunk: every chunk that overlaps the camera view plus 4 cells is active. That active area
  is about **5.8x the screen at the default zoom (ortho 10) and 3.2x at the maximum zoom-out (ortho 20)** on a 16:9
  screen. Measured on McBenchU60: 4 active chunks / ~1,240 controllers at ortho 10, 9 chunks / ~3,240 at ortho 20.
  [code: AC/KBatchedAnimUpdater.cs UpdateVisibility; AC/Grid.cs GetVisibleCellRangeInActiveWorld; measured:
  reports/test13-nav-and-baselines.md §4, U60; ratio derived in reports/zoomed-out-presentation.md §0]
- Every active batch is drawn with `Graphics.DrawMesh` on a mesh whose bounds are `float.MaxValue`, so Unity never
  culls a batch; every camera whose culling mask has that layer processes it. [code: FP/KAnimBatchGroup.cs:420 (763796);
  FP/KAnimBatchManager.cs Render]
- A visible controller whose frame index changes marks its batch slot dirty; `KAnimBatch.UpdateDirty` rewrites the
  slot (112 bytes) and re-uploads the batch's data texture (`dataTex.Apply()`) once per dirty batch per frame.
  [code: FP/KAnimBatch.cs UpdateDirty, WriteBatchedAnimInstanceData; AC/KBatchedAnimController.cs UpdateFrame]
- Gameplay timing comes from **`AnimEventManager`'s clock**, which runs for every playing anim whether on screen or
  not, and from `TriggerStop` -> `GameHashes.AnimQueueComplete`. Anim "events" themselves are all sound events. The
  draw path (dirty slots, uploads, DrawMesh) has no gameplay reader. [code: AC/AnimEventManager.cs Update;
  AC/KBatchedAnimController.cs TriggerStop; AC/SoundEvent.cs]
- Zooming out from ortho 10 to 20 cost +2.5 ms per frame at speed 3 on McBenchU60 (F 13.12 -> 15.63 ms); vanilla fps at
  speed 3 (60 Hz cap) went 35.0 -> 29.4. Speed 1 stays at the 60 Hz cap at both zooms. [measured:
  reports/test13-nav-and-baselines.md §0, zoomed-out-presentation.md §0, U60] A later run with a 2-mod list: 33.7 ->
  30.9 fps capped, 34.3 -> 26.0 with the game's vsync (vsync costs −16 % zoomed out) [measured:
  reports/test15-combined-zoom.md §2, U60].
- **Exact culling and deferral of kanim work made frames slower, not faster.** Deferring off-view uploads, skipping
  draws of batches no camera sees and binding atlases once were pixel-exact (0 px difference after a pan, 0 mismatches
  in 3,705 verify checks) but added **+1.5 to +1.9 ms per frame at ortho 20** (fps −11 %) and nothing at ortho 10; the
  per-item camera and extent tests cost more than the uploads and draws they removed. A reduced-rate animation LOD
  cost +1.0 ms on its own. [measured: reports/test15-combined-zoom.md §3-4, U60] Section "What reducing presentation
  work gained".

## Where things live

| Type | File | Role |
|---|---|---|
| `KAnimBatchManager` | `FP/KAnimBatchManager.cs` | singleton; batch sets by `BatchKey` (chunk, group, material, layer); `UpdateActiveArea`, `UpdateDirty`, `Render`, `RenderKAnimPostProcessingEffects` |
| `KAnimBatch`, `BatchSet` | `FP/KAnimBatch.cs`, `FP/BatchSet.cs` | one draw call: controllers list, `dirtySet`, `dataTex`, `symbolInstanceTex`, `symbolOverrideInfoTex` |
| `KAnimBatchGroup` | `FP/KAnimBatchGroup.cs` | shared mesh and materials per batch group (`BuildMesh`, infinite bounds) |
| `KBatchedAnimController` | `AC/KBatchedAnimController.cs` | per-object controller: `UpdateAnim`, `UpdateFrame`, `SetDirty`, `SetVisiblity`, `GetTransformMatrix` |
| `KAnimControllerBase` | `AC/KAnimControllerBase.cs` | `Play`/`Queue`, `elapsedTime`, `VisibilityType`, `StartAnimEventSequence`/`StopAnimEventSequence` |
| `KBatchedAnimUpdater` | `AC/KBatchedAnimUpdater.cs` | chunk grid of controllers, visible chunks, update lists; `LateUpdate` called from `Global.LateUpdate` |
| `AnimEventManager` | `AC/AnimEventManager.cs` | anim clocks and sound events; `Update` called from `Global.Update` |
| `World.LateUpdate` | `AC/World.cs` | ground render, then `UpdateActiveArea` -> `UpdateDirty` -> `Render`, falling water |
| `CameraController` | `AC/CameraController.cs` | creates the game cameras, zoom (`OrthographicSize`, `SetMaxOrthographicSize`) |
| `PropertyTextures`, `TextureLerper` | `AC/PropertyTextures.cs`, `AC/TextureLerper.cs` | sim data textures for overlays and gas/liquid drawing |
| `NameDisplayScreen`, `StatusItemRenderer` | `AC/NameDisplayScreen.cs`, `AC/StatusItemRenderer.cs` | world-space name tags/bars, status icons |

## Frame order of the anim pipeline (main thread)

1. `CameraController.Update` moves and zooms the cameras (before any LateUpdate). [code: AC/CameraController.cs Update]
2. `Global.Update` -> `AnimEventManager.Update`: advances every anim clock, plays sound events, then calls
   `TriggerStop` on anims that finished this frame. [code: AC/Global.cs Update; AC/AnimEventManager.cs Update]
3. `Global.LateUpdate` -> `KBatchedAnimUpdater.LateUpdate`: `ProcessMovingAnims` (movers that changed chunk),
   `UpdateVisibility` (recompute active chunks, `SetVisiblity` on controllers of chunks that entered or left),
   `ProcessRegistrations`, `CleanUp` (16 chunks per frame), then `UpdateAnim` for the always-update list with
   **unscaled** time and for the update list with `Time.deltaTime` (skipped while paused).
   [code: AC/Global.cs LateUpdate; AC/KBatchedAnimUpdater.cs LateUpdate, UpdateRegisteredAnims]
4. `World.LateUpdate`: `KAnimBatchManager.UpdateActiveArea(vis_chunk_min, vis_chunk_max)`, `UpdateDirty(frame)`,
   `Render()`. During a timelapse capture it activates the whole world (`0..9999`) instead. [code: AC/World.cs LateUpdate]
5. Engine `PostLateUpdate.FinishFrameRendering`: every enabled camera culls and draws; the KAnim post-processing
   effects draw active batches a second time on the `Overlay` layer. [code: AC/KAnimActivePostProcessingEffects.cs;
   FP/KAnimBatchManager.cs RenderKAnimPostProcessingEffects]

That steps 3 and 4 run in this order follows from script execution order (Global before World) [inferred].

## Visibility: chunks, not the screen

- `Grid.GetVisibleCellRangeInActiveWorld(out min, out max, padding = 4, rangeScale = 1.5f)` takes the main camera's
  viewport in cells, widens it by 4 cells, and clamps it: in Spaced Out to the active world's bounds (top edge +20
  cells), in the base game to 1.5x the grid. [code: AC/Grid.cs GetVisibleCellRangeInActiveWorld]
- `KBatchedAnimUpdater.UpdateVisibility` turns that range into chunk indices `min/32 .. max/32` inclusive. A chunk is
  visible if any cell of it is in range, so the active area is a whole number of 32x32 chunks.
  [code: AC/KBatchedAnimUpdater.cs UpdateVisibility]
- The number of active chunks depends on where the view sits on the chunk grid. With the view plus 8 cells being
  ~44x28 cells at ortho 10 (16:9), it spans 2-3 chunks wide and 1-2 tall [inferred]; the McBenchU60 camera gave 4.
- Ratio of active area to the screen (2560x1440, 1 cell = 1 world unit [code: AC/GridSettings.cs]): ortho 10 shows
  35.6x20 = 711 cells against 4 chunks = 4,096 cells (5.8x); ortho 20 shows 71x40 = 2,844 cells against 9 chunks =
  9,216 (3.2x). Most anim work at the default zoom is for sprites that are not on the screen.
  [measured chunk counts: reports/test13-nav-and-baselines.md §4; ratio: zoomed-out-presentation.md §0, U60]
- `UpdateActiveArea` walks **all** batch sets in the world every frame and activates those whose chunk is in range;
  UI-material batch sets and controllers with `VisibilityType.Always` are always active. [code: FP/KAnimBatchManager.cs
  Register, UpdateActiveArea]
- Grid sizes: the updater's chunk grid covers the world camera area x1.5 (`VISIBLE_RANGE_SCALE`).
  [code: AC/KBatchedAnimUpdater.cs GetVisibleSize, InitializeGrid]

### What a controller does depending on visibility

`KAnimControllerBase.VisibilityType` is `Default`, `OffscreenUpdate` or `Always`. [code: AC/KAnimControllerBase.cs]

| State | In the update list? | `UpdateAnim` work |
|---|---|---|
| `Default`, chunk visible, playing | yes | own clock advance, AnimEventManager resync check, `UpdateFrame` (SetDirty on frame change, `TriggerStop`, `AnimEnter`) |
| `Default`, chunk not visible, not moving | no (`SuspendUpdates(true)` on leaving view) | none; the controller's own `elapsedTime` freezes |
| moving (CellChangeMonitor "moving") | yes, even off screen | position/chunk re-registration (`ValidateRegistration`) and `SetDirty` when `transform.hasChanged` |
| `OffscreenUpdate`, off screen | yes | clock advance only |
| `Always` | always-update list, unscaled time | full |
| paused/stopped/finished `Once` | removed (`SuspendUpdates(true)`) | none |

[code: AC/KBatchedAnimController.cs UpdateAnim, ConfigureUpdateListener, SetVisiblity]

`SetVisiblity(true)` re-enables updates, marks the slot dirty and pushes the controller's clock into its
AnimEventManager entry (`UpdateAnimEventSequenceTime`); both directions trigger `GameHashes.ControllerVisibilityChanged`
(vanilla subscriber: the temperature overlay's infrared visualiser only). [code: AC/KBatchedAnimController.cs
SetVisiblity; AC/KAnimControllerBase.cs UpdateAnimEventSequenceTime; grep of 6106694]

Measured on the 122-dupe jet colony: per frame 1,067 `UpdateAnim` calls on screen and 484 off screen, of which 458 had
moved; off-screen controllers in the update list are almost all movers. [measured: reports/packB-per-frame.md §2.1, U60]

## Uploads: `SetDirty` and `KAnimBatch.UpdateDirty`

- `KBatchedAnimController.SetDirty` -> `KAnimBatch.SetDirty` -> slot index added to `dirtySet` (a `List<int>` with a
  `Contains` check), batch set flagged, `needsWrite = true`. Nothing else reads these fields. [code: FP/KAnimBatch.cs
  SetDirty, AddToDirty]
- An unchanged frame is not re-uploaded: `UpdateFrame` calls `SetDirty` only when the frame index changes (or on a
  forced rebuild). Below one anim frame per displayed frame there is no extra work; at speed 3 anims change frames
  three times as often, so uploads grow with game speed. [code: AC/KBatchedAnimController.cs UpdateFrame; measured
  behaviour: reports/zoomed-out-presentation.md §2.1]
- `KAnimBatch.UpdateDirty` (only for active batch sets): per dirty slot, write instance data (position and transform
  matrix read from the transform: several native calls), write symbol-instance data if its version changed, apply
  symbol overrides (`ApplySymbolOverrides`, which begins by binding every atlas texture of the batch); then
  `dataTex.Apply()`, and the other two textures only if written. [code: FP/KAnimBatch.cs UpdateDirty]
- Removing a controller from a batch (`Deregister`, also on every chunk crossing of a mover) clears its slot, applies
  the texture, and marks **every** remaining slot dirty. [code: FP/KAnimBatch.cs Deregister]
- Symbol overrides and tints are event-driven (version checks; tint setters only `SetDirty` on change), so they cost
  nothing per frame when unchanged. [report: reports/zoomed-out-presentation.md §3.2, not re-checked]

## Cameras

`CameraController.OnPrefabInit` builds the camera set: `baseCamera` (with `MultipleRenderTarget` and the light-buffer
compositor), `Infrared`, `SimOverlayCamera`, `Overlay` (the original `Camera.main`), `Light Buffer`, `overlayNoDepth`,
`uiCamera`, and timelapse cameras; `OrthographicSize` sets the size on every camera in its list.
[code: AC/CameraController.cs OnPrefabInit, OrthographicSize]. With the six `TextureLerper` cameras and
`VirtualCursorCamera` the game renders **15 cameras** per frame. [measured: reports/m0-engine-time.md §1.1,
packB-per-frame.md §2.5, U60]

| Camera(s) | CPU per frame (jet100) |
|---|---|
| baseCamera MRT / baseCamera | 0.195 / 0.081 ms |
| six TextureLerper cameras (Flow, Liquid, LiquidData, GasColour, GasDanger, GasPressure) | 0.27 ms together |
| uiCamera, Overlay, overlayNoDepth, SimOverlayCamera, timelapseCamera, VirtualCursorCamera, Light Buffer | 0.03-0.045 ms each |
| **total** | **0.81 ms** |

[measured: reports/packB-per-frame.md §2.5, U60]

- Engine rendering on jet100: 1.23 ms/frame (Camera.Render 1.05, culling 0.37, drawing 0.22), 461 draw calls, 360
  SetPass, 132k triangles. The render thread (1.5 ms) and GPU (~12 ms) never made the main thread wait.
  [measured: reports/m0-engine-time.md §0, §1.1, U60]
- Camera rectangles at ortho 20 (McBenchU60): every anim layer (Default, Pickupable, World, …) is seen only by cameras
  whose view equals the main view (73 × 42 cells); **no anim layer is world-sized**. The `Overlay`, `PlaceWithDepth`
  and `Construction` layers are seen by a second camera offset ~40 cells right and ~48 cells lower, so the union for
  those layers is wider than the screen. `VirtualCursor` is huge and `RTT` tiny; neither is an anim layer. A cull or
  defer test must use the union per layer. [measured: reports/test15-combined-zoom.md §4.1, U60]
- The lerper cameras cannot skip frames exactly: gas lerpers never reach blend 1 within a sim step at speed 3, and
  `lerp(a, b, 1)` on the float Flow texture is not bit-exact. [report: reports/packB-per-frame.md §2.5, not re-checked]
- `timelapseCamera` (a clone of the overlay camera hosting `Timelapser`) renders the overlay layers every frame from
  the position it was created at; disabling it is not provably invisible. [report: reports/packB-per-frame.md §2.5]

## Zoom facts

- Orthographic size is half the view height in cells. Vanilla default zoom is ortho 10 (saved camera in McBenchU60),
  maximum `maxOrthographicSize = 20` (private; `SetMaxOrthographicSize(float)` changes it, which camera-zoom mods use),
  minimum `minOrthographicSize` is a prefab value; the debug free camera uses `maxOrthographicSizeDebug`.
  [code: AC/CameraController.cs; measured default: reports/test13-nav-and-baselines.md §4]
- At ortho 20 a cell is 36 px on a 1440p screen (27 px on 1080p); an animated building is 70-150 px wide and a 0.5-cell
  status icon 18 px. At ortho 10 a cell is 72 px at 1440p [derived]. "Too small to see" does not hold at vanilla's
  maximum zoom, so reduced-rate animation is noticeable on fast machinery at speed 3.
  [report: reports/zoomed-out-presentation.md §3.1, §3.2]
- A sim-texture texel (one cell) is 27-36 screen pixels at maximum zoom, never under a pixel.
  [report: reports/zoomed-out-presentation.md §3.2]

### What vanilla already hides or skips when zoomed out

| Thing | Rule | Evidence |
|---|---|---|
| Duplicant name tags and their bars | canvas disabled when `orthographicSize >= HideDistance` (serialized prefab value) or an overlay is open; while shown, `Culling` re-tests up to 500 entries per frame against the visible range | [code: AC/NameDisplayScreen.cs IsVisibleToZoom, LateUpdate, Culling] |
| `AnimEventHandler.UpdateOffset` | skipped entirely at ortho >= 40; otherwise only for handlers in the visible range | [code: AC/AnimEventHandlerManager.cs] |
| Low-priority sounds | not played when ortho > `AudioMixer.LOW_PRIORITY_CUTOFF_DISTANCE` (10), outside cinematics | [code: AC/SoundEvent.cs IsLowPrioritySound; AC/AudioMixer.cs] |
| Threaded property textures | only the visible extents + 16 cells are filled | [code: AC/PropertyTextures.cs GetVisibleCellRange] |
| Kanim batches | only active chunks are updated and drawn (but see the 3-6x area above) | [code: AC/World.cs LateUpdate] |

Nothing in vanilla lowers animation rate, status-icon drawing or world-space bars with zoom.

## Gameplay versus presentation: what must stay untouched

- **AnimEventManager clocks.** `PlayAnim` creates an entry per playing anim (world list on scaled time, UI list for
  `VisibilityType.Always` on unscaled time). Each frame, for every non-paused entry: frame index from the clock,
  `PlayEvents`, clock `+= dt * GetPlaySpeed()`, updating events, and for a non-loop anim that reached its last frame,
  `StopEvents` and a queued `TriggerStop`. This runs for **off-screen** anims too. [code: AC/AnimEventManager.cs]
- **`TriggerStop` is gameplay.** It starts the next queued anim or, for a finished `Once` anim, stops it, raises
  `GameHashes.AnimQueueComplete` (state machines' `OnAnimQueueComplete` transitions hang on it) and may destroy the
  object (`destroyOnAnimComplete`). [code: AC/KBatchedAnimController.cs TriggerStop; AC/GameStateMachine.cs
  OnAnimQueueComplete]
- **Anim events are sounds.** Every `AnimEvent` subclass in U60 derives from `SoundEvent`, and the event lists come
  from `GameAudioSheets`. [code: grep of `: SoundEvent`/`: AnimEvent` in AC/; AC/AnimEventManager.cs PlayAnim]
- **The controller's own clock is visual but resynced.** `UpdateAnim` pushes the controller's time into the entry when
  they differ by 0.01 s or more, and `StopAnimEventSequence` copies the entry's time back into the controller.
  Skipping entries or clock advances therefore makes animations drift or jump. [code: AC/KBatchedAnimController.cs
  UpdateAnim; AC/KAnimControllerBase.cs StopAnimEventSequence; report: reports/packB-per-frame.md §1.1]
- **`UpdateFrame`'s `TriggerStop`/`AnimEnter`** on the visible path must run as vanilla; turning a chunk-visible but
  off-screen controller into an invisible one changes which controllers fire `AnimEnter`, so it is not exact.
  [report: reports/zoomed-out-presentation.md §2.5]
- **Safe to change (render-only):** when `KAnimBatch.SetDirty` is called for a stationary controller, which batches get
  a `DrawMesh` call, and redundant `MaterialPropertyBlock` writes. No gameplay code reads `dirtySet`, `needsWrite`, the
  batch textures or draw calls. [code: FP/KAnimBatch.cs; report: reports/zoomed-out-presentation.md §4]
- Batch membership and slot order decide draw order among equal-depth sprites in one batch; deferring re-registration
  of off-screen movers changes which of two overlapping sprites is on top. [report: reports/packB-per-frame.md §2.1]

Camera dependence in vanilla [inferred from code, not observed in game]: an off-screen `Default` controller's own clock
is frozen while its AnimEventManager entry keeps running. When its chunk becomes visible, `SetVisiblity(true)` writes
the frozen controller time into the entry. A `Once` anim that started off screen and scrolls into view before finishing
would therefore restart its event clock from the earlier time and finish later than if the camera had stayed away.

## Measured costs

| Item, per frame | Value | Evidence |
|---|---|---|
| `KAnimBatch.UpdateDirty` (McBench default zoom; ~120 dirty batches, ~12 us each) | 1.44 ms | [measured: zoomed-out-presentation.md §1, 744825] |
| `KAnimBatchManager.Render` | 1.09 ms | same |
| `KBatchedAnimUpdater.UpdateRegisteredAnims` / rest of its LateUpdate | 1.29 / 0.48 ms | same |
| AnimEventManager (`Global.Update`) | 0.71 ms (McBench); 2.22 ms on jet100 | same; [measured: packB-per-frame.md §1.1, U60] |
| Kanim pipeline share of F at default zoom (McBenchU60, F 13.1 ms) | ~4.5-5 ms | [estimate: zoomed-out-presentation.md §1] |
| jet100 default zoom: UpdateRegisteredAnims / ProcessMovingAnims / UpdateDirty / Render | 2.0 / ~1.1 / 0.24 / 0.38 ms | [measured: zoomed-out-presentation.md §5, U60] |
| Zoom ortho 10 -> 20, McBenchU60 speed 3: F | 13.12 -> 15.63 ms (+2.5) | [measured: zoomed-out-presentation.md §0, test13, U60] |
| same, speed 1 | ~+1.1 ms | [derived: zoomed-out-presentation.md §0] |
| same: render thread / GPU | 1.26 -> 2.16 / 6.3 -> 7.8 ms (not limiting) | [measured: zoomed-out-presentation.md §1, U60] |
| same: updateList | 1,189 -> 1,338 | [measured: zoomed-out-presentation.md §1, U60] |
| Hot Unity calls on McBenchU60 (speed 3): `GetPosition` / `PositionIncludingOffset` / `UpdateAnim` / `GetTransformMatrix` | 7,310 / 2,098 / 1,659 / 1,246 calls | [measured: test14-caches-subtick.md §2, U60] |
| PropertyTextures full-grid uploads (5 textures, `LoadRawTextureData` + `Apply`) | ~4.5 MB on jet100 | [code: AC/PropertyTextures.cs; measured: packB-per-frame.md §1.3, U60] |

Of the +2.5 ms zoom-out delta, about 85 % is estimated to be draw submission growing with active batches (Render plus
the engine's per-camera culling, +0.8 to +1.3 ms, speed-independent) and frame-change uploads (UpdateDirty plus
visible `UpdateAnim`, +1.0 to +1.5 ms at speed 3). This split is an estimate, not a per-section measurement.
[estimate: reports/zoomed-out-presentation.md §1]

Fps on McBenchU60 (60 Hz cap via `targetFrameRate`, hooks off, one 22 s window each) [measured:
reports/test13-nav-and-baselines.md §0, U60]:

| Speed | ortho 10 vanilla / with the project's exact fixes | ortho 20 vanilla / with fixes |
|---|---|---|
| 1 | 57.1 / 58.1 | 55.6 / 57.4 |
| 3 | 35.0 / 42.1 | 29.4 / 35.0 |

Combined table (test 15): vanilla vs the project's mod with every exact feature that passed (Unity-call caches on,
presentation cuts off), McBenchU60 (40 dupes), mods Airlock Door + probe, hooks off, 25 s windows; "capped" = vsync
off and a 60 fps cap, "game vsync" = `vSyncCount 1` as the game sets it; display 59.95 Hz. [measured:
reports/test15-combined-zoom.md §6, U60]

| Speed | Zoom | Pacing | Vanilla fps (p99 ms) | Mod fps (p99 ms) | Change |
|---|---|---|---|---|---|
| 3 | ortho 10 | capped | 33.7 (52.7) | 42.0 (36-41) | +25 % |
| 3 | ortho 10 | game vsync | 34.3 (53.9) | 37.7 (48.9) | +10 % |
| 3 | ortho 20 | capped | 30.9 (53.7) | 36.9 (40) | +19 % |
| 3 | ortho 20 | game vsync | 26.0 (67.0) | 35.5 (51.1) | +36 % |
| 1 | ortho 20 | capped | 56.5 (44.0) | 57.3 (31.4) | +1.5 % |
| 1 | ortho 20 | game vsync | 58.2 (38.8) | 58.6 (31.7) | +0.5 % |

- Sim cost M1 at speed 3: vanilla 160-171 ms per game-second, mod 144-147; F vanilla 14.7 (ortho 10) / 16.3 (ortho 20)
  ms, mod 13.3 / 15.3.
- At speed 1 both sit at the 60 Hz cap; the difference is in hitches (p99 31-32 vs 39-44 ms).
- At speed 3 zoomed out the mod is still ×1.6-1.7 away from 60 fps. The frame model gives
  (1000 − 3 × 144.5) / 15.3 = 37 fps, matching the measurement; even with the sim entirely off the main thread, the
  main thread's own cap would be 1000 / F = 65 fps at ortho 20 [derived: same §6].
- Noise: four "all off" windows of the same cell read 33.4-38.5 fps (mean 36.4); single-window cells carry ±5-10 %.

## What reducing presentation work gained

| Change (all exact: same pixels and gameplay) | Gain | Evidence |
|---|---|---|
| AnimEventManager: update no-event entries in place, same clock expression and finish test | `Global.Update` 2.215 -> 1.421 ms/frame (-0.79) on jet100; 0 mismatches in 657,346 entries | [measured: packB-per-frame.md §1.1, U60] |
| Skip re-uploading sim textures when no sim step ran since the last upload | -0.08 ms/frame on jet100 (29-30 % of uploads skipped; 52 % on McBench) | [measured: packB-per-frame.md §1.3, U60] |
| `SuitMarker.Update` (gameplay, every checkpoint every frame): vanilla calls `CanDropOffSuit`, `GetPartiallyChargedOutfit`, `GetStoredOutfit` per attached dock, each rescanning the dock's storage with a `GetComponent<KPrefabID>` per item; scan once per dock and cache components while alive (`GetComponent` returns the first component of its type, which stays first until destroyed) | 0.305 -> 0.167 ms/frame on jet100 (9 checkpoints, 5-6 docks each; ~32 µs per call); 0 mismatches in 9,351 | [measured: U60-763325] |
| Cache transform positions / components / object liveness (many presentation call sites) | F 13.86 -> 13.24 ms (-0.62), fps +8.2 % on McBenchU60 | [measured: test14-caches-subtick.md §2, U60] |
| Defer uploads of stationary sprites no camera can see; skip `DrawMesh` for batches with no sprite near any camera; bind atlases once per batch | estimated −1.2 to −2.3 ms at ortho 20; **measured +1.5 to +1.9 ms (slower)** at ortho 20, no gain at ortho 10; exact (see below) | [measured: test15-combined-zoom.md §3-4, U60] |

Why the exact presentation cuts lost (ortho 20, speed 3, hooks-on section pair; main thread ms per frame) [measured:
reports/test15-combined-zoom.md §4.3, U60]:

| Item | off | on | Δ |
|---|---|---|---|
| `KAnimBatchManager.Render` (culling replacement loop) | 0.766 | 1.551 | **+0.79** |
| `KAnimBatch.UpdateDirty` (dirty batches per frame) | 0.751 (86) | 0.549 (63) | −0.20 |
| `KBatchedAnimUpdater.UpdateRegisteredAnims` (per-change off-view test) | 1.512 | 1.747 | +0.24 |
| engine `Camera.Render`, 15 cameras | 1.21 | 1.14 | −0.07 |
| render thread (not limiting) | 2.19 | 1.83 | −0.35 |

- The cull removed 26 % of draws at ortho 20 (148 of 567 batches; 9 % at ortho 10) but read ~1,350 positions per
  frame to decide, costing more than vanilla's whole `Render` (~0.6 µs per position read [derived]). Engine culling
  and drawing on the main thread barely moved (−0.07 ms) although a quarter of the draws were gone.
- The off-view deferral skipped 72 % of frame-change uploads (570 of ~790 per frame) and saved ~0.2 ms, while the
  per-change decision cost ~0.24 ms: net zero. Atlas bind-once skipped 43-47 % of binds, too small to resolve.
- Frames over 100 ms appeared in 5 of 10 speed-3 windows with any of these features on vs 0 of 10 with all off,
  which suggests per-frame allocation bringing the incremental GC's finishing frame forward [estimate; no heap log].
- A reduced-rate animation LOD (stationary on-screen sprites updated every 2nd frame) deferred only 8 % of frame
  changes (63 of 807) and cost +1.0 ms alone. Its look was recorded frame by frame for a later decision; the clips were
  not kept. (Recording every rendered frame from inside the game, by copying the back buffer to a RenderTexture at
  end of frame and reading it back asynchronously, roughly halved the frame rate: 17.7-26.2 fps against 33-38.)
- Lesson for any culling or LOD feature: a test that costs well under a microsecond per item, run per controller or
  per batch each frame, can exceed the work it saves; cache bounding boxes per batch and refresh them on membership or
  move events, compare with the chunk rectangle first, and measure the decision cost separately before the saving.
- For your own UI graphics the same holds for texture uploads: a frame-time graph drawn by rewriting an 840×280
  `Texture2D` cost 18.9-33.8 µs per frame with its tab open and 0.6-3.4 ms per redraw (under Moono); a mesh of at most
  420 quads replaced it at a few µs. [measured: reports/mod-perf-port.md stage 2, U60-764025]

Cuts that were evaluated and found not worth it or not exact: culling status icons or name tags (readable at ortho 20;
names already hidden), lower-rate property textures (texels are larger than pixels), symbol/tint updates (already
event-driven), reduced-rate updates for moving sprites (visible stepping). [report: reports/zoomed-out-presentation.md §3.2]

What dirties uGUI every frame (171 frames, 122 dupes) [measured: reports/packB-per-frame.md §2.3-2.4, U60-763325]:
- World-space canvas: content `KImage`s, 39 calls per frame. `ProgressBar.Update` sets `fillAmount` every frame, but
  Unity dirties a graphic only on a real change.
- Screen-space overlay canvas (5,062 graphics): re-dirtied by `NotificationScreen` (its BG collider) in 30 % of frames,
  `PopFX` in 8-19 %, the vitals sparklines in 9 %. No writes of unchanged text or meter values were found.
- Small per-instance `Update`s (heat post-processing effect ×1,252, `MultiToggle` ×692): the body is ~50-100 ns each,
  the rest is Unity's native dispatch; only disabling the component removes that cost.

### Why they lost, and a per-batch redesign (2026-11-19)

- **Upload cost follows dirty batches, not sprites:** 8.7 µs per dirty batch (one `Texture2D.Apply` plus fixed
  overhead) both with and without off-view deferral. Deferring 72 % of sprites removed only 27 % of dirty batches,
  because a batch with one visible change still pays in full; the per-controller test meanwhile ran ~790 times per
  frame. Culling per object cost more (1,352 native transform reads per frame) than the draws it removed, and its saving
  landed on the render thread. [measured: test15 numbers analysed in zoomout-presentation.md §1]
- A redesign that decides once per batch set per frame was built (the performance mod 0.13, off by default) and measured once on
  763796 at ortho 20: the batch-set upload throttle gave nothing (F +0.08-0.09 ms); throttling the four every-frame
  `PropertyTextures` (SolidDigAmount, FogOfWar, SolidLiquidGasMass, SolidLiquidGasMassForLight) to every 2nd frame
  lowered F by 0.3-0.8 ms in 4 of 4 pairs; neither helps at the default zoom (ortho 10). Details, the must-stay list
  and the owner's no-mechanics rule: compromise-speedups.md. [measured: sessionO-variants-zoom.md §5]
- **The default zoom on load is ortho 10**; same launch, F was 10.0 ms there against 12.1-12.9 ms at ortho 20.
  [measured: sessionO-variants-zoom.md §5]

## Guidance for mods

- Leave new animated objects at `VisibilityType.Default`. `OffscreenUpdate` keeps a controller in the update list off
  screen, `Always` puts it in an always-active, never-culled batch set. [code: AC/KBatchedAnimController.cs
  ConfigureUpdateListener; FP/KAnimBatchManager.cs Register]
- Every moving kanim object costs `UpdateAnim` and a `SetDirty` every frame wherever it is, plus a whole-batch
  re-upload on each 32-cell chunk crossing. Hundreds of movers are the main presentation cost on big colonies.
  [code: AC/KBatchedAnimController.cs UpdateAnim; FP/KAnimBatch.cs Deregister; measured: packB-per-frame.md §2.1]
- Move kanim objects with the game's position setters (`TransformExtensions.SetPosition`, which marks
  `CellChangeMonitor` dirty) rather than raw `transform.position` writes. A controller that is not in the update list
  only notices a move through those paths. [code: FP/TransformExtensions.cs SetPosition; inferred from
  AC/KBatchedAnimController.cs UpdateAnim; report: zoomed-out-presentation.md risk R3]
- To cull or defer kanim work, test against **every enabled camera's** rectangle for that layer plus the `Overlay`
  layer (post-processing redraws batches there), and flush everything during timelapse capture (`World.LateUpdate`
  draws the whole world then). [code: AC/World.cs LateUpdate; FP/KAnimBatchManager.cs RenderKAnimPostProcessingEffects]
- If you need an object's anim to finish on time regardless of the camera, drive gameplay from game time (a timer or
  state-machine duration), not from `AnimQueueComplete` alone (see the camera-dependence note above). [inferred]
- Never skip AnimEventManager entries or `TriggerStop`; only render-side calls are safe to defer or drop.

## Not investigated

- The vertex shader (not in the decompile); see kanim-data-and-loading-screen.md for what is rebuilt from data.
- `StatusItemRenderer` internals beyond its measured cost (0.12 ms/frame, one DrawMesh and SetPass per visible entry
  [report: zoomed-out-presentation.md §1]); `GroundRenderer`/`BlockTileRenderer`, light buffer and fog of war (GPU side).
- The value of `NameDisplayScreen.HideDistance` and `CameraController.minOrthographicSize` (prefab data).
- The camera-dependence of `Once` anims has not been observed in game.
- The presentation cuts in the shipping (non-dev) build, on the 122-dupe colony, and with a heap log over an on/off pair.
- Moving presentation work into the render window (frame-loop-and-scheduler.md "The render window"): estimated at
  +1 to +4 % fps, not built.

## Sources

- Decompile U60: `FP/KAnimBatchManager.cs`, `FP/KAnimBatch.cs`, `FP/KAnimBatchGroup.cs`, `AC/KBatchedAnimController.cs`,
  `AC/KAnimControllerBase.cs`, `AC/KBatchedAnimUpdater.cs`, `AC/AnimEventManager.cs`, `AC/AnimEventHandlerManager.cs`,
  `AC/SoundEvent.cs`, `AC/AudioMixer.cs`, `AC/World.cs`, `AC/Global.cs`, `AC/Grid.cs`, `AC/GridSettings.cs`,
  `AC/CameraController.cs`, `AC/NameDisplayScreen.cs`, `AC/PropertyTextures.cs`, `AC/GameHashes.cs`,
  `AC/GameStateMachine.cs`.
- Reports: `zoomed-out-presentation.md`, `test13-nav-and-baselines.md`, `test14-caches-subtick.md`,
  `test15-combined-zoom.md`, `partial-threading-candidates.md`,
  `packB-per-frame.md`, `m0-engine-time.md`, `prior-art-unity-perf-mods.md` §A2, §D.
