using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;

namespace OniProbe.Harness.Platform;

/// <summary>Real input on Linux under X11 (or XWayland), through xdotool.</summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxDesktopInput : IDesktopInput
{
    public bool Focus(Process game)
    {
        string window = Window(game);
        Xdotool("windowactivate", "--sync", window);
        return Xdotool("getactivewindow").Trim() == window;
    }

    public (int X, int Y) ToScreen(Process game, int x, int y)
    {
        // "X=..", "Y=.." lines: the window's position on the screen.
        Dictionary<string, string> geometry = Xdotool("getwindowgeometry", "--shell", Window(game))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('=', 2)).Where(kv => kv.Length == 2)
            .ToDictionary(kv => kv[0], kv => kv[1].Trim());
        return (int.Parse(geometry["X"], CultureInfo.InvariantCulture) + x, int.Parse(geometry["Y"], CultureInfo.InvariantCulture) + y);
    }

    public void MoveTo((int X, int Y) screen) =>
        Xdotool("mousemove", screen.X.ToString(CultureInfo.InvariantCulture), screen.Y.ToString(CultureInfo.InvariantCulture));

    public void Button(bool right, bool down) => Xdotool(down ? "mousedown" : "mouseup", right ? "3" : "1");

    public void Wheel(bool up) => Xdotool("click", up ? "4" : "5");

    public void Key(string name, bool down) => Xdotool(down ? "keydown" : "keyup", name switch
    {
        "escape" => "Escape",
        "enter" => "Return",
        "tab" => "Tab",
        _ when name.Length > 1 && name[0] == 'f' => "F" + name[1..],
        _ => name,
    });

    private static string Window(Process game) =>
        Xdotool("search", "--onlyvisible", "--pid", game.Id.ToString(CultureInfo.InvariantCulture)).Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
        ?? throw new HarnessException($"no visible window of pid {game.Id}");

    private static string Xdotool(params string[] args)
    {
        ProcessStartInfo psi = new("xdotool") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }
        Process p;
        try
        {
            p = Process.Start(psi) ?? throw new HarnessException("cannot start xdotool");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new HarnessException("os input on Linux needs xdotool (install the xdotool package)", ExitCode.Usage);
        }
        using (p)
        {
            string text = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0 ? text : throw new HarnessException($"xdotool {string.Join(' ', args)} failed: {p.StandardError.ReadToEnd().Trim()}");
        }
    }
}
