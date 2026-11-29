# Mono runtime, JIT settings, pre-loader and GC

Build: U60-763612 (public_testing, buildid 26744932), Unity 6000.3.17f1 (cf0352b38e81), Mono `mono-2.0-bdwgc.dll`
(SHA-256 0CB20F71…, Boehm, incremental). Written 2026-11-18 from the retired performance project's reports of the night
of 2026-11-17/18.
**Updated 2026-11-19 for the released build U60-763796** (default branch, buildid 26770249): release player, release IL,
same Mono code (§1b); pre-loader 1.1.0 for the release player (§4b); the rebuilt Mono with the LLVM JIT has its own file,
mono-rebuild-llvm.md. Where §1-§4 describe the test build, they still hold for it; §1b says what changed.
**2026-11-26:** hotfix U60-764025 (buildid 26798728; same `UnityPlayer.dll` B3938532… and Mono 39EFA6FA… as 763796):
turning incremental GC off and scheduling collections (§6b, pre-loader 1.2.0 in §4c); how to rebuild the pre-loader and
the JIT-state tools whose source is not kept (§4, §1b); pointers into the retired project removed.
Confidence: high for facts read from the binaries and for the in-game A/B results (one machine, Ryzen 7800X3D, 40-dupe
McBenchU60, speed 3, zoomed out); medium for the offline host ratios (engine-free game code only); low for the CoreCLR
projections (estimates for things never built).
Read this when: you want a global speed-up of all managed code (JIT flags, inline limit, IL clean-up), you need a setting
in the game process before Mono starts (pre-loader), you reason about Boehm GC costs, or someone proposes swapping the
runtime (CoreCLR, oni-moono) or the Unity player.
Related: main-thread-time.md (where the main thread's time goes; the 74 % managed share), project-setup-and-harmony.md
(Harmony on Mono, generic sharing, `-O=-gshared,-inline` for patching), performance-and-threading.md (frame model, GC in
play, what paid), PITFALLS-performance-and-threads.md #91 and #124-#132, debugging-and-testing.md (testing aids).

Report names in evidence tags refer to the retired project's reports, which are not kept; the numbers are given here.
2026-11-26 abbreviations: GTP = gc-trade-prep.md, GT2 = gc-trade-v2.md, SS/ST/SU = sessionS-gc-trade.md,
sessionT-gc-option-b.md, sessionU-gc-load-end.md. Abbreviations: NWR = non-workshop-routes.md,
SA = sessionA-release-player.md, RRF = runtime-replacement-feasibility.md, SD = sessionD-sampler-jitflags.md,
SE = sessionE-jitflags-confirm.md, PJ = preloader-jitflags.md, GMG = global-managed-gains.md, S2R =
threaded-sim-stage2-results.md. 2026-11-19: PP = port-public-763796.md, SI/SJ/SK/SL/SM/SN/SO = sessionI-rebuilt-mono.md,
sessionJ-perfmon-and-preloader.md, sessionK-llvm-mono.md, sessionL-check-and-perfmon-retest.md,
sessionM-release-build-first-look.md, sessionN-release-build-stack.md, sessionO-variants-zoom.md.

## Summary

- **2026-11-19: the released build 763796 ships Unity's stock release (non-development) player and release-compiled
  game IL, with the same Mono code as the test build** (only the signature differs). The release player has no
  `MONO_ARGUMENTS`, no profiler markers or `FrameTimingManager`, and no main-thread checks. `MONO_INLINELIMIT` still
  works (Mono reads it). Pre-loader 1.1.0 applies the `-O` set before `mono_jit_init_version` through a one-shot
  `GetProcAddress` pass-through. On 763796 the pre-loader layer measured **+10.2 % fps over the performance mod applying `-O` at mod
  load** (3 vs 2 launches, every P launch above every M launch). [measured: PP §1, §4; SM Q2; SN Part 2]

- **The test branch ships Unity's development player and debug-compiled IL.** `UnityPlayer.dll` is byte-identical to
  Unity's `win64_player_development_mono` variant; Assembly-CSharp and firstpass carry `DebuggableAttribute(263)` with
  9.8-11.9 % `nop`s. Unity's own `UnityEngine.CoreModule.dll` is debug-compiled too, in the release player as well.
  The live branch (744825) ships a release player and optimised game IL. [measured: NWR §1.1-1.2; GMG §2]
- **Mono ignores that `DebuggableAttribute`** (it only decodes the two-bool constructor), so the game's IL is optimised
  and inlined like any other. The real cost of debug IL on Mono is size: methods grow past the 20-byte inline limit
  (2,683 game methods lost inlinability). CoreCLR does obey the attribute. [measured: NWR §1.2; RRF §1.4]
- **One global lever pays: Mono JIT settings.** `MONO_INLINELIMIT=100` plus
  `-O=abcrem,ssa,leaf,sched,aggressive-inlining` (with `,-float32` kept off) gave **+14 % fps, −5.4 % M1, −1.2 ms F**
  over 2 launches against 3 baselines, and +21.6 % / −8.5 % against a slower baseline in a later session (same absolute
  fps). The `-O` flags alone, which a normal mod can set, gave **+4-6 % fps, −2 to −3 % M1** (one launch in each of two
  sessions). The performance mod's after-load save comparison found 0 mismatches in 71,247 objects with the full set.
  [measured: SE; PJ §5-6, U60-763612]
- **Where the inline limit comes from matters.** It must be in the process environment before Mono compiles its first
  method; a mod is too late. The development player also reads **`MONO_ARGUMENTS`** and passes it to
  `mono_jit_parse_options` before `mono_jit_init`; the release player does not. [measured: PJ §1]
- **Delivery that worked: a 267 KB `version.dll` proxy** (own Rust code) that sets the two variables in `DllMain` after
  checking the host exe, the Mono runtime hash and the player, and forwards the 17 real exports. Doorstop was rejected
  (its managed entry runs after `mono_jit_init`), and so was a launcher exe (a stale Steam launch option breaks the
  game). [measured: PJ §2-3]
- **Not every flag helps.** On real game IL, `abcrem` and `ssa` make one hot game method
  (`AttributeInstance.GetTotalValue`) 2.3× slower; `float32` is faster but changes float results (unsafe for an exact
  mod); removing default flags costs 5-13 %; inline limits above 100 add ≤ 1 %. Yet dropping `abcrem,ssa` (S3), which
  the host predicted at +2 to +6 %, was **slower in game: fps −4.3 %, M1 +2.9 %** (2 S3 launches vs 1 control; sign
  solid, size rough). **Keep S5**, and decide flag sets in game, not on host workloads. [measured: GMG §3-4;
  sessionG-s3-vs-s5.md]
- **IL clean-up of the debug IL is real but small:** +4.6 % on host workloads at default settings, +2.5-3 % on top of
  the JIT settings, ≈ +1 % fps expected in game; the live build's Roslyn-optimised IL is within ±3 % of the cleaned IL.
  [measured: GMG §4]
- **Boehm offers nothing to tune:** no `GC_*` environment variables, no parallel marking, a full collection costs
  **~270-300 ms per GB** single-threaded, and incremental mode costs 15-22 % of managed throughput in write barriers.
  [measured: GMG §2, §5; SS]
- **2026-11-20: turning incremental mode off paid in game.** Write barriers are compiled into each method when it is
  JIT-compiled, so the switch must happen before game code compiles: Mono's exported `mono_gc_set_incremental(0)`
  called from a pre-loader right after `mono_jit_init_version`. With collections held off in play (`GCMode = Disabled`)
  and run at load end and in saves with ≥ 700 MB growth: **+13 to +17 % fps, M1 −6 to −7 %** on McBenchU60 (764025),
  0 frames over 250 ms in play; the price is ~1.9 s more in collecting autosaves (about one in three) and one 2-4 s
  collection at the end of each load, while still paused (§6b). [measured: SS; ST; SU]
- **Swapping the player for the release `UnityPlayer.dll`:** no gain beyond the spread (fps +3 %, F −0.6 ms, M1 +0.8 %,
  one launch each) and it loses the main-thread checks. **Replacing Mono with CoreCLR** under Unity's engine is
  research-grade (307 Mono exports, 10,946 internal calls, a moving GC); the third-party oni-moono replaces the whole
  engine instead. [measured: SA; RRF]

## 1. What the test branch ships

| Item | Test branch (U60-763612) | Live (U59-744825) | Evidence |
|---|---|---|---|
| `UnityPlayer.dll` | development player, 84,111,280 B, SHA-256 C7F6B854… = Unity's `win64_player_development_mono` variant of 6000.3.17f1; embedded PDB path `..._player_development_mono_x64.pdb` | release player (no player-connection lines; `Build: ... (release)`) | [measured: NWR §1.1] |
| `boot.config` | `player-connection-mode=Listen`, `-guid`, `-debug=0`, `-ip=…`, `wait-for-native-debugger=0`, `gfx-enable-gfx-jobs=1`, `gfx-threading-mode=6`, `hdr-display-enabled=0`, `gc-max-time-slice=3` | no player-connection lines | [measured: NWR §1.1] |
| `mono-2.0-bdwgc.dll` | same runtime as the release variation (differs only in 564 bytes between header and signature) | - | [measured: NWR §1.1] |
| Assembly-CSharp IL | `DebuggableAttribute` 263 (DisableOptimizations\|EnableEditAndContinue\|…), 2,019,248 instructions, 9.8 % `nop`, 13,197 branch-to-next, 58,637 `stloc x; ldloc x`; 5.50 MB IL | attribute 2, 0 % `nop`, 4.79 MB | [measured: NWR §1.2; GMG §2] |
| Conditional calls compiled in | `ENABLE_PROFILER` 31 (`Profiler.Begin/EndSample`), `UNITY_ASSERTIONS` 31, `DEVELOPMENT_BUILD` 11 (`DevOnly.Assert`), `UNITY_EDITOR` 11, `DEBUG` 9 | `STRICT_CHECKING` 4 | [measured: NWR §1.2] |
| `UnityEngine.CoreModule.dll` | attribute 263, 16,106 nops, 2,932 branch-to-next; **identical IL in the development and release player variants** | same (Unity ships its modules so) | [measured: GMG §2] |
| Burst | `Unity.Burst.dll` present, no `lib_burst_generated.dll`: no Burst code runs | | [measured: NWR §1.3] |

- **What Mono does with the attribute:** `is_jit_optimizer_disabled()` in Unity's Mono fork decodes only the
  `DebuggableAttribute(bool, bool)` constructor; the game uses the one-argument `DebuggingModes` form, so Mono treats the
  assembly as optimisable. Patching or removing the attribute measured 0.998× (no effect). Debugger de-optimisation needs
  the debugger agent, which is off (`-debug=0`). [measured: NWR §1.2 (Mono source); GMG §4]
- **What debug IL does cost on Mono:** the 20-byte inline limit (`INLINE_LENGTH_LIMIT 20`). 1,937 Assembly-CSharp methods
  (6,409 static call sites) and 746 firstpass methods were under 20 bytes in 744825 and are over it now (IL ×1.11-1.18).
  Extra `stloc`/`ldloc` pairs and branches, mostly but not always removed by copyprop/deadce, and the 62 profiler and
  assertion calls. `nop` emits no code. [measured: NWR §1.2]
- **The only like-for-like number:** live 744825 (release player, optimised IL, incremental GC off) vs U60-763325 (dev
  player, debug IL, incremental on) on vanilla McBench: M1 +4-10 % on U60, `StepTheSim` C# part +20-30 %, fps 27.0 vs
  24.1 (better on U60). Confounded by Klei's code changes. [measured: u60-port-1.md §4.3, cited in NWR §1.2]
- **Main-thread checks exist only in the development player.** The string `%s can only be called from the main thread.`
  is in the dev player only (28 main-thread strings vs 6 in release). In the release player most main-thread-only engine
  calls are **unchecked, not made safe**: they race instead of throwing. Keep the dev player for any threading work.
  [measured: NWR §1.1, §3.2]
- Everything in this section disappears for free when U60 goes live as a release build, except CoreModule's debug IL.
  (It did: §1b.)

## 1b. The released build (U60-763796, 2026-11-19)

| Item | Test build 763612 | Released 763796 | Evidence |
|---|---|---|---|
| Steam | `public_testing`, buildid 26744932 | default branch, buildid 26770249 (installed 2026-11-19 14:31); branch string `"release"` (was `"preview"`) | [measured: PP §1] |
| Unity | 6000.3.17f1 | unchanged | [measured: PP §1] |
| `UnityPlayer.dll` | development player C7F6B854… (84 MB) | **stock non-development player** B3938532… (36,583,848 B), byte-identical to Unity's `win64_player_nondevelopment_mono` | [measured: PP §1; SM Q2] |
| Mono | 0CB20F71… | 39EFA6FA…: **same code**; the 564 differing bytes are the PE checksum and Authenticode signature; same 1,238 exports, version 6.13.0 | [measured: PP §1] |
| Game IL | `DebuggableAttribute` 263, 2,019,248 instructions in Assembly-CSharp, 197,230 `nop`s | attribute 2, 1,631,536 instructions, 43 `nop`s; no PDBs; `DEVELOPMENT_BUILD`, `UNITY_ASSERTIONS`, `ENABLE_PROFILER` code compiled out (`DevOnly.Assert`, `Debug.Assert`, `Profiler.BeginSample`) | [measured: PP §1] |
| `boot.config` | with `player-connection-*` lines | those lines gone, new build-guid; `gc-max-time-slice=3` kept, so **incremental GC is still on** | [measured: SL; PP §1] |
| Player.log | `Using monoOptions …` when `MONO_ARGUMENTS` was set | no such line, ever: the release player has no `MONO_ARGUMENTS` string; it still applies Unity's own `-O=-float32` | [measured: SM Q2; PP §4.1] |

What this did to earlier findings:
- **Baselines moved and must be re-measured on release IL.** Vanilla code + the JIT set ran 34.8-36.0 fps on McBenchU60
  zoomed out at speed 3 (SM M5; SN V had 35.1 with no JIT flags at all). With the performance mod and the pre-loader, 44.0 fps (SN,
  §3.1 below). Compare only within one session (performance-measuring.md).
- **The inline-limit gain was expected to shrink** (release IL brings many of the 2,683 bloated methods back under the
  20-byte limit) [report: PP §5]. Measured on 763796, the whole pre-loader layer (inline 100 + `-O` before init) was
  still worth +10.2 % fps over `-O` at mod load without the inline limit (SN). The split between the two parts was not
  measured on 763796.
- **`-O` correctness carries over** (same Mono code): after-load comparison 0 mismatches in 71,247 objects on 763796
  with pre-loader 1.1.0 [measured: SN P1].
- **The release player races instead of throwing** on off-thread Unity calls (§1 last bullet). Threading work has no
  check left on the live build.
- **Porting a mod's patches:** nearly every method body differs as text between debug and release IL; see
  decompiling.md "Porting across a debug-to-release IL change".
- **Measuring the JIT state from inside:** Mono does not export the running mask. Session M compiled small test methods
  and read their native code sizes (probe `jit/fp`), then applied S5 with `mono_jit_parse_options` and compiled
  copies (`jit/fpcal`). Unchanged sizes mean S5 was already in force; a helper inlined twice (size 143 vs 82) means an
  inline limit above 20; the array method's size (115 → 86) shows a missing `-O` set; LLVM gives different sizes again.
  [measured: SM Q2; SN P2] How the probe did it (its source is not kept): pairs of identical private static test
  methods, never called before: `Inl1`/`Inl2` = `H(a,b) + H(b,a)` with `H` about 40 IL bytes of integer mixing (inlined
  only when the limit is above 20); `Arr1`/`Arr2` = a summing loop over an `int[]` (bounds checks that `abcrem`+`ssa`
  remove); `Fl1`/`Fl2` = a small `float` expression (float32). For each: `MethodHandle.GetFunctionPointer()` (compiles
  it), then P/Invoke `mono_jit_info_table_find(mono_domain_get(), ptr)` and `mono_jit_info_get_code_size(ji)` from
  `mono-2.0-bdwgc.dll` (cdecl). Read copy 1 at any time; to calibrate, call `mono_jit_parse_options(1, {S5})` and read
  copy 2 (it changes the JIT state for the rest of the launch, so do it after measuring).

## 2. Mono JIT settings: how they get applied

### 2.1 What the player does at start-up

Read from the dev `UnityPlayer.dll` (`Runtime/Mono/MonoBootstrap.cpp`, disassembled) [measured: PJ §1]:
1. `--gc-params=incremental=%d` (or `strict-wbarriers,incremental=%d`);
2. `--unity-mixed-callstack=%d`, only if enabled;
3. **`-O=-float32`**, always (also in the release player);
4. `monoOptions`, logged as `Using monoOptions %s`, only if non-empty. It is the CRT `getenv("MONO_ARGUMENTS")` when set,
   else the debugger-agent string (built only with script debugging on). **The release player has neither string.**

All four run before `mono_jit_init`. Other routes that do not work: `MONO_ENV_OPTIONS` (the player never calls
`mono_parse_env_options`), `boot.config` (no key passes JIT options or environment), `MonoBleedingEdge\etc\mono\config`
(dllmap only). [measured: NWR §1.3; PJ §1]

`MONO_INLINELIMIT` is read by Mono itself (`g_getenv`, i.e. `GetEnvironmentVariableW`) at its first inlining decision.
Other variables this Mono reads that could matter: `MONO_THREADS_SUSPEND` (crashes, §7), `MONO_GC_PARAMS` (only
`max-heap-size=` and `incremental=`), `MONO_DEBUG`. [measured: GMG §2]

### 2.2 Optimisation masks (this runtime)

| Set | Mask | Notes |
|---|---|---|
| Mono default | `0x165169ff` | peephole, branch, inline, cfold, consprop, copyprop, deadce, linears, cmov, intrins, loop, fcmov, aot, exception, float32, gshared, simd, alias-analysis |
| Unity start-up (default − float32) | `0x161169ff` | read from the player's code; no getter exists to read it live |
| + abcrem / ssa / leaf / sched / aggressive-inlining | +`0x40000` / `0x200000` / `0x8000` / `0x400` / `0x20000000` | none of these is in the default |
| **S5** = `-O=abcrem,ssa,leaf,sched,aggressive-inlining,-float32` | `0x3635edff` | the set deployed tonight |
| **S3** = `-O=leaf,sched,aggressive-inlining,-float32` | `0x3611edff` (logged in Session G) | tested in game and rejected: slower than S5 (§3.1) |

[measured: SD; SE; PJ §1; GMG §2, §8]

- Session E stated that Unity's start-up set "evidently differs from Mono's default in at least float32" and that other
  differing bits could not be listed. The later reading of the player (PJ §1, confirmed by GMG §2) settles it: the only
  difference is float32. Use the later statement.

### 2.3 Setting flags from a mod (`OnLoad`)

- P/Invoke `mono_jit_parse_options(1, {"-O=…"})` from `UserMod2.OnLoad`. Mods load in `Global.Awake`, before the save, so
  **gameplay code is JIT-compiled after the flags**; front-end, menu and corlib code compiled earlier keeps the old flags.
  [measured: SD; PJ §4]
- **Every call starts from Mono's default mask, not from the current one.** So:
  - a call without `-float32` turns float32 **on** (a float32 canary went 1 → 0), which changes float results. Always
    append `,-float32` and check a canary after the call;
  - **the last caller decides the whole mask.** Two mods that each call it overwrite each other. Seen in the project: a
    dev mod loaded before the performance mod set `-gshared,-inline`, then the performance mod's JitFlags call switched both back on; the fix was a
    postfix that re-applied the first mod's set. [measured: SE; S2R §2 "JIT state of the launch"]
- Unknown option names make Mono call `exit(1)` (PITFALLS #91). The performance mod keys its check on the runtime, not the game build:
  the loaded `mono-2.0-bdwgc.dll` must hash to a known value, `mono_parse_default_optimizations(null)` must return
  `0x165169ff`, and each flag must add its known bit; otherwise it stands down. On `OnDisable` it re-issues
  `-O=-float32`. [measured: PJ §4]
- The flags affect the whole process and every mod. The `-gshared,-inline` set used for patching generic code
  (project-setup-and-harmony.md) is a different set; the S5/S3 sets leave `gshared` and `inline` **on**, so the shared
  generic patching hazard (PITFALLS #81) still applies with them.

### 2.4 Setting them at process start

- `MONO_INLINELIMIT` has to exist before Mono's first inlining decision; `MONO_ARGUMENTS` before `mono_jit_init` (dev
  player only). Both are plain environment variables of the game process.
- `steam://` launches inherit Steam's environment, not your shell's. For tests the project started
  `OxygenNotIncluded.exe` directly from a throw-away child shell, with a temporary `steam_appid.txt` (457140) in the game
  folder so `SteamAPI.RestartAppIfNecessary` does not relaunch through Steam; Steam login, Workshop mods and the branch
  check still worked (debugging-and-testing.md). [measured: SA "L3"]
- Do not ship `setx` of these variables: a user-level variable leaks into every other Mono/Unity game started from Steam.
  [report: NWR §6.2]
- For players: the pre-loader (§4). A launch option `cmd /c "set …&& %command%"` would also work but was not used on
  Windows (untested quoting, console flash); `MONO_INLINELIMIT=100 %command%` is the documented, untested route for
  native Linux / Steam Deck. [report: PJ §2]

## 3. Measured effects

### 3.1 In game (McBenchU60, speed 3, ortho 20, vsync off / 60 cap, 3 × 20 s windows per launch)

All launches had the performance mod (installed shipping build) plus the measuring probe, whose patches stood down 12 the performance mod
features, so M1 is ~155 rather than the ~144 of a full the performance mod; compare within a session. [measured: SA; SD; SE; PJ §5]

| Condition (launches) | fps | M1 | F | p99 | Source |
|---|---|---|---|---|---|
| Baseline D/E (3 launches) | 34.90 (34.36-35.32) | 154.9 ms/gs (±0.8 %) | 15.33 ms | 49.4 ms | SE |
| `-O` S5 at mod load (1) | **+5.8 %** (+4.5 to +7.4) | −2.1 % | −0.56 ms | −3.8 ms | SE |
| `MONO_INLINELIMIT=100` + S5 at mod load (2) | **+14.2 %** (+11.3 to +17.5) | **−5.4 %** (−4.2 to −6.2) | **−1.23 ms** | −7.1 ms | SD, SE |
| Baseline F (2 launches) | 32.67 | 158.6 | 16.10 | 52.0 | PJ |
| The performance mod 0.11 S5 at mod load (1) | +3.8 % (+3.4 / +4.1) | −2.8 % | −0.26 ms | −2.6 ms | PJ |
| Pre-loader: inline 100 + S5 before the first JIT (1) | +21.6 % (+21.2 / +22.0) | −8.5 % | −1.89 ms | −8.3 ms | PJ |
| `MONO_INLINELIMIT=30` alone, release player (1) | −3 % vs release player alone (inside spread) | +0.4 % | +0.5 ms | | SA |

How to read it:
- **The full set is real.** Every "both" and pre-loader window beat every baseline window on every metric; the "both"
  gap is about 6× the baseline launch spread on M1. Fit check: frame 29.1 → 25.4 ms with the non-managed 26 % held fixed
  means managed code ran ~1.2× faster. [measured: SD; SE]
- **The pre-loader's +21.6 % is not a bigger effect than +14 %.** Session F's baselines were slower (32.67 vs 34.90 fps);
  in absolute terms the pre-loader launch equals the D/E "both" launches (39.72 vs 39.84 fps; M1 145.1 vs 146.6).
  Applying `-O` before the first JIT is **at least as good** as at mod load, with an unresolved 0 to ~7 % extra.
  [measured: PJ §5]
- **`-O` alone is about 40 % of the gain** (+4-6 % fps, −2 to −3 % M1; its M1 windows touch the baseline in E, do not
  overlap in F). The rest needs the inline limit, i.e. process-start delivery. [measured: SE; PJ §5]
- **`MONO_INLINELIMIT=30`** showed no gain in its one launch, with window drift (M1 155.6 → 164.1) larger than any
  plausible effect; the offline host later measured il60 at +4.5 % and il100 at +4.1 %. Treat the 30 result as "not
  measurable in one launch", not as "the inline limit does nothing". [measured: SA; GMG §3]
- **Correctness:** the performance mod's after-load comparison (serializer output of every object vs the game's own) ran with the full
  set twice: **71,247 / 71,247 objects, 0 mismatches** (late and early `-O`). No save-diff was done, and the comparison
  covers the save path's writers, not the sim logic. 0 errors, exceptions or asserts in all launches. [measured: SE; PJ §6]
- **Start-up cost:** more optimisation passes make each JIT compile slower. The after-load comparison took 9.5 s (compiled
  part 2,401 ms) under the pre-loader vs 7.5 s (1,573 ms) with late flags; boot 74 s vs 70 s (one sample each).
  [measured: PJ §5]
- **Pre-loader on vs off, test build (session J, 3 + 3 alternated launches, the performance mod 0.11.0 + McProbe):** P (pre-loader:
  inline 100 + `-O` at boot) 37.12 fps, M (the performance mod applies the same `-O` at mod load, no inline limit) 31.68 fps:
  **+17.2 %**, every P launch above every M launch; +10.9 % without P's fastest launch. M1 −7.6 %, F −1.6 ms. M also had
  worse first-30-s stutter (3-34 frames over 100 ms against 3-5). The running `-O` mask was identical (0x3635edff); M
  lacked only the inline limit and boot-time timing. [measured: SJ Part 2]
- **The layers on the released build 763796 (session N, order P V M P V M P V, McBenchU60, ortho 20, speed 3, vsync
  off / 60 cap):**

  | Condition | fps (launches) | mean fps | M1 ms/gs | F ms |
  |---|---|---|---|---|
  | V: vanilla game, no the performance mod, no pre-loader | 35.96 / 35.32 / 33.99 | 35.09 | 157.1 | 15.07 |
  | M: the performance mod 0.12.1 (applies `-O` at mod load) | 39.28 / 40.50 | 39.89 | 146.9 | 14.03 |
  | P: the performance mod 0.12.1 + pre-loader 1.1.0 | 43.98 / 43.01 / 44.91 | 43.97 | 140.1 | 13.19 |

  M vs V +13.7 %, P vs V **+25.3 %**, P vs M **+10.2 %** fps; every launch separated on fps and F. P vs M on M1 was
  −4.6 %, below the 5 % bar, though every P launch was lower. P boots about 5 s slower (66 vs 61 s). **Caveat:** McProbe
  was loaded, and 9 the performance mod features stood down because the probe patches the same methods, so M and P undervalue
  the performance mod (performance-measuring.md, "Probe patches make features stand down"). [measured: SN Part 2]

### 3.2 Offline, on real game IL (GMG)

Method: a Rust host loads a copy of the game's own `mono-2.0-bdwgc.dll` with the player's start-up (`-O=-float32`,
incremental 3 ms, `collect_a_little` per unit) and runs 13 workloads that call the game's shipped IL directly
(Satsuma, the duplicant NavGrid and `PathFinder`, `EventSystem`, update buckets, tags, KSerialization, `ScenePartitioner`,
`AttributeInstance`, YamlDotNet, Voronoi, Clipper, FuzzySharp, Unity `==` on `UnityEngine.Object`). Ratios against 2-3
interleaved baseline copies (±1 %); checksums compared. [measured: GMG §1]

| Setting (ratio > 1 = faster) | Geomean | Notable |
|---|---|---|
| `MONO_INLINELIMIT` 60 / 100 / 200 / 400 | 1.045 / 1.041 / 1.053 / 1.058 | `uobjnull` +24-27 % |
| `+aggressive-inlining` | 1.052 | the only added flag worth having alone (`uobjnull` +36 %, `tags` +13 %) |
| `+sched`, `+tailc`, `+leaf`, `+ssapre`, `+gsharedvt`, `+sse2` | 1.00-1.02 | noise level |
| `+abcrem` / `+ssa` | **0.945 / 0.950** | `attrib` **0.44** (2.3× slower), `events` −2 to −6 % |
| `+unsafe` | 1.018 | **rejected:** removes bounds and null checks |
| `+float32` | 1.054 | **rejected:** changes float results (`attrib` checksum) |
| removing `deadce` / `linears` / `inline` / `branch` | 0.903 / 0.874 / 0.907 / 0.952 | leave the defaults alone |
| removing `loop`, `simd`, `alias-analysis`, `cmov`, `copyprop`, `exception` | 1.00-1.02 | within spread |
| S5 alone / **S5 + il100 (deployed)** | 1.002 / **1.091** (exp1c: 1.065) | `abcrem`/`ssa` pay only together with il100 (`partition` 1.30 vs 1.14) |
| S3 + il100 | **1.149** (exp1c: 1.120) | vs deployed: **+4.9 %** (+2.3 to +6.1), but **−1 %** without `attrib`; **in game −4.3 % fps** (below) |
| S5 + il100 + float32 | 1.203 | unsafe, rejected |

- **The `abcrem`/`ssa` slowdown** is one method, `Klei.AI.AttributeInstance.GetTotalValue` (#15 in the game profile,
  0.52 % of the main thread), and it vanishes with float32 on, which points at Mono's SSA handling of `float` locals when
  floats are computed as doubles (the game's mode). `abcrem` alone causes it (it implies SSA). [measured: GMG §3, §4.1]
- **Prediction quality:** synthetic kernels predicted 1.21× for S5 + il100 (RRF §1.4), real IL 1.09× (1.18× without
  `attrib`), the game showed ~1.2× on managed code. These workloads exclude engine-touching code (most of the profile):
  they under-predicted the deployed set and got the sign of S3 vs S5 wrong (next bullet). [measured: GMG §3;
  sessionG-s3-vs-s5.md]
- **S3 vs S5 in game (Session G): the host got the sign wrong.** With `MONO_INLINELIMIT=100` in both and masks logged
  and checked per launch (S3 `0x3611edff`, S5 `0x3635edff`), S3 was **slower**:

  | | fps | M1 ms/gs | F ms | p99 ms |
  |---|---|---|---|---|
  | S3 (2 launches), mean | 38.29 (37.86 / 38.71) | 149.5 | 14.41 | 45.4 |
  | S5 (1 launch) | 40.01 | 145.3 | 14.09 | 43.0 |
  | S3 vs S5 | **−4.3 %** | **+2.9 %** | +0.32 ms | +2.4 ms |

  The worst S5 M1 window (147.1) beat the best S3 window (147.7); fps and F windows overlap slightly. Earlier S5 launches
  under the same delivery (Sessions D, E: 39.31 / 40.37 fps, M1 146.2 / 147.0) agree with the control, so both S3
  launches sit below all three controls. Sign solid, size rough (2 + 1 launches). The report's reading: `abcrem`/`ssa`
  help engine-touching game code the host workloads do not cover by more than the 2.3× loss on `GetTotalValue`
  [report's inference]. **S5 stays the set.** Lesson: host workloads of engine-free game IL mispredicted not just the
  size but the sign of a flag change; decide flag sets by in-game A/B (PITFALLS #132). No correctness check was run for S3
  (not adopted). [measured: sessionG-s3-vs-s5.md]

## 4. The pre-loader (`version.dll` proxy)

Built and tested by the retired performance project (own code, MIT; installed on the owner's machine from 2026-11-19 as
1.1.0 and then 1.2.0; its source tree is not kept). [measured: PJ §1-3, §8-10]

**To rebuild it:** a Rust `cdylib` crate whose library name is `version` (so the output is `version.dll`), built with
`cargo +stable-x86_64-pc-windows-gnu build --release` (mingw toolchain; no MSVC linker needed), release profile with
LTO, one codegen unit, stripped; about 270 KB. Raw `extern "system"` imports from kernel32 only (`GetModuleFileNameW`,
`GetSystemDirectoryW`, `LoadLibraryW`, `GetProcAddress`, `DisableThreadLibraryCalls`, `Get/SetEnvironmentVariableW`,
`GetModuleHandleW`, `VirtualProtect`). The 17 exports (`GetFileVersionInfoA/W`, `…ExA/W`, `…ByHandle`,
`GetFileVersionInfoSizeA/W/ExA/ExW`, `VerFindFileA/W`, `VerInstallFileA/W`, `VerLanguageNameA/W`, `VerQueryValueA/W`)
are each a function taking pointer-sized arguments that loads `%SystemRoot%\System32\version.dll` on first use and
tail-calls the real export with the same arguments (on x64 the registers and stack slots pass through unchanged).
`DllMain` on `DLL_PROCESS_ATTACH` calls `DisableThreadLibraryCalls`, then the checks below inside `catch_unwind`. SHA-256
of the Mono DLL and the PE identity of `UnityPlayer.dll` (file size, `TimeDateStamp`, `SizeOfImage`, `CheckSum` from
the first 4 KB) are compared against built-in tables. The player package is the DLL plus a `PerfModPreload\` folder
(README, licence, install/uninstall scripts that copy or delete the two items, SHA256SUMS, the source). Offline test
harness, run with and without each marker and opt-out (59 checks for 1.2.0): a Rust host exe
named `OxygenNotIncluded.exe`, run from a scratch folder holding a copy of the release `UnityPlayer.dll`, the
built `version.dll`, a copy of the real Mono DLL (only hashed) and a fake Mono DLL that records calls; it loads
`UnityPlayer.dll` (which pulls in `version.dll` as the game does), then calls through UnityPlayer's `GetProcAddress`
import entry the way the player's Mono bootstrap does and prints PASS/FAIL lines.

**Why `version.dll`:** `OxygenNotIncluded.exe` imports only `UnityPlayer.dll` and `KERNEL32`; `UnityPlayer.dll`
statically imports `VERSION.dll` (6 functions) and `WINHTTP.dll` (4). Neither is a KnownDLL, so Windows looks in the
game folder first. `version.dll` has 17 exports (vs 60+ for `winhttp.dll`), so it is easy to proxy completely. Its
`DllMain` runs before UnityPlayer initialises, which is before Mono loads.

**Checks before it sets anything** (all in `catch_unwind`; any failure = start vanilla):
1. Host exe is `OxygenNotIncluded.exe`; any other loader of the file (`UnityCrashHandler64`, `Restarter`) gets only the
   forwarding.
2. `MCCORE_PRELOAD` not already present (a child process of the game).
3. SHA-256 of `MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll` is one of the two known 6000.3.17f1 runtimes; else
   nothing is set (Mono `exit(1)`s on an unknown `-O` name).
4. For `MONO_ARGUMENTS` only: `UnityPlayer.dll` is the known development player (file size plus PE TimeDateStamp,
   SizeOfImage and CheckSum from the first 4 KB; hashing 84 MB in `DllMain` is too slow). Else only `MONO_INLINELIMIT`.
5. A variable the user already set is kept.

It writes nothing to disk and changes only its own process environment. It sets a handshake variable
`MCCORE_PRELOAD=v1;set=…;mono=…;player=…`; the performance mod sees it, logs it, skips its own `-O` call ("already set at boot"),
and **removes the variables from the process** so browsers, the crash reporter or other programs the game starts do
not inherit them (the game's `Restarter` relaunch gets them again from the proxy). Player.log shows
`Using monoOptions -O=…` when it worked.

| Option | Sets the inline limit in time? | Verdict |
|---|---|---|
| Unity Doorstop (`winhttp.dll`, LGPL-2.1) | No: its managed entry point runs after `mono_jit_init`; it sets only `DOORSTOP_*` variables | rejected; adds a managed loader not needed |
| Own minimal `version.dll` proxy | Yes (`DllMain`) | **chosen**; removal = delete 2 items |
| Launcher exe + Steam launch option | Yes | rejected: a launch option left pointing at a deleted launcher stops the game from starting; manual Steam edits both ways |
| Launch option only | Yes | kept for native Linux / Deck (untested); Proton: `WINEDLLOVERRIDES="version=n,b" %command%` (untested) |

- **Antivirus:** an unsigned DLL with a system DLL's name next to an exe is a known false-positive pattern. Defender did
  not flag it; first load 647 ms, then 24-47 ms (consistent with one scan). If removed, the game runs vanilla.
- **Updates:** not a depot file, so Steam updates and "verify" leave it alone; a new Mono or player makes it a no-op
  until its tables are extended (a new player alone drops only `MONO_ARGUMENTS`).
- **Side effect:** `MONO_ARGUMENTS` replaces Unity's own debugger-agent argument (matters only to someone attaching a
  managed debugger to a development build).
- Licences of the package: own code MIT; statically linked Rust std (MIT/Apache), mingw-w64 CRT start-up, libgcc
  (GPL-3.0 with the runtime exception). No Klei or Unity file, no Doorstop code.
- The earlier routes study had recommended a "Doorstop-style" proxy that rewrites `Assembly-CSharp` in memory; for JIT
  settings alone the minimal proxy is enough. Substituting rewritten assemblies would need a hook on
  `mono_image_open_from_data_with_name` with a cached rewritten copy keyed by the original's SHA-256 (not built).
  [report: NWR §6; GMG §6]
- **`MONO_ARGUMENTS` is passed as one argument.** The development player hands the whole variable to
  `mono_jit_parse_options` as a single argv entry (`argc=1`), so `MONO_ARGUMENTS="--llvm -O=…"` is one unknown option and
  Mono `exit(1)`s at boot. Only one option fits in it. [measured: SI, side finding]

### 4b. Pre-loader 1.1.0 on the release player (763796)

The release player has **no environment route for `-O`**: no `MONO_ARGUMENTS`, `Using monoOptions`, `debugger-agent` or
`MONO_ENV_OPTIONS` string. Its Mono bootstrap calls `mono_jit_parse_options` for `--gc-params=incremental=…`, one
conditional option and `-O=-float32`, then `mono_jit_init_version`. It resolves every Mono entry point by name through
`KERNEL32!GetProcAddress` (an import of `UnityPlayer.dll`) right after loading Mono. [measured: PP §4.1, static analysis
with an own x86 cross-reference tool]

**How 1.1.0 applies `-O` anyway** (own Rust code, about 150 lines; described, not copied):
1. In `DllMain`, only for the known release player (size + PE stamp, SizeOfImage, CheckSum) **and** a known Mono hash,
   replace UnityPlayer's import-table entry for `GetProcAddress` with a pass-through.
2. On the lookup of `"mono_jit_init_version"`, resolve `mono_jit_parse_options` from the same module, **put the import
   entry back** (one-shot) and return a wrapper.
3. The wrapper, called once by the bootstrap, calls the real `mono_jit_parse_options(1, {"-O=abcrem,ssa,leaf,sched,
   aggressive-inlining,-float32"})` and then the real `mono_jit_init_version`, and sets a handshake
   `MCCORE_PRELOAD_O=applied;…`. The performance mod sees it, logs "already set at boot by the pre-loader before
   mono_jit_init_version" and applies nothing.
4. `MONO_INLINELIMIT=100` is still set in the environment: Mono itself reads it (the string is in the Mono DLL), so it
   works on the release player too.

**Safety conditions** (each fail-closed): unknown Mono → nothing; unknown player → inline limit only; the import entry
must hold exactly kernel32's `GetProcAddress` (proves the import is bound and nobody else hooked it) or nothing is
patched; the wrapper is returned only if both real entry points exist; a second wrapper call only forwards; opt-out
`MCCORE_PRELOAD_HOOK=0`; nothing on disk changes. It puts the same argument at the same point as `MONO_ARGUMENTS` did on
the development player (after Unity's `-O=-float32`, before the runtime starts). [report: PP §4.2]

**Verified in game on 763796** (session N): the performance mod's line showed the handshake; `jit/fp` gave the boot-time `-O`
signature at ready and re-applying the set changed nothing; after-load comparison 0 mismatches in 71,247 objects; 0
errors. Linux/Proton untested. [measured: SN P1-P2]

**Before 1.1.0** (1.0.0 on the release build, session M): it recognised the release Mono, set only `MONO_INLINELIMIT`
and left `MONO_ARGUMENTS` unset; the performance mod then applied `-O` at mod load ("inline 100 + late `-O`"). [measured: SM Q1]

### 4c. Pre-loader 1.2.0: incremental GC off without editing a game file (764025)

[report: GT2 §2; measured: ST, SU]
- The shipped Mono (39EFA6FA…) exports `void mono_gc_set_incremental(MonoBoolean)` (it calls `GC_disable_incremental()`:
  one full collection, then `GC_incremental = FALSE`) and `MonoBoolean mono_gc_is_incremental(void)`.
- In the `mono_jit_init_version` wrapper of §4b, after the real init returns non-null and before the player loads any
  game assembly: resolve both exports from Mono's module; if `is` already returns 0, report `already`; else call
  `set(0)` and verify with `is()`. A missing export (either one: without `is` the result cannot be verified) or a failed
  init means nothing is called.
- **Opt-in by a marker file** in the game folder (`PerfModPreload\gc-nonincremental.on`; no environment variable, no
  admin); absent = 1.1.0 behaviour; acted on only when the import hook is installed (known release player and Mono,
  not opted out). The mod's options screen creates or removes the marker; it takes effect at the next start.
- Handshake to the mod: `MCCORE_PRELOAD` gains `gc=requested` / `gc=default` / `gc=default(marker-ignored:no-hook)`;
  `MCCORE_PRELOAD_GC` = `nonincremental` | `default` | `failed:<why>` (`pending` if the wrapper never ran). The mod logs
  it and clears it. In game: `gc=requested`, `MCCORE_PRELOAD_GC=nonincremental`, `GarbageCollector.isIncremental`
  false, `boot.config` untouched (`gc-max-time-slice=3` still there).

## 5. Re-optimising the shipped IL (the ceiling)

Cecil passes, all semantics-preserving, checksums unchanged in every configuration [measured: GMG §4]:
- (a) remove `nop`s and branches to the next instruction, thread branches to branches (retargeting references,
  handler boundaries included);
- (b) remove adjacent `stloc X; ldloc X` when X is never address-taken, that `ldloc` is X's only load and not a branch
  target; never for `float32` locals (the store narrows); small-int and bool locals only when the value is already in
  range;
- (c) `DebuggableAttribute` → 2 (as live): **0.998**, no effect on Mono;
- (e) remove pure-argument asserts (135 sites): 1.010.

| Variant | vs original, default JIT | vs original, on top of S5 + il100 |
|---|---|---|
| (a) nop + br | 1.026 | |
| (b) nop + br + stld | 1.041 | 1.032 |
| all three DLLs (Assembly-CSharp, firstpass, CoreModule) | 1.046 | 1.025-1.029 |
| CoreModule only | 1.009 | 1.016 |

- Assembly-CSharp 5.50 → 5.15 MB; methods ≤ 20 bytes 33,059 → 34,490 (+4 %).
- **Ceiling:** where the live build's code is the same, its Roslyn-release IL is within ±3 % of the cleaned IL (Satsuma
  1.11 cleaned vs 1.12 live). The big live-build wins on `events` (2.3-3.2×), `path` and `attrib` are Klei's code
  changes, not the compiler.
- **`UnityEngine.Object.IsNativeObjectAlive`** (#1 in the game profile) is 22 bytes only because CoreModule is
  debug-compiled; a cleaned body is 17 bytes and exact. With `MONO_INLINELIMIT=100` it is already inlined, so cleaning
  it adds only ~1-2 %.
- Expected in game ≈ +1 % fps after derating. Risks: Workshop transpilers that match debug-IL patterns stop matching;
  PDB line numbers in logs go wrong; IL fingerprints change; must be redone per build; delivery needs new pre-loader
  code. Not built for players.

## 6. Boehm GC on this Mono

[measured: GMG §2, §5; RRF §1.4; S2R §4; performance-and-threading.md "Garbage collection" for in-play frequencies]

- **No tunables:** none of bdwgc's environment variables (`GC_MARKERS`, `GC_NPROCS`, `GC_FREE_SPACE_DIVISOR`,
  `GC_INITIAL_HEAP_SIZE`, `GC_MAXIMUM_HEAP_SIZE`, …) is present as a string, no `GC_*` function is exported, and there is
  no parallel-mark code. What is reachable: incremental on/off (`boot.config` / `--gc-params`), the time slice, and
  `MONO_GC_PARAMS=max-heap-size=` (a cap, not a speed knob).
- **Full collection ≈ 270 ms per GB, linear, CPU time = wall time** (single-threaded mark): 0.63 GB 169 ms, 1.27 GB 341,
  2.51 GB 680, 5.04 GB 1,366-1,373. In incremental mode the first forced full collection at 1.3 and 5 GB cost ~1.7×
  (627 and 2,339 ms). This matches the old build's 1.3-1.4 s per 4.5 GB, and a forced `GC.Collect()` in game took
  1,659 ms on a 5.9 GB heap.
- **Incremental mode costs managed throughput** through write barriers: non-incremental was 1.18× faster (1.22× with a
  1.5 GB retained heap), concentrated in struct-with-reference copies (`List<Entry>` element stores 2.4-2.6× slower,
  Clipper 1.55×). An earlier synthetic-kernel study gave +49 % on a state-machine kernel and 4-11 % geomean (RRF); the
  later real-IL study's **15-22 %** is the number to use. In game the barrier wrappers are 2.2 % of main-thread samples
  (main-thread-time.md). It is per code site; no global switch removes it while keeping incremental mode. Turning
  incremental off with the game's own collection policy brings back 1.3-1.4 s freezes every 16-22 s (old build); with
  collections held off in play and scheduled, it paid +13 to +17 % fps in game (§6b).
- **Time slice 1 / 3 / 5 / 10 ms: no measurable throughput effect.** It only sets how much GC work each frame absorbs.
- Allocation takes a global lock; stop-the-world suspends every registered thread (a `System.Threading.Thread` is
  registered at start).

## 6b. Incremental off, collections scheduled (764025)

[source read in Unity's Mono fork (`mini/mini-gc.c`, `metadata/boehm-gc.c`), same code as the shipped runtime: GTP §1;
measured: SS, ST, SU; McBenchU60, ~40 dupes, ~6.4 GB live heap, speed 3, ortho 20, uncapped]

**Write barriers are decided per method at JIT time.** `mini_gc_init_cfg` sets `cfg->gen_write_barriers =
mono_gc_needs_write_barriers()`, which on Boehm is `GC_is_incremental_mode()`. Methods compiled while incremental is on
contain barrier calls (`wbarrier_conc` → `mono_gc_wbarrier_generic_nostore_internal` → `GC_dirty`) and barrier-aware
struct copies; methods compiled while it is off contain plain stores. Turning the mode off later makes `GC_dirty` a cheap
flag test, but already compiled code keeps the call and the slow struct copy. Turning it back **on** after barrier-free
methods were compiled is **unsafe** (the incremental marker would miss their stores), so any switch is one-way.

| Route | Possible? | Removes the barrier cost? |
|---|---|---|
| Unity API at run time | **No**: `GarbageCollector` has `isIncremental` (get only), `incrementalTimeSliceNanoseconds`, `GCMode`, `CollectIncremental`; no setter (checked in the 764025 `UnityEngine.CoreModule.dll`). A slice of 0 does not turn the mode off | – |
| P/Invoke `mono_gc_set_incremental(false)` from a mod's `OnLoad` | yes | partly: only methods compiled afterwards; start-up, menu, already compiled BCL and shared generic code keep barriers. Not measured |
| Delete the `gc-max-time-slice` line from `boot.config` | yes; what 744825 shipped | **yes**; but it edits a game file that Steam restores on update or verify. Do **not** write `gc-max-time-slice=0`: Boehm's parameter parser calls `GC_enable_incremental()` for any number, 0 included (`boehm-gc.c`) |
| Pre-loader: `mono_gc_set_incremental(0)` right after `mono_jit_init_version` (§4c) | yes | **yes, practically** (only corlib methods compiled inside runtime start-up keep barriers); no game file edited |

**Holding collections off in play** (the performance mod's GcTrade feature; reusable design) [report: GTP §2, GT2 §1, ST, SU]:
- Arm on the first frame after a load finishes (`Game` present, `App.isLoading` and `Game.IsLoading()` false;
  `Game.OnSpawn` has paused the game), then set `GarbageCollector.GCMode = Disabled`, which blocks Boehm's own triggers.
  To collect, switch to `Manual` for one `GC.Collect()` and back. With a non-incremental process and the feature off or
  stood down, leave `GCMode` as the game has it, so Boehm's automatic collections still run.
- **Why `Manual` is not enough** (Unity's `unity-utils.c` and bdwgc `alloc.c`, measured on 744825, non-incremental):
  `Manual` = `GC_enable()` + `GC_set_disable_automatic_collection(TRUE)`, which only silences the bytes-allocated test
  in `GC_should_collect()`; `GC_collect_or_expand()` (every allocation that finds no free block) still collects when
  more than 500 finalizable objects were registered since the last collection. `Disabled` = `GC_disable()`
  (`GC_dont_gc`) blocks every path, `GC.Collect()` included. Measured in `Manual`: 10 collections and 0 `GC.Collect`
  calls in 170 s (vanilla `Enabled`: 7 in 240 s); injected rounds of 2,000 finalizable objects + 64 MB gave 6/6
  collections, 64 MB of plain arrays gave 0 (the heap expanded instead). The game registers > 500 finalizable objects
  per interval, so Boehm collects instead of expanding: the heap stays full (collections at 0-19 MB free, each freeing
  only the ~30-80 MB allocated since the last), and the bytes trigger (gigabytes here) never fires. Free heap from a
  save's dropped buffers is headroom, so vanilla's freezes fade after 2-4 autosaves in a long session; a live on/off
  A/B of a collector policy is therefore invalid (the other arm inherits the headroom). Probably irrelevant with
  incremental on (that clause is guarded by `!GC_incremental` in bdwgc; not checked in game).
- Collect: **once at load end**, after the mod's own after-load work and while the game is still paused (wait at most
  120 s, then collect anyway); **at saves only when the heap grew ≥ 700 MB** since the last full collection (otherwise
  skip, and log the decision); on a growth budget (1,536 MB), a hard ceiling (then hand the collector back) and low free
  system memory (< 2,048 MB, hand back if still low). A "collect when paused ≥ 2 s with ≥ 256 MB growth" trigger
  existed and was switched off by default from 0.14.1; the load-end collection replaced it.
- Restore the game's mode on disable, stand-down, leaving a colony, or when anything else changes the mode.
- **Placement inside a held autosave:** Boehm stops every managed thread, the main thread included, so a collection
  cannot overlap a main-thread object walk: pause = walk + collection whatever the order. Collect at the **start** of
  the hold (sim paused, "Saving" shown, before the snapshot): the long frame then lands while paused, the background
  writer is never stopped mid-write, and the walk's slice sizing starts after it. It does not shorten the pause; that
  would need parallel marking (not compiled into this Boehm, §6) or fewer collections.

**Measured** (alternated launches, same session; INC = shipped incremental, NOINC = non-incremental + held collections):

| Session | Route, save policy | INC fps / M1 | NOINC fps / M1 | Autosave pause INC | Autosave pause NOINC |
|---|---|---|---|---|---|
| S (3 + 3) | `boot.config` line removed; collect at every autosave | 46.98 / 134.5 | **53.23 (+13.3 %) / 125.0 (−7.0 %)** | 2.81-3.11 s | 4.65-4.83 s (collection 1.92-1.95 s at 6.4-6.7 GB, plus a ~0.65 s hitch) |
| T (2 + 2) | pre-loader; collect only with ≥ 700 MB growth | 41.19 / 138.1 | **48.33 (+17.3 %) / 129.4 (−6.3 %)** | 2.82, 3.54 s | skip: 2.72 s; collect: 4.13-4.18 s (collection 1.92 s) |

- Every NOINC launch beat every INC launch on fps and M1; 0 frames over 250 ms outside saves; after-load comparison 0
  mismatches; 0 errors. Pause = first held frame to the first frame under 100 ms. [measured: SS; ST]
- **Allocation rate with collections off: 1.7 MB per real second** at speed 3, ~340 MB per 200 s autosave interval, so
  about one autosave in three collects at a 700 MB threshold. [measured: SS; ST] Peak memory about +0.5 GB [inferred:
  GTP §3].
- **The first collection after a load is long:** 4.06 s (an autosave right after a reload, collecting 634 MB of reload
  leftovers) and 4.04 s (a budget collection during the reload) against ~1.9 s later; at load end, still paused, 2.90 s on
  a fresh start (5,857 → 5,198 MB) and 1.86 s after an in-process reload (8,383 → 6,213 MB). Hence the load-end
  collection: with it, 180 s of play at speed 3 had 0 frames over 250 ms and no collection. [measured: ST; SU]
- **The hitch after any held save** (INC 0.54-0.56 s longest frame; NOINC ~0.65 s) comes from the colony preview the game
  requests at the end of the save (`Timelapser.SaveColonyPreview`: a screen copy at the end of one frame, then a
  zoomed-out render and `ReadPixels` the next; 128-131 ms and 260-262 ms measured on a test build) plus the first unpaused
  sim frame. [inferred from code and earlier measurements: GT2 §1]
- Expectation vs result: offline barrier cost 15-22 % of managed throughput, 2.2 % of main-thread samples in barrier
  wrappers (struct copies counted elsewhere), predicted +2 to +10 % fps; measured +13 to +17 %.

## 7. Other global levers checked

| Lever | Result | Evidence |
|---|---|---|
| Release `UnityPlayer.dll` (Unity's own non-development variant of 6000.3.17f1, swapped in for one launch) | fps +3.1 %, F −0.59 ms (2 of 3 windows below every dev window), M1 +0.8 %, p99 +1.8 ms: **none beyond the spread**. All mods and Harmony worked; `FrameTimingManager` returns nothing; no main-thread checks. Not worth a campaign; disappears when U60 goes live (it did: 763796 ships this exact player, §1b) | [measured: SA] |
| `MONO_THREADS_SUSPEND=hybrid` / `coop` | runtime exits `0xE0000001` before running anything | [measured: GMG §6] |
| `MONO_NO_SMP` | drops memory barriers; unsafe with `JobManager` threads; not tested | [report: GMG §6] |
| Mono AOT / LLVM-AOT | the AOT compiler is inside `mono-2.0-bdwgc.dll`, but needs an external assembler; Unity loads game assemblies from memory into a child domain, which the AOT lookup does not serve; same back-end. Not usable | [measured: GMG §2] |
| IL2CPP conversion of a shipped Mono game | needs the Unity project and pipeline; no case found | [report: NWR §2 row 9] |
| Graphics/job boot settings (session H, 2026-11-18, test build, one launch each against two baselines) | **No gain found.** `job-worker-count=4` (honoured; 159 threads instead of 171) 29.8 fps; `-force-d3d12` (D3D12 + split graphics jobs; renders correctly, two harmless d3d12 log lines) 29.8 fps and the highest F; `-force-gfx-mt` (classic render thread) 32.6 fps. The two identical baseline launches gave **30.2 and 36.9 fps (22 % apart)**, so an effect of the expected 1-3 % could not be seen; settling it would need ≥ 4 alternated launches per condition. Default: D3D11 legacy graphics jobs, 15 job workers on 8C/16T. Not tried: Vulkan/GL (no shaders likely), single-threaded rendering | [measured: sessionH-boot-settings.md] |
| Rebuilt Mono with the LLVM JIT | +11 % fps on the test build's debug IL, inside noise on release IL, +108 s boot; shelved | mono-rebuild-llvm.md |
| Shipping files into the game folder | Steam does not check extra or changed files at launch; an update that touches a file overwrites it; "verify" restores originals. No Klei or Unity binary may be redistributed | [report: NWR §5] |

## 8. Replacing the runtime: CoreCLR feasibility

[report: RRF; measured parts labelled]

**Two different ideas:**
- **(a) CoreCLR behind Unity's Mono API**: a shim `mono-2.0-bdwgc.dll` under the real player. The player resolves **307
  Mono exports** by name at run time (286 in release; the 21 missing are profiler callbacks), 58 of them Unity-specific.
  Behind them sit **10,946 Unity internal calls** (1,636 with managed-reference arguments) that native engine code
  implements against Boehm's conservative, non-moving heap, reading objects in place by Mono's header and array offsets.
  Hardest parts in order: moving GC vs raw pointers in engine memory; `mono_raise_exception` unwinding through native
  frames; no public icall registry in CoreCLR; emulating `MonoClass*`/`MonoMethod*`/field-offset handles. Unity itself
  has worked on this since 2022 and calls its CoreCLR player experimental in 2026. **Research-grade:** a 2-4 week spike
  to the main menu at perhaps 20-35 % odds [estimate]; locked to the Unity version. [measured: RRF §1.2-1.3]
- **(b) Replace the whole engine** (what oni-moono does, §9): person-years of conventional work. Rejected for a mod.

**Runtime factor measured on this PC** (game's own Mono vs CoreCLR 9, interleaved) [measured: RRF §1.4]:

| Code | CoreCLR 9 vs game Mono |
|---|---|
| six game-shaped kernels + an allocation kernel, optimised IL | geomean 5.1× (3.6-8.1×) |
| real game IL (Satsuma in firstpass), attribute stripped | **3.0×** |
| the same real IL as shipped on the test branch (DisableOptimizations) | **1.0×** |
| the kernels compiled Debug | 1.7× |

CoreCLR obeys `DebuggableAttribute`, so any CoreCLR route must strip it at load (or wait for the release build).

- **Per kernel** (release IL, game Mono incremental 3 ms vs CoreCLR 9): `PathFinder`-shaped 3.6×, state-machine buckets
  3.7×, `KCompactedVector` struct walk 5.1×, kanim frame composition 6.5×, `EventSystem.Trigger` 5.1×, KSerialization
  writer 4.9×, allocation with old→young stores 8.1×. Incremental off on Mono alone gave the state-machine kernel 1.49×.
  With a 1.5 GB retained heap the ratios held (5.12×). An outside public measurement (Unity 6 Mono vs .NET 10 on real
  game simulation code) found 2.5×, close to the real-IL 3.0×. [measured: RRF §1.4]
- **The boundary a CoreCLR shim would have to honour** [measured: RRF §1.2-1.3, 763612]: `UnityPlayer.dll` imports
  nothing from Mono statically and resolves every `mono_*` name at run time; native-to-managed calls go through
  `mono_runtime_invoke` and delegate pointers (`mono_compile_method` and unmanaged thunks are unused). The engine builds
  and reads managed objects in place by layout queries (`mono_unity_object_header_size`,
  `..._offset_of_array_length/bounds_in_array_object_header`): Mono header 16 B, array length at 24, data at 32;
  CoreCLR 8 B, 8 and 16. Native field stores go through `mono_gc_wbarrier_set_field`. Of the 11,571 icalls (10,946
  outside mscorlib; CoreModule 3,972, Physics2D 1,239, ParticleSystem 832, Animation 696, Physics 536, Audio 376),
  7,949 are Unity 6 `*_Injected` bindings and 5,200 take `IntPtr _unity_self` (the cached native pointer, address-
  independent). P/Invoke sites: `simdll` 32 (3 with managed references), `steam_api64` 930, `fmodstudiol` 585,
  `cimgui` 610 (plus WeGame/Epic SDKs unused on Steam). Reflection.Emit users: Harmony, Newtonsoft.Json, System.Core,
  mscorlib; the game's own DLLs emit nothing.

**What it could be worth:** with the measured managed share of 74 % (main-thread-time.md) the derated estimate is about
50-55 fps against 37 at speed 3 zoomed out (1.35-1.5×); after the JIT settings the remaining CoreCLR factor over tuned
Mono is roughly R/1.2 (3.0× → ~2.5×) and the estimate must be rebased on the tuned baseline. Engine work (UnityPlayer
23 % of samples), SimDLL waits and rendering do not speed up under (a). [estimate: RRF §3; SD]

**Blockers in game code for any CoreCLR route:** `Thread.Abort` (worldgen `Cluster.cs`, `ThreadedHttps.cs`) throws;
`BinaryFormatter` (`SerializingCloner`) is off in .NET 8 and removed in 9; x64 float→int conversions saturate on .NET 9+
(unlike Mono); an unhandled exception on a worker thread terminates a CoreCLR process (Mono logs and continues); the
game's `0Harmony.dll` is the net48 build; Unity's GC API has no equivalent. [measured: RRF §1.3 grep; report: §4]

**A cheaper variant in the same spirit, not built:** load CoreCLR (hostfxr) side by side from a mod and call
`[UnmanagedCallersOnly]` kernels with pinned arrays for pure-data work (path probers, NavGrid rebuild, conduit managers);
estimated 5-15 ms/gs of M1, with two GCs in one process as the risk. [estimate: RRF §6-7]

## 9. oni-moono (third party)

Described from its public README, `docs/` and issue list only; it is **all rights reserved**, its code was not read by
the project and must not be copied. Not measured by the project (no release for 763612 existed). [web:
https://github.com/tigin-backwards/oni-moono, docs read 2026-11-17/18, via RRF §1.1 and NWR §2]
- A clean-room reimplementation of the UnityEngine API the game, uGUI, TMP, Timeline and FMODUnity use, an OpenGL 4.5
  renderer that runs Unity's shader blobs, its own asset reader, all on stock .NET 10 CoreCLR. "Nothing from UnityPlayer,
  UnityEngine.*Module.dll, Unity's packages or Mono is loaded." Klei's DLLs run unmodified apart from narrow load-time IL
  rewrites (including 672 float→int conversion sites).
- Started by a Steam launch option; no game file is replaced. Saves load in vanilla (about 14 % larger).
- Claimed (author's tables, same PC, back to back): 3.2-4.5× fps with no tweaks on 11-27 fps colonies; with default
  tweaks 11.2 → 98 fps on U60-763023. Spread up to 43 % between launches.
- Limits it documents: each release is locked to one game build (fingerprinted tweaks, hard-coded build); a Unity version
  change is a much larger job; no compute shaders or 2D physics queries; floats not bit-exact; higher RAM, out of memory
  at 75 % RAM on save; many native-crash issues. Mods: tested against 2,119 Workshop mods, with its own Harmony
  adjustments.
- For a modder: it shows the size of the prize when engine and runtime both change; it cannot be packaged or redistributed
  (link to its releases only). A mod that manages GC must stand down under it.

## Not investigated

- Early vs late `-O` in one session; S3 vs S5 with more than one control launch (sign settled, size rough).
- A save-diff under the JIT settings; the sim-logic correctness beyond the serializer comparison and normal play.
- The fps and memory cost of `-O=-gshared,-inline` (the patching set); JIT settings on other CPUs and on the 122-dupe colony.
- Whether the Linux/macOS players read `MONO_ARGUMENTS`; the pre-loader under Proton.
- Graphics/job boot settings; the release player in alternated repeats.
- IL clean-up in game; a CoreCLR spike; side-loaded CoreCLR kernels; oni-moono on this machine.

## Sources

- Reports: sessionG-s3-vs-s5, non-workshop-routes, sessionA-release-player, runtime-replacement-feasibility, sessionD-sampler-jitflags,
  sessionE-jitflags-confirm, preloader-jitflags, global-managed-gains, threaded-sim-stage2-results (JIT state, forced
  GC), u60-port-1 (live vs U60).
- 2026-11-26: gc-trade-prep, gc-trade-v2, sessionS-gc-trade, sessionT-gc-option-b, sessionU-gc-load-end (all reports
  belong to the retired project and are not kept); the pre-loader's and probe's source read before the project's
  deletion (§1b, §4).
- Binaries read by the project: `UnityPlayer.dll` (dev and release variants of 6000.3.17f1 from Unity's own package),
  `mono-2.0-bdwgc.dll`, the 763612 `Managed` folder (not kept; the 764025 copy is
  `<refs>\managed-764025\`).
- Web (cited by the reports, not re-read here): Unity's Mono fork https://github.com/Unity-Technologies/mono
  (`mini/method-to-ir.c`, `mini.c`, `driver.c`, `optflags-def.h`); https://tirania.org/blog/archive/2018/Apr-11.html
  (`MONO_INLINELIMIT`); Unity CoreCLR status pages listed in runtime-replacement-feasibility.md §11;
  https://github.com/tigin-backwards/oni-moono (docs only).
