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
| `plugin/hooks/` | Guards: no `Debug.LogError` in mod code; deploying into the real game profile asks first |
| `kit/` | Shared C# compiled into each mod (build against the game, core helpers, UI kit and style, PLib) |
| `harness/` | The in-game test harness: probe mod, driver script (instances, memory guard), test kit |
| `mcp/` | The `oniprobe` MCP server over the harness (C#, .NET 10) |

## Using it in a mod repository

Add the toolbox as a git submodule, so the shared code is pinned with the mod and builds anywhere:

    git submodule add https://github.com/ozy-the-sysadmin/oni-modding-toolbox toolbox

and enable the plugin for that repository only, in its `.claude/settings.json`:

```json
{
  "extraKnownMarketplaces": {
    "oni-modding-toolbox": { "source": { "source": "github", "repo": "ozy-the-sysadmin/oni-modding-toolbox" }, "autoUpdate": true }
  },
  "enabledPlugins": { "oni-modding@oni-modding-toolbox": true }
}
```

then, once per clone, in Claude Code: `/plugin install oni-modding@oni-modding-toolbox --scope project`. The plugin is
cloned onto the machine with your own git credentials; nothing is uploaded anywhere.

The MCP server runs from the submodule (an installed plugin carries only `plugin/`), registered in the mod
repository's `.mcp.json`:

```json
{ "mcpServers": { "oniprobe": { "command": "toolbox\\mcp\\oniprobe-mcp.cmd" } } }
```

The harness reads the mod's `oniprobe.json` (see `harness/README.md`); the kit is imported from the mod's `.csproj`
(see `kit/README.md`).

## Never in this repository

The game's own files: its assemblies and decompiled source stay in each mod's git-ignored `_refs/` folder, produced
locally (see `plugin/skills/oni-modding/reference/decompiling.md`). No personal data or local paths.

## License

MIT with an attribution condition; see `LICENSE`.
