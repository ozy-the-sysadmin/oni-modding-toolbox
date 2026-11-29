# Starting a new mod

A new mod repository that builds against the game, uses the shared kit, runs in-game tests and publishes to the
Workshop from day one.

## Layout

```
<repo>/
  toolbox/                     git submodule: https://github.com/ozy-the-sysadmin/oni-modding-toolbox
  src/<Mod>/<Mod>.csproj       imports toolbox/kit/OniGame.props and toolbox/kit/OniKit.props
  src/<Mod>/<Mod>Mod.cs        UserMod2 entry point; first line of OnLoad: OniKit.Log.Tag = "<Mod>";
  src/<Mod>/mod.yaml           title, description, staticID <Mod>
  src/<Mod>/mod_info.yaml      supportedContent, minimumSupportedBuild, version, APIVersion: 2
  tools/tests/                 in-game tests (namespace OniTests), see the oni-testing skill
  workshop/                    description.bbcode, preview.png (item-id.txt after the first upload)
  oniprobe.json                the test harness's view of the mod (oni-testing skill)
  Directory.Build.props        GameManaged -> _refs\managed-<build> when present; PathMap for the repo root
  .claude/settings.json        the toolbox plugin for this repository only (README of the toolbox)
  _refs/                       git-ignored: the game's assemblies and decompiled source (decompiling.md)
  LICENSE, README.md, .gitignore
```

## Steps

1. `git init`, add the toolbox: `git submodule add https://github.com/ozy-the-sysadmin/oni-modding-toolbox toolbox`.
2. Copy the game's `OxygenNotIncluded_Data\Managed` into `_refs\managed-<build>` and decompile it
   ([decompiling.md](decompiling.md)). Git-ignore `_refs/`.
3. Project file:

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <Import Project="..\..\toolbox\kit\OniGame.props" />
     <Import Project="..\..\toolbox\kit\OniKit.props" />
     <PropertyGroup>
       <AssemblyName>MyMod</AssemblyName>
       <RootNamespace>MyMod</RootNamespace>
     </PropertyGroup>
     <ItemGroup>
       <None Include="mod.yaml;mod_info.yaml" CopyToOutputDirectory="PreserveNewest" />
       <None Include="..\..\toolbox\kit\THIRD-PARTY-NOTICES" Link="THIRD-PARTY-NOTICES" CopyToOutputDirectory="PreserveNewest" />
       <None Include="..\..\LICENSE" Link="LICENSE" CopyToOutputDirectory="PreserveNewest" />
     </ItemGroup>
   </Project>
   ```

   plus a `Deploy` target copying the output into `$(OniUserDir)\mods\Dev\<Mod>` when `-p:Deploy=true` (copy Gravitas
   Toolkit's `DeployToDevFolder` target): the test harness and the Workshop script both package through it.
4. `Directory.Build.props` at the repo root: `PathMap` of the repo root to `/_/`, and `GameManaged` pointing at
   `_refs\managed-<build>` when it exists.
5. `oniprobe.json` and the first test (oni-testing skill); `workshop/` files (oni-publishing skill).
6. `.claude/settings.json` enabling the plugin for this repository, then `/plugin install oni-modding@oni-modding-toolbox --scope project`.
7. Build with 0 warnings; start a harness instance; check the mod loads (`log`), commit.

The conventions for the code itself: [conventions.md](conventions.md).
