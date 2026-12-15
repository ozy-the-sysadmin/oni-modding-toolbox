using System.Diagnostics;
using System.Globalization;

namespace OniProbe.Harness;

// Builds of the mod, the probe, extra mods and test DLLs for this session.
public sealed partial class Session
{
    // Each instance builds the probe and its tests into its own folder (several instances and repositories share one
    // toolbox). Paths end in '/': MSBuild adds no slash to a global property.
    private void BuildProbe() => Dotnet(true, HarnessFiles.ProbeProject, "-c", "Release", "-nologo", "-v", "q", "-p:Deploy=true",
        $"-p:OniUserDir={UserDir}", $"-p:ModRepo={Config.RepoRoot}",
        $"-p:BaseIntermediateOutputPath={Path.Combine(BuildDir, "probe", "obj")}/", $"-p:OutputPath={Path.Combine(BuildDir, "probe", "bin")}/");

    /// <summary>Builds the mod and the probe into the instance's run home, without launching: for compiling tests only.</summary>
    public void BuildAndDeploy()
    {
        BuildMod(Config.Project ?? throw new HarnessException("oniprobe.json names no project", ExitCode.Usage), UserDir);
        BuildProbe();
    }

    private void BuildMod(string project, string? userDir)
    {
        if (!File.Exists(project))
        {
            throw new HarnessException($"project not found: {project}", ExitCode.Usage);
        }
        List<string> a = [project, "-c", "Release", "-nologo", "-v", "q", "-p:Deploy=true"];
        if (userDir != null)
        {
            a.Add($"-p:OniUserDir={userDir}");
        }
        Dotnet(true, [.. a]);
    }

    /// <summary>
    /// Runs dotnet build on a project (<paramref name="args"/>: the project, then options); on failure prints its error
    /// lines and throws. Returns its output. No build server: one outliving the build would hold the output pipes open.
    /// </summary>
    private string Dotnet(bool show, params string[] args)
    {
        ProcessStartInfo psi = new("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("build");
        psi.ArgumentList.Add("--disable-build-servers");
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }
        using Process p = Process.Start(psi) ?? throw new HarnessException("cannot start dotnet");
        Task<string> err = p.StandardError.ReadToEndAsync();
        string text = p.StandardOutput.ReadToEnd() + err.GetAwaiter().GetResult();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            // The error lines, else the end of the output: MSBuild's failures are not always worded "error".
            List<string> lines = [.. text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0)];
            List<string> errors = [.. lines.Where(l => l.Contains("error", StringComparison.OrdinalIgnoreCase)).Distinct()];
            (errors.Count > 0 ? errors : lines.TakeLast(40)).ToList().ForEach(output.WriteLine);
            throw new HarnessException($"build failed: {Path.GetFileName(args[0])}");
        }
        if (show)
        {
            foreach (string line in text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0))
            {
                output.WriteLine(line);
            }
        }
        return text;
    }

    /// <summary>Builds and deploys the --extra-mod projects, and remembers them for this session's test builds.</summary>
    private void DeployExtraMods(StartOptions o)
    {
        List<string> lines = [];
        foreach (string proj in o.ExtraMods)
        {
            string projPath = Path.GetFullPath(proj);
            string name = Path.GetFileNameWithoutExtension(projPath);
            if (!o.NoBuild)
            {
                BuildMod(projPath, UserDir);
            }
            string dll = Path.Combine(DevDir, name, name + ".dll");
            if (!File.Exists(dll))
            {
                throw new HarnessException($"{dll} missing (run without --no-build)");
            }
            lines.Add($"{name}|{dll}");
        }
        File.WriteAllLines(Path.Combine(StateDir, "extramods.txt"), lines);
    }

    /// <summary>
    /// Installs the content mods of this start into the run home's mods\Dev, each a copy of its folder; a make.cs in
    /// the folder is not copied but run (dotnet run --file make.cs -- &lt;installed copy&gt; &lt;game folder&gt;) to write
    /// files into the copy, such as files made from the game's own install, which a repository must not hold. Content mods
    /// of an earlier start are removed.
    /// </summary>
    private void DeployContentMods(StartOptions o)
    {
        string state = Path.Combine(StateDir, "contentmods.txt");
        List<string> names = ContentModNames(o);
        foreach (string name in names.Where(n => n is ModConfig.ProbeId || n == Config.ModId || ExtraMods().Any(x => x.Name == n)))
        {
            throw new HarnessException($"content mod {name}: the name of a mod the harness deploys itself", ExitCode.Usage);
        }
        foreach (string old in File.Exists(state) ? File.ReadAllLines(state) : [])
        {
            string dir = Path.Combine(DevDir, old);
            if (old.Length > 0 && !names.Contains(old) && Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
        string? gameDir = null;
        foreach (string folder in o.ContentMods.Select(Path.GetFullPath))
        {
            if (!Directory.Exists(folder))
            {
                throw new HarnessException($"content mod folder not found: {folder}", ExitCode.Usage);
            }
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            string dest = Path.Combine(DevDir, name);
            if (Directory.Exists(dest))
            {
                Directory.Delete(dest, true);
            }
            CopyTree(folder, dest, mirror: true);
            string make = Path.Combine(dest, "make.cs");
            if (File.Exists(make))
            {
                // Run from the toolbox cache, outside any repository: a file-based program picks up the Directory.Build.props
                // of the folders above it, and a mod's would compile the game and the mod's kit into it.
                string text = File.ReadAllText(make);
                string runDir = Path.Combine(HarnessFiles.CacheRoot, "content-mods", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..12]);
                Directory.CreateDirectory(runDir);
                File.WriteAllText(Path.Combine(runDir, "make.cs"), text);
                File.Delete(make);
                gameDir ??= platform.FindGameDir();
                RunMake(Path.Combine(runDir, "make.cs"), dest, gameDir);
            }
            output.WriteLine($"content mod {name}: installed{(File.Exists(Path.Combine(folder, "make.cs")) ? " (files written by its make.cs)" : "")}");
        }
        File.WriteAllLines(state, names);
    }

    /// <summary>The staticIDs of this start's content mods: their folder names.</summary>
    private static List<string> ContentModNames(StartOptions o) => [.. o.ContentMods.Select(f => Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(f))))];

    private void RunMake(string make, string dest, string gameDir)
    {
        ProcessStartInfo psi = new("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(make)! };
        foreach (string a in new[] { "run", "--file", make, "--", dest, gameDir })
        {
            psi.ArgumentList.Add(a);
        }
        using Process p = Process.Start(psi) ?? throw new HarnessException("cannot start dotnet");
        Task<string> err = p.StandardError.ReadToEndAsync();
        string text = p.StandardOutput.ReadToEnd() + err.GetAwaiter().GetResult();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).TakeLast(30).ToList().ForEach(output.WriteLine);
            throw new HarnessException($"content mod {Path.GetFileName(dest)}: its make.cs failed ({p.ExitCode})");
        }
    }

    /// <summary>Extra mods of this session (start --extra-mod): staticID and DLL, remembered for later test builds.</summary>
    private List<(string Name, string Dll)> ExtraMods()
    {
        string f = Path.Combine(StateDir, "extramods.txt");
        return !File.Exists(f) ? [] : [.. File.ReadLines(f).Where(l => l.Contains('|', StringComparison.Ordinal)).Select(l => (l.Split('|')[0], l.Split('|')[1]))];
    }

    /// <summary>
    /// Compiles test sources (and the toolbox's test kit, the mod's testKit files; for acceptance the Gherkin runner and
    /// common steps too) against the DLLs deployed for this session, into a uniquely named DLL; returns its path. The
    /// 40 newest are kept.
    /// </summary>
    public string BuildTestDll(string stem, IReadOnlyList<string> files, bool acceptance)
    {
        string probeDll = Path.Combine(DevDir, ModConfig.ProbeId, ModConfig.ProbeId + ".dll");
        string modDll = Path.Combine(DevDir, Config.ModId, Config.ModId + ".dll");
        foreach (string d in new[] { probeDll, modDll }.Where(d => !File.Exists(d)))
        {
            throw new HarnessException($"{d} missing (run oniprobe start first)", ExitCode.NotRunning);
        }
        foreach (string f in Config.TestKit.Where(f => !File.Exists(f)))
        {
            throw new HarnessException($"oniprobe.json testKit file not found: {f}", ExitCode.Usage);
        }
        string asm = $"OniTest_{stem}_{DateTime.Now:MMddHHmmssfff}";
        string bin = Path.Combine(BuildDir, "tests", "bin");
        Stopwatch sw = Stopwatch.StartNew();
        // %3B: a ';' would end the -p value.
        List<string> a = [HarnessFiles.TestProject, "-c", "Release", "-nologo", "-v", "q", $"-p:TestAsm={asm}",
            $"-p:ModName={Config.ModId}", $"-p:ModDll={modDll}", $"-p:OniProbeDll={probeDll}", $"-p:ModRepo={Config.RepoRoot}",
            $"-p:TestOut={bin}/", $"-p:BaseIntermediateOutputPath={Path.Combine(BuildDir, "tests", "obj")}/"];
        if (acceptance)
        {
            a.Add("-p:Acceptance=true");
            if (files.Count > 0)
            {
                a.Add($"-p:AcceptanceFiles={string.Join("%3B", files)}");
            }
        }
        else if (files.Count > 0)
        {
            a.Add($"-p:TestFile={files[0]}");
        }
        if (Config.TestKit.Count > 0)
        {
            a.Add($"-p:TestKitFiles={string.Join("%3B", Config.TestKit)}");
        }
        List<(string Name, string Dll)> extra = ExtraMods();
        if (extra.Count > 0)
        {
            a.Add($"-p:ExtraRefs={string.Join("%3B", extra.Select(x => x.Dll))}");
            a.Add($"-p:ExtraNames={string.Join("%3B", extra.Select(x => x.Name))}");
        }
        Dotnet(false, [.. a]);
        string dll = Path.Combine(bin, asm + ".dll");
        if (!File.Exists(dll))
        {
            throw new HarnessException($"build produced no {dll}");
        }
        output.WriteLine($"compiled {asm} in {sw.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)} s");
        foreach (FileInfo old in new DirectoryInfo(bin).GetFiles("OniTest_*").OrderByDescending(f => f.LastWriteTimeUtc).Skip(40))
        {
            try
            {
                old.Delete();
            }
            catch (IOException)
            {
            }
        }
        return dll;
    }
}
