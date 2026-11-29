# Project setup and Harmony patching

Build: U60-763325 (public_testing, buildid 26714353); still valid on U60-763612 (decompiling.md). Verified: 2026-11-17. Updated 2026-11-17 night from reports up to threaded-sim-stage1b.md and test14-caches-subtick.md; refreshed 2026-11-17 late night from threaded-sim-stage1b/1c results and port-763612.md (JIT flags, generic sharing shown in game, two-transpiler coexistence); 2026-11-18 from non-workshop-routes.md,
sessionE-jitflags-confirm.md, preloader-jitflags.md and global-managed-gains.md (Mono ignores `DebuggableAttribute`,
the start-up mask, mask conflicts between mods, pre-loader instead of Doorstop). Confidence: medium-high (build setup verified by the project's builds and a U60 load; Harmony API details are from Harmony docs, not decompiled; Mono inlining/transpile-cost facts measured in game).
Read this when: creating a mod project (csproj, references, target framework), choosing how and when to patch, patching many methods or tiny/generic ones, or making a mod coexist with others.
Related: mod-loading-and-packaging.md, debugging-and-testing.md, community-libraries.md, state-machines.md, performance-and-threading.md, unity-api-and-threads.md, decompiling.md, mono-runtime-and-jit.md (JIT settings for speed, the pre-loader, what the test build ships).

## Summary

- Target **`net48`** with `Microsoft.NETFramework.ReferenceAssemblies`, reference the game DLLs from
  `OxygenNotIncluded_Data\Managed\` with `Private="false"`, and **do not reference the game's `Managed\netstandard.dll`**
  in a net48 project (CS7069 on types such as `Queue<>`). This builds against U60 and the resulting DLL loaded and patched
  on U60-763325. [measured: reports/u60-port-1.md Task 3.1, U60; measured: Player.log 2026-11-17, U60]
- Alternative that Peter Han's current tree uses: `<TargetFramework>netstandard2.1</TargetFramework>` plus the
  `Lib.Harmony.Ref` 2.4.2 package. [code: refs/fasttrack/ONIMods-FastTrackBeta/Directory.Build.props]
- Harmony in the game is **2.4.2** (`Managed\0Harmony.dll`); reference it, never ship it. The game creates one
  `Harmony` per mod with id = your `staticID` and passes it to `UserMod2.OnLoad`. [code: AC/KMod/DLLLoader.cs]
- Private access: `Krafs.Publicizer` (`<Publicize Include="Assembly-CSharp;Assembly-CSharp-firstpass" />`). Works on the
  game's Mono at runtime (used by the project's mods on both builds). Add `DoNotPublicize` for members that clash.
- `OnLoad` runs before `Db`, `Assets`, strings and `Game` exist. Patch the creators (e.g. postfix `Db.Initialize`,
  prefix `GeneratedBuildings.LoadGeneratedBuildings`) instead of touching game data in `OnLoad`.
- Prefer attribute patches (`[HarmonyPatch]` + `base.OnLoad` -> `PatchAll`) for simple mods; for robust mods resolve each
  target with `AccessTools`, check it is not null, and `harmony.Patch(...)` inside try/catch so one broken target only
  disables one feature.
- Never patch by IL offset. Transpilers should match call targets (`CodeMatcher`), and fail closed when the pattern is
  not found. U60 test-branch IL is compiled unoptimised and will change again at release. [measured: reports/u60-port-1.md Task 1]
- Compiler-generated names (`<>c__DisplayClass..`, `d__207`) change between builds: find them by reflection
  (`AccessTools.EnumeratorMoveNext`, `AccessTools.Inner`, scanning nested types), never by hard-coded name.
  [measured: reports/u60-port-1.md Task 2.2 (`Game.DelayedSave` iterator d__207 -> d__210)]
- Mass patching is affordable: 1,432 game methods transpiled in 3.6 s on the game's Mono (2.5 ms each). Mono **does**
  inline tiny methods of an optimised mod assembly into callers JITed earlier, so a patch on a tiny method can be
  bypassed; re-patch ("touch") its callers. A patch on one reference-type instantiation of a generic method replaces
  the body of **all** of them: in game this made every `GetSMI<X>()` return the wrong type and broke the save load
  (689 `InvalidCastException`s). Mono's JIT flags `-O=-gshared,-inline`, set in `OnLoad` before gameplay code is
  compiled, avoid both problems. See "Harmony on the game's Mono" below. [measured:
  reports/threaded-sim-stage0-results.md §1, §4.2; threaded-sim-stage1c-results.md attempt 1, U60]

## The csproj (worked example)

Shared props (`src\Directory.Build.props` in the project):

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Optimize>true</Optimize>
    <DebugType>none</DebugType>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
    <GameDir>C:\Program Files (x86)\Steam\steamapps\common\OxygenNotIncluded</GameDir>
    <GameManaged>$(GameDir)\OxygenNotIncluded_Data\Managed</GameManaged>
  </PropertyGroup>
</Project>
```

Mod project (trimmed from `src\PerfMod\PerfMod.csproj`):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <AssemblyName>MyMod</AssemblyName>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>   <!-- needed by Publicizer's Unsafe strategy only if you use unsafe code; harmless -->
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="1.0.3" PrivateAssets="all" />
    <PackageReference Include="Krafs.Publicizer" Version="2.3.0" PrivateAssets="all" />
    <Publicize Include="Assembly-CSharp;Assembly-CSharp-firstpass" />
    <DoNotPublicize Include="Assembly-CSharp-firstpass:KButton.onClick" />   <!-- event vs backing field clash -->
  </ItemGroup>
  <ItemGroup>
    <Reference Include="Assembly-CSharp" HintPath="$(GameManaged)\Assembly-CSharp.dll" Private="false" />
    <Reference Include="Assembly-CSharp-firstpass" HintPath="$(GameManaged)\Assembly-CSharp-firstpass.dll" Private="false" />
    <Reference Include="0Harmony" HintPath="$(GameManaged)\0Harmony.dll" Private="false" />
    <Reference Include="UnityEngine" HintPath="$(GameManaged)\UnityEngine.dll" Private="false" />
    <Reference Include="UnityEngine.CoreModule" HintPath="$(GameManaged)\UnityEngine.CoreModule.dll" Private="false" />
    <!-- add as needed: Newtonsoft.Json, UnityEngine.UI, UnityEngine.UIModule, Unity.TextMeshPro, UnityEngine.TextRenderingModule,
         UnityEngine.ImageConversionModule, UnityEngine.IMGUIModule, UnityEngine.InputLegacyModule, FMODUnity -->
    <!-- NOT on U60 with net48: <Reference Include="netstandard" HintPath="$(GameManaged)\netstandard.dll" /> -->
  </ItemGroup>
  <ItemGroup>
    <None Include="mod.yaml;mod_info.yaml" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

- `Private="false"` keeps game DLLs out of the output folder (a copied `Assembly-CSharp.dll` in the mod folder would be
  loaded by `DLLLoader` as a mod assembly). Peter Han's tree does the same with an `ItemDefinitionGroup` and a
  `ClearGameFolderCopyLocal` target. [code: refs/fasttrack/ONIMods-FastTrackBeta/Directory.Build.props, .targets]
- The project's `PerfMod.csproj` keeps the game `netstandard` reference behind `Condition="'$(UseGameNetstandard)' == 'true'"`
  (off by default) so the same project can be pointed at the old build if needed.
- Copy the output (`MyMod.dll`, `mod.yaml`, `mod_info.yaml`) to `Documents\Klei\OxygenNotIncluded\mods\Dev\MyMod\`
  (Peter Han's Debug configuration copies straight into `mods/dev/<Project>`).
- Build: `dotnet build -c Release`. The project also uses a define switch (`-p:PerfModDev=false`) to strip debug hooks
  from shipping builds.

## Target framework on U60: net48 vs netstandard2.1 (the open question)

Facts:
- U60 game assemblies reference **only `netstandard 2.1.0.0`**; 744825 referenced `mscorlib`/`System`/`System.Core`.
  [measured: reports/u60-port-1.md Task 1, U60]
- `Managed\` still ships the Mono 4.x class library: `mscorlib.dll` 4.6.57, `System.dll`, `System.Core.dll`,
  `System.Runtime.dll`, and a `netstandard.dll` 2.1.0.0 facade (90 KB). [measured: directory listing of Managed\, 2026-11-17]
- KMod loads mod DLLs with `Assembly.LoadFrom` into the same AppDomain; no framework check is made; only
  `mod_info.yaml` `APIVersion: 2` is required. [code: AC/KMod/DLLLoader.cs LoadDLLs; AC/KMod/Mod.cs ScanContent]
- A net48 mod (McProbe, `probe\Probe.csproj`: net48, reference pack, Publicizer, no netstandard reference) was built
  against U60 and in the 2026-11-17 U60 session logged `Loading MOD dll: McProbe.dll`, then
  `[McProbe] patched unity callbacks: 221, extra methods: 100`, then auto-loaded a save.
  [measured: Player.log 2026-11-17 lines 144-147, U60-763325]
- **Compile-time gotcha:** a net48 project that also references the game's `netstandard.dll` fails with
  `CS7069: Queue<> declared in mscorlib but not found` wherever a game signature uses such a type: the game's facade
  forwards `Queue<T>` to Mono's `mscorlib`, but the net48 reference `mscorlib` does not define it (it is in `System.dll`).
  Fix: drop that reference; the reference pack's own `netstandard` facade forwards correctly. The old build still
  compiles with this change. [measured: reports/u60-port-1.md Task 3.1, U60]
- Peter Han's tree compiles net48 mods against the **game's** `mscorlib.dll` + `netstandard.dll` (consistent pair) and his
  current mods target `netstandard2.1`; PLib multi-targets `net48;netstandard2.1`.
  [code: refs/fasttrack/ONIMods-FastTrackBeta/Directory.Build.props; PLibCore/PLibCore.csproj]

Verdict: **net48 builds and loads on U60** (verified for one non-trivial Harmony mod). Inferred, not verified: other
net48 mods built against the old build keep loading because their references (`mscorlib`, `System`, `System.Core`)
still resolve in `Managed\`; they fail only where Klei changed members they use. Three valid setups:

| Setup | References | Notes |
|---|---|---|
| A. net48 + reference pack (this project) | `Microsoft.NETFramework.ReferenceAssemblies`, game DLLs, no game netstandard | verified on U60 and 744825 |
| B. net48 + game corlib | game `mscorlib.dll` + `netstandard.dll` as references (no reference pack) | used by ONIMods; not built here |
| C. netstandard2.1 | `Lib.Harmony.Ref` 2.4.2 package, game DLLs | ONIMods default today; not built here; PLib README says to enable `CopyLocalLockFileAssemblies` for ILRepack [web: https://github.com/peterhaneve/ONIMods/blob/main/PLib/README.md, unverified] |

**Default interface methods under net48 (setups A and B):** game interfaces with default-bodied members
(`IEntityConfig.GetDlcIds`, `IHasDlcRestrictions.GetAnyRequiredDlcIds`, `IUserControlledCapacity.ControlEnabled`,
`IGameObjectEffectDescriptor.CollectDescriptors`/`GetDescriptors`, `ISidescreenButtonControl`) cannot be partially
implemented from a net48 project: the compiler reports CS8702 for every default member you leave out. Write all of them
out. Verified for setup A with a throwaway project against the U60 DLLs (2026-11-17); setup C
(netstandard2.1) was not tested and presumably does not have this restriction [inferred].

APIs newer than .NET Framework 4.8 (e.g. `Span<T>` overloads used by Unity 6) may not compile against net48 reference
assemblies; the project had to bind `ImageConversion.LoadImage` lazily for this reason. [measured: reports/build10-options-and-release.md section 2]

## Krafs.Publicizer

- `Publicize` makes non-public members of the named assemblies public **at compile time only**; the produced IL accesses
  private members directly. Mono does not enforce the access checks for such code in this game (both project mods
  read/write privates, e.g. the probe sets the private-setter `GenericGameSettings.instance.disableAutosave`).
  [code: probe/ProbeMod.cs Driver.Update; FP/Klei/GenericGameSettings.cs]
- Publicizer has two runtime strategies (Unsafe, `IgnoresAccessChecksToAttribute`), both on by default.
  [web: https://github.com/krafs/Publicizer, unverified]
- Known clashes and fixes (both hit by this project) [measured: reports/build10-options-and-release.md section 2]:
  - Event vs its compiler-generated backing field become ambiguous (`KButton.onClick`, `KToggle.onValueChanged`,
    `KSlider.onDrag`): `DoNotPublicize` the member.
  - Overriding a protected virtual that was publicized (`KMonoBehaviour.OnPrefabInit`, `KScreen.OnSpawn`,
    `OnDeactivate`, `OnCleanUp`) with `protected override` fails; `DoNotPublicize` them, or use `IncludeVirtualMembers="false"`.
- Publicized access compiles to ordinary member references, so a renamed private member is a `MissingFieldException`
  / `MissingMethodException` at JIT time, not a compile error against the old build. Recompile against each build.

## Harmony 2 conventions

Patch types (Harmony 2.4.2) [web: https://harmony.pardeike.net/articles/patching.html, unverified]:

| Kind | Signature shape | Use |
|---|---|---|
| Prefix | `static void|bool Prefix(...)` | run before; `return false` skips the original (other prefixes still run; use `__runOriginal` to see) |
| Postfix | `static void Postfix(...)` | run after; can change `ref __result` |
| Transpiler | `static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction>, ILGenerator, MethodBase)` | rewrite IL |
| Finalizer | `static Exception Finalizer(Exception __exception)` | runs like finally; return null to swallow |

Injected parameters: `__instance`, `__result`, `__state` (prefix -> postfix), `___fieldName` (three underscores, private
field, add `ref` to write), original parameters by name, `__originalMethod`, `__args`.

Attribute patch (applied by `base.OnLoad` -> `PatchAll`):

```csharp
[HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
static class Db_Initialize_Patch {
    static void Postfix() { /* Db.Get() is populated here: add statuses, techs, effects */ }
}

[HarmonyPatch(typeof(Storage), "Store")]                                 // overloads: add argument types
[HarmonyPatch(new[] { typeof(GameObject), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
static class Storage_Store_Patch {
    static void Postfix(Storage __instance, GameObject go) { }
}
```

Manual patch with a fail-closed check (shape used by the performance mod and the probe):

```csharp
public override void OnLoad(Harmony harmony) {          // no base.OnLoad: nothing is patched implicitly
    var target = AccessTools.Method(typeof(App), nameof(App.LoadScene));
    if (target == null) { Debug.LogWarning("[MyMod] App.LoadScene not found; feature off"); return; }
    try {
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(MyMod), nameof(LoadScene_Prefix)) { priority = Priority.First });
    } catch (Exception e) { Debug.LogWarning("[MyMod] patch failed: " + e); }   // LogWarning: LogError opens the crash dialog
}
static void LoadScene_Prefix() { }
```

Special targets:
- Properties: `[HarmonyPatch(typeof(T), nameof(T.Prop), MethodType.Getter)]` or `AccessTools.PropertyGetter`.
- Constructors: `MethodType.Constructor` / `AccessTools.Constructor(typeof(T), new[] {...})`.
- Iterators / coroutines (e.g. `Game.DelayedSave`): patch `AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Game), "DelayedSave"))`;
  the state machine class name (`<DelayedSave>d__210` on U60) changes per build.
- Lambdas inside state machines (`InitializeStates` builds many `<>c` delegates): prefer a postfix on
  `InitializeStates` that replaces or adds handlers on the state objects (see state-machines.md) over patching the
  compiler-generated lambda.
- Generic methods and methods of generic types: see "Generic code is shared" below; a patch on one reference-type
  instantiation affects all of them.
- Tiny methods: see "Inlining and the touch set" below.

Ordering between mods: `priority` (`Priority.First`..`Priority.Last`), `before`/`after` (Harmony ids = staticIDs).
A call-site transpiler that should see other mods' IL runs `Priority.Last`; one that must see the original IL runs
`Priority.First`. Both coexisted with 6 other mods' patches on the same methods without conflicts.
[measured: reports/threaded-sim-stage0-results.md §1; report: stage1a-unity-caches.md §2, not re-checked]

## Harmony on the game's Mono (measured)

Mods load in `Global.Awake` (`modManager.Load(Content.DLL)`), so `OnLoad` runs before the main menu is built and
before any save is loaded [code: AC/Global.cs Global.Awake]; see mod-loading-and-packaging.md. Gameplay code (state
machines, buckets, managers) is first JITed when a save loads, i.e. after your patches; frontend, mod-loader and
`Global` code was JITed before them. [report: threaded-sim-stage1b.md §7.1, not re-checked]

### Cost of patching many methods

| Install | Methods | Time on Mono, in game | Per method | Source |
|---|---|---|---|---|
| Call-site transpiler (counters + rewrites), game paused | 1,432 | 3,605 ms (freeze 3,702 ms); worst single method 125 ms (`Klei.AI.EffectInstance.RegisterEmote`) | 2.5 ms | [measured: reports/threaded-sim-stage0-results.md §1] |
| Same, counter-only, 122-dupe save | 1,229 | 2,609 ms | 2.1 ms | same |
| Uninstall (unpatch) of the 1,432 | 1,432 | 3,716 ms | 2.6 ms | same |
| Small transpilers on 90 helpers | 90 | 157 ms | 1.7 ms | [measured: reports/test14-caches-subtick.md §2] |
| Timing prefix/postfix pairs re-applied after load | 308 | 1.04 s | 3.4 ms | [measured: reports/test14-caches-subtick.md §5] |

- Harmony's work runs on the main thread; do it in `OnLoad` or behind a loading screen, never mid-game unless you
  pause. The project's earlier planning figure of 5-10 ms per method (7-14 s for this install) was 2-4× too
  pessimistic. [measured: same §1; report: threaded-sim-stage0.md]
- Each instrumented call site costs **8.9 ns counting / 2.8 ns idle** on Mono (jet colony 10.2 / 3.5 ns), so
  counter-only transpiles are a cheap way to census call rates before building a feature.
  [measured: reports/threaded-sim-stage0-results.md §1]
- Patch a funnel helper instead of every call site where you can: transpiling all 9,223 `GetComponent` sites would
  take about a minute at load [estimate, report: stage1a-unity-caches.md §2].
- An offline CoreCLR harness ran the same transpilers 1.75× faster than the game's Mono (1.43 vs 2.52 ms/method);
  use that ratio if you time installs offline. [measured: reports/threaded-sim-stage1b.md §5]
- Larger installs, game paused: 3,044 methods in 11.27 s (3.70 ms/method, worst 95 ms; offline estimate 6.3 s),
  uninstall 7.1 s; a later build of the same table, 3,057 methods plus 19 Unity writer hooks, in 8.0 s (2.6 ms/method;
  estimate 10-13 s). Two near-identical installs differed by ~30 %, and the estimates missed in both directions. [measured:
  reports/threaded-sim-stage1b-results.md §2; threaded-sim-stage1c-results.md "Install", U60]

### Inlining and the touch set

- A detour (any Harmony patch) replaces the method's native body. A caller that was JITed **before** the patch and
  inlined the old body keeps running the old body; the patch never runs from it.
- Measured with a canary in the game's Mono: a tiny static method in the mod's own (optimised) assembly, called in a
  loop by a caller JITed before the patch, reached the patch **0/1000** times; a caller JITed after the patch reached
  it 1000/1000. [measured: reports/threaded-sim-stage0-results.md §4.2 "self canary"]
- Fix ("touch"): also patch every caller of each small patched method (the project used IL ≤ 32 bytes as "small");
  Harmony's replacement of the caller is a fresh JIT that calls the detoured callee. 145 small patched game methods
  had 0 cases of fewer entries than call-site calls after touching 104 callers. Cost: about +15 % methods to patch.
  [measured: same §4.2; report: threaded-sim-stage0.md, not re-checked]
- Game code: U60's game assemblies carry `DebuggableAttribute(263)` (DisableOptimizations), but **Mono ignores it**:
  Unity's Mono fork decodes only the two-bool constructor, and the game uses the one-argument `DebuggingModes` form, so
  game methods are optimised and inlined like mod code. Changing the attribute measured 0.998× (no effect). (CoreCLR
  does obey it.) [measured: reports/non-workshop-routes.md §1.2 (Mono source); global-managed-gains.md §4] Correction:
  this file used to say game callers did not inline game helpers because of the attribute. Hot 12-18 byte game helpers
  (`TransformExtensions.GetPosition`, `KPrefabIDExtensions.HasTag`, `KMonoBehaviour.get_transform`) did keep counting
  calls after being transpiled [measured: reports/test14-caches-subtick.md §2]; the likelier reasons [inferred] are that
  debug IL makes such helpers bigger than they look (2,683 game methods grew past the limit) and that their callers
  were first JITted at save load, after the patch. Mono's inline limit is **20 bytes of IL** (`INLINE_LENGTH_LIMIT`), overridable by
  `MONO_INLINELIMIT` before Mono starts (mono-runtime-and-jit.md §2). [report: non-workshop-routes.md §1.2]
- Rules: never rely on a patch of a tiny method being seen everywhere; prefer patching a larger caller; if you must,
  touch the callers, and check with a counter (entries vs calls). Unity's own small wrappers (e.g.
  `AddComponent(Type)` 13 B, `Object.set_name` 10 B) are inline candidates; hooks on the 22-29 byte setters are not.
  [report: threaded-sim-stage1b.md §1 and its risk list]
- A likely case in the wild: PLib's bootstrap prefix on the three-line `KMod.Mod.PostLoad` is installed but never runs
  when `Manager.Load` calls it on U60, while a direct call runs it; so no PLib mod gets an Options button (PITFALLS #133,
  community-libraries.md "PLib on U60"). Inlining is the inferred cause, not proven. [measured: the test mod, U60-763612,
  2026-11-18]

### Generic code is shared

- Mono compiles one body for all reference-type instantiations of a generic method or a method of a generic type
  (`gshared`, on by default in Unity); value-type instantiations usually get their own. Harmony's docs warn that a patch
  on one instantiation can affect all of them. [web: https://harmony.pardeike.net/articles/patching-edgecases.html,
  unverified; web: https://www.mono-project.com/docs/advanced/runtime/docs/generic-sharing/, unverified]
- Consequence in ONI: a prefix on `UpdateBucketWithUpdater<T>.Update` (every state-machine and `ISim*` bucket) would
  run for every T, and code compiled against one T would dispatch wrongly for the others. Replace objects (e.g. swap a
  bucket in its list for your own subclass) or redirect call sites in non-generic callers to your own generic helper
  with the identical signature, instead of patching shared generic code. [code: FP/UpdateBucketWithUpdater.cs;
  report: coarse-tick-engine.md §1.2; threaded-sim-stage0-results.md §5]
- The busiest generic funnels in sim code are `GetSMI<T>`, `StateMachine.Instance.GetComponent<T>`,
  `TargetParameter.Context.Set`, `Ref<T>.Get`, `ModifierInstance<T>.GetComponent`, `Parameter<T>.Set`.
  [report: stage1a-unity-caches.md §2; threaded-sim-stage1b.md §2]
- Harmony cannot read the IL of an open generic method (`NotSupportedException`); fingerprint or transpile a closed
  instantiation (`typeof(HybridListHashSet<Handle>)`). [report: packA-exact-fixes.md §1.5, tested offline]
- A sharing detector that works: patch `Canary<A>.Id` to return 2 and call `Canary<B>.Id`; 2 means shared code.
  Comparing function pointers is **not** a valid test (CoreCLR returned different pointers for shared code).
  On the game's Mono the canary (and one on the game's `Util.GetRandom<T>`) read **shared** without JIT flags.
  [report: threaded-sim-stage1b.md §7.1; measured: threaded-sim-stage1b-results.md §1, U60]
- **Shown in the game (2026-11-17, U60-763612).** A test mod patched
  `StateMachineControllerExtensions.GetSMI<T>(GameObject)` for two closed `T` (`CritterTemperatureMonitor.Instance`,
  `CreatureCalorieMonitor.Instance`) with counting postfixes in `OnLoad`, without JIT flags. Harmony compiled the
  replacement for one `T` and installed it over the shared body, so every `GetSMI<X>()` during the save load returned
  instances of the wrong type: 1,042 `[ERROR]` lines, 689 `InvalidCastException`s (critters, ranching), an NRE in
  `ClusterMapScreen.OnSpawn`, then a hang after "game ready". The same save, build and mods with the flags below: 0
  errors. [measured: reports/threaded-sim-stage1c-results.md attempt 1, U60]
- Rule: **never Harmony-patch a closed instantiation of a generic method or a method of a generic type over reference
  types** unless the JIT flags below are in force. Value-type instantiations have their own code.

### Turning generic sharing and inlining off: Mono JIT flags

Measured in game on U60 [measured: reports/threaded-sim-stage1b-results.md §1; threaded-sim-stage1c-results.md
attempt 1; design in threaded-sim-stage1c.md §7 "JIT-flag check"]:
- `mono-2.0-bdwgc.dll` exports `mono_jit_parse_options(int argc, char** argv)`. A mod P/Invokes it from
  `UserMod2.OnLoad` with the single argument `-O=-gshared,-inline`.
- Effect, launch with flags vs control launch without:
  - generic canaries (own `Canary<T>` and the game's `Util.GetRandom<T>`): own code per instantiation (PASS) vs shared;
  - inlining canary: a caller JITted before the patch reached it 1000/1000 times vs 0/1000 (inlining defeats patches);
  - real game code: with the patches applied **in `OnLoad`, right after setting the flags**, both patched
    `GetSMI<T>` instantiations were called (37 and 106 calls in 15 s) and saw 0 results of a foreign type;
  - launch A: 0 errors, 0 exceptions in Player.log.
- **The flags apply only to code JITted afterwards.** In the first trial the patch was applied after the save had
  loaded; the patched instantiation then received **0 calls** in 10 s (vs 1,770/s in the control), most likely
  because callers compiled at load already held their own instantiation [report: threaded-sim-stage1b-results.md §1,
  "not proven"]. Set the flags and apply generic patches in `OnLoad`, before any gameplay code runs.
- `mono_jit_parse_options` **starts from Mono's default mask (0x165169ff) on every call**, not from the current
  state. Unity's start-up set is that default minus `float32` (the player always passes `-O=-float32`; read from the
  player's code), so a call without `-float32` turns float32 on and changes float results (a float32 canary went
  1 → 0). Pass `-O=-gshared,-inline,-float32` and check the canary after the call. Unknown option names make Mono call
  `exit(1)` (PITFALLS #91). [measured: reports/sessionE-jitflags-confirm.md; preloader-jitflags.md §1]
- **The last caller sets the whole mask.** If two mods call it (one for `-gshared,-inline`, one for speed flags such as
  the performance mod's JitFlags), the later call silently undoes the earlier one; the project had to re-apply its set in a postfix
  on the other mod's call. Generic patches made between the two calls are then unprotected. (PITFALLS #124)
  [measured: reports/threaded-sim-stage2-results.md §2]
- Cost: one window each gave 33.2 fps with flags vs 38.3 without (about −13 %), but that pair was one trailing window
  each, inside the ±25 % launch noise; the cost is **not established**. More JIT work and memory are expected (one
  native body per reference-type instantiation) [inferred].
- These flags affect the whole process, every mod included. A shipping mod that sets them changes how other mods'
  patches behave (for the better on generic methods, but it is a global switch); prefer call-site redirection
  (above) unless you control the whole mod list.
- The same call also carries **speed** flags (`-O=abcrem,ssa,leaf,sched,aggressive-inlining,-float32`, +4-6 % fps from
  `OnLoad`; with `MONO_INLINELIMIT=100` set before Mono starts, +14 %). Those leave `gshared` and `inline` on, so the
  generic-patching rule above still applies with them. Measurements, hazards and delivery: mono-runtime-and-jit.md.

### Constructors

- Patch with `MethodType.Constructor` / `AccessTools.Constructor`. A call-site transpiler cannot simply replace
  `base(...)`/`this(...)` constructor calls or base calls of virtual methods (`call` on a virtual); the project left them
  unrewritten (e.g. the `FixedCaptureChore`/`RancherChore` constructors). Constructors of generic types
  (`WorkChore<T>..ctor`, `GameInstance..ctor`) are shared code like any other generic method.
  [report: threaded-sim-stage0-results.md §1; threaded-sim-stage1b.md §2]

### Detecting that a target changed (fingerprints)

What the project's mods did, and recommend for any mod that replaces or replicates game code:
- For each method you replace, copy or rely on, store a **token list** generated offline from the decompiled
  assemblies (opcodes plus referenced member names, normalised; "SAME" or codegen-only differences approved per
  build). At load, compute the list from Harmony's reader of the live IL and compare; on mismatch, skip that feature
  (or only that target) and log a warning. [report: build7-fixes.md; build11-jet-brains.md, not re-checked]
- Token lists do not cover string literals; compare those separately if your equivalence depends on them (e.g. a
  regex pattern). Cecil and reflection name some members differently (3-D array accessor `[0...,0...,0...]` vs
  `[,,]`): generate and check with the same reader. Key methods of constructed generic types by the generic
  definition's name. [report: build7-fixes.md; packA-exact-fixes.md §1.5]
- Also stand down when another mod patches a method you rely on (`Harmony.GetPatchInfo(m).Owners`), and regenerate
  the table for each game build. [report: build7-fixes.md]
- Ship one table per supported build and select it by `KleiVersion.ChangeList` read by reflection. For the
  763325 → 763612 update the regenerated table was identical (427 entries) and no mod source change was needed; the
  porting procedure is in decompiling.md. [measured: reports/port-763612.md §2, U60]

### Leads not verified in this game

- The `mono_jit_parse_options` flags were a lead here; they have now been run in game ("Turning generic sharing and
  inlining off" above). Prior art: none known in a Unity game [report: prior-art-unity-perf-mods.md C1.1; web:
  https://github.com/DaZombieKiller/JitInspector, unverified].
- **Pre-patching assemblies before load.** BepInEx preloader patchers and Cities: Skylines' Patch Loader install
  Unity Doorstop (a proxy `winhttp.dll` + config next to the exe), require a restart, then rewrite assemblies with
  Cecil before Unity loads them. RimWorld's Prepatcher reloads a rewritten Assembly-CSharp in-process, which likely
  fails in ONI because scenes and prefabs serialise many Assembly-CSharp components [inferred]. No ONI mod is known to
  use either; writing files next to the exe needs explicit user consent. Since then the project built a minimal
  `version.dll` proxy for ONI that only sets Mono environment variables (no assembly rewriting), and rejected Doorstop
  for that job because its managed entry point runs after `mono_jit_init` (mono-runtime-and-jit.md §4). [web:
  https://docs.bepinex.dev/articles/dev_guide/preloader_patchers.html, https://github.com/CitiesSkylinesMods/PatchLoader,
  https://github.com/Zetrith/Prepatcher/wiki/How-it-works, all unverified; report: prior-art-unity-perf-mods.md C2]

## Patch timing

All times main thread. See mod-loading-and-packaging.md for the boot sequence.

| When | Hook | What is safe |
|---|---|---|
| `UserMod2.OnLoad` | game calls it from `Global.Awake` | apply Harmony patches; read your own files (`mod.ContentPath`); `KPlayerPrefs`; no `Db`, `Assets`, `Game`, strings |
| `UserMod2.OnAllModsLoaded` | after every mod's OnLoad | detect other mods by `staticID`; `Harmony.GetPatchInfo(method)?.Owners` to see who patched what |
| strings | postfix `Localization.Initialize` (AC/Localization.cs) or PLib `PLocalization` | register `Strings.Add` / LocString classes (strings-and-localisation.md) |
| `Db.Initialize` postfix | via `Db.Get()` from `Assets.CreatePrefabs` | add to `Db` resource sets |
| `GeneratedBuildings.LoadGeneratedBuildings` prefix | inside `LegacyModMain.Load()` from `Assets.CreatePrefabs` | add building strings / plan screen entries before configs run |
| `Db.PostProcess` | after `LegacyModMain.Load` in `Assets.CreatePrefabs` | everything registered; tech tree post-processing |
| `Game.OnPrefabInit` / `Game.OnSpawn` | per save load | per-colony setup; `Game.Instance` valid |
| `App.LoadScene` prefix | leaving a scene | restore global state before the scene changes |

[code: AC/Assets.cs OnPrefabInit, CreatePrefabs; AC/Db.cs Initialize, PostProcess; AC/LegacyModMain.cs Load; AC/GeneratedBuildings.cs]

Running code every frame without patching: create a `GameObject` in `OnLoad`, `Object.DontDestroyOnLoad` it, add your
`MonoBehaviour` (`Update` / `LateUpdate`); `[DefaultExecutionOrder(30000)]` makes it run after game scripts.
[code: src/PerfMod/PerfMod.cs Driver] For sim-tick timing (200 ms, 1000 ms buckets, `ISim200ms`) see
frame-loop-and-scheduler.md.

## Mod-to-mod compatibility

- Detect a mod: in `OnAllModsLoaded`, `mods.Where(m => m.IsEnabledForActiveDlc()).Select(m => m.staticID)`. Known ids
  seen: `PeterHan.FastTrack`, `PeterHan.FastSave`, `Aze.BetterInfoCards` [code: PerfMod.cs; measured: Player.log 2026-11-17].
- Detect a conflicting patch: `Harmony.GetPatchInfo(original)` lists `Prefixes`, `Postfixes`, `Transpilers` and `Owners`.
  If another owner replaced the method (prefix returning false), stand down.
- A prefix that returns false hides the original from every later postfix author's assumptions; prefer postfixes.
- Your patch methods are attributed to you by the crash reporter (`patched_methods`): an exception in someone else's code
  inside a method you patched can get **your** mod auto-disabled. [code: AC/KMod/Manager.cs SearchForModsInStackTrace]
- Never ship `0Harmony.dll`, game DLLs, or a second copy of a library DLL; merge libraries (community-libraries.md).

### Two mods that transpile the same methods

Seen between the project's two mods, the performance mod (a Unity-call cache that rewrites call sites in 90 helper methods) and
McThread (a threading prototype whose transpiler checks every rewritten call site against an offline table)
[measured: reports/threaded-sim-stage1b-results.md §0, §2; threaded-sim-stage1c.md §7; threaded-sim-stage1c-results.md
"Coexistence", U60]:
- **A site table keyed by call ordinals breaks when another transpiler inserts calls.** McThread failed closed with
  **262 mismatched sites in 81 methods**: the performance mod had inserted a dev counter call (`UcStats.Site`) before sites, which
  shifted every later ordinal, and had replaced Unity calls (`get_gameObject`, `GetComponent<T>`) with its own proxy
  calls. Failing closed was correct; it also meant nothing was measured that run.
- **What fixed it without touching the other mod:** an explicit ownership rule. The later transpiler (both at
  `Priority.Last`, McThread patched later) skips the known counter calls when counting ordinals, treats each known
  proxy call as the Unity member it replaced (after checking the stack signature), and swaps it for its own proxy. Any
  unknown foreign call still counts as a mismatch, so the plan keeps failing closed. Result: 0 mismatches, 123 proxy
  calls taken over and 123 counter calls skipped.
- **The other side stands down.** the performance mod checks foreign patches on the methods it relies on and stood down
  **15 of its features** once McThread had patched those methods ("the game's own code runs"). Both mods stayed exact,
  but the user silently lost those 15 features while both were installed. Report such stand-downs to the user.
- Rules for your mod: run rewriting transpilers at `Priority.Last` and verify call sequences instead of assuming
  them; recognise another known mod's inserted calls explicitly rather than skipping "anything unknown"; check
  `Harmony.GetPatchInfo` owners by kind at load and after other mods load; never assume your rewritten method still
  holds the IL you saw offline.

## Packaging output

Ship exactly: `MyMod.dll` (with merged libraries), `mod.yaml`, `mod_info.yaml`, optional `preview.png`, asset folders,
licence notices. The project's release check also verifies no dev hooks, no network code and no test configs in the
shipping output [measured: reports/build10-options-and-release.md section 3.1].

Several shipping sets from one tree: `-p:Set=lean|full` defines constants and drives `<Compile Remove>` item groups, and
a check target rejects unknown values. Put options and catalog entries under the same `#if` as their feature, filter a
generated fingerprint table to the compiled set, and keep unknown JSON sections when loading and saving options so an old
config loads silently. [report: reports/prune-build.md §0, §2-3]

## Changed in U60

Compared U60 against `AC@744825/` and the project's port report.
- Game assemblies target .NET Standard 2.1, are unoptimised, ship PDBs, define `DEVELOPMENT_BUILD` (so `DevOnly.Assert`
  calls inside game code are live on this branch). [measured: reports/u60-port-1.md Task 1]
- net48 + game `netstandard.dll` reference no longer compiles (CS7069); drop it. [measured: same, Task 3.1]
- Enum values can shift: `DebugHandler.OnKeyDown`'s `Action` constants all moved by +1 (a new `Action` member). Code that
  inlined enum values must be recompiled. [measured: same, Task 2.2]
- Harmony unchanged (2.4.2, identical file). Iterator class names changed (`Game.DelayedSave` d__207 -> d__210).
- Some members changed signature (e.g. `LocText.ParseText(string)` -> `bool ParseText(string, out string)`,
  `Timelapser.SaveColonyPreview(string)` -> `(string, bool)`). [measured: same, Task 2.1]

## Not investigated

- Setups B and C were not built in this project; only A was verified.
- Linux/macOS builds (paths, case sensitivity of `mod_info.yaml` is handled with `ToLower()` in the loader).
- Prefix chaining details were not tested against this game. Inlining was measured for mod code and partly for game
  code (above).
- Game-method inlining on the release build (optimised IL, so more methods under 20 bytes).
- The fps and memory cost of `-O=-gshared,-inline` (one noisy pair only); assembly pre-patching at load (only the
  environment-variable pre-loader was built).

## Sources

- The retired research project (not kept; the setup is reproduced above): `src/Directory.Build.props`, `src/PerfMod/PerfMod.csproj`, `src/PerfMod/PerfMod.cs`, `probe/Probe.csproj`,
  `probe/ProbeMod.cs`; `reports/u60-port-1.md`; `reports/build10-options-and-release.md`; `FINDINGS.md` section 8; `CLAUDE.md`.
- Reports (Mono/Harmony specifics): `threaded-sim-stage0.md`, `threaded-sim-stage0-results.md`, `threaded-sim-stage1b.md`,
  `stage1a-unity-caches.md`, `test14-caches-subtick.md`, `coarse-tick-engine.md`, `build7-fixes.md`, `packA-exact-fixes.md`,
  `prior-art-unity-perf-mods.md`, `threaded-sim-stage1b-results.md`, `threaded-sim-stage1c.md`,
  `threaded-sim-stage1c-results.md`, `port-763612.md`; 2026-11-18: `non-workshop-routes.md`,
  `sessionE-jitflags-confirm.md`, `preloader-jitflags.md`, `global-managed-gains.md`, `threaded-sim-stage2-results.md`.
- Peter Han's ONIMods repository, FastTrack beta branch (MIT; github.com/peterhaneve/ONIMods; `refs/fasttrack/...` tags
  in this file mean that repository): `Directory.Build.props`, `Directory.Build.targets`, `PLibCore/PLibCore.csproj`.
- Decompile: `AC/KMod/DLLLoader.cs`, `AC/Assets.cs`, `AC/Db.cs`, `AC/LegacyModMain.cs`, `AC/GeneratedBuildings.cs`,
  `AC/Localization.cs`, `FP/DevOnly.cs`, `FP/Klei/GenericGameSettings.cs`.
- Player.log 2026-11-17 (U60); `Managed\` directory listing.
- Web: harmony.pardeike.net (patching articles); github.com/krafs/Publicizer README; PLib README.
