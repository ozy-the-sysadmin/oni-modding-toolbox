// The Steam Workshop of a test game: items the player is subscribed to and the announcements Steam makes about them,
// through the offline Steam stand-in (harness/SteamStandIn, its OniProbeSteam_ exports). Steam's answers reach the
// game's mod list only at the main menu: the game's SteamUGCService does nothing while a colony is loaded.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using KMod;
using Steamworks;
using UnityEngine;
using Directory = System.IO.Directory;

namespace OniTests.Acceptance
{
    /// <summary>The stand-in's Workshop: items with their state and install folder, and callbacks to the game.</summary>
    public static class Workshop
    {
        public const uint Subscribed = 1, Installed = 4;
        public const int SubscribedCallback = 1321, UnsubscribedCallback = 1322, UpdatedCallback = 1330;
        // Kept by the process, not by this assembly (loaded again for every scenario): ids already handed out.
        private const string NextIdKey = "OniTests.Acceptance.Workshop.nextId";

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint VersionFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetItemFn(ulong id, uint state, byte[] folder, uint timestamp);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CallbackFn(int callback, ulong id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int PendingFn();

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32", CharSet = CharSet.Ansi, BestFitMapping = false)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("libdl.so.2")]
        private static extern IntPtr dlopen(string file, int mode);
        [DllImport("libdl.so.2")]
        private static extern IntPtr dlsym(IntPtr handle, string name);

        private static IntPtr library;

        /// <summary>The game's Steam library, already loaded; never loads one (that could be the real Steam's).</summary>
        private static IntPtr Library()
        {
            if (library != IntPtr.Zero) return library;
            if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
            {
                library = GetModuleHandleW("steam_api64.dll");
            }
            else
            {
                // RTLD_NOW | RTLD_NOLOAD: the handle of the copy the game loaded, found by its path.
                string path = File.ReadAllLines("/proc/self/maps").Select(l => l.IndexOf('/') >= 0 ? l.Substring(l.IndexOf('/')) : "")
                    .FirstOrDefault(p => p.EndsWith("/libsteam_api.so", StringComparison.Ordinal));
                if (path != null) library = dlopen(path, 2 | 4);
            }
            return library;
        }

        private static T Export<T>(string name) where T : class
        {
            IntPtr lib = Library();
            IntPtr fn = lib == IntPtr.Zero ? IntPtr.Zero
                : Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor ? GetProcAddress(lib, name) : dlsym(lib, name);
            if (fn == IntPtr.Zero)
                throw new StepFailed("this game does not run on the toolbox's Steam stand-in (no " + name + "): a game started with --real-steam has no test Workshop");
            return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
        }

        /// <summary>The stand-in answers for the Workshop.</summary>
        public static bool Available
        {
            get
            {
                try { return Export<VersionFn>("OniProbeSteam_Version")() >= 1; }
                catch (StepFailed) { return false; }
            }
        }

        /// <summary>Declares an item (state: <see cref="Subscribed"/> | <see cref="Installed"/>), or forgets it (state 0).</summary>
        public static void SetItem(ulong id, uint state, string folder)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes((folder ?? "") + "\0");
            Export<SetItemFn>("OniProbeSteam_SetItem")(id, state, utf8, (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }

        /// <summary>Queues a callback about an item for the game (<see cref="SubscribedCallback"/>, ...).</summary>
        public static void Callback(int callback, ulong id)
        {
            if (Export<CallbackFn>("OniProbeSteam_Callback")(callback, id) == 0) throw new StepFailed("the Steam stand-in's callback queue is full");
        }

        /// <summary>A Workshop id no other item of this game has.</summary>
        public static ulong NewId()
        {
            ulong next = AppDomain.CurrentDomain.GetData(NextIdKey) is ulong n ? n : 990000000UL;
            AppDomain.CurrentDomain.SetData(NextIdKey, next + 1);
            return next;
        }

        /// <summary>Every callback taken and every Steam answer worked into the game's mod list.</summary>
        public static bool Settled()
        {
            SteamUGCService s = SteamUGCService.Instance;
            return Export<PendingFn>("OniProbeSteam_Pending")() == 0 && (s == null || (s.details_query == UGCQueryHandle_t.Invalid
                && s.downloads.Count == 0 && s.queries.Count == 0 && s.proxies.Count == 0 && s.publishes.Count == 0 && s.removals.Count == 0));
        }

        /// <summary>Waits until <see cref="Settled"/>, then until the main menu's mod dialogs are closed, as a player would.</summary>
        public static IEnumerator Settle(string what)
        {
            yield return Kit.Frames(2);
            yield return Wait.Until(Settled, 60f, what);
            yield return Kit.Frames(5);
            OniProbe.Ui.CloseDialogs();
            yield return Kit.Frames(2);
        }

        /// <summary>Writes a mod's mod.yaml and mod_info.yaml: a mod with nothing in it, for every DLC and game build.</summary>
        public static void WriteMod(string folder, string title)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "mod.yaml"), "title: \"" + title + "\"\ndescription: \"A Workshop mod of an acceptance test.\"\n");
            File.WriteAllText(Path.Combine(folder, "mod_info.yaml"), "minimumSupportedBuild: 0\nAPIVersion: 2\n");
        }

        /// <summary>Where the stand-in keeps a subscribed item's files, as Steam keeps them in its own library.</summary>
        public static string DownloadFolder(ulong id) => Path.Combine(Path.Combine(Util.RootFolder(), "workshop-stand-in"), id.ToString());

        /// <summary>The game's mod list entry for a Workshop item, or null.</summary>
        public static Mod Entry(ulong id) =>
            Global.Instance.modManager.mods.FirstOrDefault(m => m.label.distribution_platform == Label.DistributionPlatform.Steam && m.label.id == id.ToString());

        /// <summary>Forgets an item everywhere a scenario may have left it: the stand-in, the game's Steam service and mod list, its folders.</summary>
        public static void Forget(ulong id)
        {
            SetItem(id, 0, null);
            SteamUGCService s = SteamUGCService.Instance;
            var file = new PublishedFileId_t(id);
            if (s != null)
            {
                s.mods.RemoveAll(m => m.fileId == file);
                s.downloads.Remove(file);
                s.queries.Remove(file);
                s.proxies.Remove(file);
                s.removals.Remove(file);
            }
            Manager manager = Global.Instance.modManager;
            if (manager.mods.RemoveAll(m => m.label.distribution_platform == Label.DistributionPlatform.Steam && m.label.id == id.ToString()) > 0) manager.Save();
            foreach (string dir in new[] { DownloadFolder(id), Path.Combine(Path.Combine(Manager.GetDirectory(), "Steam"), id.ToString()) })
            {
                try
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        /// <summary>The titles the game's Mods screen shows, read from the screen opened as its main menu button does.</summary>
        public static IEnumerator ModsScreenTitles(List<string> titles)
        {
            Expect.That(MainMenu.Instance != null, "not at the main menu: the Mods screen is opened from there");
            ModsScreen screen = Util.KInstantiateUI<ModsScreen>(ScreenPrefabs.Instance.modsMenu.gameObject, MainMenu.Instance.transform.parent.gameObject);
            try
            {
                yield return Kit.Frames(3);
                foreach (ModsScreen.DisplayedMod row in screen.displayedMods)
                {
                    if (row.rect_transform != null) titles.Add(row.rect_transform.name);
                }
            }
            finally
            {
                screen.Deactivate();
                OniProbe.Ui.CloseDialogs();
            }
            yield return Kit.Frames(2);
        }
    }

    public static class WorkshopSteps
    {
        private static ulong Id(string title) =>
            ScenarioContext.Values.TryGetValue("workshop: " + title, out object v) ? (ulong)v : throw new Exception("no Workshop mod \"" + title + "\" in this scenario");

        private static ulong Declare(string title)
        {
            Expect.That(Workshop.Available, "this game does not run on the toolbox's Steam stand-in: a game started with --real-steam has no test Workshop");
            ulong id = Workshop.NewId();
            ScenarioContext.Values["workshop: " + title] = id;
            ScenarioContext.OnCleanup(() => Workshop.Forget(id));
            return id;
        }

        private static void AtMainMenu() =>
            Expect.That(Game.Instance == null && MainMenu.Instance != null, "not at the main menu: the game takes Steam's Workshop answers only there");

        [Given("the player is subscribed to the Workshop mod {string}")]
        public static IEnumerator SubscribedTo(string title)
        {
            ScenarioContext.SetupOnly("subscribing to a Workshop mod");
            AtMainMenu();
            ulong id = Declare(title);
            string folder = Workshop.DownloadFolder(id);
            Workshop.WriteMod(folder, title);
            Workshop.SetItem(id, Workshop.Subscribed | Workshop.Installed, folder);
            Workshop.Callback(Workshop.SubscribedCallback, id);
            yield return Workshop.Settle("Steam's announcement of \"" + title + "\"");
            Expect.That(Workshop.Entry(id) != null, "the game did not add the Workshop mod \"" + title + "\" (" + id + ") to its mod list");
            ScenarioContext.Note("Workshop mod \"" + title + "\": item " + id);
        }

        /// <summary>An entry the game kept, its files in mods\Steam\&lt;id&gt;, with Steam no longer listing the item.</summary>
        [Given("the Workshop mod {string} is still installed though the player is no longer subscribed to it")]
        public static void StillInstalled(string title)
        {
            ScenarioContext.SetupOnly("leaving a Workshop mod installed");
            AtMainMenu();
            ulong id = Declare(title);
            var label = new Label { id = id.ToString(), distribution_platform = Label.DistributionPlatform.Steam, title = title, version = 1 };
            Workshop.WriteMod(label.install_path, title);
            var mod = new Mod(label, id + ".Steam", "", new KMod.Directory(label.install_path), STRINGS.UI.FRONTEND.MODS.TOOLTIPS.MANAGE_STEAM_SUBSCRIPTION, null)
            {
                status = Mod.Status.Installed,
                enabledForDlc = new List<string>(),
            };
            Manager manager = Global.Instance.modManager;
            manager.mods.Add(mod);
            manager.Save();
        }

        [When("Steam reports an update to the Workshop mod {string}")]
        public static IEnumerator Updated(string title)
        {
            AtMainMenu();
            Workshop.Callback(Workshop.UpdatedCallback, Id(title));
            return Workshop.Settle("Steam's update of \"" + title + "\"");
        }

        [When("the player unsubscribes from the Workshop mod {string}")]
        public static IEnumerator Unsubscribes(string title)
        {
            AtMainMenu();
            ulong id = Id(title);
            Workshop.SetItem(id, 0, null);
            Workshop.Callback(Workshop.UnsubscribedCallback, id);
            return Workshop.Settle("Steam's unsubscribe of \"" + title + "\"");
        }

        /// <summary>Steam announces an unsubscribe while still listing the item (seen when Steam drops an item for a moment).</summary>
        [When("Steam briefly reports the Workshop mod {string} as unsubscribed")]
        public static IEnumerator BrieflyUnsubscribed(string title)
        {
            AtMainMenu();
            Workshop.Callback(Workshop.UnsubscribedCallback, Id(title));
            return Workshop.Settle("Steam's unsubscribe of \"" + title + "\"");
        }

        /// <summary>Read from the game's mod list and mods folder: opening the Mods screen would make the game itself
        /// remove an entry Steam did not announce this session (KMod.Manager.Sanitize).</summary>
        [Then("the game no longer has the Workshop mod {string} or its files")]
        public static void Gone(string title)
        {
            ulong id = Id(title);
            Mod entry = Workshop.Entry(id);
            string folder = new Label { id = id.ToString(), distribution_platform = Label.DistributionPlatform.Steam }.install_path;
            bool files = Directory.Exists(folder);
            Expect.That(entry == null && !files, "the game still has the Workshop mod \"" + title + "\": "
                + (entry != null ? "in its mod list (" + entry.status + ")" : "") + (entry != null && files ? " and " : "")
                + (files ? "its files in " + folder : ""));
        }

        [Then("the Mods screen lists {string}")]
        public static IEnumerator Lists(string title)
        {
            var titles = new List<string>();
            yield return Workshop.ModsScreenTitles(titles);
            Expect.That(titles.Contains(title), "the Mods screen does not list \"" + title + "\"; it lists " + string.Join(", ", titles.Select(t => "\"" + t + "\"").ToArray()));
        }

        [Then("the Mods screen does not list {string}")]
        public static IEnumerator DoesNotList(string title)
        {
            var titles = new List<string>();
            yield return Workshop.ModsScreenTitles(titles);
            Expect.That(!titles.Contains(title), "the Mods screen still lists \"" + title + "\"");
        }
    }
}
