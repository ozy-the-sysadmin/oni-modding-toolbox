# Kanim data model, and what can run during a load

Build: U60-763325. Source: decompiled `KAnim.cs`, `KBatchGroupData.cs`, `KGlobalAnimParser.cs`,
`KAnimGroupFile.cs`, `KBatchedAnimController.cs`, `SymbolOverrideController.cs`, `AccessorySlot(s).cs`,
`MinionStartingStats.cs`, `UIDupeRandomizer.cs`, `LoadingOverlay.cs`, `App.cs`.
Confidence: data layout high (read from code); drawing maths medium (the vertex shader is not in
the decompile, the maths is rebuilt from the data the GPU receives). Written 2026-11-17; on 2026-11-18
The test mod's loading screen, built on this file, ran in game (U60-763612), and the native-window advice
was corrected from a standalone repro (see "Loading blocks the main thread"). 2026-11-19: Duplicant
accessories, swap builds and the kanim file format (code read for a planned personalities feature);
later that day hair construction and the Bionic look (code read, sprite measurements, offline renders).

## Loading blocks the main thread

- `LoadingOverlay.Load(cb)` shows the "Loading..." screen, then its `Update` waits one frame and
  calls `cb` on the next. `cb` ends in `App.LoadScene(name)`, which only sets a flag;
  `App.LateUpdate` of the same frame runs `SceneManager.LoadScene` **synchronously**.
- From there until the colony has spawned, the main thread barely returns to Unity: no rendering,
  no input, no coroutines. A mod cannot animate a Unity object during a save load.
- The `LoadingOverlay` object is parented to the front end (or `ssOverlayCanvas` in game), so the
  scene change destroys it. `Game.DestroyInstances` clears the static.
- New-game world generation (`OfflineWorldGen`) is different: it runs on worker threads and the
  screen stays live; it then calls `App.LoadScene` directly, without `LoadingOverlay`.
- What still runs during the freeze: other threads. A Win32 window created by a background thread
  has its own message queue, so it keeps receiving the mouse and can repaint, **provided it has no
  owner or parent on the game's thread**. Corrected 2026-11-18 (an earlier version of this file
  recommended an owned `WS_POPUP`): a cross-thread owner or parent attaches the two threads' input
  queues, and during a load every key press and every mouse move (Unity registers raw input, one
  `WM_INPUT` per move) queues input for the frozen thread, so the overlay gets no clicks until the
  load ends (PITFALLS #184) [measured: standalone repro, 2026-11-18]. What works: an unowned
  `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` popup, `MA_NOACTIVATE` on
  `WM_MOUSEACTIVATE` (focus stays with the game), hidden while a window of another process is in
  the foreground (allow class `Ghost`, Windows' stand-in for a hung window; during a load the game's
  foreground window is that ghost). `SetCapture` from the overlay thread still works for drags.
  Paint with `BeginPaint`/`EndPaint` and bound the messages handled per frame (PITFALLS #185).
  Calls that send messages to the game window (`SetWindowPos` on it, `SendMessage`) block on the
  frozen thread; `GetClientRect`, `ClientToScreen`, `GetWindowDpiAwarenessContext` and `IsIconic` do
  not send messages and are safe. That thread must not touch any Unity object: copy what it needs
  (pixels, glyph metrics, animation data) on the main thread first. Managed threads still pause
  during the main thread's garbage collections. The test mod's loading screen is built this way and ran
  in game on 2026-11-18 (OS screen captures showed the overlay; a Duplicant was dragged and thrown
  during a load) [measured: the test mod's harness `oscapture.ps1`].
- The game's hand cursor is the texture `Assets.GetTexture("cursor_hand")`, hot spot top-left
  (`InterfaceTool.SetLinkCursor`) [code: AC/InterfaceTool.cs ~407].
- The game only uses `FullScreenMode.FullScreenWindow`, `Windowed` and `MaximizedWindow`
  (`GraphicsOptionsScreen`), never exclusive fullscreen, so another window can sit on top.
- End of a load, from a mod's point of view: `App.isLoading` false, `Game.Instance.isSpawned`, and
  a few consecutive short frames. `Game.OnSpawnComplete` fires from the first `Game.LateUpdate`.

## Kanim: where the parsed data lives

Raw bytes are dropped after boot (`KAnimFile.FinalizeLoading`). Everything is in `KBatchGroupData`,
one per batch group: `KAnimBatchManager.Instance().GetBatchGroupData(tag)`. Flat lists: `anims`,
`animFrames`, `frameElements`, `builds`, `frameElementSymbols`, `symbolFrameInstances`, `textures`.
All of it is loaded once per process, before the main menu (`Assets.LoadAnims`, then `Db`).

| Type | Fields that matter |
|---|---|
| `KAnimFileData` (`KAnimFile.GetData()`) | `batchTag`, `animBatchTag`, `animCount`, `GetAnim(i)`, `build` |
| `KAnim.Anim` | `name`, `frameRate`, `firstFrameIdx` (absolute in `animFrames`), `numFrames` |
| `Anim.Frame` | `firstElementIdx` (absolute in `frameElements`), `numElements` |
| `Anim.FrameElement` | `symbol` (hash), `frame`, `transform` (`Matrix2x3`), `multAlpha`. No layer, no RGB. |
| `Build.Symbol` | `hash`, `build`, `firstFrameIdx` (absolute in `symbolFrameInstances`), `numFrames`, `GetFrameIdx(animFrame)` (absolute index or -1 = draw nothing) |
| `Build.SymbolFrameInstance` | `bboxMin/Max` (animation units), `uvMin/Max`, `buildImageIdx` (index in the group's `textures`, -1 on anim-only copies) |

Name to frames: find the anim by `name` among `data.GetAnim(0..animCount)`; then
`group.TryGetFrame(anim.firstFrameIdx + f, out frame)` and
`group.GetFrameElement(frame.firstElementIdx + k)` with the group of `data.animBatchTag`.

## Kanim: how an element becomes a quad

- Animation space: kanim units, **y down**, origin at the object's pivot (a Duplicant's feet).
  200 units = one cell; the controller scales by `animScale = 0.005` and flips y.
- Quad corners = the symbol frame's box (`bboxMin`..`bboxMax`) pushed through the element's
  transform: `x' = m00*x + m01*y + m02`, `y' = m10*x + m11*y + m12`.
- `uvMin` is the top-left of the picture, `uvMax` the bottom-right, in Unity's bottom-up v
  (so `uvMin.y > uvMax.y`). Box units per texture pixel is not always 1: map box to uv rectangle.
- Colour: multiply by `multAlpha` only. Instance tint is white by default.
- Draw order: element 0 of a frame is in front (inferred from `KAnimBatchGroup.BuildMesh`); draw
  from the last element to the first. Check on screen: eyes must be over the head.
- Atlases are not script-readable. Copy with `Graphics.Blit` to a `RenderTexture` and `ReadPixels`.
  `StreamedTextures.GetTexture(tex.name)` gives the high-resolution copy when
  `StreamedTextures.AreBundlesLoaded()`; uvs are fractions, so either texture works.

## Kanim: how a Duplicant's look is assembled

- Animations come from `anim_*_kanim` files in the `"human"` group; they contain no pictures.
- `body_comp_default_kanim` supplies the default picture for every symbol.
- Each accessory slot (`Db.Get().AccessorySlots`: Hair, Eyes, HeadShape, Mouth, Body, Arm, ArmLower,
  Belt, Hand, Neck, Cuff, Pelvis, Leg, Foot, ArmLowerSkin, ArmUpperSkin, LegSkin, Hat, HatHair...)
  has a `targetSymbolId` (`snapTo_hair`, `torso`, ...) and accessories whose `symbol` lives in a swap
  build (`head_swap_kanim`, `hair_swap_kanim`, `body_swap_kanim`, `hat_swap_kanim`).
- Personality to accessories: `MinionStartingStats.CreateBodyData(personality)` then
  `slot.Lookup(bodyData.x)`. `UIDupeRandomizer.Apply` (the main-menu Duplicants) is the shortest
  complete example.
- An override replaces the target symbol's frame number `i` (ordinal among the target's symbol
  frames) with the source symbol's frame `min(i, source.numFrames - 1)`, and always uses the source
  build's texture 0 (`SymbolOverrideController.ApplyOverrides`).
- Hidden on a plain Duplicant: `snapTo_hat`, `snapTo_hat_hair`, `snapTo_headfx`, `snapTo_chest`,
  `snapTo_neck`, `snapTo_goggles`, `snapTo_pivot`, `snapTo_rgtHand`, `necklace`, `skirt`.
  Symbol hashes are case-insensitive (`KAnimHashedString`).
- In-game faces are driven further by `FaceGraph` (expressions, blinking); the plain override is
  what the main menu uses.

Details read for a planned personalities feature (2026-11-19; code read, plus an independent offline
parser that renders correct Duplicants; nothing run in game) [code: AC/MinionStartingStats.cs,
AC/Accessorizer.cs, AC/AccessorySlot.cs, AC/Database/Accessories.cs, AC/KGlobalAnimParser.cs]:
- `CreateBodyData(p)` builds names `eyes_{n:000}`, `hair_{n:000}`, `headshape_{n:000}`, `mouth_{n:000}`,
  `torso_ / arm_sleeve_ / arm_lower_sleeve_{body:000}`, `arm_lower_ / arm_upper_ / leg_skin_{arm_skin or
  leg_skin or headShape:000}`; neck, leg, belt, pelvis, foot, hand_paint and cuff use `_{n:000}` when
  n != 0, else the default symbol. `Accessorizer.ApplyBodyData` adds one accessory per slot plus
  `HatHair.Lookup("hat_" + hairName)`.
- Accessories are registered by `AccessorySlot.AddAccessories` (symbols of the slot's swap build whose
  name starts with the slot id, lower case) and `Accessories.AddCustomAccessories` (story Duplicants'
  bodies), which picks the slot by **substring** of the slot id, first match in slot order (Eyes, Hair,
  HeadShape, Mouth, Hat, Hat_Hair, ...), so a `hat_hair_*` symbol lands in Hair: add those yourself.
- Adding a mod accessory after the slots exist (the test mod's HairstyleContent, 2026-11-20, compiled, not run): the same
  steps as `AccessorySlot.AddAccessories` — `new Accessory(symbolName, Db.Get().Accessories, slot, anim.batchTag, symbol,
  anim)` (the constructor adds it to `Db.Accessories`), `slot.accessories.Add`, `HashCache.Get().Add(IdHash.HashValue,
  Id)` — **plus `Db.Get().ResourceTable.Add(accessory)`** when done after `Db.Initialize`: the table is filled once by
  `CollectResources` at the end of `Initialize`, and `ResourceRef.OnDeserialized` resolves saved accessories through
  `Db.GetResource` (a linear search of that table), so without it a saved Duplicant loses the accessory. The saved id is
  the guid `<Accessories guid>.<symbol name>`: two mods registering the same symbol name read each other's saves.
  Appended accessories are never picked at random (`MinionStartingStats` only takes `accessories[0]` of HatHair, Belt,
  Foot, Cuff, Hand as fallbacks). [code: AC/AccessorySlot.cs:45-60, AC/Db.cs:219-258, AC/ResourceRef.cs:47-58,
  FP/Resource.cs:20-35]
- **Every hair needs a `hat_<hair symbol>` in HatHair.** `MinionIdentity.OnSpawn`, `CrewPortrait`,
  `FullBodyUIMinionWidget` call `HatHair.Lookup("hat_" + HashCache.Get().Get(hair.symbol.hash)).symbol` with no null
  check, so a hair without its hat version throws when the Duplicant spawns or is drawn in a portrait.
  [code: AC/MinionIdentity.cs:202, AC/CrewPortrait.cs:247,283, AC/FullBodyUIMinionWidget.cs:51,80,90]
- Swap builds: `head_swap` (headshape_001-007/009/010, eyes_001-014, mouth_001-009, cheek_001-009,
  headfx_*), `hair_swap` (hair_ and hat_hair_ 001-023, 027-033, 035-038, 043-057), `body_swap`
  (torso/arm_sleeve/arm_lower_sleeve 001-007, arm_lower/arm_upper/leg_skin 001-005/009/010),
  `body_comp_default` (defaults, plus neck/belt/cuff/foot/hand_paint/pelvis/leg _005/_006). Parts no
  personality uses: hair_051 (bald), eyes_014, headshape_006, mouth_007, torso_006 are the Remote
  Worker's (`RemoteWorkerConfig.CreateBodyData`); eyes_010, eyes_011, torso_007 are referenced nowhere.
- Skin tone and hair colour are baked into each numbered symbol (no tint). A skin tone spans
  headshape_N, mouth_N, cheek_N (`MinionIdentity.OnSpawn` derives the cheek from the mouth name),
  arm_lower_N, arm_upper_N, leg_skin_N. Frames per symbol: hair 3 (front, back, side), hat_hair 3,
  headshape 4, eyes 44-46, mouth 55, torso 15, arm_sleeve 8; `FaceGraph` re-maps eyes/mouth frames
  through `head_master_swap_kanim`.
- Portrait anims in `anim_idles_default_kanim`: `ui_idle` (1 frame, head only; element 0 in front) and
  `idle_default` frame 0 (full body); hair minus headshape offset is (6, -120.95) units, eyes carry a
  ~10 degree rotation. sharedassets0 holds half-resolution atlases (0.5 px per kanim unit); the
  full-resolution copies are `<build>_hires_0` in `StreamingAssets/hires_base_bundle`.
- File formats (`KGlobalAnimParser`): build = "BILD", version 9/10, symbol count, frame count, name,
  then per symbol hash, path (v10), colourChannel, flags, frame count, and per frame sourceFrame,
  duration, imageIndex, x, y, w, h, u1, v1, u2, v2 ((x, y) = box centre, v top-down); trailing hash
  table. anim = "ANIM", version 5, two ints, anim count, per anim name, root hash, fps, frame count, per
  frame bbox and elements (symbol, frame, folder, flags, alpha, r, g, b, m00, m10, m01, m11, m02, m12,
  z); trailing int and hash table.
- New art from a mod (not run): a mod kanim (`anim/<group>/<name>/<name>_build.bytes`, `_anim.bytes`,
  `_0.png`), then in a postfix on the `AccessorySlots` constructor `slot.accessories.Add(new
  Accessory("hair_901", Db.Get().Accessories, slot, anim.batchTag, symbol, anim))`, and the same for
  `hat_hair_901` in `HatHair`. `SymbolOverrideController` adds the source build's texture 0 to a
  per-controller atlas list capped by `KAnimBatchManager.MaxAtlasesByMaterialType`: keep all new art in
  one kanim with one texture. Whether a mod kanim needs batch-group setup to serve as an override
  source is unknown.
- Missing accessories after a mod is removed: save-load-and-serialization.md "What happens when a mod is
  removed".

Hair construction and the Bionic look (2026-11-19, second study; code read, data measured from the hi-res sprites,
offline renders only, preview pages in `<mod repo>\_previews\dupes\`; nothing built or run in
game) [code: AC/Accessorizer.cs, AC/MinionResume.cs AddHat/RemoveHat, AC/MinionStartingStats.cs, AC/BaseMinionConfig.cs,
AC/BionicMinionConfig.cs]:
- A hair is two symbols in `hair_swap`: `hair_NNN` (frames 0 front/three-quarter, 1 back, 2 side profile) and
  `hat_hair_NNN` (3 frames; hair_046's has 5). In `anim_idles_default`, frame 0 is used by `idle_default`,
  `idle_emote`, `slouch` and `ui_idle`, frame 1 at the start of `idle_pst` (turning away), frame 2 by `ladder_idle` and
  `pole_idle`; which frame walking uses was not checked. All hair symbols share one snap point, so a piece cut from one
  hair's frame k sits correctly on another hair's frame k.
- With a hat (`Accessorizer.UpdateHairBasedOnHat`, `MinionResume.AddHat/RemoveHat`) `snapto_hair` is hidden and
  `snapto_hat_hair` + `snapto_hat` shown. The hat-hair is a separate drawing: often identical (hat_hair_004 = hair_004),
  but buns move low (hat_hair_008/030 twin buns at ear level, hat_hair_037 Pei's bun at the nape).
- Hair is drawn over eyes, mouth and head (`ui_idle` order: neck, hat, goggles, mouth, hat_hair, hair, eyes, headfx,
  headshape; element 0 in front), so anything "behind the head" must be pre-cut against the head silhouette (all head
  shapes share one). Facial hair can be a hair accessory: Jorge's beard is drawn inside hair_045's front frame, leaving
  the mouth's 55 frames vanilla.
- Drawing style measured on 40 human hairs (front frames, hi-res: 1 texture px = 1 kanim unit): outline 4.5 px median
  (2-9 px, 1-2 px at lock tips, 10-20 px pooled in crevices), no thicker side; ink pure black on light and mid hair, a
  dark tint of the hair colour on dark hair; edge anti-aliasing over 1.25-1.5 px; ink 30-40 % of the painted area; two
  flat tones with a hard edge, shade about 0.7x fill luminance and mostly under the fill (light from above); a third
  highlight tone only in some later hairs (021, 022, 055, 057); 4-9 big locks with pointed tips, volume beyond the head.
- Mixing hairs works offline: cut a polygon from one hair, re-ink the cut edge, recolour onto the base hair's tone ramp,
  and layer it behind the base so the base outline covers the join (45 min to 1.5 h per style for all six sprites).
  Locks only a few px wide turn into black lines when recoloured darker.
- **The Bionic look is accessories.** Bionic personalities use Body/Neck/Belt/Cuff/Foot/Hand/Pelvis/Leg 5 (the suit),
  ordinary skin-tone parts, eyes 7-13 (cyber eyes; Sonyar keeps eyes_004) and hair 035 or 046-050; Steela's
  headshape_007 adds a grey skull band. All head hardware (side plates, ear ports, jaw plates, the fin, light tubes) is
  drawn **inside** hair_046-050 (all frames and hat versions); there is no hardware slot. Both models build from
  `BaseMinionConfig.BaseMinion` with the same 9 anim files, so any accessory works on either.
- What makes a Duplicant Bionic in game logic is `Personality.model`: `MinionStartingStats` picks by model, rolls Bionic
  traits and skips aptitudes for it, and `Deliver` instantiates `Assets.GetPrefab(personality.model)`. A Bionic look for
  a new face therefore needs a new personality with `model = GameTags.Minions.Models.Bionic` and `requiredDlcId =
  DLC3_ID` (one model per personality) whose hair is a mod symbol (regular hair plus hardware). `BionicMinionConfig`
  requires DLC3, so such a personality must never be offered without it. Offline, regular faces with the suit, cyber
  eyes and hardware under their own hair read as Bionic in 6 of 8 renders.

## Useful Duplicant animations

| File | Anim |
|---|---|
| `anim_idles_default_kanim` | `idle_default` |
| `anim_loco_new_kanim` (floor and ladder locomotion; also `anim_loco_firepole_kanim`, `anim_loco_tube_kanim`) [reported: RemoteWork findings] | `floor_floor_1_0_loop` (walk in place, facing right), `fall_loop` |
| `anim_cheer_kanim` | `cheer_pre`, `cheer_loop`, `cheer_pst` |
| `anim_react_wave_kanim` | `react` |
| `anim_sleep_floor_kanim` | `working_loop` |
| `anim_interacts_planttender_kanim` (plant tending, crouched; same batch group 0x11B1B1ED as Duplicant and robot anims) [seen: batch 13] | exactly `working_pre`, `working_loop`, `working_pst`: a generic work loop another worker (the Remote Worker) can play |
| `anim_construction_default_kanim` (Duplicants list it second) [seen: batch 13] | 48 anims (pickup, place, dig, build); **no `working_*`** |

Looking anims up by name: `KAnimFileData.GetAnim(string)` takes the name; `HashedString.ToString()` returns "0x" plus the
hex hash, never the name, so passing a `HashedString` through `ToString()` never matches. Keep anim names as `string`
constants (PITFALLS #235) [code: FP/HashedString.cs; seen: batch 13].

Navigation transition anim names default to `<start>_<end>_<x>_<y>` in lower case, with `_pre`/`_loop`
when looping with a pre anim and `_x`/`_y` with an axis (`NavGrid.Transition` constructor); the fall
anim's file is not confirmed from code: search the anims by name at run time.

See ui-screens-and-side-screens.md, ui-hud-overlays-and-game-screens.md ("A HUD element of your own", `LoadingOverlay`), frame-loop-and-scheduler.md.
