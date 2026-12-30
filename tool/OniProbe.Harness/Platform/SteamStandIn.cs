using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace OniProbe.Harness.Platform;

/// <summary>
/// Builds (once per game build and generator) the offline Steam stand-in for test games and returns its path: the
/// game's Steam API library (steam_api64.dll on Windows, libsteam_api.so on Linux) generated from the game's own
/// Steamworks.NET (harness/SteamStandIn/gen.cs): Steam up, signed in, the game and its DLCs owned, the Workshop items a
/// test declares (none at start), nothing sent to Steam. Test games use it so they never take the player's Steam
/// session (Steam lets one device play at a time). The compiler: on Windows llvm-mingw, a pinned release checked against
/// its SHA-256, kept in the toolbox cache; on Linux the system's C compiler, for the Windows game under Proton its mingw-w64.
/// </summary>
internal static class SteamStandIn
{
    private const string MinGw = "x86_64-w64-mingw32-gcc";
    private const string LlvmTag = "20261202";
    private const string LlvmName = "llvm-mingw-" + LlvmTag + "-ucrt-x86_64";
    private const string LlvmSha256 = "89853ceeae5863c9e69b13576d0da910b586aff5b250a3a4c2951cd71b497158";

    /// <summary>The stand-in for the game in <paramref name="gameDir"/>: for its Windows version (on Linux: under Proton) or its Linux one.</summary>
    public static string Build(string gameDir, TextWriter output, bool windowsGame)
    {
        string managed = Path.Combine(gameDir, "OxygenNotIncluded_Data", "Managed");
        string steamworks = Path.Combine(managed, "com.rlabrecque.steamworks.net.dll");
        if (!File.Exists(steamworks))
        {
            throw new HarnessException($"Steam stand-in: {steamworks} not found");
        }
        string gen = HarnessFiles.StandInGenerator;
        string key = (Hash12(steamworks) + "-" + Hash12(gen)).ToLowerInvariant();
        string outDir = Path.Combine(HarnessFiles.CacheRoot, "steam-stand-in", key);
        string lib = Path.Combine(outDir, windowsGame ? "steam_api64.dll" : "libsteam_api.so");
        if (File.Exists(lib))
        {
            return lib;
        }
        Directory.CreateDirectory(outDir);
        string src = Path.Combine(outDir, "steam_api.c");
        Run(output, "dotnet", "run", "--file", gen, "--", managed, src);
        if (windowsGame)
        {
            Run(output, OperatingSystem.IsWindows() ? WindowsCompiler(output) : MinGw, "-O1", "-shared", "-nostdlib", "-Wl,--no-insert-timestamp", "-o", lib, src);
        }
        else
        {
            Run(output, "cc", "-O1", "-shared", "-fPIC", "-nostdlib", "-o", lib, src);
        }
        return File.Exists(lib) ? lib : throw new HarnessException("Steam stand-in: the compiler produced no library");
    }

    private static string WindowsCompiler(TextWriter output)
    {
        string tools = Path.Combine(HarnessFiles.CacheRoot, "tools");
        string clang = Path.Combine(tools, LlvmName, "bin", "x86_64-w64-mingw32-clang.exe");
        if (!File.Exists(clang))
        {
            DownloadCompiler(tools, output);
        }
        return clang;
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
        Process? started;
        try
        {
            started = Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new HarnessException(exe == MinGw
                ? $"Steam stand-in: {exe} not found; the Windows game under Proton needs mingw-w64's C compiler (the package gcc-mingw-w64-x86-64, mingw64-gcc or mingw-w64-gcc)"
                : $"Steam stand-in: {exe} not found (on Linux, install a C compiler: gcc or clang); --real-steam runs without the stand-in", ExitCode.Usage);
        }
        using Process p = started ?? throw new HarnessException($"cannot start {exe}");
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
