# Changelog

Each released version is a git tag `v<version>`; mods name the version they use (see
`plugin/skills/oni-modding/reference/toolbox-versions.md`).

## 0.2.1 (2026-11-29)

- The harness's memory guard asks for 8 GB free before a start (was 10): a game measured 6.2-6.9 GB, so about 1.5 GB
  stays free, enough for a simple test; below that Windows pages. `-MinFreeGB` / `ONIPROBE_MIN_FREE_GB` still override.

## 0.2.0 (2026-11-29)

- Works wherever the game is installed: `kit/OniGamePaths.props` finds the game's Managed folder through Moono's
  install record (the Steam library it came from), then Steam's registry entry, then the default Steam folder; an
  explicit `GameManaged` still wins. Used by the kit and the harness.
- The game's user folder is Windows' Documents folder wherever it is redirected (OneDrive), in builds and in the harness.
- Moono is a stated requirement (README, `toolbox-versions.md`); the harness says how to get it when it is missing.

Upgrading from 0.1.0: a mod that set its own default `GameManaged` (the Steam folder under Program Files) should drop
that default and keep only its `_refs` copy, so the lookup above applies.

## 0.1.0 (2026-11-29)

First release.

- Plugin `oni-modding`: skills `oni-modding` (game knowledge, conventions, UI rules, new mod, toolbox versions),
  `oni-testing`, `oni-publishing`; hooks refusing `Debug.LogError` in mod code and asking before a deploy into the real
  game profile.
- `kit/`: `OniGame.props` (build against the game), `OniKit.props` (OniKit core helpers, OniKit.Ui, PLib 4.26).
- `harness/`: OniProbe, `oniprobe.ps1` (instances, ports from 8771, memory guard, `ONIPROBE_TEST_SAVES`), test kit
  (namespace `OniTests`).
- `mcp/`: the `oniprobe` MCP server (instances, start, stop, send, test, log, screenshot).
- `plugin/skills/oni-publishing/scripts/publish.ps1`: Workshop uploads through SteamCMD.
