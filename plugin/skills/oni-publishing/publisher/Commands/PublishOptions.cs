namespace OniPublish.Commands;

/// <param name="Repo">The mod repository.</param>
/// <param name="Visibility">Set the item's visibility; null keeps it (Private for a new item).</param>
/// <param name="UpdateDescription">Send description.bbcode and the title again.</param>
/// <param name="ChangeNote">A line of its own in the notes, with or without notes in changes/.</param>
/// <param name="Bump">major, minor or patch instead of the step the notes call for.</param>
/// <param name="Version">The version itself, x.y.z.</param>
/// <param name="Branch">The branch released from and pushed to.</param>
/// <param name="DryRun">Show the release and build the zip; change nothing.</param>
/// <param name="NewItem">A new item even though item-id.txt names one.</param>
/// <param name="Project">The mod's .csproj; null: the only one under src/.</param>
/// <param name="GameManaged">The game's Managed folder for the mod's build; null: the mod's own choice.</param>
internal sealed record PublishOptions(
    string Repo,
    string? Visibility,
    bool UpdateDescription,
    string? ChangeNote,
    string? Bump,
    string? Version,
    string Branch,
    bool DryRun,
    bool NewItem,
    string? Project,
    string? GameManaged);
