---
name: oni-publishing
description: Publishing an Oxygen Not Included mod to the Steam Workshop - every upload a release with its own version (git tag, CHANGELOG, change notes from changes/), what is new since the last release, first upload as a Private beta, visibility (Private, Unlisted, Friends only, Public), the Workshop page text, thumbnail and gallery pictures. Use when the player asks to upload, update, release or version a mod, or what changed since the last release.
---

# Publishing to the Steam Workshop

Every upload is a **release**: a new version, tagged `v<major>.<minor>.<patch>` in git, with its change notes in
`CHANGELOG.md` and on the Workshop. The program in [publisher/](publisher) does all of it from a clean checkout of
`origin/main`, on Windows and Linux: it builds the mod with its own deploy step and uploads it **as one zip, the way
Klei's uploader does**, through Steam's single-file Workshop API (compiled against the game's own Steamworks.NET).
Never upload a folder (SteamCMD `workshop_build_item`): the game loads it, but the Mod Updater mod, which about half a
million players use, then shows the mod as out of date for good and its force update fails with "No file found to
download". Uploading is outward-facing: run it only when the player asks.

It runs with the .NET 10 SDK, from the toolbox version the mod uses (`<toolbox>` below:
`%LOCALAPPDATA%\oni-modding-toolbox\v<version>` on Windows, `~/.local/share/oni-modding-toolbox/v<version>` on
Linux):

```
dotnet run --project <toolbox>/plugin/skills/oni-publishing/publisher -- <command> [options]
```

The first run builds it against the installed game, found as for mod builds (`kit/OniGamePaths.props`), and copies the
game's native Steam library beside it (`steam_api64.dll` on Windows, `libsteam_api.so` on Linux). A `GameManaged`
environment variable is not used for this build, since a reference copy of the game has no native library; to choose
another install, add `-p:GameManaged=<install>/OxygenNotIncluded_Data/Managed` before the `--`.

| Command | What |
|---|---|
| `whats-new [--ref origin/main] [--since <tag>] [--repo <folder>]` | What is new since the last release. Reads only. |
| `publish [options]` | The release (below). |
| `check <item id>` | Signs into Steam and tells whether an item is a single file or folder content, its visibility, its last update. |
| `zip <mod folder> <zip>` | Only packs an installed mod folder into the zip an upload would send. |

`publish` and `check` sign this machine's Steam into the game for a few seconds: a game the player runs on another
device (a Steam Deck) may be disconnected. Ask them to close it first.

## Versions

- **Nobody types a version.** The build takes it from git tags (the kit's `OniModVersion.props`, toolbox 0.6.0 and
  later): `0.3.0` at the release tag, `0.3.1-dev.7+2d76b2d` seven commits after it, `.dirty` with uncommitted changes.
  It goes into the DLL and the shipped `mod_info.yaml`; the source `mod_info.yaml` has no version line. The mod logs it
  at load (`ModVersion.Current`).
- **Change notes wait in `changes/`**, one file per player-visible change, added in the same commit as the change:
  `<topic>.<kind>.md`, kind `new`, `changed` or `fixed`, one plain line for players (more lines if needed). Separate
  files, so agents pushing in parallel never conflict. Internal work (tests, docs, refactors) adds none.
- **The release picks the version:** a minor step when a note is `new`, a patch step otherwise; `--bump major` (1.0.0
  on release day) or `--version x.y.z` to choose. Pre-release builds stay 0.x.
- **What is new since the last release:** `whats-new` lists the commits on `origin/main` since the last tag, the
  waiting notes, the commits that added none, and the next version (`--ref HEAD` for the local checkout, `--since
  <tag>` to count from an older release). Run it before a release, or when the player asks what changed; a
  player-visible commit without a note gets one first (a commit adding `changes/<topic>.<kind>.md`, pushed).

## The mod's Workshop files

In the mod repository, `workshop/` (or `tools/workshop/`):

| File | What |
|---|---|
| `description.bbcode` | The page text in Steam markup (`[h1]`, `[b]`, `[list][*]`, `[url=...]`). At most 8000 characters. |
| `preview.png` | Square thumbnail (512x512 is plenty), our own screenshot, never extracted game art. |
| `item-id.txt` | Written by the first upload; the release commits it. Without it the next upload creates a second item. |
| `gallery/` | Optional. The pictures above the page's text (Steam's additional previews), sent in file-name order (`01-starmap.png`, `02-dupelife.png`). PNG, JPEG or GIF, each under 1 MB. |

With a `gallery/` folder, every release makes its pictures the page's: the item's image previews are removed and these
added (videos stay), so a rerun never doubles them; an empty folder removes them. Without the folder the page's
pictures stay as they are. `--dry-run` lists the pictures and refuses a file Steam would not take (another format,
1 MB or more); `check <item id>` counts the pictures on the page. They go in a second update right after the zip's:
should it fail, the release stands and the next one sends the gallery.

## Releasing

The upload talks to the Steam client on this machine: Steam must be running and signed in as the item's owner. No
password is asked, so it can run from a tool call once the player has asked for the upload. Run it from a clean
checkout of `origin/main`; a fresh worktree keeps it away from work in progress:

```
git fetch origin
git worktree add --detach <scratch folder> origin/main
dotnet run --project <toolbox>/plugin/skills/oni-publishing/publisher -- publish --repo <scratch folder> --dry-run
dotnet run --project <toolbox>/plugin/skills/oni-publishing/publisher -- publish --repo <scratch folder>
git worktree remove <scratch folder>
```

1. `--dry-run` first: it shows the version, the commits since the last release, the `CHANGELOG.md` entry and the
   Workshop change note, and builds the zip players would get. It changes nothing. Show the notes to the player if
   they were not written with them.
2. The release refuses a dirty tree, a checkout that is not `origin/main` (`--branch` names another), no change notes
   and no `--change-note`, an existing tag, a description over 8000 characters and a DLL containing a local path.
3. It commits "Release v<version>" (the `CHANGELOG.md` entry; the notes deleted), tags it, builds that commit, uploads
   it, then pushes the commit and the tag to `origin/main`, merging first if someone pushed meanwhile. If the build or
   the upload fails, the commit and the tag are taken back and nothing is pushed.

- First upload: creates the item **Private** (only the owner sees and subscribes; good for testing on another
  machine such as a Steam Deck) and commits `item-id.txt`.
- `--change-note "..."` adds a line of its own to the notes (a rebuild for a new game build has no note in `changes/`).
- `--visibility Unlisted` (anyone with the link), `FriendsOnly`, `Public` (release day). Visibility, title and
  description are otherwise left as they are on the page; `--update-description` sends `description.bbcode` and the
  title again.
- Options: `--repo`, `--project` (when `src/` holds several projects), `--game-managed` (the game's Managed folder for
  the mod's build; default: the `GameManaged` environment variable, else the mod's own choice), `--new-item` (a new
  item even though `item-id.txt` names one: an item first uploaded as a folder cannot become a single file).
- To publish only some changes (a fix for testers while other work is unreleased): a branch from the last release tag
  plus those changes (with their notes), pushed, released with `--branch <that branch>`; it gets the next version after
  the highest tag. Merge the branch into main afterwards. Never upload work that is not meant to ship yet.
- A published tag never moves and is never deleted; a bad release is fixed by the next one.

## Before going Public

- `mod_info.yaml`: `minimumSupportedBuild` matches the game build players have (not a test branch build).
- 1.0.0: `--bump major --visibility Public`.
- Credits for borrowed ideas are on the page; the license line names the code's credit condition.
- Anything the page links to (source repository) is reachable.
