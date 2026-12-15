# Starting a new mod

A new mod repository that builds against the game, uses the shared kit, runs in-game tests and publishes to the
Workshop from day one.

## Layout

```
<repo>/
  src/<Mod>/<Mod>.csproj       imports $(OniToolboxDir)\kit\OniGame.props and OniKit.props
  src/<Mod>/<Mod>Mod.cs        UserMod2 entry point; first line of OnLoad: OniKit.Log.Tag = "<Mod>";
  src/<Mod>/mod.yaml           title, description, staticID <Mod>
  src/<Mod>/mod_info.yaml      supportedContent, minimumSupportedBuild, APIVersion: 2 (no version: the build writes it)
  changes/README.md            change notes waiting for the next release (copy Gravitas Toolkit's)
  tools/tests/                 in-game tests (namespace OniTests), see the oni-testing skill
  workshop/                    description.bbcode, preview.png, optional gallery/ (item-id.txt after the first upload)
  oniprobe.json                the test harness's view of the mod (oni-testing skill)
  Directory.Build.props        OniToolboxVersion and OniToolboxDir (toolbox-versions.md); GameManaged -> _refs\managed-<build>
                               when present; PathMap for the repo root
  .claude/settings.json        the toolbox plugin for this repository only (the toolbox's README)
  .mcp.json                    the oniprobe MCP server from the mod's toolbox version (toolbox-versions.md)
  _refs/                       git-ignored: the game's assemblies and decompiled source (decompiling.md)
  LICENSE, README.md, .gitignore
```

## Steps

1. `git init`; pick the newest toolbox version and fetch it ([toolbox-versions.md](toolbox-versions.md)).
2. Copy the game's `OxygenNotIncluded_Data\Managed` into `_refs\managed-<build>` and decompile it
   ([decompiling.md](decompiling.md)). Git-ignore `_refs/`.
3. Project file:

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <Import Project="$(OniToolboxDir)\kit\OniGame.props" />
     <Import Project="$(OniToolboxDir)\kit\OniKit.props" />
     <PropertyGroup>
       <AssemblyName>MyMod</AssemblyName>
       <RootNamespace>MyMod</RootNamespace>
     </PropertyGroup>
     <ItemGroup>
       <None Include="mod.yaml;mod_info.yaml" CopyToOutputDirectory="PreserveNewest" />
       <None Include="$(OniToolboxDir)\kit\THIRD-PARTY-NOTICES" Link="THIRD-PARTY-NOTICES" CopyToOutputDirectory="PreserveNewest" />
       <None Include="..\..\LICENSE" Link="LICENSE" CopyToOutputDirectory="PreserveNewest" />
     </ItemGroup>
   </Project>
   ```

   plus a `Deploy` target copying the output into `$(OniUserDir)\mods\Dev\<Mod>` when `-p:Deploy=true` (copy Gravitas
   Toolkit's `DeployToDevFolder` target): the test harness and the Workshop script both package through it.
4. `Directory.Build.props` at the repo root: `OniToolboxVersion` and `OniToolboxDir` with a target that stops the
   build early when the version is not fetched ([toolbox-versions.md](toolbox-versions.md); copy Gravitas Toolkit's),
   `PathMap` of the repo root to `/_/`, and `GameManaged` pointing at `_refs\managed-<build>` when it exists.
5. `oniprobe.json` and the first test (oni-testing skill); `workshop/` files (oni-publishing skill).
6. `.claude/settings.json` enabling the plugin for this repository, then `/plugin install oni-modding@oni-modding-toolbox --scope project`;
   `.mcp.json` registering the MCP server.
7. Build with 0 warnings; start a harness instance; check the mod loads (`log`), commit.

The conventions for the code itself: [conventions.md](conventions.md).
