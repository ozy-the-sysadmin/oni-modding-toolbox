using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using Steamworks;

namespace OniWorkshopUpload
{
    /// <summary>
    /// Publishes an Oxygen Not Included mod as Klei's uploader does: the mod's files in one zip at the zip's root, written
    /// to Steam remote storage and published (or an existing item updated) through the single-file API. The game reads
    /// that zip directly, and tools that fetch the item's file (the Mod Updater mod's force update) find it; a SteamCMD
    /// folder upload has no such file. Needs the Steam client running and signed in as the item's owner.
    ///
    ///   check &lt;item id&gt;                       item kind (single file or folder), visibility, last update
    ///   zip &lt;mod folder&gt; &lt;zip&gt;                only build the zip
    ///   publish --folder F --preview P [--id N] [--title T --description-file D] [--visibility V] [--note N]
    /// Without --id a new item is created (visibility Private unless given). Prints "ITEM &lt;id&gt;" on success.
    /// </summary>
    internal static class Program
    {
        private static readonly AppId_t App = new AppId_t(457140);

        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 3 && args[0] == "zip")
                {
                    Zip(args[1], args[2]);
                    Console.WriteLine("zip written: " + args[2]);
                    return 0;
                }
                if (args.Length == 2 && args[0] == "check")
                {
                    return WithSteam(() => Check(new PublishedFileId_t(ulong.Parse(args[1]))));
                }
                if (args.Length >= 1 && args[0] == "publish")
                {
                    Dictionary<string, string> o = Options(args);
                    return WithSteam(() => Publish(o));
                }
                Console.Error.WriteLine("usage: check <id> | zip <folder> <zip> | publish --folder F --preview P [--id N] [--title T --description-file D] [--visibility Private|FriendsOnly|Unlisted|Public] [--note N]");
                return 2;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("ERROR " + e.Message);
                return 1;
            }
        }

        private static Dictionary<string, string> Options(string[] args)
        {
            Dictionary<string, string> o = new Dictionary<string, string>();
            for (int i = 1; i + 1 < args.Length; i += 2)
            {
                if (!args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException("unexpected " + args[i]);
                }
                o[args[i].Substring(2)] = args[i + 1];
            }
            return o;
        }

        /// <summary>The mod folder's files at the zip's root, as Klei's uploader packs them.</summary>
        private static void Zip(string folder, string zip)
        {
            folder = Path.GetFullPath(folder).TrimEnd('\\', '/');
            if (!File.Exists(Path.Combine(folder, "mod.yaml")))
            {
                throw new ArgumentException("no mod.yaml in " + folder);
            }
            if (File.Exists(zip))
            {
                File.Delete(zip);
            }
            using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                {
                    string entry = file.Substring(folder.Length + 1).Replace('\\', '/');
                    archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
                }
            }
        }

        private static int WithSteam(Func<int> action)
        {
            if (!SteamAPI.Init())
            {
                throw new InvalidOperationException("Steam is not running or not signed in (SteamAPI.Init failed).");
            }
            try
            {
                // Remote storage answers NotLoggedOn until the client has finished connecting this app.
                DateTime ready = DateTime.UtcNow.AddSeconds(15);
                while (!SteamUser.BLoggedOn() && DateTime.UtcNow < ready)
                {
                    SteamAPI.RunCallbacks();
                    Thread.Sleep(100);
                }
                for (int i = 0; i < 30; i++)
                {
                    SteamAPI.RunCallbacks();
                    Thread.Sleep(100);
                }
                Console.WriteLine("Steam user " + SteamFriends.GetPersonaName() + " (" + SteamUser.GetSteamID() + "), connected " + SteamUser.BLoggedOn());
                return action();
            }
            finally
            {
                SteamAPI.Shutdown();
            }
        }

        /// <summary>Waits for a Steam call's result, pumping callbacks.</summary>
        private static T Await<T>(SteamAPICall_t call, string what) where T : struct
        {
            if (call == SteamAPICall_t.Invalid)
            {
                throw new InvalidOperationException(what + ": Steam refused the call.");
            }
            T result = default;
            bool done = false, failed = false;
            CallResult<T> handler = CallResult<T>.Create((r, ioFailure) =>
            {
                result = r;
                failed = ioFailure;
                done = true;
            });
            handler.Set(call);
            DateTime limit = DateTime.UtcNow.AddMinutes(10);
            while (!done && DateTime.UtcNow < limit)
            {
                SteamAPI.RunCallbacks();
                Thread.Sleep(50);
            }
            if (!done || failed)
            {
                throw new InvalidOperationException(what + ": no answer from Steam.");
            }
            return result;
        }

        private static int Check(PublishedFileId_t id)
        {
            // The remote-storage details also answer for the owner's private items.
            RemoteStorageGetPublishedFileDetailsResult_t r = Await<RemoteStorageGetPublishedFileDetailsResult_t>(SteamRemoteStorage.GetPublishedFileDetails(id, 0), "details");
            if (r.m_eResult == EResult.k_EResultOK)
            {
                bool hasFile = r.m_hFile != UGCHandle_t.Invalid && r.m_hFile.m_UGCHandle != 0;
                Console.WriteLine("item " + id + " \"" + r.m_rgchTitle + "\": " + (hasFile ? "single file " + r.m_pchFileName + " (" + r.m_nFileSize + " B)" : "folder content (no single file)") +
                    ", visibility " + r.m_eVisibility + ", updated " + DateTimeOffset.FromUnixTimeSeconds(r.m_rtimeUpdated).UtcDateTime.ToString("u"));
                return 0;
            }
            UGCQueryHandle_t query = SteamUGC.CreateQueryUGCDetailsRequest(new[] { id }, 1);
            SteamUGCQueryCompleted_t done = Await<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query), "query");
            try
            {
                if (done.m_eResult != EResult.k_EResultOK || !SteamUGC.GetQueryUGCResult(query, 0, out SteamUGCDetails_t d) || d.m_eResult != EResult.k_EResultOK)
                {
                    Console.WriteLine("item " + id + ": not found (" + done.m_eResult + ")");
                    return 1;
                }
                bool single = d.m_hFile != UGCHandle_t.Invalid && d.m_hFile.m_UGCHandle != 0;
                Console.WriteLine("item " + id + " \"" + d.m_rgchTitle + "\": " + (single ? "single file " + d.m_pchFileName + " (" + d.m_nFileSize + " B)" : "folder content (no single file)") +
                    ", visibility " + d.m_eVisibility + ", updated " + DateTimeOffset.FromUnixTimeSeconds(d.m_rtimeUpdated).UtcDateTime.ToString("u"));
                return 0;
            }
            finally
            {
                SteamUGC.ReleaseQueryUGCRequest(query);
            }
        }

        private static ERemoteStoragePublishedFileVisibility Visibility(string v)
        {
            switch (v)
            {
                case "Public":
                    return ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic;
                case "FriendsOnly":
                    return ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityFriendsOnly;
                case "Unlisted":
                    return ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted;
                case "Private":
                    return ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPrivate;
                default:
                    throw new ArgumentException("visibility must be Private, FriendsOnly, Unlisted or Public");
            }
        }

        /// <summary>
        /// Writes a local file into Steam remote storage under <paramref name="name"/> and shares it, which uploads it:
        /// publishing refers to the uploaded file.
        /// </summary>
        private static void Store(string path, string name)
        {
            byte[] data = File.ReadAllBytes(path);
            // Asynchronous write: the blocking FileWrite refused a file while Steam was still syncing an older copy.
            RemoteStorageFileWriteAsyncComplete_t written = Await<RemoteStorageFileWriteAsyncComplete_t>(
                SteamRemoteStorage.FileWriteAsync(name, data, (uint)data.Length), "write " + name);
            if (written.m_eResult != EResult.k_EResultOK)
            {
                SteamRemoteStorage.GetQuota(out ulong total, out ulong available);
                throw new InvalidOperationException("could not write " + name + " to Steam remote storage: " + written.m_eResult + " (" + data.Length +
                    " B; " + available + " of " + total + " B free)");
            }
            // Right after a write that replaces a file, Steam may still answer FileNotFound for a moment.
            RemoteStorageFileShareResult_t shared = default;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (attempt > 0)
                {
                    for (int i = 0; i < 20; i++)
                    {
                        SteamAPI.RunCallbacks();
                        Thread.Sleep(100);
                    }
                }
                shared = Await<RemoteStorageFileShareResult_t>(SteamRemoteStorage.FileShare(name), "share " + name);
                if (shared.m_eResult != EResult.k_EResultFileNotFound)
                {
                    break;
                }
            }
            if (shared.m_eResult != EResult.k_EResultOK)
            {
                throw new InvalidOperationException("could not upload " + name + ": " + shared.m_eResult + " (Steam Cloud for the account " +
                    SteamRemoteStorage.IsCloudEnabledForAccount() + ", for Oxygen Not Included " + SteamRemoteStorage.IsCloudEnabledForApp() + ")");
            }
            Console.WriteLine("uploaded " + name + " (" + data.Length + " B)");
        }

        /// <summary>Deletes this mod's files left in Steam remote storage by earlier uploads.</summary>
        private static void Cleanup(string modId)
        {
            List<string> ours = new List<string>();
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
                Console.WriteLine("removed old upload file " + file);
            }
        }

        private static int Publish(Dictionary<string, string> o)
        {
            string folder = o["folder"];
            string modId = Path.GetFileName(Path.GetFullPath(folder).TrimEnd('\\', '/'));
            string zip = Path.Combine(Path.GetTempPath(), modId + "-workshop.zip");
            Zip(folder, zip);
            // A fresh name per upload: replacing a file Steam is still syncing fails (FileNotFound on share). Earlier
            // uploads' files (ours only) are deleted first; the published item keeps its own copy.
            Cleanup(modId);
            string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            string fileName = modId + "_" + stamp + ".zip", previewName = modId + "_" + stamp + "_preview.png";
            Store(zip, fileName);
            Store(o["preview"], previewName);
            File.Delete(zip);
            o.TryGetValue("note", out string note);
            string title = o.TryGetValue("title", out string t) ? t : null;
            string description = o.TryGetValue("description-file", out string df) ? File.ReadAllText(df) : null;

            if (!o.TryGetValue("id", out string idText) || idText == "0")
            {
                if (title == null || description == null)
                {
                    throw new ArgumentException("a new item needs --title and --description-file");
                }
                ERemoteStoragePublishedFileVisibility visibility = Visibility(o.TryGetValue("visibility", out string v) ? v : "Private");
                RemoteStoragePublishFileResult_t created = Await<RemoteStoragePublishFileResult_t>(SteamRemoteStorage.PublishWorkshopFile(fileName, previewName, App,
                    title, description, visibility, new List<string>(), EWorkshopFileType.k_EWorkshopFileTypeCommunity), "publish");
                if (created.m_eResult != EResult.k_EResultOK)
                {
                    throw new InvalidOperationException("publish failed: " + created.m_eResult);
                }
                Legal(created.m_bUserNeedsToAcceptWorkshopLegalAgreement);
                Console.WriteLine("ITEM " + created.m_nPublishedFileId);
                return 0;
            }

            PublishedFileId_t id = new PublishedFileId_t(ulong.Parse(idText));
            PublishedFileUpdateHandle_t update = SteamRemoteStorage.CreatePublishedFileUpdateRequest(id);
            SteamRemoteStorage.UpdatePublishedFileFile(update, fileName);
            SteamRemoteStorage.UpdatePublishedFilePreviewFile(update, previewName);
            if (title != null)
            {
                SteamRemoteStorage.UpdatePublishedFileTitle(update, title);
            }
            if (description != null)
            {
                SteamRemoteStorage.UpdatePublishedFileDescription(update, description);
            }
            if (o.TryGetValue("visibility", out string vis))
            {
                SteamRemoteStorage.UpdatePublishedFileVisibility(update, Visibility(vis));
            }
            if (!string.IsNullOrEmpty(note))
            {
                SteamRemoteStorage.UpdatePublishedFileSetChangeDescription(update, note);
            }
            RemoteStorageUpdatePublishedFileResult_t updated = Await<RemoteStorageUpdatePublishedFileResult_t>(SteamRemoteStorage.CommitPublishedFileUpdate(update), "update");
            if (updated.m_eResult != EResult.k_EResultOK)
            {
                throw new InvalidOperationException("update failed: " + updated.m_eResult);
            }
            Legal(updated.m_bUserNeedsToAcceptWorkshopLegalAgreement);
            Console.WriteLine("ITEM " + updated.m_nPublishedFileId);
            return 0;
        }

        private static void Legal(bool needed)
        {
            if (needed)
            {
                Console.WriteLine("Steam: accept the Workshop legal agreement on the item's page, or the item stays hidden.");
            }
        }
    }
}
