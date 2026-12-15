using System.Diagnostics;
using System.Globalization;

namespace OniProbe.Harness.Platform;

/// <summary>
/// Real mouse and keyboard input to the player's own game window, for the few checks the probe's simulated input
/// cannot cover. Focuses the game window (takes the desktop): foreground mode only. Coordinates are the game's
/// client pixels. The gestures are the same on every platform; <see cref="IDesktopInput"/> sends the events.
/// </summary>
public static class OsInput
{
    public const string Usage = "usage: oniprobe os focus | click X Y [--mods shift] [--button right] | move X Y | wheel X Y [--notches -3] | drag X Y --to \"X2,Y2\" [--mods alt] | key K [--mods ctrl]";

    public static string Run(IDesktopInput input, Process game, string action, int x, int y, string? modifiers, string button, int notches, string? to, string? key)
    {
        string[] mods = [.. (modifiers ?? "").Split([',', '+', ' '], StringSplitOptions.RemoveEmptyEntries).Select(Modifier)];
        bool right = button == "right";
        switch (action)
        {
            case "focus":
                return $"focused={input.Focus(game)}";
            case "wheel":
                {
                    bool focused = input.Focus(game);
                    input.MoveTo(input.ToScreen(game, x, y));
                    Thread.Sleep(150);
                    for (int i = 0; i < Math.Abs(notches); i++)
                    {
                        input.Wheel(up: notches > 0);
                        Thread.Sleep(60);
                    }
                    return $"ok wheel {notches} at client {x},{y} focused={focused}";
                }
            case "click":
            case "move":
                {
                    bool focused = input.Focus(game);
                    (int X, int Y) p = input.ToScreen(game, x, y);
                    input.MoveTo(p);
                    Thread.Sleep(120);
                    if (action == "click")
                    {
                        Hold(input, mods, true);
                        Thread.Sleep(80);
                        input.Button(right, down: true);
                        Thread.Sleep(80);
                        input.Button(right, down: false);
                        Thread.Sleep(80);
                        Hold(input, mods, false);
                    }
                    return $"ok {action} at client {x},{y} (screen {p.X},{p.Y}) focused={focused}";
                }
            case "drag":
                {
                    string[] xy = (to ?? "").Split(',');
                    if (xy.Length != 2)
                    {
                        throw new HarnessException("os drag X Y --to \"X2,Y2\"", ExitCode.Usage);
                    }
                    bool focused = input.Focus(game);
                    (int X, int Y) a = input.ToScreen(game, x, y);
                    (int X, int Y) b = input.ToScreen(game, int.Parse(xy[0], CultureInfo.InvariantCulture), int.Parse(xy[1], CultureInfo.InvariantCulture));
                    input.MoveTo(a);
                    Thread.Sleep(150);
                    Hold(input, mods, true);
                    Thread.Sleep(120);
                    input.Button(right, down: true);
                    Thread.Sleep(120);
                    for (int i = 1; i <= 12; i++)
                    {
                        input.MoveTo((a.X + ((b.X - a.X) * i / 12), a.Y + ((b.Y - a.Y) * i / 12)));
                        Thread.Sleep(40);
                    }
                    Thread.Sleep(120);
                    input.Button(right, down: false);
                    Thread.Sleep(100);
                    Hold(input, mods, false);
                    return $"ok drag client {x},{y} -> {to} mods={modifiers} focused={focused}";
                }
            case "key":
                {
                    string k = KeyName(key ?? "");
                    bool focused = input.Focus(game);
                    Hold(input, mods, true);
                    Thread.Sleep(50);
                    input.Key(k, down: true);
                    Thread.Sleep(80);
                    input.Key(k, down: false);
                    Hold(input, mods, false);
                    return $"ok key {k} mods={modifiers} focused={focused}";
                }
            default:
                throw new HarnessException(Usage, ExitCode.Usage);
        }
    }

    /// <summary>
    /// The key's name as <see cref="IDesktopInput.Key"/> takes it: a lower-case letter or digit, f1..f24, escape, enter,
    /// space, tab, or a modifier (shift, ctrl, alt).
    /// </summary>
    public static string KeyName(string k)
    {
        string n = k.ToLowerInvariant();
        if (n.Length == 1 && char.IsAsciiLetterOrDigit(n[0]))
        {
            return n;
        }
        if (n.Length > 1 && n[0] == 'f' && int.TryParse(n[1..], out int fn) && fn is >= 1 and <= 24)
        {
            return n;
        }
        return n is "escape" or "enter" or "space" or "tab" ? n
            : throw new HarnessException($"unknown key '{k}' (a letter, a digit, F1..F24, escape, enter, space or tab)", ExitCode.Usage);
    }

    private static string Modifier(string m) => m.ToLowerInvariant() is "shift" or "ctrl" or "alt" ? m.ToLowerInvariant()
        : throw new HarnessException($"unknown modifier '{m}' (shift, ctrl, alt)", ExitCode.Usage);

    private static void Hold(IDesktopInput input, string[] mods, bool down)
    {
        foreach (string m in mods)
        {
            input.Key(m, down);
        }
    }
}
