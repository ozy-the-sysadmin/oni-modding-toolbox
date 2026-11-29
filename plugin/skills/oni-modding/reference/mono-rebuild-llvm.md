# Rebuilding the game's Mono with the LLVM JIT

Build: U60-763612 (test build, development player, debug IL) for the build work and session K; U60-763796 (released,
release player, release IL) for session M. Unity 6000.3.17f1, Mono 6.13.0 (`mono-2.0-bdwgc.dll`).
Written: 2026-11-19 from the retired performance project's reports `mono-rebuild-feasibility.md` (§0-§13),
`sessionI-rebuilt-mono.md`, `sessionK-llvm-mono.md`, `sessionL-check-and-perfmon-retest.md`,
`sessionM-release-build-first-look.md`, `port-public-763796.md` §5. 2026-11-26: pointers into the retired project
removed; its work tree (scripts, patched source, built DLLs) is not kept, so §2-§3 are the record; the exact fix added.
Nothing from the later sessions P-Y concerns this runtime (they all ran the stock Mono).
Confidence: high for the build facts, the bug and its fix, and the in-game results as measured (one machine, Ryzen
7800X3D, McBenchU60, speed 3, ortho 20); low for anything about players' machines, tiering or AOT (estimates, nothing
built). **Status: shelved.** The project did not ship it.
Read this when: you consider replacing the game's Mono runtime with your own build, want LLVM-quality code for ONI's
managed code, or hit a silent `exit(1)` from a rebuilt Mono.
Related: mono-runtime-and-jit.md (the shipped runtime, JIT flags, pre-loader, CoreCLR, oni-moono),
performance-measuring.md (why the in-game numbers below are read the way they are), main-thread-time.md (the 74 %
managed share that bounds any JIT gain).

Report names in evidence tags refer to the retired project's reports, which are not kept; the numbers are given here.
Abbreviations: MRF = mono-rebuild-feasibility.md, SI/SK/SL/SM = sessionI/K/L/M reports.

## Summary

- **Unity's Mono fork is MIT-licensed and builds with a portable toolchain.** A plain rebuild ran the game; an
  LLVM-JIT build for Windows x64 needed the JIT enabled by hand (the fork supports Windows LLVM only for AOT) and a few
  fixes. Shipping our own `mono-2.0-bdwgc.dll` is allowed with the licence notices. [measured/read: MRF §1, §3, §11]
- **The first LLVM build killed the game silently** (exit code 1 about 20 s after start, no dump, no log). Cause: Mono's
  `Math.Round/Floor/Ceiling` intrinsic produced invalid LLVM IR with `float32` off (Unity's mode); release LLVM aborts
  instead of verifying. A two-line fix plus a pre-codegen type check that falls back to mini made all 256,272 game
  methods compile. [measured: SI; MRF §12]
- **In game on the test build (debug IL): +11.2 % fps, M1 −5.5 %, F −1 ms** (3 vs 3 alternated launches, every LLVM
  launch above every baseline), but **+108 s boot** (178 vs 70 s) and heavy first-minute stutter (31-32 frames over
  100 ms in the first 30 s against 4-6; compile hitches still 60 s after ready). After-load save comparison: 0
  mismatches in 71,247 objects. [measured: SK; SL]
- **On the released build (release IL, the performance mod's patches off in both arms): inside noise.** The report's +1.9 % compares
  two LLVM launches with one baseline, and the faster LLVM launch ran beside an offline harness; the only undisturbed
  pair was 34.61 (LLVM) vs 34.75 fps. The release-compiled IL appears to have taken much
  of the gain, though the two sessions also differ in the performance mod's features. [measured: SM Q3-Q4; inference]
- **Unresolved: a forced LLVM/mini mix gave a wrong result** (an `OverflowException` in `StreamReader.Init` from a bad
  array length) at one call boundary; targeted ABI tests all pass and the cause was not isolated. [measured: MRF §12.1,
  §13.1]
- **Why shelved:** inside noise on the build players have, 2.5× boot time, compile stutter, an unexplained runtime
  slowdown in the clang-cl build, an unsupported upstream configuration, and real tiering estimated at 3-6 days of
  agent work with medium risk. [report: MRF §13.2; SM]

## 1. Source, licence, what ships

- **Source:** Unity's fork, branch `unity-6000.3-mbe`, matches the shipped DLL (version 6.13.0, 1,238 exports). The
  test build's Mono (`0CB20F71…`) and the release build's (`39EFA6FA…`) are the same code with different signatures, so
  one rebuild stands in for both. [read: MRF §1.1; PP §1, §5]
- **Licence:** the runtime is MIT, plus permissive third-party code. A rebuilt DLL may be given to players with these
  notices: Mono's `LICENSE` (MIT); Boehm GC notice plus a "modified" statement; libatomic_ops; zlib and brotli (MIT);
  LLVM 6.0.1's University of Illinois/NCSA licence. The statically linked Microsoft CRT came from the VS Build Tools
  packages (accepted by the owner through xwin); whether a notice is needed was left to check. [read: MRF §1.2, §11.5]
- **Exports:** the player resolves 307 Mono names (development player) or 288 (release player; it drops 21 profiler
  callbacks). The rebuilt DLL exports all 1,238 of the game DLL's names. [measured: MRF §11.1; PP §5]

## 2. How it was built (portable toolchain)

1. **Plain rebuild first** (about 50 minutes of effort): the fork built with a mingw toolchain loaded in the project's
   own embedding host (`monohost`), exported every player name and ran 13 workloads of real game IL with checksums
   equal to the game's DLL. It measured +3.4 % on the host, but **that came from different Boehm settings**
   (`PARALLEL_MARK`, `USE_MUNMAP` and others from the autotools build, i.e. Unity's Linux/macOS settings, which Unity's
   Windows build does not use). Do not ship a GC configured differently from the game's. [measured: MRF §0, §11.2]
   Recipe: sparse shallow clone of `unity-6000.3-mbe` plus bdwgc, libatomic_ops and corefx (brotli) at the pinned
   commits; llvm-mingw (Linux-hosted cross compiler) with autotools built from source in WSL; `configure
   --host=x86_64-w64-mingw32` with Unity's desktop options from its `build.pl` (`--enable-unity-define`,
   `--with-glib=embedded`, `--enable-no-threads-discovery`, `--enable-ignore-dynamic-loading`,
   `--enable-dont-register-main-static-data`, `--enable-thread-local-alloc=no`, `--disable-mcs-build`), `-O2`; stub out
   `scripts/update_submodules.sh` (configure otherwise clones every submodule, LLVM included). Five small patches,
   all because Unity compiles these files only with MSVC: `metadata/oop.c` (`#undef HAVE_BOEHM_GC/HAVE_SGEN_GC` before
   `mini.h`), `utils/mono-publib.h` (`-Wdeprecated-declarations` to a warning), `mini/mixed_callstack_plugin.c` (a
   conflicting `static`), `mini/mini-windows-dlldac.c` (`read_memory` static), `metadata/etw-profiler.c` (GNU89 inline,
   own `GUID_NULL`). Output `libmonoboehm-2.0.dll`: imports only system DLLs and the UCRT, 2,241 exports including all
   307 the player resolves. [measured: MRF §3.1]
2. **LLVM:** Mono's own LLVM fork, 6.0.1 (the version the fork pins), built for Windows x64 with **clang-cl 19,
   lld-link and the xwin-packaged MSVC CRT and Windows SDK** (619 MB, no Visual Studio install), CMake + Ninja, X86 only,
   static CRT. One backport: a constexpr constructor in LLVM's `ManagedStatic.h`; without it LLVM 6 built against the
   current MSVC STL re-zeroes its command-line registry at start-up. [measured: MRF §11.1]
3. **The fork with the MSVC ABI, as Unity builds it:** a script read the source lists of the fork's own
   `msvc\libmono-dynamic.vcxproj` (Release|x64, boehm, LLVM on), generated `config.h` the way Unity's targets do, and
   drove clang-cl / llvm-ml / lld-link: 313 C/C++ files, bdwgc with Unity's exact defines, `win64.asm`. Mono supports
   the LLVM JIT on Windows x64 only in MSVC-ABI builds; a mingw build cannot have it. [measured: MRF §3.3, §11.1]
4. **Enabling the LLVM JIT on Windows** (`llvm-jit.h` defines it only for macOS and Linux; the first run aborted with
   "LLVM JIT not supported on this platform"), then fixing what broke: RuntimeDyld does not flag COFF symbols as
   exported, so callee slots resolved to 0 (search all symbols instead); `__chkstk`, `memcpy`/`memset`/`memmove`, `fmod`
   and `bzero` handed to the JIT from the static CRT; small clang-cl fixes in the runtime (`__typeof__`, inline asm for a
   missing intrinsic, `NOMINMAX`). [measured: MRF §11.1]
5. **Module memory fix:** `llvm-jit.cpp` kept every LLVM module alive, about **45 KB per compiled method** never freed
   (hundreds of MB to over 1 GB at game scale [estimate]). Dropping each module and its RuntimeDyld object once the code
   is in Mono's code manager cut it to about 15 KB per method (peak working set on the workloads 221 → 150 MB, mini
   115 MB). The memory manager had been wrapped in an owning `shared_ptr` per module, so the first removal deleted it;
   that ownership bug had to be fixed first. [measured: MRF §11.2, §12.4]
6. **Switch:** an environment variable read inside the DLL at start-up (`MCCORE_MONO_LLVM=1` on, `=0` forced off);
   without it the same DLL is plain mini, so an A/B and a fallback need no file swap. Policy, deny-list, code-generator
   level and log variables were added later (MRF §13.4). On the release player this is the only way to turn LLVM on,
   because `MONO_ARGUMENTS` does not exist there, and `--llvm` cannot share `MONO_ARGUMENTS` with `-O=` on the
   development player (it is passed as one argument). [measured: SI; MRF §12.5, §13]

## 3. The silent death and its fix

- **Symptom (session I, 3 of 3 launches):** Player.log stops at the end of the first scene load (`UnloadTime`); about
  15 s of silence; exit code 1; no dump, no Windows event, no Unity crash handler, empty stderr. Mono's own fatal paths
  abort with code 3, so code 1 pointed at LLVM's `report_fatal_error` → `exit(1)`. [measured: SI]
- **Reproduced offline** by a JIT walk: compile every non-generic method of every game assembly in player order inside
  the host with the player's start-up options. It died 15 times in 15 segments with `Cannot select: v2f64 =
  scalar_to_vector <f32>`. Victims included `Color32` conversions, `Mathf.RoundToMultipleOf`, `Vector2Int.RoundToInt`,
  `GUIStyle.get_lineHeight`: code that runs at the first scene load. [measured: MRF §12.1]
- **Root cause:** on SSE4.1 CPUs Mono turns `Math.Round/Floor/Ceiling(double)` into a convert-to-vector plus
  `ROUNDPD`. With `float32` off the operand can still be an LLVM `float`, and Mono's LLVM back-end inserted it into a
  `<2 x double>` without conversion. Release LLVM does not verify IR, so instruction selection aborts the process.
  Presumably latent on Linux/macOS too. **Fix:** convert the operand to the vector's element type in the two convert
  opcodes (`mini-llvm.c`): for `OP_FCONV_TO_R8_X`, build the insert as `LLVMBuildInsertElement(builder,
  LLVMConstNull(sse_r8_t), convert(ctx, lhs, LLVMDoubleType()), LLVMConstInt(LLVMInt32Type(), 0, FALSE), "")`, i.e.
  wrap the operand in `convert(…, LLVMDoubleType())`. [measured: MRF §12.1; source read 2026-11-26]
- **Safety net:** before code generation, a targeted check scans each method for the type mismatches that make
  instruction selection abort; on a hit the method is compiled by mini and logged. LLVM's full verifier could not be
  used: it rejects Mono's per-method modules by design (5,150 false hits in mscorlib). After the fix: 256,272 methods
  walked, **0 fatal errors, 0 fall-backs**; natural fall-backs to mini 0.7-1.3 % of methods (gsharedvt, filter clauses,
  unusual calling conventions). [measured: MRF §12.1-§12.2]
- **Logging that would have saved a session:** every fatal error with the method being compiled, every fall-back and
  any process exit during a compile go to a log next to Player.log; its first line proves the mode is on. A trace mode
  logs every method before compiling it, for hunting a silent death. [report: MRF §12.5]

## 4. Results

**Host (13 real-game-IL workloads, 3 interleaved reps, S5 + inline 100):** LLVM 1.50-1.53× geomean against the game's
DLL, **1.28-1.30× without the one outlier** (`attrib`, 10.6×, where LLVM sidesteps the abcrem/ssa slowdown of
mono-runtime-and-jit.md). All checksums equal. JIT compile cost about **17× mini** (≈ 5.3 ms vs 0.3 ms per method).
The same clang-cl DLL in mini mode was **0.90-0.91×** of the game's DLL: a runtime regression in handle/TLS paths behind
reflection icalls (`kser` 0.52×, `yaml` 0.8×), cause not found. In game the mini launches showed no M1 regression at
session I's noise, which fits it being workload-specific. [measured: MRF §11.2, §12.3, §13.3; SI]

**Where LLVM gains, and what it needs** (first estimate, before the Windows build: the same fork built natively for
Linux in WSL with and without `--enable-llvm` against Mono's prebuilt LLVM 6.0 package, 11 workloads, 3 reps, S5 +
il100; checksums equal): 1.64× geomean, 1.36× without `attrib`. Largest on dictionary/event dispatch (`events` 1.98×),
Unity `==` (`uobjnull` 1.80×), partitioner (1.56×), Satsuma graph code (1.40×); nothing on serialisation (`kser`
1.01×), YAML (1.05×) or state-machine buckets (1.09×), which are dominated by runtime helpers, reflection and write
barriers LLVM does not touch. **Inlining happens in Mono's front end before LLVM**, so `-O=` and `MONO_INLINELIMIT` still
matter: LLVM at Unity's default flags was 1.37× (1.13× without `attrib`). Write barriers are emitted in Mono's IR before
either back-end, so incremental Boehm works under LLVM. The prebuilt upstream Mono 6.12 LLVM module does not load into
this fork (`libmono-llvm.so` needs `mono_codeman_enable_write`). [measured: MRF §2, §4.1-4.2]

**In game:**

| Session (build) | Arms | fps | M1 ms/gs | Boot | First 30 s: frames > 100 ms / worst | Verdict |
|---|---|---|---|---|---|---|
| I (763612, dev player, debug IL) | rebuilt DLL in mini vs game DLL, 2 + 2 | 32.6 / 31.2 vs 30.9 / 35.8 | 150.1 / 150.0 vs 153.0 / 145.5 | 78 vs 70-79 s | same as baseline | mini runs; inside noise. LLVM: did not boot (§3) |
| K (763612) | LLVM vs game DLL, L B B L L B | **39.24 vs 35.28 (+11.2 %)**; slowest L 38.42 > fastest B 36.27 | 136.3 vs 144.3 (−5.5 %) | **178 vs 70 s** | 31-32 / 1.2-1.5 s vs 4-6 / 0.27-0.45 s | LLVM gains, at a large start-up cost |
| L (763612) | LLVM, after-load comparison | – | – | – | – | **0 mismatches in 71,247 objects**, 0 errors, 0 fall-backs |
| M (763796, release player, release IL) | LLVM vs vanilla + S5, the performance mod's patches stood down in both | 34.61 / 36.21 vs 34.75 (clean) | 147.4 / 143.8 vs 149.1 | 176-180 vs 66-69 s | 35-38 / 1.27-1.37 s vs 5 | **inside noise** (report: +1.9 %; undisturbed pair 34.61 vs 34.75) |

- Session K's +108 s was spread over the whole start-up: +31 s before mods load, +35 s from mod load to the save load
  (Harmony patching is JIT-heavy), +12 s inside `SaveLoader.Load`, about +30 s after. Memory at ready was unchanged;
  about +200 MB at the end, inside the baseline's own 800 MB spread. [measured: SK]
- An offline harness used about one core during session M's launches M1 (a baseline, dragged to 24.95 fps), M3 and M6
  (the faster LLVM launch, 36.21). The report's "+1.9 % without the disturbed M1" still includes M6. The clean launches were M4 (LLVM,
  34.61), M5 (baseline, 34.75) and M2 (a configuration that proved identical to the baseline on this player, 31.73).
  Read M as "no demonstrated gain". [measured: SM]

## 5. Unresolved: wrong result under a forced LLVM/mini mix

- Forcing about 5,000 methods back to mini (the full verifier's false hits) made `StreamReader.Init` throw an
  `OverflowException` from a bad array length. Reproduced deterministically with test policies that alternate methods
  between LLVM and mini; the minimal pair is an LLVM-compiled `StreamReader..ctor(Stream, Encoding, bool, int, bool)`
  calling a mini-compiled `StreamReader.Init` with the same six arguments (two of them on the stack under Win64).
- 14 targeted boundary tests in both directions (stack-passed bool/int/bool, short/byte arguments, float/double mixes,
  struct by value and return, an exact replica of the StreamReader shape) all pass, and broader ABI groups give
  identical checksums. **Cause not isolated**; inferred to be a detail of the real corlib method the replica lacks.
- In practice natural fall-backs are rare (0.7-1.3 %) and session K/L saw 0 errors and a clean save comparison. A deny
  list can force a named method (and so a boundary) back to mini if a culprit is ever found. [measured: MRF §13.1]

## 6. Compile cost: what static policies buy

Walk time over a start-up-like subset (139k methods) vs speed on the workloads, relative to the same DLL in mini mode
(1.00; the game's DLL is about 1.10 here). Boot estimates scale session K's +108 s by the walk ratio (one calibration
point). [measured: MRF §13.2; boot estimates are estimates]

| Policy | Methods under LLVM | Speed vs mini, no `attrib` | Est. extra boot |
|---|---|---|---|
| all (default) | 99.3 % | 1.46 | +108 s (measured) |
| all with a shorter IR pass list | 99.3 % | 1.36 | ≈ +92 s |
| game assemblies only | 69 % | not measured (label clash) | ≈ +80 s |
| methods with loops | 6.4 % | 1.17 | ≈ +28 s |
| game methods with loops | 4.0 % | 1.12 | ≈ +23 s |

- The code generator is not where the time goes (its fastest level crashes; level 1 is no faster). The IR passes are
  about 15 % of compile time and a third of the gain.
- **Static selection does not work well:** the hot code is small, loop-free and often in corlib (dictionary and event
  dispatch, Unity `==`, small helpers). No static policy meets "boot within +20 s of mini while keeping most of the
  gain"; "loops" keeps roughly a third for about +28 s.
- **Real tiering** (mini first with a call counter; hot methods compiled by LLVM on a background thread; the mini entry
  redirected by a patched jump so existing callers, vtables and delegates follow) is the design that would fit:
  estimated 3-6 days of agent work, medium risk. **AOT images** at install time would remove JIT cost but Unity loads
  game assemblies from memory into a child domain (path-based AOT lookup does not serve them), every update invalidates
  them, and Harmony patches AOT code only through Mono's normal path: estimated 1-2 weeks, high risk. Neither built.

## Not investigated

- LLVM on the released build with the performance mod's patches on in both arms; a second clean baseline on release IL.
- The clang-cl runtime regression's cause; the mixed-mode wrong result's cause.
- Tiering, AOT, Linux/Proton; players' CPUs other than the Ryzen 7800X3D (the JIT targets `cpu generic`).

## Sources

- Reports: mono-rebuild-feasibility (§0-§13; §13.5-13.6 verification of the v3 DLL not filled in at the time of
  writing), sessionI-rebuilt-mono, sessionK-llvm-mono, sessionL-check-and-perfmon-retest (Part 1),
  sessionM-release-build-first-look (Q3-Q4), port-public-763796 §5.
- Work tree of the retired project (about 10 GB: toolchain downloads, LLVM and Mono builds, the embedding host
  `monohost2`, the JIT walker, ABI tests, built DLLs, about 30 build and sweep scripts): not kept. Its source patches,
  marked "mono-rebuild study patch", touched `mini-llvm.c` (the convert fix of §3, the pre-codegen check with
  fall-back to mini, releasing each method's LLVM module after emission), `llvm-jit.cpp`/`llvm-jit.h` (Windows enable,
  symbol search, CRT helpers, module ownership), `mini.c`, `mini-runtime.c`, `mini-windows.c` and the mixed-callstack
  code; this file describes them and copies no Unity or third-party code. Rebuilding means redoing §2 from upstream.
- Upstream: https://github.com/Unity-Technologies/mono (branch `unity-6000.3-mbe`), Mono's LLVM fork 6.0.1 (cited by the
  report, not re-read here).
