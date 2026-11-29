using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace OniProbe
{
    /// <summary>
    /// Background mode: the game never takes the desktop focus, for the whole session (oniprobe.ps1 only watches while
    /// it starts a game). Three layers:
    /// 1. At the source: Moono's window calls that activate (GLFW maximise, restore, show, focus, request attention,
    ///    through Brutal.GlfwApi.Glfw.PInvoke) are patched: maximise, focus and attention do nothing, restore and show
    ///    become a non-activating show (a minimised window stays minimised).
    /// 2. The game's windows get WS_EX_NOACTIVATE: Windows does not hand them the focus when the user minimises or
    ///    closes a window, or clicks them.
    /// 3. A thread checks the foreground every 40 ms for anything left: when it is one of this game's windows, the window
    ///    goes behind all others and the focus goes back to the window the user had (the foreground process may set the
    ///    foreground; one in the background may not), else the window is minimised. Other harness games (same
    ///    executable) never count as "the user's window". It runs off the main thread, so it also acts while the game loads.
    /// The launch itself (before mods load) is oniprobe.ps1's: started through WMI, minimised, Moono's --no-focus.
    /// Off with -KeepOnTop (focusGuard=0) or <c>focusguard?on=0</c>; the patches then pass every call through.
    /// </summary>
    internal static class FocusGuard
    {
        public static volatile bool Enabled;
        /// <summary>May minimise as a last resort (off with -NoMinimize: Moono ignores size changes while minimised).</summary>
        public static volatile bool MayMinimise = true;
        private static int grabs;
        private static Thread thread;
        private static uint ownPid;
        private static string ownName = "";
        private static IntPtr userWindow;
        private static uint lastPid;
        private static bool lastPidIsGame;
        private static int tick;
        private static bool warned;

        public static int Grabs => Volatile.Read(ref grabs);

        public static string Report => "focus_guard=" + (Enabled ? "on" : "off") + " focus_grabs=" + Grabs + " window_calls_blocked=" + Volatile.Read(ref blocked) +
            (patched ? "" : " (window calls not patched)");

        private static int blocked;
        private static bool patched;
        private static MethodInfo win32Window;

        /// <summary>Patches Moono's GLFW window calls (layer 1). Under the original Unity player the type is absent: nothing.</summary>
        public static void PatchWindowCalls(Harmony harmony)
        {
            Type pinvoke = AccessTools.TypeByName("Brutal.GlfwApi.Glfw+PInvoke");
            if (pinvoke == null)
            {
                return;
            }
            win32Window = AccessTools.Method(pinvoke, "GetWin32Window");
            int n = 0;
            foreach (string name in new[] { "MaximizeWindow", "FocusWindow", "RequestWindowAttention", "RestoreWindow", "ShowWindow" })
            {
                MethodInfo target = AccessTools.Method(pinvoke, name);
                if (target == null)
                {
                    Probe.Warn("focus guard: Glfw.PInvoke." + name + " not found");
                    continue;
                }
                string prefix = name == "RestoreWindow" || name == "ShowWindow" ? nameof(ShowQuietly) : nameof(Skip);
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(FocusGuard), prefix));
                n++;
            }
            patched = n == 5;
        }

        private static bool Skip()
        {
            if (!Enabled)
            {
                return true;
            }
            Interlocked.Increment(ref blocked);
            return false;
        }

        private static bool ShowQuietly(object window)
        {
            if (!Enabled || win32Window == null)
            {
                return true;
            }
            Interlocked.Increment(ref blocked);
            IntPtr h = win32Window.Invoke(null, new[] { window }) is IntPtr handle ? handle : IntPtr.Zero;
            if (h != IntPtr.Zero && !IsIconic(h))
            {
                ShowWindow(h, SwShowNoActivate);
            }
            return false;
        }

        public static void Start(bool enabled, bool mayMinimise)
        {
            Enabled = enabled;
            MayMinimise = mayMinimise;
            if (thread != null)
            {
                return;
            }
            using (Process self = Process.GetCurrentProcess())
            {
                ownPid = (uint)self.Id;
                ownName = self.ProcessName;
            }
            thread = new Thread(Loop) { IsBackground = true, Name = "OniProbe focus guard", Priority = System.Threading.ThreadPriority.AboveNormal };
            thread.Start();
        }

        private static void Loop()
        {
            while (true)
            {
                Thread.Sleep(Enabled ? 40 : 500);
                if (!Enabled)
                {
                    continue;
                }
                try
                {
                    Check();
                }
                catch (Exception e)
                {
                    if (!warned)
                    {
                        warned = true;
                        Probe.Warn("focus guard: " + e.Message);
                    }
                }
            }
        }

        private static void Check()
        {
            if (tick++ % 25 == 0)
            {
                EnumWindows(MarkNoActivate, IntPtr.Zero);
            }
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero)
            {
                return;
            }
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid != ownPid)
            {
                if (fg != userWindow && !IsHarnessGame(pid))
                {
                    userWindow = fg;
                }
                return;
            }
            Interlocked.Increment(ref grabs);
            SetWindowPos(fg, HwndBottom, 0, 0, 0, 0, SwpNoSizeNoMoveNoActivate);
            bool handedBack = userWindow != IntPtr.Zero && IsWindow(userWindow) && IsWindowVisible(userWindow) && !IsIconic(userWindow)
                && SetForegroundWindow(userWindow);
            if (!handedBack && MayMinimise)
            {
                ShowWindow(fg, SwMinimize);
            }
        }

        private static bool IsHarnessGame(uint pid)
        {
            if (pid == lastPid)
            {
                return lastPidIsGame;
            }
            lastPid = pid;
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    lastPidIsGame = string.Equals(p.ProcessName, ownName, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (ArgumentException)
            {
                lastPidIsGame = false;
            }
            catch (InvalidOperationException)
            {
                lastPidIsGame = false;
            }
            return lastPidIsGame;
        }

        private static readonly EnumWindowsProc MarkNoActivate = (h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == ownPid)
            {
                long ex = GetWindowLongPtrW(h, GwlExStyle).ToInt64();
                if ((ex & WsExNoActivate) == 0)
                {
                    SetWindowLongPtrW(h, GwlExStyle, new IntPtr(ex | WsExNoActivate));
                }
            }
            return true;
        };

        /// <summary>The probe's <c>focusguard?on=0|1</c> command.</summary>
        public static string Command(string on)
        {
            if (on == "0" || on == "1")
            {
                Enabled = on == "1";
                Debug.Log(Probe.Tag + "focus guard " + (Enabled ? "on" : "off"));
            }
            return Report;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private static readonly IntPtr HwndBottom = new IntPtr(1);
        private const uint SwpNoSizeNoMoveNoActivate = 0x0001 | 0x0002 | 0x0010;
        private const int SwMinimize = 6;
        private const int SwShowNoActivate = 4;
        private const int GwlExStyle = -20;
        private const long WsExNoActivate = 0x08000000;

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int index);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int index, IntPtr value);
    }
}
