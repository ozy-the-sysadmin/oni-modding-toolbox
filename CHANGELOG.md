# Changelog

Each released version is a git tag `v<version>`; mods name the version they use (see
`plugin/skills/oni-modding/reference/toolbox-versions.md`).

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
