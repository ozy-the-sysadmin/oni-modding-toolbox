using Steamworks;

namespace OniPublish.Steam;

/// <summary>What Steam knows of a Workshop item: single file or folder content, visibility, last update.</summary>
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
            return true;
        }
        UGCQueryHandle_t query = SteamUGC.CreateQueryUGCDetailsRequest([id], 1);
        try
        {
            SteamUGCQueryCompleted_t done = SteamSession.Await<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query), "query");
            if (done.m_eResult != EResult.k_EResultOK || !SteamUGC.GetQueryUGCResult(query, 0, out SteamUGCDetails_t d) || d.m_eResult != EResult.k_EResultOK)
            {
                output.WriteLine($"item {id}: not found ({done.m_eResult})");
                return false;
            }
            output.WriteLine(Line(id, d.m_rgchTitle, d.m_hFile, d.m_pchFileName, d.m_nFileSize, d.m_eVisibility, d.m_rtimeUpdated));
            return true;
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
