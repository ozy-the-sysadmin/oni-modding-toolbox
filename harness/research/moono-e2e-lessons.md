# What Moono's end-to-end testing teaches us

Notes for the design of our acceptance runner (`../ACCEPTANCE.md`). Source: the oni-moono repository's
documentation, spec files, list files, commit messages and, with the owner's later permission, a look at how its
runner behaves. Moono's code is "All rights reserved": everything here is ideas and behaviour in our own words, nothing
to copy. Each item says what they do, why, and what we should do: **adopt**, **adapt** or **skip**.

Their situation differs from ours: they test their own engine against Klei's original player, with thousands of
third-party mods, on Linux under virtual displays. Our question is narrower: does each of the ~95 options of one mod
still work on a new game build, under Moono on Windows, in the background. Their "original player" is the reference
that tells a broken spec from a real failure; we have no second player, so we need another reference (see Ideas 1).

Read: `tests/e2e/README.md`, `docs/research/mod-play-testing.md`, `docs/GAME-UPDATES.md`, `docs/RUNQ.md`,
`docs/DEVELOPMENT.md` (Testing, Game tests in CI), `docs/MOD_COMPATIBILITY.md` (header), `tools/E2eDriver/README.md`,
`tests/e2e/known-findings.yaml`, `release.txt`, `periodic.txt`, a sample of specs (`game-update-smoke`,
`load-mod-differences`, `quit-to-desktop`, `plib-options-copies`, `issue-130-modded-save`, the Sweep By Type mod spec),
commit messages of `tests/e2e`, the runner and the driver, and briefly the runner's log-signature and save-wait logic.

## 1. Ideas

**A reference run proves the spec before it judges anything.** Every spec runs first in Klei's own player; a spec
that fails there is a broken spec or a mod broken upstream, never a verdict on Moono. This stops "the test was wrong"
from being reported as "the product is broken", and catches specs that encode a bug as the expectation. *Adapt:* our
reference is the same scenario with the feature's option off. A behaviour scenario should state what changes, so its
key expectation must hold with the option on and must not hold with it off. Running the off case (a Scenario Outline
row, or an automatic control run) proves the scenario actually observes the feature and is not passing vacuously.
Cheap, since both run in the same launch when the option is live-toggleable.

**Reflection may prepare a test, never perform the thing under test.** A mod was marked "played" because its features
were called by reflection while its screens were broken (their issue #6). Since then reflective calls are only allowed
in a spec's setup block and the runner rejects them in the steps. *Adopt:* in Gherkin terms, `Given` steps may spawn,
teleport, grant research or set fields; `When` steps must be player input (clicks, keys, tools, UI). The runner should
enforce it by step kind, not leave it to review.

**Outcomes and invariants, not trajectories.** Checks are "N construction sites exist", "only sandstone was marked",
"debris mass is at least 95 % of what was dug", never "the Duplicant walked this path". Random content (names, cards)
is asserted by relation ("the label names the trait that was clicked"), not by value. *Adopt:* this is what makes a
spec survive a game update.

**Time passes only in explicit run steps.** The save loads paused; UI evidence is taken before the first run, or right
after an expectation pins the state. That removes most timing noise from UI checks. *Adopt:* our probe loads paused
already; make "the game is paused unless a step runs it" a runner rule.

**Log signatures with a baseline.** An error or exception line, with numbers, hex, source locations and the run's own
folder masked, plus its first stack frame past runtime internals, is a signature. A run fails on a signature that the
baseline lacks; the baseline is the same save without mods, run once per sweep. In CI each game build also has a
signature budget: an error not in the budget fails. *Adopt,* it is already in our draft. Add: per-build budget file,
and masking of run-home paths (they found that a mod logging a path inside its profile made every run look "new").

**Silence is not zero.** A verification run must report each check it was meant to make; a check that reports nothing
fails like a wrong answer. *Adopt:* if a scenario's feature did not activate (feature broken, conflict, option not
applied), the run must fail, not pass with nothing checked. Our probe's `features` reply gives this for free.

**The runner's own failures are not verdicts.** In the load sweep, a run the runner cannot get through (a button off
screen, a dialog it cannot close) stops the sweep instead of counting against the mods; a crash screen over the dialog
counts as the game failing. *Adopt:* three outcomes per item: pass, fail, blocked (harness or engine problem), plus
flaky. Our draft's step 1 ("Moono cannot run this build") is one case of blocked; generalise it.

**Two passes, and flaky is a recorded state.** A mod is "played" after one passing reference run and two passing runs
of theirs. In the sweep, when both halves of a failing batch pass, the batch runs once more: a failure that does not
come back is recorded as flaky; one that does is an interaction of the set. *Adapt:* we run by hand occasionally, so
one pass is enough, but a failure gets one rerun and the report says "flaky" when the rerun passes. Rerun in a fresh lab
(or fresh launch for load-time features), not on the state the failure left.

**Bisection names the culprit.** A failing batch of mods is split, first by the assemblies the errors name, else in
halves, until each failing mod is named. *Adapt:* our "all options on" load can bisect over options the same way when
it fails, so the report names the feature rather than "something in the all-on load".

**Known findings: reviewed, narrow, linked, temporary.** A difference understood to be the engine's is listed with an
id, a description, a link and a narrow match (component, members, path, specs). It turns a failure into a warning that
cites the id; anything else in the same evidence still fails. A finding is removed with its fix. *Adopt:* a
`known-issues` file for things like "feature X logs warning Y on build Z, accepted, link". Narrow matching, a link and
review are what keep it from hiding new problems.

**One committed result record per spec.** Each spec's record holds verdict, why, mods and their DLL hashes, game build,
commit, note, date and a summary of each run. One file per spec so parallel work never conflicts; a table is
regenerated from the records, never merged by hand. A result older than the mod's update reads "re-check pending".
*Adapt:* one record per feature/scenario with game build, mod version, verdict, note; "stale" when the game build or
mod version differs from the record's. Commit it, so the history answers "which build last passed this".

**Fixtures by manifest, not in git.** Saves are listed in a manifest with hash, size, game mode, DLCs, build saved on,
mods it needs, which specs use it, and a description by kind (no colony or player names: some came from other
players). Files come from a cache or private release by hash; a fixture with another hash is moved aside, not
silently used. A small ladder (landing, early base, mid base, late) covers most needs; anything more a spec sets up in
setup rather than demanding a new save. *Adopt* the manifest (our test saves live in the owner's folder; record their
hash and build so a run says which saves it used). *Adopt* "set up in Given rather than add fixtures".

**Fixtures are made by specs.** The early-base save is the output of a spec that plays a new game, digs and builds;
blessing copies the spec's save into the fixtures. So a fixture can be rebuilt on a new build. *Adapt:* worth it for
one base-game and one Spaced Out save, so our saves are reproducible and not tied to an old build.

**A mod card in every spec header.** What the feature does, how a player reaches it, what changes. *Already ours;*
in Gherkin it becomes the Feature description.

**Short release list, long periodic list.** A core list (~40 minutes on two lanes) gates releases; everything else is
"periodic". Each line carries its last measured time; longest first so lanes even out. A game-update list is three
items. *Adopt:* a `game-update` list run first, then the full run; measured times in the list.

**Game-update workflow as a checklist.** Identify the build (changelist, Unity version: a Unity change is a far bigger
job, stop), freeze a copy, add it to a decompiled history, list changed members between builds, grep their own hooks
for every changed type, check removed members that mods use, then retarget and run the smoke list. Re-signed or
rebuilt-identical binaries count as unchanged. *Adopt the shape:* our patch-target check should go one step further than
"target still exists": list game members whose body changed between builds and flag features that patch them
(transpilers and prefixes that skip the original are most at risk).

**Smoke specs name no build.** The game-update smoke plays whatever game is configured, so it is never edited on an
update. *Adopt.*

**Calibrate thresholds on vanilla first.** Before any mod spec, measure the noise floor of screenshots on vanilla
screens and set thresholds at about twice it. *Skip mostly:* we decided screenshots are never compared; keep this in
mind only if we ever compare pictures.

**Shared machine, one broker.** All game launches go through a queue daemon that owns lanes, memory, CPU and the
Windows slot; it never starts a Windows game while the owner is in ONI, and stops jobs that idle or overrun. *Adapt
lightly:* our memory guard covers most of it. Worth adding: refuse or wait while the owner's own game runs (identified
by a game process with no harness run home).

## 2. Features

**Rich waits.** Wait for an element to exist, be gone, active, interactable, on/off, have a text, or be *stable* (its
screen rect unchanged for N consecutive frames, which means a tween has ended). Wait on game state in wall-clock time,
polled, so it works while paused (for an autosave that the game starts on its own). `run` takes an `until` condition
that stops early. A key can be pressed "until" a screen appears (at most a few times). Each wait has a frame or second
budget and reports the last state it saw on timeout. *Adopt all;* in Gherkin as `Then within 60 s ...`, `When I wait
until the X panel is stable`.

**Occlusion check before every UI click.** The element is found, then the topmost raycast hit at its centre must be the
element or a child; otherwise the step fails with "occluded by PATH" and nothing is clicked. This tells "covered by
another panel" apart from "button does nothing". *Adopt:* our `ui/click` sends EventSystem events straight to the
element, so it can click things a player could not. Add the hit check (and keep a "force" escape hatch).

**Expectations with memory and relations.** A value can be saved (`before`) and later compared with arithmetic
(`>= before + 0.95 * dug`); operators, contains/equals, exists/missing, lists of conditions. Aggregate reads count or
sum a member over all objects of a type with filters, in one frame, and sum a value over a rectangle of cells.
*Adopt:* most feature checks are "count of X with property Y" or "mass in area before/after".

**Duplicate keys rejected; offline validation.** The loader refuses a spec mapping that repeats a key (YAML would keep
only the last) and a `--check` mode parses specs and the known-findings file without a game. *Adopt:* a dry-run that
checks every step matches a definition and every option name exists in the registry, before launching anything.

**Method call counting.** The driver can start counting calls of any game method (by adding a counting patch at run
time) and the spec relates the counts. *Adopt, high value for us:* after a game update, count calls of each feature's
patch targets during its scenario. "Target exists" is necessary; "the patch ran while the feature was exercised" is the
real check.

**Build menu settled.** Before any screenshot or UI dump, wait until the build menu shows what the game would compute
now; the game updates it round-robin over many frames, so buttons show stale states for dozens of frames. *Adopt* as a
wait step for features that touch the build menu (ours do: search, Deck build wheel).

**Pointer parking.** Before a screenshot the pointer goes to a corner, unless the spec asks to keep it (hover cards and
building cards react to the pointer leaving). *Adopt* for our `shot` step.

**Seeding.** A step seeds Unity's and the game's random generators (and later self-seeded game generators) before a
random screen opens. *Adapt:* useful for immigrant screens and for our duplicant customiser; still assert relations.

**Expect the process to exit.** A click can be marked as quitting, and a step waits for the game to exit by itself
with a given code; afterwards only file checks may follow. *Adopt* for save-and-quit and "loads without the mod"
checks.

**File and profile reads.** Expectations read files in the run's profile (`exists`, folder entry count). A stand-in
for the system's URL opener records every link a mod opens to a file instead of a browser. *Adopt both:* on Windows a
mod opening a URL in a test would open the owner's browser; the run home should catch it.

**Structural UI dump as evidence.** A subtree dumped with rect, active, interactable, text and other public state,
diffed with tolerances and masks. *Skip* as an oracle (no second player), *keep* as failure evidence in the report:
cheaper and more readable than a screenshot.

**Image helpers.** Shots cropped to an element, masks by path or rectangle, "specks" that ignore thin differences, a
blank-image check (one colour over 90 %, or too few colours), "same as an earlier shot in this run". *Adapt:* the blank
check is worth having for our `shot` step (a black or empty frame is a real failure even without comparisons).

**Hold for authoring.** `--hold` keeps the game running after the steps, `--hold-on-fail` after a failing step, so the
author can inspect with the probe. Paths come from real finds, never guesses. *Adopt.*

**Per-run output with unique ids.** Each invocation has a run id; every run writes a log, one result line per step,
the run's record, and its evidence into its own folder; a "latest" pointer. *Adopt;* it fits `.oniprobe/acceptance/`.

**Status that explains waits.** One command shows, per lane, who holds it (alive or dead), what it runs now or what it
waits for, its processes, and leftovers a dead runner left that the next one would clean; waits are announced when they
start, when they change and every ten minutes; a maximum wait fails the run with its reason. *Adopt* for `instances`
and the accept runner: say what it waits for (memory guard, the owner's game).

**Hang watchdog with diagnostics.** Progress is the log growing or any reply from the probe; none for 5 minutes means
hung. Before killing, managed stacks, thread states and the log tail are saved into the run folder, and the failure
message names the main thread's state. *Adopt:* our long acceptance run must not sit forever on a stuck game.

**Grouping specs into warm launches.** Specs that agree on what a launch fixes (mods, options at load, language,
DLC) run in one game, loading each save over the last; a load takes seconds instead of a full start. Five specs went
from 1206 s to 253 s. *Adopt:* already in our draft (group by launch). Their numbers confirm it is the biggest
speed-up.

**Options written before launch.** Options are merged into the mod's config file before launch, in every folder of the
mod that holds a DLL (the game may load an archived version) and in the shared config location. *Adapt:* our options
for restart-required features are written before launch; make sure we write where the game actually loads the mod
from.

**No screenshots in CI, verdicts only.** The public CI uploads no game files, saves, shots or logs; it prints verdicts
and short report lines. *Adopt in spirit:* our committed results carry no game art or personal paths.

## 3. Pitfalls

**The mod-differences dialog after every load.** Any save made with other mods opens it. With a long list its OK button
falls below the screen and the dialog does not scroll; Escape closes it as OK does. A translated dialog must be found
too. After closing, they check that the pause menu is not open and that the dialog gave its pause back: after a load
the game holds two pauses (the game's and the runner's), so one resume does not run the game. A shot or check while the
dialog is open fails at once naming it. (README "The load's MOD DIFFERENCES dialog"; commits "Escape closes a load
dialog whose OK button is off screen", "a translated mod differences dialog is dismissed too", "check the load's MOD
DIFFERENCES dialog closes cleanly".) *Us:* `start` closes it; the runner must do the same after every in-run load and
verify the pause count.

**A headless player cannot be clicked from outside.** When fixtures started opening the dialog, CI's headless player
had no window for real input, so the click never arrived and runs timed out. Fixed with synthetic input inside the
game. (Commit "a headless player's load dialog closed through synthetic input".) *Us:* our virtual input is already
in-process; keep everything there.

**Loading while the game runs never finishes.** Both players tear the colony down every frame and never load; a
player loads from the pause menu, so pause first. (E2eDriver README, game.load; commit "the soak loads paused".) *Us:*
already in our traps; the runner must enforce it.

**Loading right after a save crashed the game.** After a save the game captures the colony preview; a load issued in
that frame read freed simulation memory and crashed U59, in Klei's player too. The save step now waits for the preview
PNG to be complete (or the "skipped" log line) and for the save file itself to be whole. (Commit "a save step waits for
the colony preview before the next step".) *Us:* a save step waits for the save and its preview to be complete, by
content, before any next step.

**Quitting before the autosave starts.** The autosave waits for its indicator animation; the faster player reached
Save and Quit before it began, so the file never appeared. Fixed by waiting in wall time for the file. (Commit
"overlap-manual waits for the autosave before Save and Quit".) *Us:* the faster engine exposes ordering assumptions; wait
for the effect, not for a delay.

**The run step did not resume the paused game.** The first run after a load stalled because the load had paused the
game. (Commit "e2e.py waits for screenshots, resumes a paused game in run".) *Us:* `run` must unwind pauses and re-pause
afterwards.

**The screenshot reply came before the file.** The tool answered with the path before writing it; shots were dropped
silently. The folder was shared by all lanes, so names now carry the lane. (Same commit.) *Us:* wait for a file newer
than the request whose size has settled; per-instance names.

**The build menu is stale for dozens of frames.** The game updates inventory one tag a frame and ten buttons a frame;
picking a building just unlocked by setup opened the wrong tool, depending on frame rate. (README "The build menu
catches up over frames".) *Us:* relevant to every feature touching the build menu or search.

**Pointer position changes what is shown.** A building's card collapses when the pointer leaves the build menu;
whether a shot caught it depended on frame timing (2 of 3 runs). (Commit "five product cards are shot with the pointer
on their button".)

**Wait on the moving part, not the screen root.** A click landed on the wrong thing in one player because the root
was stable while a child still tweened. (README, "Things that went wrong in the pilot".)

**Some actions need the game to have run since the load.** A mod placed nothing before the game had run a moment; a
short run before UI steps is allowed. (Same section.) *Us:* matches our trap about reachability staying stale while
paused.

**Fixed frame budgets break under load.** A new-game scenario timed for worldgen on a quiet machine (~300 frames) still
showed the worldgen screen at 1800 frames beside other players. Steps now wait on state with generous budgets ("real
time is cheap"). (Commit "newgame waits ample frames for worldgen".) Conversely, raising a wait from 300 to 900 frames
did not fix a nightly failure: the wait was not the cause. (Commit "build-menu-search waits the default 300 frames
again".) *Us:* never fix a flaky step by lengthening its wait; find the condition.

**Frame-rate dependent behaviour.** At 6 fps a screen's spring animation overshot and rested in different places run
to run; the spec now waits until it settles and checks movement relative to that start. (Commit "research-pan checks
hold for the original's uneven frames".) *Us:* background Moono runs slowly (our vsync note); check relative changes.

**Simulation drift.** After 180 game seconds Duplicants, water and particles differ; the smoke threshold went from 2 %
to 3 %. (Commit "game-update smoke shot threshold to 3%".) *Us:* nothing positional after a run is exact; assert counts
and ranges.

**A bad seed looks like a broken feature.** A worldgen spec failed on one seed because the cluster had no room for its
POIs; a second seed tells a bad seed from a real failure. (Commit "Infinity star tries seed 1".) *Us:* the New colony
tool's tests should fix a known-good seed and try a second before failing.

**Plain error lines escape signatures.** `Debug.LogError` writes a plain line, so signatures saw only exceptions and
`[ERROR]` lines, and a verify run reported no errors over thousands. They now have the player list logged errors
separately. (Commit "count errors logged as plain lines among the log signatures".) *Us:* check what our counters miss;
Klei's logs go to stdout, Unity's callback to Player.log.

**Signatures differ by runtime wording and paths.** Message quotes, trailing periods, inlined frames and generic
parameter lists made the same error look new; a mod logging a path with the run id made every run "new". (Commits
"log signatures read the same from Mono's log and ours", "a log signature masks the run's own folder", "a trace on its
message's line gives the signature's frame".) *Us:* mask paths, numbers and patch-wrapper suffixes in frames (Harmony
names replacement methods with a numbered suffix that changes).

**Coordinates break on updates; paths survive.** A scenario's click at fixed pixels, moved for U60's taller dialog,
selected a conveyor loader on a reload that had no dialog. Scenarios now click by element path and text; world clicks
stay pixels with a comment. Klei's live news tiles change daily and must be masked. (Commit "U60 dogfood scenarios,
news tiles masked, saveload's stray click"; DEVELOPMENT "Scenario input".) *Us:* our draft already uses paths and text.

**Leftover dialogs steal input.** Crash alerts and a password prompt from other tools held the keyboard and made a test
fail. (Commit "occlusion's focus failures were leftover dialogs".)

**Kill only what you own.** A test copy of their daemon killed the real daemon's running games because it matched by
folder name; now a leftover is killed only when its own records hold that job. Every process is tagged with its
runner's id and start time; a watcher cleans up if the runner dies; agents never kill by name. (Commit "kill the
leftover games of this daemon's own ended jobs only"; README "Nothing outlives its run".) *Us:* the owner plays the
same executable; act on games only by their run home.

**Quit first, kill later.** Killing a player in the middle of a GPU wait was once followed by a kernel lockup. Every
teardown sends a quit request, waits about 10 s, then kills. (Commit "teardowns quit players first, then kill what is
left".) *Us:* our `stop` quits cleanly; the runner's teardown and watchdog should do the same.

**Memory is not the only limit.** With more than four players the GPU ran out of hardware queues and new players
failed to create a context. A per-player memory estimate by save size (6 GB small, 11 mid, 15 late) and a player cap.
(README "Memory".) *Us:* cap instance count too; budget by save size.

**Small races in the tooling.** A lock record read while its holder rewrote it came back empty (retry the read); run
ids with 24 random bits collided once in 800 runs. (Commits "a reader without the lane lock looks again at a torn
record", "run ids take 32 random bits".)

**Test runs must not phone home.** The game's Data Collection option is off in every test profile, since a test run
once sent Klei an error report. (README top-level keys, `data_collection`.) *Us:* set it off in the run home.

**A player's dialog grows with its text.** The mod-differences dialog is taller on U60 than U59; a long batch needed a
taller screen (1280x1024). (Commit "the load sweep gets past a batch's mod dialog".) *Us:* our run home's resolution is
large; keep it so.

**Game-update traps.** A Unity version change invalidates far more than code; binaries re-signed or rebuilt with the
same code look changed by hash; removed game members break mods silently until loaded (U60 removed two that 14 mods
used). (GAME-UPDATES §1, §3, §4.) *Us:* the patch-target check covers removed members; add "changed body".

**Configuration written in more than one place.** A mod may read its options beside its DLL or in a shared config
folder, and the game may load an archived version of the mod. (README, options.) *Us:* write options where the loaded
copy reads them, and check from the game (our `get`) that they took.

## Top 10 for us

1. **Control run with the option off**: a behaviour scenario's key expectation must fail with the feature off, which
   proves the scenario observes the feature (our stand-in for their "original player first").
2. **Reflection only in `Given`**: `When` steps are player input; the runner enforces it.
3. **Verdicts pass / fail / blocked / flaky**: harness or engine trouble never counts against a feature; one rerun in a
   fresh lab marks flaky.
4. **Patch-hit counting**: count calls of each feature's patch targets during its scenario; with a changed-member diff
   between game builds, this is the real game-update check.
5. **Log signatures, normalised, against a no-mod baseline and a per-build budget**, with plain error lines included,
   paths masked, and "a check that reports nothing fails".
6. **Waits on conditions, never on time**: stable-for-N-frames, gone, state in wall time while paused, `until` on
   runs, generous budgets; lengthening a wait is not a fix.
7. **Save and load hygiene in the runner**: pause before loading, wait for the save and its preview to be complete,
   close the mod-differences dialog (Escape when OK is off screen) and check the pause count.
8. **Occlusion check on UI clicks**: the top raycast hit must be the element or a child, so we never click what a
   player cannot.
9. **One committed result record per scenario** with game build, mod version, verdict, note and known-issue ids; stale
   when the build changes; a narrow, linked, temporary known-issues file.
10. **Teardown and watchdog**: quit then kill, only our own processes (by run home), a hang watchdog that saves stacks
    and log tail, and a status that says what the run waits for.
