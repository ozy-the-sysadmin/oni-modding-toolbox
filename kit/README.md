# Shared kit

Code every mod of ours can use, compiled into the mod's own DLL (a second DLL in a mod folder would be loaded by the
game as a mod assembly). Types are `internal`, so several mods built with the kit coexist in one game.

| File | What |
|---|---|
| `OniGame.props` | Builds a mod against the game: net48, the game's assemblies (never copied), Krafs.Publicizer, deterministic DLL without local paths, analyzers, the version (below) |
| `OniModVersion.props` | Imported by `OniGame.props`: the mod's version from git tags (`0.3.0` at tag `v0.3.0`, `0.3.1-dev.7+<hash>` after it), written into the DLL and the output's `mod_info.yaml`; `-p:OniModVersion=<v>` overrides |
| `OniKit.props` | Compiles `OniKit/` and PLib into the mod, embeds PLib's translations, PLib's DoNotPublicize entries |
| `OniKit/` | Core helpers (namespace `OniKit`): `Log` (tagged, never `Debug.LogError`), `Patching` (patch or mark broken), `Ticker` (one per-frame callback host), `KeyInput`, `GameBuild`, `SaveBracket` (run code around the save body), `PrefabComponents` (add/keep saved components), `TagListSideScreen`, `QueueBadge`, `PLibBootstrapFix`, `ModVersion` (the build's version, for the load log) |
| `OniKit/Ui/` | The UI kit (namespace `OniKit.Ui`): stage, palette, text and fonts, buttons, switches, segments, sliders, steppers, fields, menus, popovers, sheets, scroll, glyph painter, game art lookup. Rules for using it: `plugin/skills/oni-modding/reference/ui-guidelines.md` |
| `ThirdParty/PLib/` | PLib by Peter Han (MIT), Core, UI and Options; local changes listed in `THIRD-PARTY-NOTICES` |
| `check/` | Builds the kit alone: `dotnet build kit\check\OniKit.Check.csproj -c Release -p:GameManaged=<game Managed folder>` |

## In a mod

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$(OniToolboxDir)\kit\OniGame.props" />
  <Import Project="$(OniToolboxDir)\kit\OniKit.props" />
  <PropertyGroup>
    <AssemblyName>MyMod</AssemblyName>
  </PropertyGroup>
</Project>
```

First thing in the mod's `OnLoad`: `OniKit.Log.Tag = "MyMod";`. Ship `kit/THIRD-PARTY-NOTICES` with the mod (PLib's
MIT notice must travel with it).

`$(OniToolboxDir)` is the mod's toolbox version (`plugin/skills/oni-modding/reference/toolbox-versions.md`). Change the
kit here, check it builds (`check/`), release a new version, then upgrade the mods that want it.
