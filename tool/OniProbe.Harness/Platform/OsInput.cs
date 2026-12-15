using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OniProbe.Harness.Platform;

/// <summary>
/// Real mouse and keyboard input to the player's own game window, for the few checks the probe's simulated input
/// cannot cover. Focuses the game window (takes the desktop): foreground mode only. Coordinates are the game's
/// client pixels.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class OsInput
{
    private const uint KeyUp = 2;

    public static string Run(Process game, string action, int x, int y, string? modifiers, string button, int notches, string? to, string? key)
    {
        _ = SetProcessDPIAware();
        IntPtr h = game.MainWindowHandle;
        byte[] mods = [.. (modifiers ?? "").Split([',', '+', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(m => m.ToLowerInvariant() switch { "shift" => (byte)0x10, "ctrl" => (byte)0x11, "alt" => (byte)0x12, _ => throw new HarnessException($"unknown modifier '{m}'", ExitCode.Usage) })];
        (uint down, uint up) = button == "right" ? (0x0008u, 0x0010u) : (0x0002u, 0x0004u);
        switch (action)
        {
            case "focus":
                return $"focused={Focus(h)}";
            case "wheel":
                {
                    bool f = Focus(h);
                    MoveTo(h, x, y);
                    Thread.Sleep(150);
                    for (int i = 0; i < Math.Abs(notches); i++)
                    {
                        mouse_event(0x0800, 0, 0, notches < 0 ? -120 : 120, UIntPtr.Zero);
                        Thread.Sleep(60);
                    }
                    return $"ok wheel {notches} at client {x},{y} focused={f}";
                }
            case "click":
            case "move":
                {
                    bool f = Focus(h);
                    Point p = MoveTo(h, x, y);
                    Thread.Sleep(120);
                    if (action == "click")
                    {
                        Hold(mods, true);
                        Thread.Sleep(80);
                        mouse_event(down, 0, 0, 0, UIntPtr.Zero);
                        Thread.Sleep(80);
                        mouse_event(up, 0, 0, 0, UIntPtr.Zero);
                        Thread.Sleep(80);
                        Hold(mods, false);
                    }
                    return $"ok {action} at client {x},{y} (screen {p.X},{p.Y}) focused={f}";
                }
            case "drag":
                {
                    string[] xy = (to ?? "").Split(',');
                    if (xy.Length != 2)
                    {
                        throw new HarnessException("os drag X Y --to \"X2,Y2\"", ExitCode.Usage);
                    }
                    bool f = Focus(h);
                    Point a = ToScreen(h, x, y), b = ToScreen(h, int.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture));
                    _ = SetCursorPos(a.X, a.Y);
                    Thread.Sleep(150);
                    Hold(mods, true);
                    Thread.Sleep(120);
                    mouse_event(down, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(120);
                    for (int i = 1; i <= 12; i++)
                    {
                        _ = SetCursorPos(a.X + ((b.X - a.X) * i / 12), a.Y + ((b.Y - a.Y) * i / 12));
                        Thread.Sleep(40);
                    }
                    Thread.Sleep(120);
                    mouse_event(up, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(100);
                    Hold(mods, false);
                    return $"ok drag client {x},{y} -> {to} mods={modifiers} focused={f}";
                }
            case "key":
                {
                    byte vk = VirtualKey(key ?? "");
                    bool f = Focus(h);
                    Hold(mods, true);
                    Thread.Sleep(50);
                    Key(vk, true);
                    Thread.Sleep(80);
                    Key(vk, false);
                    Hold(mods, false);
                    return $"ok key {key} (vk {vk}) mods={modifiers} focused={f}";
                }
            default:
                throw new HarnessException("usage: oniprobe os focus | click X Y [--mods shift] [--button right] | move X Y | wheel X Y [--notches -3] | drag X Y --to \"X2,Y2\" [--mods alt] | key K [--mods ctrl]", ExitCode.Usage);
        }
    }

    internal static byte VirtualKey(string k)
    {
        if (k.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return Convert.ToByte(k[2..], 16);
        }
        if (byte.TryParse(k, out byte n) && k.Length > 1)
        {
            return n;
        }
        if (k.Length == 1)
        {
            return (byte)char.ToUpperInvariant(k[0]);
        }
        if (k.Length > 1 && (k[0] == 'F' || k[0] == 'f') && int.TryParse(k[1..], out int fn) && fn is >= 1 and <= 24)
        {
            return (byte)(0x6F + fn);
        }
        return k.ToLowerInvariant() switch
        {
            "escape" => 0x1B,
            "enter" => 0x0D,
            "space" => 0x20,
            "tab" => 0x09,
            _ => throw new HarnessException($"unknown key '{k}' (a letter, F1..F24, escape/enter/space/tab or a VK code)", ExitCode.Usage),
        };
    }

    private static bool Focus(IntPtr h)
    {
        if (IsIconic(h))
        {
            _ = ShowWindow(h, 9);
        }
        // A synthetic Alt press lets a background process take the foreground.
        Key(0x12, true);
        Key(0x12, false);
        _ = SetForegroundWindow(h);
        Thread.Sleep(300);
        return GetForegroundWindow() == h;
    }

    private static void Hold(byte[] mods, bool down)
    {
        foreach (byte m in mods)
        {
            Key(m, down);
        }
    }

    private static void Key(byte vk, bool down) => keybd_event(vk, (byte)MapVirtualKey(vk, 0), down ? 0 : KeyUp, UIntPtr.Zero);

    private static Point ToScreen(IntPtr h, int x, int y)
    {
        Point p = new() { X = x, Y = y };
        _ = ClientToScreen(h, ref p);
        return p;
    }

    private static Point MoveTo(IntPtr h, int x, int y)
    {
        Point p = ToScreen(h, x, y);
        _ = SetCursorPos(p.X, p.Y);
        return p;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDPIAware();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr h);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr h, int c);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr h);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(IntPtr h, ref Point p);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCursorPos(int x, int y);

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [LibraryImport("user32.dll")]
    private static partial void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static partial uint MapVirtualKey(uint code, uint type);
}
