using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OniProbe.Harness.Platform;

/// <summary>Real input on Windows: the cursor and synthetic mouse and keyboard events of user32.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsDesktopInput : IDesktopInput
{
    private const uint KeyUpFlag = 2;

    public WindowsDesktopInput() => _ = SetProcessDPIAware();

    public bool Focus(Process game)
    {
        IntPtr h = game.MainWindowHandle;
        if (IsIconic(h))
        {
            _ = ShowWindow(h, 9);
        }
        // A synthetic Alt press lets a background process take the foreground.
        Key("alt", true);
        Key("alt", false);
        _ = SetForegroundWindow(h);
        Thread.Sleep(300);
        return GetForegroundWindow() == h;
    }

    public (int X, int Y) ToScreen(Process game, int x, int y)
    {
        Point p = new() { X = x, Y = y };
        _ = ClientToScreen(game.MainWindowHandle, ref p);
        return (p.X, p.Y);
    }

    public void MoveTo((int X, int Y) screen) => _ = SetCursorPos(screen.X, screen.Y);

    public void Button(bool right, bool down) =>
        mouse_event(right ? (down ? 0x0008u : 0x0010u) : (down ? 0x0002u : 0x0004u), 0, 0, 0, UIntPtr.Zero);

    public void Wheel(bool up) => mouse_event(0x0800, 0, 0, up ? 120 : -120, UIntPtr.Zero);

    public void Key(string name, bool down)
    {
        byte vk = VirtualKey(name);
        keybd_event(vk, (byte)MapVirtualKey(vk, 0), down ? 0 : KeyUpFlag, UIntPtr.Zero);
    }

    private static byte VirtualKey(string name) => name switch
    {
        "shift" => 0x10,
        "ctrl" => 0x11,
        "alt" => 0x12,
        "escape" => 0x1B,
        "enter" => 0x0D,
        "space" => 0x20,
        "tab" => 0x09,
        _ when name.Length == 1 => (byte)char.ToUpperInvariant(name[0]),
        _ => (byte)(0x6F + int.Parse(name[1..], System.Globalization.CultureInfo.InvariantCulture)),
    };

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
