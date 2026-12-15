# Contributing

Thanks for helping. Issues and pull requests are welcome, small ones especially.

## Setting up

- The .NET 10 SDK, git, and Oxygen Not Included from Steam (Windows or Linux).
- `dotnet test tool -c Release` builds and tests everything that runs without the game: the `oniprobe` tool, its
  library and the MCP server. CI runs the same on Windows and Linux for every pull request.
- The parts that run inside the game (`harness/OniProbe`, `harness/acceptance`, `harness/tests`, `kit/`) compile
  against your own copy of the game: run `dotnet run --project tool/OniProbe.Cli -- start` from a mod repository that
  has an `oniprobe.json` (`harness/README.md`), then the test or spec that covers your change.

## Rules of the house

- Never commit the game's files: its assemblies, decompiled code or art. Decompiled code may be read to understand the
  game, not copied.
- No personal data or local paths in anything committed.
- Keep a change to one topic. Say in the pull request how you checked it, in the game when it touches the harness or
  the kit.
- Users notice the change? Add a line under the next version in `CHANGELOG.md`.
- Code style: the analyzers and `.editorconfig` settings the build enforces (warnings are errors in `tool/`).

## Releases

A maintainer tags `v<version>`; the release workflow tests, packs and publishes the `oniprobe` tool to NuGet and
attaches it to the GitHub release.
