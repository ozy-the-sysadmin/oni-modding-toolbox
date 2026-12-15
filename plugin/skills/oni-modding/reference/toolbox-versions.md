# The toolbox in a mod: versions

A mod uses one released version of this toolbox (a git tag `v<version>`), never a moving branch. The mod's repository
holds only the version number; the files are a read-only copy of the tag in a cache folder on each machine.

The mod's `Directory.Build.props` names it:

```xml
<OniToolboxVersion>0.6.0</OniToolboxVersion>
<OniToolboxDir Condition="'$(OniToolboxDir)' == ''">$(LOCALAPPDATA)\oni-modding-toolbox\v$(OniToolboxVersion)</OniToolboxDir>
```

Below, **`<toolbox>`** is that folder: `%LOCALAPPDATA%\oni-modding-toolbox\v<version>`.

## Requirements of a machine

Windows with PowerShell 5.1, git with access to the toolbox repository, the .NET 10 SDK, Oxygen Not Included from
Steam (any library), and **Moono**: subscribed on the game's Steam Workshop and started once, so its player is in
`%LOCALAPPDATA%\oni-moono`. Check: `Test-Path "$env:LOCALAPPDATA\oni-moono\versioned\state\source"`. If it is
missing, ask the player to install Moono; do not work around it. The build finds the game through Moono's install
record (`kit/OniGamePaths.props`); the harness runs the game under it.

## Before building or testing a mod

1. Read `OniToolboxVersion` in the mod's `Directory.Build.props`.
2. If `<toolbox>` does not exist, fetch the tag (the player's own git credentials; the repository is private):

   ```powershell
   git clone --quiet --depth 1 --branch v<version> https://github.com/ozy-the-sysadmin/oni-modding-toolbox.git "$env:LOCALAPPDATA\oni-modding-toolbox\v<version>"
   ```

   Use the SSH address (`git@github.com:ozy-the-sysadmin/oni-modding-toolbox.git`) when that is how the machine reaches
   GitHub. Never edit files in `<toolbox>`: it is that version, exactly.
3. Build as usual. Without the folder the build stops first with "toolbox v<version> not found" and this page's name.

## Where things are

| What | Where |
|---|---|
| Build against the game, shared code | `<toolbox>\kit\OniGame.props`, `<toolbox>\kit\OniKit.props`, imported by the mod's `.csproj` through `$(OniToolboxDir)` |
| PLib's notice shipped with the mod | `<toolbox>\kit\THIRD-PARTY-NOTICES` |
| Test harness | the `oniprobe` tool, pinned at the toolbox's version in the mod's `.config/dotnet-tools.json` (`dotnet tool restore` after a clone, then `dotnet oniprobe ...` from the mod repository); reference `<toolbox>\harness\README.md` |
| MCP server | `dotnet tool run oniprobe mcp`, registered in the mod's `.mcp.json` |
| Workshop release (version, tag, upload) | `dotnet run --project <toolbox>/plugin/skills/oni-publishing/publisher -- publish` |
| What is new since the last release | `dotnet run --project <toolbox>/plugin/skills/oni-publishing/publisher -- whats-new` |
| The mod's version from git tags | `<toolbox>\kit\OniModVersion.props` (imported by `OniGame.props`) |

## Upgrading a mod to a newer toolbox

1. See what exists and what changed: `git ls-remote --tags https://github.com/ozy-the-sysadmin/oni-modding-toolbox.git`
   and `CHANGELOG.md` in the newer version.
2. Change `OniToolboxVersion` in `Directory.Build.props`, and the tool to the same version: `dotnet tool update oniprobe --version <version>`
   (it writes `.config/dotnet-tools.json`).
3. Fetch the new version (above), build with 0 warnings, run the mod's tests, commit ("Toolbox v<version>").

## Changing the toolbox itself

1. Work in a clone of the toolbox repository (for example `Documents\oni-modding-toolbox`), never in a cache folder.
2. Try the change in a mod before releasing: set the environment variable `OniToolboxDir` to the clone for that shell
   (MSBuild reads it as the property; the tool is then `dotnet run --project <clone>\tool\OniProbe.Cli -c Release --`). Check the kit alone builds:
   `dotnet build kit\check\OniKit.Check.csproj -c Release`.
3. Release: add the version's lines to `CHANGELOG.md`, set the same `version` in `plugin/.claude-plugin/plugin.json`,
   commit, `git tag v<version>`, `git push origin main v<version>`. The tag's release workflow publishes `oniprobe` at
   that version to NuGet. A published tag never moves; fix forward with a
   new version.
4. Upgrade the mods that want the change (above). A mod that does not upgrade keeps building with its version.
