using Steamworks;

namespace OniPublish.Steam;

/// <summary>What Steam knows of a Workshop item: single file or folder content, visibility, last update, pictures.</summary>
internal static class WorkshopItemCheck
{
    /// <summary>Writes the item's line; false when Steam does not find it.</summary>
    public static bool Describe(PublishedFileId_t id, TextWriter output)
    {
        // The remote-storage details also answer for the owner's private items.
        RemoteStorageGetPublishedFileDetailsResult_t r = SteamSession.Await<RemoteStorageGetPublishedFileDetailsResult_t>(
            SteamRemoteStorage.GetPublishedFileDetails(id, 0), "details");
        if (r.m_eResult == EResult.k_EResultOK)
        {
            output.WriteLine(Line(id, r.m_rgchTitle, r.m_hFile, r.m_pchFileName, r.m_nFileSize, r.m_eVisibility, r.m_rtimeUpdated));
        }
        else
        {
            string? line = QueryDetails(id, (_, d) => Line(id, d.m_rgchTitle, d.m_hFile, d.m_pchFileName, d.m_nFileSize, d.m_eVisibility, d.m_rtimeUpdated), out EResult result);
            if (line is null)
            {
                output.WriteLine($"item {id}: not found ({result})");
                return false;
            }
            output.WriteLine(line);
        }
        IReadOnlyList<uint>? pictures = ImagePreviewIndexes(id);
        output.WriteLine(pictures is null ? "  gallery: not listed by Steam" : $"  gallery: {pictures.Count} pictures above the text");
        return true;
    }

    /// <summary>The indexes of the item's additional image previews (not videos); null when Steam does not answer.</summary>
    public static IReadOnlyList<uint>? ImagePreviewIndexes(PublishedFileId_t id) =>
        QueryDetails(id, (query, _) =>
        {
            List<uint> images = [];
            uint count = SteamUGC.GetQueryUGCNumAdditionalPreviews(query, 0);
            for (uint i = 0; i < count; i++)
            {
                if (SteamUGC.GetQueryUGCAdditionalPreview(query, 0, i, out string _, Constants.k_cchPublishedFileURLMax,
                    out string _, Constants.k_cchFilenameMax, out EItemPreviewType type) && type == EItemPreviewType.k_EItemPreviewType_Image)
                {
                    images.Add(i);
                }
            }
            return (IReadOnlyList<uint>)images;
        }, out EResult _);

    /// <summary>The ISteamUGC details of one item, additional previews included, read by <paramref name="read"/>; null when Steam does not find it.</summary>
    private static T? QueryDetails<T>(PublishedFileId_t id, Func<UGCQueryHandle_t, SteamUGCDetails_t, T> read, out EResult result) where T : class
    {
        UGCQueryHandle_t query = SteamUGC.CreateQueryUGCDetailsRequest([id], 1);
        try
        {
            SteamUGC.SetReturnAdditionalPreviews(query, true);
            SteamUGCQueryCompleted_t done = SteamSession.Await<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query), "query");
            result = done.m_eResult;
            if (done.m_eResult != EResult.k_EResultOK || !SteamUGC.GetQueryUGCResult(query, 0, out SteamUGCDetails_t d) || d.m_eResult != EResult.k_EResultOK)
            {
                return null;
            }
            return read(query, d);
        }
        finally
        {
            SteamUGC.ReleaseQueryUGCRequest(query);
        }
    }

    private static string Line(PublishedFileId_t id, string title, UGCHandle_t file, string fileName, int fileSize,
        ERemoteStoragePublishedFileVisibility visibility, uint updated)
    {
        bool single = file != UGCHandle_t.Invalid && file.m_UGCHandle != 0;
        string content = single ? $"single file {fileName} ({fileSize} B)" : "folder content (no single file)";
        return $"item {id} \"{title}\": {content}, visibility {visibility}, updated {DateTimeOffset.FromUnixTimeSeconds(updated).UtcDateTime:u}";
    }
}
