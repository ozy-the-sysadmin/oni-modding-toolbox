using System.Globalization;
using Steamworks;

namespace OniPublish.Steam;

/// <param name="ModFolder">The mod's files as installed (mod.yaml at its root); its folder name names the upload files.</param>
/// <param name="PreviewFile">The thumbnail.</param>
/// <param name="ItemId">The item to update; null creates one.</param>
/// <param name="Title">The page title: required for a new item, otherwise left as on the page when null.</param>
/// <param name="Description">The page text: required for a new item, otherwise left as on the page when null.</param>
/// <param name="Visibility">One of <see cref="WorkshopVisibility.Names"/>; null keeps an item's, Private for a new one.</param>
/// <param name="ChangeNote">The update's change note (an update only).</param>
/// <param name="Gallery">The pictures that replace the page's (<see cref="WorkshopGallery"/>); null leaves them as they are.</param>
internal sealed record WorkshopUploadRequest(
    string ModFolder, string PreviewFile, ulong? ItemId, string? Title, string? Description, string? Visibility, string ChangeNote,
    IReadOnlyList<GalleryImage>? Gallery);

/// <summary>
/// Publishes a mod as Klei's uploader does: the mod's files in one zip, written to Steam remote storage and published
/// (or an existing item updated) through the single-file API. The game reads that zip directly, and tools that fetch
/// the item's file (the Mod Updater mod's force update) find it; a SteamCMD folder upload has no such file.
/// </summary>
internal static class WorkshopUpload
{
    /// <summary>Uploads within an open <see cref="SteamSession"/>; returns the item's id.</summary>
    public static ulong Publish(WorkshopUploadRequest request, TextWriter output)
    {
        string modId = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.ModFolder)));
        string zip = Path.Combine(Path.GetTempPath(), modId + "-workshop.zip");
        ModZip.Write(request.ModFolder, zip);
        // A fresh name per upload: replacing a file Steam is still syncing fails (FileNotFound on share). Earlier
        // uploads' files (ours only) are deleted first; the published item keeps its own copy.
        RemoveOldUploadFiles(modId, output);
        string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        string fileName = $"{modId}_{stamp}.zip", previewName = $"{modId}_{stamp}_preview.png";
        Store(zip, fileName, output);
        Store(request.PreviewFile, previewName, output);
        File.Delete(zip);

        ulong id = request.ItemId is ulong existing
            ? Update(new PublishedFileId_t(existing), fileName, previewName, request, output)
            : Create(fileName, previewName, request, output);
        if (request.Gallery is not null)
        {
            // The release is uploaded by now: a gallery that fails does not take it back.
            try
            {
                WorkshopGallery.Replace(new PublishedFileId_t(id), request.Gallery, request.ItemId is null, output);
            }
            catch (PublishException e)
            {
                Warning.Write($"The release is uploaded, but not its gallery ({e.Message}). The next release sends it again.");
            }
        }
        output.WriteLine($"ITEM {id}");
        return id;
    }

    private static ulong Create(string fileName, string previewName, WorkshopUploadRequest request, TextWriter output)
    {
        if (request.Title is null || request.Description is null)
        {
            throw new PublishException("a new item needs a title and a description");
        }
        RemoteStoragePublishFileResult_t created = SteamSession.Await<RemoteStoragePublishFileResult_t>(SteamRemoteStorage.PublishWorkshopFile(
            fileName, previewName, SteamSession.OxygenNotIncluded, request.Title, request.Description,
            WorkshopVisibility.Parse(request.Visibility ?? "Private"), [], EWorkshopFileType.k_EWorkshopFileTypeCommunity), "publish");
        if (created.m_eResult != EResult.k_EResultOK)
        {
            throw new PublishException($"publish failed: {created.m_eResult}");
        }
        TellAboutLegalAgreement(created.m_bUserNeedsToAcceptWorkshopLegalAgreement, output);
        return created.m_nPublishedFileId.m_PublishedFileId;
    }

    private static ulong Update(PublishedFileId_t id, string fileName, string previewName, WorkshopUploadRequest request, TextWriter output)
    {
        PublishedFileUpdateHandle_t update = SteamRemoteStorage.CreatePublishedFileUpdateRequest(id);
        SteamRemoteStorage.UpdatePublishedFileFile(update, fileName);
        SteamRemoteStorage.UpdatePublishedFilePreviewFile(update, previewName);
        if (request.Title is not null)
        {
            SteamRemoteStorage.UpdatePublishedFileTitle(update, request.Title);
        }
        if (request.Description is not null)
        {
            SteamRemoteStorage.UpdatePublishedFileDescription(update, request.Description);
        }
        if (request.Visibility is not null)
        {
            SteamRemoteStorage.UpdatePublishedFileVisibility(update, WorkshopVisibility.Parse(request.Visibility));
        }
        if (request.ChangeNote.Length > 0)
        {
            SteamRemoteStorage.UpdatePublishedFileSetChangeDescription(update, request.ChangeNote);
        }
        RemoteStorageUpdatePublishedFileResult_t updated = SteamSession.Await<RemoteStorageUpdatePublishedFileResult_t>(
            SteamRemoteStorage.CommitPublishedFileUpdate(update), "update");
        if (updated.m_eResult != EResult.k_EResultOK)
        {
            throw new PublishException($"update failed: {updated.m_eResult}");
        }
        TellAboutLegalAgreement(updated.m_bUserNeedsToAcceptWorkshopLegalAgreement, output);
        return updated.m_nPublishedFileId.m_PublishedFileId;
    }

    /// <summary>Writes a local file into Steam remote storage and shares it, which uploads it: publishing refers to the uploaded file.</summary>
    private static void Store(string path, string name, TextWriter output)
    {
        byte[] data = File.ReadAllBytes(path);
        // Asynchronous write: the blocking FileWrite refused a file while Steam was still syncing an older copy.
        RemoteStorageFileWriteAsyncComplete_t written = SteamSession.Await<RemoteStorageFileWriteAsyncComplete_t>(
            SteamRemoteStorage.FileWriteAsync(name, data, (uint)data.Length), "write " + name);
        if (written.m_eResult != EResult.k_EResultOK)
        {
            SteamRemoteStorage.GetQuota(out ulong total, out ulong available);
            throw new PublishException($"could not write {name} to Steam remote storage: {written.m_eResult} ({data.Length} B; {available} of {total} B free)");
        }
        // Right after a write that replaces a file, Steam may still answer FileNotFound for a moment.
        RemoteStorageFileShareResult_t shared = default;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            if (attempt > 0)
            {
                SteamSession.Pump(20, 100);
            }
            shared = SteamSession.Await<RemoteStorageFileShareResult_t>(SteamRemoteStorage.FileShare(name), "share " + name);
            if (shared.m_eResult != EResult.k_EResultFileNotFound)
            {
                break;
            }
        }
        if (shared.m_eResult != EResult.k_EResultOK)
        {
            throw new PublishException($"could not upload {name}: {shared.m_eResult} (Steam Cloud for the account " +
                $"{SteamRemoteStorage.IsCloudEnabledForAccount()}, for Oxygen Not Included {SteamRemoteStorage.IsCloudEnabledForApp()})");
        }
        output.WriteLine($"uploaded {name} ({data.Length} B)");
    }

    /// <summary>Deletes this mod's files left in Steam remote storage by earlier uploads.</summary>
    private static void RemoveOldUploadFiles(string modId, TextWriter output)
    {
        List<string> ours = [];
        int count = SteamRemoteStorage.GetFileCount();
        for (int i = 0; i < count; i++)
        {
            string file = SteamRemoteStorage.GetFileNameAndSize(i, out int _);
            if (file.StartsWith(modId, StringComparison.OrdinalIgnoreCase) || file.StartsWith("mod_publish_", StringComparison.OrdinalIgnoreCase))
            {
                ours.Add(file);
            }
        }
        foreach (string file in ours)
        {
            SteamRemoteStorage.FileDelete(file);
            output.WriteLine($"removed old upload file {file}");
        }
    }

    private static void TellAboutLegalAgreement(bool needed, TextWriter output)
    {
        if (needed)
        {
            output.WriteLine("Steam: accept the Workshop legal agreement on the item's page, or the item stays hidden.");
        }
    }
}
