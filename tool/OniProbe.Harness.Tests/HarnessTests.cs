using System.Xml.Linq;
using OniProbe.Harness;
using OniProbe.Harness.Platform;

namespace OniProbe.Harness.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("oniprobe-test-").FullName;

    public string Write(string relative, string text)
    {
        string f = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
        return f;
    }

    public void Dispose() => Directory.Delete(Path, true);
}

public class ModConfigTests
{
    [Fact]
    public void Reads_the_mod_and_fills_defaults()
    {
        using TempDir d = new();
        d.Write("oniprobe.json", """{ "modId": "MyMod", "project": "src/MyMod/MyMod.csproj", "testKit": ["tools/Kit.cs"] }""");
        ModConfig c = ModConfig.Load(d.Path);
        Assert.Equal("MyMod", c.ModId);
        Assert.Equal("MyMod", c.Title);
        Assert.Equal("MyMod", c.LogTag);
        Assert.Equal(Path.Combine(d.Path, "src", "MyMod", "MyMod.csproj"), c.Project);
        Assert.Equal(Path.Combine(d.Path, "tools", "Kit.cs"), Assert.Single(c.TestKit));
        Assert.Equal(Path.Combine(d.Path, "tests", "acceptance"), c.AcceptanceDir);
    }

    [Theory]
    [InlineData("""{ "modId": "my mod" }""")]
    [InlineData("""{ "modId": "OniProbe" }""")]
    [InlineData("""{ "modId": "M", "testSaves": "../escape" }""")]
    public void Refuses_a_bad_configuration(string json)
    {
        using TempDir d = new();
        d.Write("oniprobe.json", json);
        Assert.Equal(ExitCode.Usage, Assert.Throws<HarnessException>(() => ModConfig.Load(d.Path)).Code);
    }

    [Fact]
    public void Finds_the_repository_above_the_current_folder()
    {
        using TempDir d = new();
        d.Write("oniprobe.json", """{ "modId": "M" }""");
        string deep = Directory.CreateDirectory(Path.Combine(d.Path, "a", "b")).FullName;
        Assert.Equal(d.Path, ModConfig.FindRepo(null, deep), ignoreCase: true);
    }
}

public class InstanceTests
{
    private static readonly string Home = Path.Combine("C:", "repo", ".oniprobe", "a", "home");

    [Fact]
    public void A_run_home_under_dot_oniprobe_marks_a_harness_game()
    {
        Assert.Equal(Home, Instances.RunHomeOf($"OniMoono.exe --run-home \"{Home}\" --no-focus"));
        Assert.Equal(Home, Instances.RunHomeOf($"OniMoono.exe --run-home {Home}"));
        Assert.Null(Instances.RunHomeOf("OniMoono.exe --run-home C:\\elsewhere\\home"));
        Assert.Null(Instances.RunHomeOf("OxygenNotIncluded.exe"));
        Assert.Null(Instances.RunHomeOf(null));
    }

    [Fact]
    public void A_child_without_a_run_home_belongs_to_its_parents_instance()
    {
        GameProcess moono = new(10, 1, "OniMoono.exe", $"OniMoono.exe --run-home \"{Home}\"", null, null, 4L << 30);
        GameProcess watcher = new(11, 10, "OniMoono.exe", "OniMoono.exe --crash-watch", null, null, 1L << 30);
        GameProcess player = new(20, 1, "OxygenNotIncluded.exe", "OxygenNotIncluded.exe", null, null, 5L << 30);
        GameProcess[] all = [moono, watcher, player];

        Dictionary<int, string> homes = Instances.ResolveRunHomes(all);
        Assert.Equal(Home, homes[11]);
        Assert.False(homes.ContainsKey(20));

        Instance i = Assert.Single(Instances.Running(all));
        Assert.Equal("a", i.Name);
        Assert.Equal([10, 11], i.Pids);
        Assert.Equal(5.0, i.RamGB);
        Assert.Equal(20, Assert.Single(Instances.Others(all)).Pid);
    }

    [Fact]
    public void Memory_limits_allow_one_game_per_12_GB()
    {
        Assert.Equal(2, MemoryLimits.For(new MemoryInfo(20, 31.1)).MaxInstances);
        Assert.Equal(1, MemoryLimits.For(new MemoryInfo(5, 8)).MaxInstances);
        Assert.Equal(3, MemoryLimits.For(new MemoryInfo(5, 8), maxInstances: 3).MaxInstances);
    }

    [Fact]
    public void Steam_library_paths_are_unescaped()
    {
        string vdf = "\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Program Files (x86)\\\\Steam\" } \"1\" { \"path\" \"D:\\\\Games\" } }";
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\Games"], SteamLibraries.ParseLibraryFolders(vdf));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("with space", "\"with space\"")]
    [InlineData("", "\"\"")]
    public void Arguments_are_quoted_when_needed(string arg, string quoted) => Assert.Equal(quoted, CommandLine.Quote(arg));
}

public class ModsJsonTests
{
    [Fact]
    public void Written_mods_are_enabled_for_both_games_in_order()
    {
        using TempDir d = new();
        ModsJson m = new(Path.Combine(d.Path, "mods.json"));
        m.WriteExactly([new("OniProbe", "ONI Probe", true), new("MyMod", "My Mod", false)]);
        Assert.Equal(["", ModsJson.SpacedOut], m.EnabledFor("OniProbe"));
        Assert.Empty(m.EnabledFor("MyMod")!);
        Assert.Null(m.EnabledFor("Other"));
    }

    [Fact]
    public void Dev_entries_are_added_first_enabled_and_removed()
    {
        using TempDir d = new();
        string file = d.Write("mods.json", """{ "version": 1, "mods": [ { "label": { "distribution_platform": 1, "id": "123", "title": "Workshop", "version": 1 }, "staticID": "W" } ] }""");
        ModsJson m = new(file);
        Assert.True(m.AddDev("OniProbe", "ONI Probe"));
        Assert.False(m.AddDev("OniProbe", "ONI Probe"));
        Assert.StartsWith("""{"version":1,"mods":[{"label":{"distribution_platform":4,"id":"OniProbe""", System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.ToJsonString(), StringComparison.Ordinal);
        Assert.True(m.SetEnabledFor("OniProbe", ModsJson.SpacedOut));
        Assert.False(m.SetEnabledFor("OniProbe", ModsJson.SpacedOut));
        Assert.True(m.RemoveDev("OniProbe"));
        Assert.Null(m.EnabledFor("OniProbe"));
        Assert.Contains("\"W\"", File.ReadAllText(file), StringComparison.Ordinal);
    }
}

public class ProbeClientTests
{
    [Theory]
    [InlineData("status", "status")]
    [InlineData("screenshot?maxw=1600", "screenshot?maxw=1600")]
    [InlineData("run?dll=C:\\a b\\t.dll&arg=x=1;y", "run?dll=C%3A%5Ca%20b%5Ct.dll&arg=x%3D1%3By")]
    public void Query_values_are_escaped(string command, string encoded) => Assert.Equal(encoded, ProbeClient.Encode(command));
}

public class OwnerProfileTests
{
    [Fact]
    public void The_diff_names_lines_gone_and_lines_new() =>
        Assert.Equal(["<= SAVE a|1|1", "=> SAVE a|2|2"], OwnerProfile.Diff(["FILE x", "SAVE a|1|1"], ["FILE x", "SAVE a|2|2"]));
}

public class AcceptanceTests
{
    [Fact]
    public void Launch_keys_group_scenarios_that_share_a_launch()
    {
        Assert.Equal("default", Acceptance.LaunchKey(["option:AutoEject", "timeout:60"]));
        Assert.Equal("base-game save:A.sav", Acceptance.LaunchKey(["save:A.sav", "base-game", "option:X"]));
    }

    [Fact]
    public void The_verdict_line_gives_the_verdict_and_reason()
    {
        (string v, string why, IReadOnlyList<string> errs) = Acceptance.ParseVerdict("STEP pass Given a lab\nLOGERR NullReferenceException at X\nVERDICT fail the box accepts nothing\nRESULT FAIL 1/1 failed");
        Assert.Equal("fail", v);
        Assert.Equal("the box accepts nothing", why);
        Assert.Equal("NullReferenceException at X", Assert.Single(errs));
    }

    [Fact]
    public void No_verdict_line_is_blocked()
    {
        Assert.Equal("blocked", Acceptance.ParseVerdict("TIMEOUT after 600 s").Verdict);
        Assert.Equal("TIMEOUT after 600 s", Acceptance.ParseVerdict("TIMEOUT after 600 s").Reason);
    }

    [Fact]
    public void JUnit_maps_verdicts_to_failures_errors_and_skips()
    {
        ScenarioRun S(string name, string verdict, string reason = "", string control = "") => new()
        {
            File = "/r/Food.feature", Index = 0, Line = 3, Name = name, Tags = [], Launch = "default", Options = [], TimeoutSeconds = 600,
            Verdict = verdict, Reason = reason, Control = control, Duration = TimeSpan.FromSeconds(2),
        };
        XDocument x = Acceptance.JUnit([S("a", "pass", control: "ok"), S("b", "fail", "nope"), S("c", "blocked", "no reply"), S("d", "skipped", "@skip"), S("e", "flaky", "once")],
            new Dictionary<string, string> { ["/r/Food.feature"] = "Food" });
        XElement suites = x.Root!;
        Assert.Equal("5", suites.Attribute("tests")!.Value);
        Assert.Equal("1", suites.Attribute("failures")!.Value);
        Assert.Equal("1", suites.Attribute("errors")!.Value);
        Assert.Equal("1", suites.Attribute("skipped")!.Value);
        XElement suite = Assert.Single(suites.Elements("testsuite"));
        Assert.Equal("Food", suite.Attribute("name")!.Value);
        List<XElement> cases = [.. suite.Elements("testcase")];
        Assert.Equal("ok", cases[0].Descendants("property").Single().Attribute("value")!.Value);
        Assert.Equal("nope", cases[1].Element("failure")!.Attribute("message")!.Value);
        Assert.NotNull(cases[2].Element("error"));
        Assert.NotNull(cases[3].Element("skipped"));
        Assert.Equal("flaky: once", cases[4].Element("system-out")!.Value);
    }
}
