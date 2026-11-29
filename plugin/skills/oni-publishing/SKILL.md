---
name: oni-publishing
description: Publishing an Oxygen Not Included mod to the Steam Workshop - first upload as a Private beta, updates, change notes, visibility (Private, Unlisted, Friends only, Public), the Workshop page text and thumbnail. Use when the player asks to upload, update or release a mod.
---

# Publishing to the Steam Workshop

The script [scripts/publish.ps1](scripts/publish.ps1) builds the mod from its **committed** tree, packages it with the
mod's own deploy step and uploads it **as one zip, the way Klei's uploader does**, through Steam's single-file Workshop
API ([uploader/](uploader), built against the game's own Steamworks.NET). Never upload a folder (SteamCMD
`workshop_build_item`): the game loads it, but the Mod Updater mod, which about half a million players use, then
shows the mod as out of date for good and its force update fails with "No file found to download". Uploading is
outward-facing: run it only when the player asks.

## The mod's Workshop files

In the mod repository, `workshop/` (or `tools/workshop/`):

| File | What |
|---|---|
| `description.bbcode` | The page text in Steam markup (`[h1]`, `[b]`, `[list][*]`, `[url=...]`). At most 8000 characters. |
| `preview.png` | Square thumbnail (512x512 is plenty), our own screenshot, never extracted game art. |
| `item-id.txt` | Written by the first upload. Commit it, or the next upload creates a second item. |

## Running it

The uploader talks to the Steam client on this machine: Steam must be running and signed in as the item's owner. No
password is asked, so it can run from a tool call once the player has asked for the upload:

```powershell
cd <mod repository>
& "$env:LOCALAPPDATA\oni-modding-toolbox\v<version>\plugin\skills\oni-publishing\scripts\publish.ps1"
```

- First upload: creates the item **Private** (only the owner sees and subscribes; good for testing on another
  machine such as a Steam Deck) and writes `item-id.txt`. Commit and push it afterwards.
- Updates: same command. The change note is the last commit's subject unless `-ChangeNote "..."` is given; one note per
  upload, not the git history.
- `-Visibility Unlisted` (anyone with the link), `FriendsOnly`, `Public` (release day). Visibility, title and
  description are otherwise left as they are on the page; `-UpdateDescription` sends `description.bbcode` and the title
  again.
- `-DryRun` builds and writes the zip players would get, uploads nothing: run it first.
- Options: `-Repo`, `-Project` (when `src/` holds several projects), `-GameManaged` (the game's Managed folder, for
  the mod's build), `-NewItem` (a new item even though `item-id.txt` names one: an item first uploaded as a folder
  cannot become a single file).
- To publish only some changes (a fix for testers while other work is unreleased), build from a worktree of the last
  uploaded commit plus those changes and pass it as `-Repo`; never upload work that is not meant to ship yet.

The script refuses a dirty tree, a description over 8000 characters and a DLL containing a local path.

## Before going Public

- `mod_info.yaml`: `minimumSupportedBuild` matches the game build players have (not a test branch build), version bumped.
- Credits for borrowed ideas are on the page; the license line names the code's credit condition.
- Anything the page links to (source repository) is reachable.
