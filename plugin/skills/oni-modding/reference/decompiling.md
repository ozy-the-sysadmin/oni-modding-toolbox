# Decompiling the game and checking a build

Build: written on U60-763325 (public_testing, buildid 26714353); the 763612, 763796 and 764025 updates are described
below. The decompile kept today is U60-763796.
Verified: 2026-11-17. 2026-11-26: repointed to the kept copies under `<refs>\`; facts
first read in the 763325 and 763612 decompiles re-checked in the 763796 copy (all unchanged except PDBs and debug IL,
which the release build dropped); 764025 hotfix port and fingerprint checks on an unknown build added; the retired
project's tools described. Confidence: high.
Read this when: you need to read the game's code, the decompile is missing or stale, or the game updated.
Related: project-setup-and-harmony.md, file-map.md.

## Summary

- The game's C# lives in two assemblies in the game's install folder, `OxygenNotIncluded_Data\Managed\`:
  `Assembly-CSharp.dll` (gameplay, UI, KMod; ~15 MB on U60) and `Assembly-CSharp-firstpass.dll` (engine-ish
  foundations: KMonoBehaviour, KSerialization, StateMachine base, scheduler, JobManager, YamlDotNet, ProcGen base).
- The U60 **test builds** (763325, 763612) shipped both **with PDBs, compiled unoptimised** (`DebuggableAttribute(263)`),
  so ILSpy output was close to source with real local names. The **released builds** (763796, hotfix 764025) are
  release-compiled (`DebuggableAttribute(2)`), without PDBs, with development and assertion code compiled out: ILSpy
  output is still readable, but locals are generated (`num`, `num2`). [code: both trees; port-public-763796.md §1]
- **Kept decompile:** `<refs>\game-src-u60-763796\` (`Assembly-CSharp\` = AC/,
  `Assembly-CSharp-firstpass\` = FP/; one `.cs` per type, namespaces as subfolders, a `.csproj` per assembly).
  **Kept reference assemblies:** `_refs\managed-764025\` (all 136 DLLs of `Managed\`) and `_refs\managed-763325\`.
  764025 differs from 763796 only in the build constant and one method (section "Porting a release hotfix"); cite
  763796 source for 764025. The older decompiles (744825, 763325, 763612) lived in a retired project and are not kept.
- The live game moved on again: on 2026-11-26 Steam installed buildid 26935396 and its `Assembly-CSharp.dll` no longer
  matches the 764025 copy (MD5 74163C92… vs AFDF0E8D…). Not decompiled or diffed here. [measured 2026-11-26]
- Tool: `ilspycmd` 8.2.0.7535 (installed as a .NET global tool at `%USERPROFILE%\.dotnet\tools\ilspycmd.exe`).
- Confirm which build a decompile is from by grepping `KleiVersion.ChangeList` (`AC/KleiVersion.cs`:
  `public const uint ChangeList = 763796u;` in the kept copy). The same number is baked into `SaveGame`, `LoadScreen`,
  `MainMenu`, `KMod/Mod.cs` (minimumSupportedBuild check).
- Never ship or commit decompiled code. Quote it sparingly.

## Regenerating a decompile

Run in PowerShell (5.1 is fine). Output to a new folder named after the build; do not overwrite an existing one that
another agent may be reading.

```powershell
# one-time: install the decompiler (needs a .NET SDK; this machine has 8.0.300)
dotnet tool install -g ilspycmd --version 8.2.0.7535

$managed = '<game install folder>\OxygenNotIncluded_Data\Managed'
# read the build number first (decompile only KleiVersion is overkill; grep the strings instead):
$build = (Select-String -Path "$managed\Assembly-CSharp.dll" -Pattern 'U\d\d-\d{6}' -Encoding ascii -List).Matches.Value
$out = "<refs>\game-src-$build"   # or any scratch folder
New-Item -ItemType Directory -Force $out | Out-Null
# -p = project layout (one file per type, folders per namespace); -r = reference dir for resolving types
ilspycmd -p -o "$out\Assembly-CSharp-firstpass" -r $managed "$managed\Assembly-CSharp-firstpass.dll"
ilspycmd -p -o "$out\Assembly-CSharp"           -r $managed "$managed\Assembly-CSharp.dll"
```

Notes:
- The build-string grep above is a convenience and may find nothing (the watermark string is assembled at run time
  in `BuildWatermark`); the reliable check is after decompiling:
  `Select-String "$out\Assembly-CSharp\KleiVersion.cs" -Pattern ChangeList`.
- Expect 4,495 files for Assembly-CSharp and 3,559 for firstpass on U60 (8,054 total, the same on 763325 and 763796;
  much of firstpass is Epic Online Services bindings and bundled libraries such as YamlDotNet, FuzzySharp, Satsuma).
- A full decompile takes a few minutes. If you only need one type, decompile just that type:
  `ilspycmd -t Game -r $managed "$managed\Assembly-CSharp.dll"` prints it to stdout.
- Copy the `Managed\` folder read-only into a versioned folder (`_refs\managed-<build>\`) before Steam replaces it;
  every comparison below needs the old build's DLLs.
- The generated `.csproj` files are not meant to build; they record the target framework ILSpy detected
  (`netstandard2.1` on U60, `net40` guessed for 744825) [code: `_refs\game-src-u60-763796\Assembly-CSharp\Assembly-CSharp.csproj`].
- Line numbers in the decompile shift with every build and with the ILSpy version. Docs here cite
  `Class.Member` first and lines only as a hint.

## Seeing what changed between two builds

1. **File-level:** compare the two decompile trees' file lists. For U60 the lists were made with `Compare-Object` on relative
   paths: 1,211 added of which ~1,110 are Epic Online Services bindings; 15 removed.
2. **Text-level for one class:** `git diff --no-index <old tree>\Assembly-CSharp\X.cs <new tree>\Assembly-CSharp\X.cs`
   (git is installed; `--no-index` works outside a repository). Expect noise from renumbered compiler-generated
   names (`<>c__DisplayClass12_0`, `<DelayedSave>d__207` -> `d__210`).
3. **Members your mod uses:** check every member a mod patches or reflects on against both `Managed` folders and report
   MISSING / CHANGED signatures and changed bodies. The retired project did this with its own Cecil tool, apidiff
   (section "The apidiff tool"). On the 744825 → U60 port it found, for example, the `LocText.ParseText` signature
   change, `SimpleInfoScreen.ForgeNameAndTooltipForStoredItem` removed, and `Timelapser.SaveColonyPreview` gaining a
   bool.
4. **Harmony at run time:** a patch whose target is gone throws at `PatchAll`; the game logs it in `Player.log`
   and (depending on where) may treat it as a crash. See PITFALLS.md and debugging-and-testing.md.

## Porting a mod across a game build (worked example: 763325 → 763612)

Steam updated `public_testing` on 2026-11-17 20:23 from U60-763325 (buildid 26714353) to **U60-763612 (buildid
26744932)**. How small that update was, and how it was checked offline in about 20 minutes [report: port-763612.md]:

| Check | Result for 763325 → 763612 |
|---|---|
| MD5 of every DLL in `Managed\` (136 kept as reference) | only `Assembly-CSharp.dll` changed; firstpass, Unity, Harmony byte-identical |
| Assembly MVID (`ModuleDefinition.Mvid`, Cecil) | Assembly-CSharp `efd44185-…` → `f7aa4045-1956-4431-9a34-b823a7a6f151` |
| Whole-assembly **normalised method diff** | 97,370 methods in both, **0 added, 0 removed, 15 changed** |
| What the 15 are | 12 differ only by the inlined `KleiVersion.ChangeList` constant (`Game.Save`, `SaveGame.GetSaveHeader`, `LoadScreen.DoLoad`, `MainMenu.RefreshResumeButton`, `KCrashReporter.Error..ctor`, …); 3 logic changes (below) |
| Metadata tokens | unchanged (nothing added or removed), so token-keyed tables regenerate identical apart from the MVID line |
| Fingerprint table of every patched method | identical in content to a fresh 763325 table (427 entries, 0 line differences); no patched method changed |

The three logic changes (all three still present in the kept 763796 decompile, re-checked 2026-11-26):
- `ClearableManager.SortedClearable.comparison` now sorts by `priority_class` before `priority_value` (sweep order).
- `Clustercraft.Speed` returns 0 when the craft has no modules.
- `SquirrelTuning` static constructor adds a `SquirrelAquaticEgg` breeding chance with weight 0.

Method, reusable for any update:
1. **Hash the `Managed\` folder** against the copy your mod was built for; copy the new DLLs read-only into a
   versioned folder (`_refs\managed-<build>\`), keep the old one.
2. **Normalised diff of whole assemblies, not file diffs of decompiles.** Compare every method body as opcodes plus
   resolved member names (codegen noise such as `ldc.i4.0/1` patterns and renumbered compiler-generated names
   normalised away), and list methods added, removed and changed (apidiff `--normdiff`). Then decompile only the
   changed types into a new folder.
3. **Separate "constant only" from logic.** `const` values (`KleiVersion.ChangeList`, `SaveManager.SAVE_MINOR_VERSION`)
   are inlined into every user, so one build-number bump shows up as a dozen changed methods. Read such constants by
   reflection at runtime instead of compiling them into your mod (PITFALLS.md #72).
4. **Regenerate fingerprint tables** for the new build and compare per patched method (SAME / codegen-only / changed /
   gone); ship one table per supported build and pick it by `KleiVersion.ChangeList` at load
   (project-setup-and-harmony.md "Detecting that a target changed"). A table-per-build design alone stands every
   feature down on the next hotfix: see "Porting a release hotfix" for the unknown-build check.
5. **Check the MVID and the expected build** in anything keyed by metadata tokens (rewrite tables, transpiler site
   lists). The project's threading prototype stood down on the build-number check before it even reached the MVID check
   until its expected build was bumped. Token tables survived this update unchanged because no method was added.
6. **Refresh build-specific backups.** Scripts that restore files after a test must restore the copy taken on the
   current build. Here, two benchmark scripts restored a `boot.config` backup from the old 744825 build, which lacks
   U60's `gc-max-time-slice=3` line (incremental GC off) and the new build-guid (PITFALLS.md #121). Every later update
   (763796, 764025) changed the `build-guid` line again.
7. **Load a save once** on the new build: McBenchU60 loaded in ~30 s (game ready ~50 s) with 0 errors.

## Porting across a debug-to-release IL change (worked example: 763612 → 763796, 2026-11-19)

The released U60 build 763796 is compiled optimised (`DebuggableAttribute(2)`, no PDBs, development and assertion code
compiled out), where the test builds were debug IL. Nearly every method body differs as text. [report:
port-public-763796.md §1-§3]
- **The strict normalised diff is not enough.** apidiff `--normdiff` (calls, fields, strings, constants, type tokens;
  ignores locals, branches, `nop`s and 0/1 bool constants) still reported **1,639 changed methods**.
- **A relaxed level**, used only when the strict match fails, removes exactly the debug-vs-release Roslyn differences
  on both sides: default-value field initialisers before the base constructor call (release omits them); hoisted
  state-machine locals, closure plumbing and display-class ordinals; returned 0/1 constants (diffs made only of 0/1
  constants are listed separately). Result over 97,370 methods: **1,474 differ only in compilation, 83 only in 0/1
  constants, 82 remain**; the 37 removed / 25 added are compiler-generated lambdas renumbered.
- **Read the remaining 82 by hand.** They were: 10 build-number constants, 13 build symbols or branch string
  (code compiled out; `Debug`/`DevOnly.Assert` argument evaluation left behind), **6 Klei logic changes**
  (`SmartReservoir.UpdateLogicCircuit` and `StorageLockerSmart.UpdateLogicAndActiveState` hysteresis at 0 %/100 %,
  `SupportBuilding.ApplyBoosts/RemoveBoosts` skipping destroyed receptors, two cosmetic-pack tables), and 53 pieces of
  release-compiler residue (dead locals and empty `try` removed, tuple switches, lambda ordinals shifted). The relaxed
  level's `[Conditional]` detection misses argument evaluation with `&&`/`||`, which left about 13 build-symbol methods
  to classify by hand.
- **Fingerprints a mod embeds** (per-method lists the performance mod checks before patching): regenerate the table for the new
  build and compare every list with the new normalised body. On 763796: 427 entries, 366 same, 124 codegen-only
  (strict match), 1 relaxed match (a `? 1 : -1` became an `if`), and **2 approved by review** in a separate
  `fp-reviewed.txt` keyed to the build: `SmartReservoir.UpdateLogicCircuit` (Klei changed the thresholds, but the feature
  only swaps the final `SendSignal`, still exactly one call) and `Capturable.GetTargetPoint` (a dead local removed). No
  feature lost its fingerprint; the old builds' tables stay embedded.
- **Transpilers that match on call targets and fields survive**; none matched on `nop`/`stloc`/`ldloc`, and every
  expected count held on the release IL. A transpiler that matched on locals or `nop`s would have broken.
- **Count what a mod patches at load** and log it (the performance mod 0.13 logs `patched game methods: N`); a dev build and a
  shipping build can differ (UnityCache transpiled 90 methods in the dev build, which also caches components and time,
  and 43 in shipping, objects and positions only; session N's guess that the port report's "90" counted call targets is
  contradicted by the audit's dev-build log). [measured: sessionN-release-build-stack.md P1; feature-audit-results.md "Setup"]
  Print the count after the features install, not from the target check: the performance mod's number (124) was printed by the
  fingerprint check before any feature installed, so it did not drop when features were switched off. [measured:
  sessionP-bisect.md; sessionQ-764025.md]

## Porting a release hotfix (worked example: 763796 → 764025, 2026-11-19)

Steam's default branch went from buildid 26770249 (763796) to **26798728 (764025)** on 2026-11-19 at 19:37, in the
middle of a benchmark batch: the launch that started 1-3 s after the file rewrite still logged 763796, the next ones
764025. [report: port-764025.md §1; measured: sessionP-bisect.md "Attempt 2"]
- **What changed:** only `Assembly-CSharp.dll` (MD5 over all 136 DLLs); `UnityPlayer.dll` (B3938532…) and Mono
  (39EFA6FA…) unchanged; `boot.config` changed only its `build-guid` line. Release vs release: 97,358 methods, 0 added
  or removed, **13 changed, 0 codegen-only**: 12 only the build constant (`BuildWatermark.GetBuildText`,
  `Game.OnPrefabInit`, `Game.Save`, `Global.SetONIStaticSessionVariables`, `KCrashReporter.Error..ctor`, a KMod archive
  lambda, `LoadScreen.CheckSaveVersion` / `DoLoad` / `IsSaveFileFromUnsupportedFutureBuild`,
  `MainMenu.RefreshResumeButton`, `PerformanceCaptureMonitor.WritePerformanceCaptureData`, `SaveGame.GetSaveHeader`),
  and 1 logic change: `UserMenuScreen.OnKeyDown` now calls `Movable.get_IsMarkedForMove` / `Movable.OnClickCancel`
  (the user-menu key cancels a pending move).
- **A token diff misses operator-only edits.** A second pass compared the **opcode shape** of every method whose token
  list is equal (`--opsdiff`): 88,119 methods same shape, 0 shape-only changes. Without it, a flipped comparison or
  branch sense with the same calls and constants would pass unseen.
- **Lesson for mods with per-build tables:** the performance mod 0.13.0 had tables for 763325, 763612 and 763796. On 764025 it found
  no table, patched 11 methods instead of 124 and stood **every** feature down (28 stand-down lines), including the
  save stack, although none of its patched methods had changed. Fail-closed is right, but a hotfix should not cost the
  player every feature. [measured: sessionP-bisect.md]

**Verifying fingerprints on an unknown build** (the performance mod 0.13.1's design; reusable). When no table matches
`KleiVersion.ChangeList`, load the **newest** embedded table and accept a list only if the live method, read with
Harmony at load as always, has
1. exactly the table's token list (calls, fields, constants, switch sizes, type operands, in order), **and**
2. exactly the table's **opcode-shape hash**: FNV-1a 64 over the opcode names, canonicalised so the encoding form does
   not matter (`.s` short forms dropped; `ldloc.N`/`stloc.N`/`ldarg.N` → `ldloc`/`stloc`/`ldarg`; every `ldc.i4.*` →
   `ldc.i4`; Cecil's `ldelem.any`/`stelem.any` → `ldelem`/`stelem`, the System.Reflection.Emit spelling). Operands are
   not hashed; the token list covers them. The hash adds what the list ignores: comparison and arithmetic operators,
   branch senses, inserted or removed instructions.

A feature whose lists all pass runs; any failing list stands that feature down with the reason ("game code changed" or
"same calls and constants but a different opcode shape"). Review approvals made for an older build are stored with the
list and hash of the code the reviewer approved, so they pass only if the live code is that code. A table entry
without a hash cannot be verified on an unknown build and fails (fail closed). Log one line, e.g. `game build 764100 has
no table; verified against the live game code with the newest table (build 764025): 236/237 lists match …, 41.0 ms;
stood down because their game code changed: <feature> (<method>)`. A test switch (`MCCORE_FP_IGNORE_TABLE=<build>` in
the game's environment) treats a known build's table as absent, so the unknown-build path can be tested on any build.
[report: port-764025.md §3]

How it was proved and what it cost:
- **Offline:** a .NET 8 console tool loaded the built mod DLL plus the game assemblies and called the mod's own run-time
  routine (Harmony IL reader on CoreCLR) for every method matching every table key; a Cecil routine printed the same
  columns; outputs identical. Cross-build cases: 763796 code vs the 764025 table and the reverse, 427/427 accepted;
  763612 debug IL vs the 764025 table, 422 of 427 flagged by both; two synthetic edits on 764025 (one `brfalse.s` →
  `brtrue.s` in `SmartReservoir.UpdateLogicCircuit`, caught **only** by the opcode hash; one `ldc.r4` 0 → 1 in
  `ConduitFlow.Sim200ms`, caught by the list) flagged exactly the 3 lists of the 2 edited methods. One trap found this
  way: Harmony on CoreCLR throws `NotSupportedException` reading one `KMonoBehaviour.Trigger` overload; resolve targets
  by full signature and never read overloads you do not patch. [measured: port-764025.md §3]
- **In game (Mono, 764025):** with the table present, 374 approved lists, 0 stand-downs; with the table withheld, all
  lists matched against the 763796 table, 0 stand-downs, feature status identical, and the check took **2.3 ms** (the
  CoreCLR offline estimate was 90-140 ms, which included Harmony warm-up). The line counted 241 lists, not the 374
  expected; the cause was not worked out (lists shared between keys or only installed features verified). [measured:
  sessionQ-764025.md step 1]
- **Limits:** local-variable and branch-target numbering are not hashed (a change that only re-targets a branch with
  the same opcodes passes); a Mono-vs-CoreCLR difference in opcode names could only cause false stand-downs, never false
  acceptance.

## The apidiff tool (retired project; source not kept)

A .NET 8 console tool on Mono.Cecil 0.11.5, written for the U60 ports. It is gone with the retired project; this is
enough to rebuild it. All modes read both game assemblies (`Assembly-CSharp`, `Assembly-CSharp-firstpass`) from
`Managed` folders.
- `--old <dir> --new <dir> --list <registry.txt>`: a registry of what a mod touches, one line each (`type T`,
  `method T::Name`, `method T::Name(T1,T2)`, `field T::Name`, `property T::Name`; nested types with `+` or `/`);
  prints OK / BODY (body changed) / MISSING / CHANGED per line; exit 1 if anything is missing or changed.
- `--members <old> <new> <mod.dll>`: resolves every type and member reference a compiled mod DLL makes into the game
  against the new build; reports MISSING and signature drift. Needs no registry.
- `--registry`: finds the names a mod's source reflects on (`typeof(T), nameof(T.M)`, `AccessTools.*`,
  `[HarmonyPatch(...)]`) and compares the member set named M in both builds.
- `--normdiff <old> <new>`: every method whose normalised fingerprint differs, plus added and removed methods.
  Normalised = an ordered list of calls/`newobj` with arity (`C:Type::Name/argc`), field accesses, string literals,
  type operands (box, castclass, isinst, newarr, ldtoken, sizeof), delegate targets (`ldftn`), numeric constants and
  switch sizes. Ignored: `nop`, every branch form, local and argument loads and stores, `dup`/`pop`, arithmetic and
  compare opcodes (the debug compiler turns `bne` into `ceq; ldc.i4.0; ceq; stloc; ldloc; brfalse`). Constants 0 and 1
  are kept only where they are a used value (call argument, field/array/indirect store, boxed, returned); calls to
  `[Conditional]` methods (`DevOnly.Assert`, profiler markers) are dropped with their argument evaluation; compiler
  names lose their ordinals (`d__207` → `d__#`). The relaxed level of the 763796 port adds: default-value field
  initialisers before the base constructor call dropped (also `initobj` of a struct field), state-machine hoisted locals
  and closure plumbing treated as local traffic, display-class ordinals normalised, returned 0/1 dropped (anything that
  matches only at this level is listed for review, because it hides a `return true` ↔ `return false` flip).
- `--opsdiff <old> <new>`: methods equal by token list but different by opcode-shape hash (as above).
- `--fp-table <Managed>`: scans the mod's sources for fingerprint arrays (`static readonly string[] X = {…}` and inline
  call lists), finds the method each was written against in a reference build, compares normalised fingerprints in the
  target build and writes the target's exact lists to `fp-<build>.txt`, keyed as the mod computes keys at load; a
  `fp-reviewed.txt` (`<build> TAB <file> <name> TAB <reason>`) holds hand approvals. Entries start with
  `@ops:<hash>` and, for approvals, `@reviewed`.
- `--fp-eval`, `--tokens`, `--norm`, `--info` (target framework, references, MVID, `KleiVersion` constants),
  `--make-synthetic` (modified copies of the game DLLs for testing the checks).
The list hash both sides use is FNV-1a 64 over the entries joined by `\n`.

## Other useful extractions

- **SimDLL (native sim):** `SimDLL.dll` in the game root ships with a PDB. The retired project dumped its symbols with
  a small Rust tool (`pdb` crate 0.8: walk the DBI modules' procedure symbols and the global symbols, print
  `rva size name [object file]`, about 970 KB of text; object paths show Klei's layout, e.g. `SimDLL\SimBindings.obj`,
  `simlib\Elements.obj`) and disassembled named functions (`FrameSync::GameSync`, `GameSyncFunction`) with `iced-x86`
  plus `object`. Neither the list nor the tools were kept; both are an afternoon to rebuild from the shipped PDB. There
  is no C# for the sim; the managed side is `AC/Sim.cs` and `AC/SimMessages.cs`.
- **Data files:** elements, worldgen, templates, codex and strings are plain YAML/text in
  `OxygenNotIncluded_Data\StreamingAssets\` (and per-DLC subfolders under `StreamingAssets\dlc\`). Read them
  directly; no decompile needed.
- **Unity/TextMeshPro/uGUI:** no source; decompile `UnityEngine.UI.dll` / `Unity.TextMeshPro.dll` the same way if
  you need their internals (the project did this for panel work, build3-panels-and-verify.md).
- **Native code without symbols** (`UnityPlayer.dll` release player): the 763796 port found where the player resolves
  Mono entry points with a small Rust cross-reference tool (`iced-x86` linear sweep of executable sections: RIP-relative
  operands and 64-bit absolute pointers that reference a given ASCII string, code references to an imported function's
  IAT slot, disassembly at an RVA). Not kept. (mono-runtime-and-jit.md §4b)

## Changed in U60

- Test builds: assemblies target .NET Standard 2.1 (744825: .NET Framework profile; ILSpy reported `net40`) and are
  built unoptimised with PDBs. Released builds 763796/764025: still `netstandard2.1`, release-compiled, no PDBs
  [code: both `.csproj` files in the 763796 copy; port-public-763796.md §1].
- New namespaces: `KleiFormatters` (AC) and `KleiMemoization` (FP). See worlds/UI docs for what uses them.
- Save minor version 38 -> 39 (`SaveManager.SAVE_MINOR_VERSION`; 39 in the 763796 copy) [code: `AC/SaveManager.cs`].

## Not investigated

- Whether a newer ilspycmd (9.x) produces materially different output; the project used 8.2.
- Decompiling with `--use-varnames-from-pdb` or other options; defaults were used.
- What buildid 26935396 (installed 2026-11-26) changed.

## Sources

- `<refs>\game-src-u60-763796\` (both `.csproj`, `KleiVersion.cs`, `SaveManager.cs`,
  `ClearableManager.cs`, `Clustercraft.cs`, `SquirrelTuning.cs`; re-checked 2026-11-26); `_refs\managed-764025\`.
- Reports of the retired project (not kept; content summarised above): port-763612, port-public-763796, port-764025,
  sessionP-bisect, sessionQ-764025, u60-port-1/2; the apidiff source (usage headers of `Program.cs`, `Extra.cs`,
  `Fingerprint.cs`, read 2026-11-26).
- `ilspycmd --version` on this machine: 8.2.0.7535.
