using System.CommandLine;
using System.Text;
using OniPublish;
using OniPublish.Commands;
using OniPublish.Release;
using OniPublish.Steam;
using Steamworks;

Console.OutputEncoding = Encoding.UTF8;
TextWriter output = Console.Out;

Option<string?> repo = new("--repo") { Description = "The mod repository (default: the one holding the current folder)" };

string RepoOf(ParseResult r) =>
    r.GetValue(repo) is string given ? Path.GetFullPath(given) : Git.TopLevel(Environment.CurrentDirectory);

// A refusal or failure is one message and exit code 1, not a stack trace.
int Guard(Func<int> body)
{
    try
    {
        return body();
    }
    catch (PublishException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

RootCommand root = new("Releases an Oxygen Not Included mod to the Steam Workshop: versions from git tags, change notes, CHANGELOG.md, one zip uploaded as Klei's uploader does.");

// ---------------------------------------------------------------- whats-new
Option<string> reference = new("--ref") { Description = "The branch or commit to report on", DefaultValueFactory = _ => "origin/main" };
Option<string?> since = new("--since") { Description = "The release to count from (default: the last one)" };
Command whatsNew = new("whats-new", "What is new since the last release: commits, waiting change notes, commits without one, the next version. Reads only; fetches origin first")
{
    reference, since, repo,
};
whatsNew.SetAction(r => Guard(() => WhatsNewCommand.Run(RepoOf(r), r.GetValue(reference)!, r.GetValue(since), output)));
root.Subcommands.Add(whatsNew);

// ---------------------------------------------------------------- publish
Option<bool> dryRun = new("--dry-run") { Description = "Show the version, commits and notes, and build the zip players would get; change nothing" };
Option<string?> visibility = new("--visibility") { Description = "Private, FriendsOnly, Unlisted or Public (default: unchanged; Private for a new item)" };
visibility.AcceptOnlyFromAmong(WorkshopVisibility.Names);
Option<bool> updateDescription = new("--update-description") { Description = "Send description.bbcode and the title again" };
Option<string?> changeNote = new("--change-note") { Description = "A line of its own in the release notes" };
Option<string?> bump = new("--bump") { Description = "major, minor or patch (default: minor when a note is new, patch otherwise)" };
bump.AcceptOnlyFromAmong(NextVersion.Bumps);
Option<string?> version = new("--version") { Description = "The version itself, x.y.z" };
version.Validators.Add(v =>
{
    if (v.GetValueOrDefault<string?>() is string given && !System.Text.RegularExpressions.Regex.IsMatch(given, @"^\d+\.\d+\.\d+$"))
    {
        v.AddError("--version must be x.y.z, e.g. 1.0.0.");
    }
});
Option<string> branch = new("--branch") { Description = "The branch to release from and push to", DefaultValueFactory = _ => "main" };
Option<bool> newItem = new("--new-item") { Description = "A new Workshop item even though item-id.txt names one" };
Option<string?> project = new("--project") { Description = "The mod's .csproj (default: the only one under src/)" };
Option<string?> gameManaged = new("--game-managed")
{
    Description = "The game's Managed folder for the mod's build (default: the GameManaged environment variable, else the mod's own choice)",
    DefaultValueFactory = _ => Environment.GetEnvironmentVariable("GameManaged"),
};
Command publish = new("publish", "Release: next version, change notes into CHANGELOG.md, commit and tag, build, upload as one zip, push")
{
    dryRun, visibility, updateDescription, changeNote, bump, version, branch, newItem, repo, project, gameManaged,
};
publish.SetAction(r => Guard(() => PublishCommand.Run(
    new PublishOptions(
        Repo: RepoOf(r),
        Visibility: r.GetValue(visibility),
        UpdateDescription: r.GetValue(updateDescription),
        ChangeNote: r.GetValue(changeNote),
        Bump: r.GetValue(bump),
        Version: r.GetValue(version),
        Branch: r.GetValue(branch)!,
        DryRun: r.GetValue(dryRun),
        NewItem: r.GetValue(newItem),
        Project: r.GetValue(project) is string p ? Path.GetFullPath(p) : null,
        GameManaged: r.GetValue(gameManaged)),
    output)));
root.Subcommands.Add(publish);

// ---------------------------------------------------------------- check
Argument<ulong> itemId = new("item-id") { Description = "The Workshop item's id" };
Command check = new("check", "Signs into Steam and tells what it knows of an item: single file or folder content, visibility, last update") { itemId };
check.SetAction(r => Guard(() =>
{
    using SteamSession steam = SteamSession.Open(output);
    return WorkshopItemCheck.Describe(new PublishedFileId_t(r.GetValue(itemId)), output) ? 0 : 1;
}));
root.Subcommands.Add(check);

// ---------------------------------------------------------------- zip
Argument<string> modFolder = new("mod-folder") { Description = "The installed mod's folder (mod.yaml at its root)" };
Argument<string> zipFile = new("zip") { Description = "The zip to write" };
Command zip = new("zip", "Only packs a mod folder into the zip an upload would send") { modFolder, zipFile };
zip.SetAction(r => Guard(() =>
{
    ModZip.Write(r.GetValue(modFolder)!, r.GetValue(zipFile)!);
    output.WriteLine($"zip written: {r.GetValue(zipFile)}");
    return 0;
}));
root.Subcommands.Add(zip);

return root.Parse(args).Invoke();
