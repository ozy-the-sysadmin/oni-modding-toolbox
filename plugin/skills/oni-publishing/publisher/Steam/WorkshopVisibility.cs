using Steamworks;

namespace OniPublish.Steam;

/// <summary>Who sees a Workshop item: Private (its owner), FriendsOnly, Unlisted (anyone with the link) or Public.</summary>
internal static class WorkshopVisibility
{
    public static readonly string[] Names = ["Private", "FriendsOnly", "Unlisted", "Public"];

    public static ERemoteStoragePublishedFileVisibility Parse(string name) => name switch
    {
        "Public" => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic,
        "FriendsOnly" => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityFriendsOnly,
        "Unlisted" => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted,
        "Private" => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPrivate,
        _ => throw new PublishException("visibility must be Private, FriendsOnly, Unlisted or Public"),
    };
}
