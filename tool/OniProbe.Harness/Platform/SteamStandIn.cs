using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace OniProbe.Harness.Platform;

/// <summary>
/// Builds (once per game build and generator) the offline Steam stand-in for Windows test games and returns its path.
/// The stand-in is a steam_api64.dll generated from the game's own Steamworks.NET (harness/SteamStandIn/gen.cs):
/// Steam up, signed in, the game and its DLCs owned, no Workshop items, nothing sent to Steam. Test games use it so
/// they never take the player's Steam session (Steam lets one device play at a time). The compiler is llvm-mingw, a
/// pinned release checked against its SHA-256, kept in the toolbox cache.
/// </summary>
internal static class SteamStandIn
{
    private const string LlvmTag = "20261202";
    private const string LlvmName = "llvm-mingw-" + LlvmTag + "-ucrt-x86_64";
    private const string LlvmSha256 = "89853ceeae5863c9e69b13576d0da910b586aff5b250a3a4c2951cd71b497158";

    public static string Build(string gameDir, TextWriter output)
    {
        string tools = Path.Combine(HarnessFiles.CacheRoot, "tools");
        string clang = Path.Combine(tools, LlvmName, "bin", "x86_64-w64-mingw32-clang.exe");
        string managed = Path.Combine(gameDir, "OxygenNotIncluded_Data", "Managed");
        string steamworks = Path.Combine(managed, "com.rlabrecque.steamworks.net.dll");
        if (!File.Exists(steamworks))
        {
            throw new HarnessException($"Steam stand-in: {steamworks} not found");
        }
        string gen = HarnessFiles.StandInGenerator;
        string key = (Hash12(steamworks) + "-" + Hash12(gen)).ToLowerInvariant();
        string outDir = Path.Combine(HarnessFiles.CacheRoot, "steam-stand-in", key);
        string dll = Path.Combine(outDir, "steam_api64.dll");
        if (File.Exists(dll))
        {
            return dll;
        }
        if (!File.Exists(clang))
        {
            DownloadCompiler(tools, output);
        }
        Directory.CreateDirectory(outDir);
        string src = Path.Combine(outDir, "steam_api64.c");
        Run(output, "dotnet", "run", "--file", gen, "--", managed, src);
        Run(output, clang, "-O1", "-shared", "-nostdlib", "-Wl,--no-insert-timestamp", "-o", dll, src);
        return File.Exists(dll) ? dll : throw new HarnessException("Steam stand-in: compile produced no DLL");
    }

    // Downloaded into a folder of its own, checked, then unpacked; nothing is run from the download folder.
    private static void DownloadCompiler(string tools, TextWriter output)
    {
        string dl = Path.Combine(tools, "download-" + LlvmName);
        Directory.CreateDirectory(dl);
        string zip = Path.Combine(dl, LlvmName + ".zip");
        output.WriteLine($"Steam stand-in: downloading llvm-mingw {LlvmTag} (about 190 MB, once)");
        using (HttpClient http = new() { Timeout = TimeSpan.FromMinutes(30) })
        using (Stream from = http.GetStreamAsync(new Uri($"https://github.com/mstorsjo/llvm-mingw/releases/download/{LlvmTag}/{LlvmName}.zip")).GetAwaiter().GetResult())
        using (FileStream to = File.Create(zip))
        {
            from.CopyTo(to);
        }
        string sha;
        using (FileStream f = File.OpenRead(zip))
        {
            sha = Convert.ToHexStringLower(SHA256.HashData(f));
        }
        if (sha != LlvmSha256)
        {
            Directory.Delete(dl, true);
            throw new HarnessException("Steam stand-in: llvm-mingw download does not match its SHA-256");
        }
        ZipFile.ExtractToDirectory(zip, tools, overwriteFiles: true);
        Directory.Delete(dl, true);
    }

    private static string Hash12(string file)
    {
        using FileStream f = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(f))[..12];
    }

    private static void Run(TextWriter output, string exe, params string[] args)
    {
        ProcessStartInfo psi = new(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }
        using Process p = Process.Start(psi) ?? throw new HarnessException($"cannot start {exe}");
        Task<string> err = p.StandardError.ReadToEndAsync();
        string text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            output.Write(text);
            output.Write(err.GetAwaiter().GetResult());
            throw new HarnessException($"Steam stand-in: {Path.GetFileName(exe)} failed ({p.ExitCode})");
        }
    }
}
