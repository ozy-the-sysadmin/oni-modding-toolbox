---
name: oni-publishing
description: Publishing an Oxygen Not Included mod to the Steam Workshop - first upload as a Private beta, updates, change notes, visibility (Private, Unlisted, Friends only, Public), the Workshop page text and thumbnail. Use when the player asks to upload, update or release a mod.
---

# Publishing to the Steam Workshop

The script [scripts/publish.ps1](scripts/publish.ps1) builds the mod from its **committed** tree, packages it with the
mod's own deploy step and uploads it with SteamCMD (fetched from Valve on first use into
`%LOCALAPPDATA%\oni-modding-toolbox\steamcmd`). Uploading is outward-facing: run it only when the player asks.

## The mod's Workshop files

In the mod repository, `workshop/` (or `tools/workshop/`):

| File | What |
|---|---|
| `description.bbcode` | The page text in Steam markup (`[h1]`, `[b]`, `[list][*]`, `[url=...]`). At most 8000 characters. No straight double quotes needed: they are turned into typographic ones, because SteamCMD reads its item file without escapes. |
| `preview.png` | Square thumbnail (512x512 is plenty), our own screenshot, never extracted game art. |
| `item-id.txt` | Written by the first upload. Commit it, or the next upload creates a second item. |

## Running it

SteamCMD asks for the Steam password and Steam Guard confirmation itself, so the **player runs it in their own
terminal**, not through a tool call. Give them the command:

```powershell
cd <mod repository>
& "$env:LOCALAPPDATA\oni-modding-toolbox\v<version>\plugin\skills\oni-publishing\scripts\publish.ps1" -SteamUser <account>
```

- First upload: creates the item **Private** (only the owner sees and subscribes; good for testing on another
  machine such as a Steam Deck) and writes `item-id.txt`. Commit and push it afterwards.
- Updates: same command. The change note is the last commit's subject unless `-ChangeNote "..."` is given; one note per
  upload, not the git history.
- `-Visibility Unlisted` (anyone with the link), `FriendsOnly`, `Public` (release day). Visibility, title and
  description are otherwise left as they are on the page; `-UpdateDescription` sends `description.bbcode` and the title
  again.
- `-DryRun` builds and writes the upload file without uploading: run it yourself before handing the command over.
- Options: `-Repo`, `-Project` (when `src/` holds several projects), `-GameManaged` (the game's Managed folder).

The script refuses a dirty tree, a description over 8000 characters and a DLL containing a local path.

## Before going Public

- `mod_info.yaml`: `minimumSupportedBuild` matches the game build players have (not a test branch build), version bumped.
- Credits for borrowed ideas are on the page; the license line names the code's credit condition.
- Anything the page links to (source repository) is reachable.
