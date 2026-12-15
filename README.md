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

Windows and Linux (Linux support is new and not yet tested on a real machine: reports welcome). Base game and Spaced
Out, update U60 and later.

## Quick start

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), git and the game from Steam. On Windows, background
runs use **Moono**: subscribe to it on the Oxygen Not Included Steam Workshop and start it once. On Linux, install
`xvfb` to keep test games off your screen.

```sh
dotnet tool install -g oniprobe
```

Until the first NuGet release, from a clone of this repository: `dotnet run --project tool/OniProbe.Cli -- <command>`.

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
| `tool/` | The `oniprobe` tool (C#, .NET 10): its library, the command line, the MCP server, unit tests |
| `harness/` | What runs inside the game, compiled on your machine against your copy of it: the probe mod, the test kit, the acceptance runner |
| `kit/` | Shared C# compiled into each mod: the build against the game, core helpers, the UI kit, PLib |
| `plugin/` | The Claude Code plugin: skills (game knowledge, testing, publishing, playing, art), hooks |
| `tools/art/` | New art with an image model: game export, reference sheets, cutting, animated preview |

## With an AI coding assistant

`oniprobe mcp` serves the commands as [Model Context Protocol](https://modelcontextprotocol.io) tools, for any
assistant that speaks it. Register it in the mod repository's `.mcp.json`:

```json
{ "mcpServers": { "oniprobe": { "command": "oniprobe", "args": ["mcp"] } } }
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

Nothing in the toolbox needs an assistant: every command works from a terminal.

## Never in this repository

The game's own files: its assemblies, decompiled code and art. Each mod produces its reference copies locally in a
git-ignored folder. No personal data or local paths.

## License

[MIT](LICENSE).
