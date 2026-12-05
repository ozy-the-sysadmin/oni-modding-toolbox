# ONI Modding Toolbox

Tools for modding Oxygen Not Included with Claude Code: one Claude Code plugin (skills, hooks, an MCP server that drives
the game) and the code our mods share. Private; for Oxygen Not Included modding only.

## Layout

| Path | What |
|---|---|
| `.claude-plugin/marketplace.json` | Makes this repository a Claude Code plugin marketplace with one plugin, `oni-modding` |
| `plugin/skills/oni-modding/` | Game knowledge (`reference/`), conventions, adding a feature, UI rules, new mod, decompiling a new game build |
| `plugin/skills/oni-testing/` | In-game tests under Moono, several game instances, the oniprobe MCP tools |
| `plugin/skills/oni-publishing/` | Steam Workshop uploads (`scripts/publish.ps1`) |
| `plugin/skills/oni-playing/` | How an advanced player plays: who plays, a colony phase by phase, actions and their frequency, piloting the game through the harness, auditing controller (Steam Deck) UI |
| `plugin/skills/oni-art/` | New art with Gemini's image model: reference sheets, prompts, cutting, animated preview (tools in `tools/art/`) |
| `plugin/hooks/` | Guards: no `Debug.LogError` in mod code; deploying into the real game profile asks first |
| `kit/` | Shared C# compiled into each mod (build against the game, core helpers, UI kit and style, PLib) |
| `harness/` | The in-game test harness: probe mod, driver script (instances, memory guard), test kit |
| `mcp/` | The `oniprobe` MCP server over the harness (C#, .NET 10) |
| `tools/art/` | New art with an image model: game export (harness test), sheets of the posed character or of empty boxes, cutting, animated preview |

## Requirements

- Windows, PowerShell 5.1 (built in), git with access to this private repository, the .NET 10 SDK.
- Oxygen Not Included from Steam, installed in any Steam library.
- **Moono**, subscribed on the Oxygen Not Included Steam Workshop and started once (its launcher installs the player
  under `%LOCALAPPDATA%\oni-moono`). The harness runs the game under it, and the build finds the game through it:
  Moono's install record names the Steam library that holds the game, wherever that is (`kit/OniGamePaths.props`).
  Without Moono, set `GameManaged` to the game's `OxygenNotIncluded_Data\Managed` folder for builds; tests need Moono.

Nothing else is configured per machine: the game's user folder is Windows' Documents folder, wherever it is redirected.

## Using it in a mod repository

A mod uses one released version (a tag `v<version>`), named in its `Directory.Build.props`; each machine keeps a
read-only copy of that tag in `%LOCALAPPDATA%\oni-modding-toolbox\v<version>`. The steps (fetching, where the kit,
harness and MCP server are, upgrading, releasing a new version) are in
`plugin/skills/oni-modding/reference/toolbox-versions.md`; what each version changed: `CHANGELOG.md`.

Enable the plugin for the mod's repository only, in its `.claude/settings.json`:

```json
{
  "extraKnownMarketplaces": {
    "oni-modding-toolbox": { "source": { "source": "github", "repo": "ozy-the-sysadmin/oni-modding-toolbox" }, "autoUpdate": true }
  },
  "enabledPlugins": { "oni-modding@oni-modding-toolbox": true }
}
```

The `github` source clones over HTTPS; on a machine that reaches GitHub over SSH only, use
`"source": { "source": "git", "url": "git@github.com:ozy-the-sysadmin/oni-modding-toolbox.git" }` instead.

Then, once per machine, in a local terminal in the mod's repository (`/plugin` does not work over Remote Control):

    claude plugin marketplace add git@github.com:ozy-the-sysadmin/oni-modding-toolbox.git
    claude plugin install oni-modding@oni-modding-toolbox --scope project

(or the HTTPS address / `ozy-the-sysadmin/oni-modding-toolbox`). New sessions in that repository load the skills and
hooks. The plugin is cloned onto the machine with your own git credentials; nothing is uploaded anywhere.

The MCP server runs from the mod's toolbox version (an installed plugin carries only `plugin/`), registered in the
mod repository's `.mcp.json`:

```json
{ "mcpServers": { "oniprobe": { "command": "${LOCALAPPDATA}\\oni-modding-toolbox\\v0.5.1\\mcp\\oniprobe-mcp.cmd" } } }
```

The harness reads the mod's `oniprobe.json` (see `harness/README.md`); the kit is imported from the mod's `.csproj`
(see `kit/README.md`).

## Never in this repository

The game's own files: its assemblies and decompiled source stay in each mod's git-ignored `_refs/` folder, produced
locally (see `plugin/skills/oni-modding/reference/decompiling.md`). No personal data or local paths.

## License

MIT with an attribution condition; see `LICENSE`.
