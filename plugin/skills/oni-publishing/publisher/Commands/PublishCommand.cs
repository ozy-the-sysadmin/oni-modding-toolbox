using OniPublish.Mod;
using OniPublish.Release;
using OniPublish.Steam;

namespace OniPublish.Commands;

/// <summary>
/// Releases a mod: a new version, tagged in git, built and uploaded to the Steam Workshop as Klei's uploader does.
///
///   1. The tree must be clean and level with origin/&lt;branch&gt;: what is uploaded is what others see.
///   2. The version: the highest release tag plus one minor when a waiting change note is "new", plus one patch
///      otherwise; 0.1.0 for the first release.
///   3. The change notes go into CHANGELOG.md and the Workshop change note and are deleted, in a commit
///      "Release v&lt;version&gt;", tagged v&lt;version&gt;.
///   4. The build of that commit (its version comes from the tag) is uploaded.
///   5. The commit and tag are pushed to origin/&lt;branch&gt;, merging first if someone pushed meanwhile.
/// If the build or the upload fails, the release commit and tag are taken back and nothing is pushed.
/// </summary>
internal static class PublishCommand
{
    private const int CommitsShown = 40;

    public static int Run(PublishOptions options, TextWriter output)
    {
        Git git = new(options.Repo);
        ModRepository mod = ModRepository.Open(options.Repo, options.Project);

        RefuseUnreleasableTree(git, options);

        IReadOnlyList<string> tags = ReleaseTags.HighestFirst(git);
        string? lastTag = tags.Count > 0 ? tags[0] : null;
        IReadOnlyList<ChangeNote> notes = ChangeNote.InWorkingTree(options.Repo);
        if (notes.Count == 0 && string.IsNullOrEmpty(options.ChangeNote))
        {
            RefuseUnlessDryRun(options, "No change notes in changes/ and no --change-note: say what this release brings.");
        }
        string version = options.Version ?? NextVersion.After(lastTag, notes, options.Bump);
        string tag = "v" + version;
        if (tags.Contains(tag))
        {
            throw new PublishException($"{tag} exists already.");
        }
        if (lastTag is not null && Version.Parse(version) <= ReleaseTags.VersionOf(lastTag))
        {
            throw new PublishException($"{tag} is not above the last release, {lastTag}.");
        }
        // Refused before the release commit: a picture Steam would not take stops nothing half done.
        IReadOnlyList<GalleryImage>? gallery = WorkshopGallery.Read(mod.WorkshopFolder);
        string section = ReleaseNotes.ChangelogSection(version, DateTime.Now, notes, options.ChangeNote);
        string workshopNote = ReleaseNotes.WorkshopNote(version, notes, options.ChangeNote);

        IReadOnlyList<string> commits = git.Run("log", "--no-merges", "--format=  %h %s", lastTag is null ? "HEAD" : $"{lastTag}..HEAD");
        output.WriteLine($"Release {tag} (last: {lastTag ?? "none"}); {commits.Count} commits since:");
        foreach (string commit in commits.Take(CommitsShown))
        {
            output.WriteLine(commit);
        }
        if (commits.Count > CommitsShown)
        {
            output.WriteLine($"  ... and {commits.Count - CommitsShown} more");
        }
        output.WriteLine($"\nCHANGELOG.md entry:\n{section}");

        // Release commit and tag first, so the build carries the version from the tag. Taken back if anything fails below.
        if (!options.DryRun)
        {
            CommitRelease(git, tag, section, notes);
        }
        ulong itemId;
        bool isNew;
        try
        {
            string work = ModBuild.WorkFolder(mod.ModName);
            string content = ModBuild.Deploy(mod, work, version, forceVersion: options.DryRun, options.GameManaged);

            ulong? existing = options.NewItem ? null : mod.ItemId();
            isNew = existing is null;
            string? visibility = options.Visibility ?? (isNew ? "Private" : null);
            bool sendPage = isNew || options.UpdateDescription;
            WorkshopUploadRequest request = new(content, mod.PreviewFile, existing,
                sendPage ? mod.Title() : null, sendPage ? mod.Description() : null, visibility, workshopNote, gallery);

            output.WriteLine($"Package: {content} (uploaded as one zip, as Klei's uploader does)");
            output.WriteLine($"Item: {(isNew ? "new" : existing!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))}; visibility: {visibility ?? "unchanged"}");
            output.WriteLine($"Workshop change note:\n{workshopNote}");
            WorkshopGallery.Describe(gallery, output);
            if (options.DryRun)
            {
                string zip = Path.Combine(work, mod.ModName + ".zip");
                ModZip.Write(content, zip);
                output.WriteLine($"zip written: {zip}");
                output.WriteLine($"Dry run: nothing committed, tagged or uploaded; the zip players would get: {zip}");
                return 0;
            }

            using SteamSession steam = SteamSession.Open(output);
            itemId = WorkshopUpload.Publish(request, output);
        }
        catch (Exception e) when (!options.DryRun)
        {
            TakeBackRelease(git, tag);
            if (e is PublishException)
            {
                throw;
            }
            throw new PublishException($"Upload failed: {e.Message}");
        }

        if (isNew)
        {
            File.WriteAllText(mod.ItemIdFile, itemId + Environment.NewLine);
            git.Run("add", "--", mod.ItemIdFile);
            git.Run("commit", "--quiet", "-m", $"Workshop item {itemId}", "-m", $"Created by the upload of {tag}.");
        }
        output.WriteLine($"https://steamcommunity.com/sharedfiles/filedetails/?id={itemId}");

        if (!PushRelease(git, options.Branch, tag))
        {
            Warning.Write($"Uploaded as {tag}, but the push failed. Merge origin/{options.Branch}, then: git push origin HEAD:{options.Branch} {tag}");
            return 0;
        }
        output.WriteLine($"Released {tag}; pushed to origin/{options.Branch} with its tag.");
        return 0;
    }

    /// <summary>A release is a commit others have: a clean tree (a waiting change note counts even untracked), level with the remote.</summary>
    private static void RefuseUnreleasableTree(Git git, PublishOptions options)
    {
        List<string> dirty = [.. git.Run("status", "--porcelain", "--untracked-files=no"),
            .. git.Run("status", "--porcelain", "--untracked-files=all", "--", "changes")];
        dirty.RemoveAll(line => line.Length == 0);
        if (dirty.Count > 0 && !options.DryRun)
        {
            throw new PublishException($"Commit or stash these changes first:\n{string.Join('\n', dirty)}");
        }
        if (dirty.Count > 0)
        {
            Warning.Write("Uncommitted changes: this dry run does not match a commit.");
        }

        git.Run("fetch", "--quiet", "--tags", "origin");
        string head = git.Run("rev-parse", "HEAD")[0];
        ProgramResult remote = git.TryRun("rev-parse", "--verify", "--quiet", $"origin/{options.Branch}");
        string remoteHead = remote.ExitCode == 0 && remote.Output.Count > 0 ? remote.Output[0] : "";
        if (head != remoteHead)
        {
            string remoteShown = remoteHead.Length > 0 ? $" ({remoteHead[..7]})" : "";
            RefuseUnlessDryRun(options, $"HEAD ({head[..7]}) is not origin/{options.Branch}{remoteShown}." +
                $" Release from a checkout of origin/{options.Branch} (merge or push first), or name the branch with --branch.");
        }
    }

    private static void RefuseUnlessDryRun(PublishOptions options, string why)
    {
        if (!options.DryRun)
        {
            throw new PublishException(why);
        }
        Warning.Write(why);
    }

    private static void CommitRelease(Git git, string tag, string section, IReadOnlyList<ChangeNote> notes)
    {
        Changelog.AddSection(git.Repo, section);
        foreach (ChangeNote note in notes)
        {
            git.Run("rm", "--quiet", "--", note.File);
        }
        git.Run("add", "--", Changelog.FileName);
        git.Run("commit", "--quiet", "-m", $"Release {tag}", "-m", section);
        git.Run("tag", "-a", tag, "-m", tag, "-m", section);
    }

    private static void TakeBackRelease(Git git, string tag)
    {
        git.TryRun("tag", "-d", tag);
        git.TryRun("reset", "--quiet", "--keep", "HEAD~1");
        Warning.Write($"Release {tag} taken back: no commit, no tag, change notes restored.");
    }

    /// <summary>Pushes the release and its tag; someone may have pushed meanwhile, so merges and tries again once (the tag stays put).</summary>
    private static bool PushRelease(Git git, string branch, string tag)
    {
        string[] push = ["push", "--quiet", "--atomic", "origin", $"HEAD:refs/heads/{branch}", $"refs/tags/{tag}"];
        if (git.TryRun(push).ExitCode == 0)
        {
            return true;
        }
        git.TryRun("fetch", "--quiet", "origin");
        return git.TryRun("merge", "--quiet", "--no-edit", $"origin/{branch}").ExitCode == 0 && git.TryRun(push).ExitCode == 0;
    }
}
