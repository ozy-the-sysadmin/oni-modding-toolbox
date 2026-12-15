# Contributing

Thanks for helping. Issues and pull requests are welcome, small ones especially.

## Setting up

- The .NET 10 SDK, git, and Oxygen Not Included from Steam (Windows or Linux).
- `dotnet build -c Release` at the root builds the `oniprobe` tool (warnings are errors). CI builds it on Windows and
  Linux for every pull request, packs it, installs the package and runs it.
- Run your build from source with `dotnet run --project tool/OniProbe.Cli -c Release -- <command>`, from a mod
  repository.
- The parts that run inside the game (`harness/OniProbe`, `harness/acceptance`, `harness/tests`, `kit/`) compile
  against your own copy of the game: `start` from a mod repository that has an `oniprobe.json` (`harness/README.md`)
  compiles them, then run the test or spec that covers your change.

## Rules of the house

- Never commit the game's files: its assemblies, decompiled code or art. Decompiled code may be read to understand the
  game, not copied.
- No personal data or local paths in anything committed.
- Keep a change to one topic. Say in the pull request how you checked it, in the game when it touches the harness or
  the kit.
- Users notice the change? Add a line under the next version in `CHANGELOG.md`.
- Code style: the analyzers the build enforces. Clear names over comments; a comment says why, never what the code
  says or how it got there.
- Tests play the game: a C# test or an acceptance spec run through `oniprobe`, not unit tests of helpers.

## Releases

A maintainer tags `v<version>`; the release workflow builds, packs and publishes the `oniprobe` tool to NuGet and
attaches it to the GitHub release.
