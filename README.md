# ONI Modding Toolbox

[![CI](https://github.com/ozy-the-sysadmin/oni-modding-toolbox/actions/workflows/ci.yml/badge.svg)](https://github.com/ozy-the-sysadmin/oni-modding-toolbox/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Test your Oxygen Not Included mod inside the real game, automatically.

- **`oniprobe`**: a .NET tool that builds your mod, launches the game in the background in an isolated profile (your
  own saves and mods are never touched), loads a test save and drives the game through a small probe mod: status,
  screenshots, clicks, keys, any game value.
- **C# tests** that play the game like a player: build, spawn, run game time, click, check what the player would see.
- **Acceptance specs** in Gherkin, the language of Cucumber, run in the game after each Klei update: does every option
  of your mod still do what it says? Each scenario is also run with its option off, so a check that passes either way
  is caught. Results as Markdown and JUnit XML.
- **A shared kit** for mods (build against the game, helpers, a UI kit) and an optional **Claude Code plugin**.

Windows and Linux, natively: everything is a .NET 10 program, run from PowerShell or any shell, with no PowerShell,
Git Bash or WSL required. On Linux, whole test sessions have run with the game's Linux version and with its Windows
version under Proton. Base game and Spaced Out, update U60 and later.

## Quick start

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), git and the game from Steam. On Windows, background
runs use **Moono**: subscribe to it on the Oxygen Not Included Steam Workshop and start it once. On Linux, install
`xvfb` to keep test games off your screen; if you play the Windows version through Proton, see
[harness/README.md](harness/README.md#the-windows-version-on-linux-proton).

Install the tool in your mod's repository, pinned to a version like any other dependency:

```sh
dotnet new tool-manifest      # once: creates .config/dotnet-tools.json, commit it
dotnet tool install oniprobe
```

After a clone, `dotnet tool restore` installs it again; run it as `dotnet oniprobe <command>`, or install it globally
(`dotnet tool install -g oniprobe`) to type `oniprobe <command>` as below.

In your mod's repository, add an `oniprobe.json`:

```json
{
  "modId": "MyMod",
  "project": "src/MyMod/MyMod.csproj",
  "testSaves": "MyModTest"
}
```

`modId` is your mod's staticID. The project's build must copy the mod into `$(OniUserDir)/mods/Dev/<modId>` when
built with `-p:Deploy=true` (the kit's `OniGame.props` does it for you). Put a save or two in the game's
`save_files/MyModTest` folder. Then:

```sh
oniprobe start                 # build, deploy into .oniprobe/a/home, launch in the background, load a test save
oniprobe send status           # what the game is doing
oniprobe send "screenshot?maxw=1600"
oniprobe test tests/MyTest.cs  # compile a C# test and run it in the game
oniprobe accept                # run the Gherkin specs in tests/acceptance
oniprobe stop                  # quit, and check your own profile was not touched
```

`oniprobe --help` lists every command and option. Several instances can run side by side (`--instance b`) as memory
allows; each game needs 6 to 7 GB.

## Documentation

| | |
|---|---|
| [harness/README.md](harness/README.md) | The probe and its HTTP commands, `oniprobe.json`, writing C# tests, known traps |
| [harness/ACCEPTANCE.md](harness/ACCEPTANCE.md) | Acceptance specs: writing features and steps, verdicts, control runs, the common steps |
| [kit/README.md](kit/README.md) | The shared mod kit |
| [CHANGELOG.md](CHANGELOG.md) | What each version changed |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Building, testing, sending changes |

## Layout

| Path | What |
|---|---|
| `tool/OniProbe.Cli/` | The `oniprobe` command line and its `mcp` server: wiring only |
| `tool/OniProbe.Harness/` | What the tool does: instances, the memory guard, builds, launching, the probe client, acceptance runs; `Platform/` holds what differs between Windows and Linux |
| `harness/` | What runs inside the game, compiled on your machine against your copy of it: the probe mod (`OniProbe/`), the test kit (`tests/`), the acceptance runner (`acceptance/`), the offline Steam stand-in's generator (`SteamStandIn/`). Shipped inside the tool's package |
| `kit/` | Shared C# compiled into each mod: the build against the game, core helpers, the UI kit, PLib |
| `plugin/` | The Claude Code plugin: skills (game knowledge, testing, publishing, playing, art, Duplicants) and a hook (`hooks/guard.cs`) |
| `plugin/skills/oni-art/tool/` | `oni-art`: image-model sheets from the game's art, cutting the result into parts, previews (SkiaSharp) |
| `plugin/skills/oni-duplicants/tool/` | `oni-duplicants`: hair sheets, PSD mannequins and their read-back, the hair layer split, catalog faces (shares `oni-art`'s sources) |
| `plugin/skills/oni-publishing/publisher/` | The Workshop release: version, `CHANGELOG.md`, tag, zip, upload; built against your copy of the game, so outside the solution |
| `oni-modding-toolbox.slnx` | The solution: `dotnet build` at the root builds the tool, `oni-art` and `oni-duplicants` |

## With an AI coding assistant

`oniprobe mcp` serves the commands as [Model Context Protocol](https://modelcontextprotocol.io) tools, for any
assistant that speaks it. Register it in the mod repository's `.mcp.json`:

```json
{ "mcpServers": { "oniprobe": { "command": "dotnet", "args": ["tool", "run", "oniprobe", "mcp"] } } }
```

For Claude Code, this repository is also a plugin marketplace with one plugin, `oni-modding` (game knowledge,
conventions, testing, Workshop publishing). Enable it for the mod's repository in its `.claude/settings.json`:

```json
{
  "extraKnownMarketplaces": {
    "oni-modding-toolbox": { "source": { "source": "github", "repo": "ozy-the-sysadmin/oni-modding-toolbox" }, "autoUpdate": true }
  },
  "enabledPlugins": { "oni-modding@oni-modding-toolbox": true }
}
```

The plugin's skills run their programs with `dotnet run --project <folder> -- <command>` (see each skill), and its
hook with `dotnet run --file`: the .NET 10 SDK is all they need. Nothing in the toolbox needs an assistant: every
command works from a terminal.

## Never in this repository

The game's own files: its assemblies, decompiled code and art. Each mod produces its reference copies locally in a
git-ignored folder. No personal data or local paths.

## License

[MIT](LICENSE).
