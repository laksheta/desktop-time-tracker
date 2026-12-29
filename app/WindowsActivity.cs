using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace DesktopTimeTracker
{
    internal sealed class WindowsActivity
    {
        private readonly Dictionary<string, AppIdentity> apps =
            new Dictionary<string, AppIdentity>(StringComparer.OrdinalIgnoreCase);
        private readonly uint ownProcess;
        private readonly StringBuilder buffer = new StringBuilder(1024);

        private const int SmCMonitors = 80;
        private const uint MonitorDefaultToNull = 0;
        private const uint MonitorDefaultToNearest = 2;
        private const int GwlExStyle = -20;
        private const int WsExToolWindow = 0x00000080;
        private const int DwmwaCloaked = 14;
        private const uint Th32csSnapProcess = 0x00000002;
        private const int FullscreenTolerance = 2;

        internal const uint ForegroundEvent = 3;
        internal delegate void WinEvent(IntPtr hook, uint type, IntPtr window, int objectId,
            int childId, uint thread, uint eventTick);
        private delegate bool EnumWindow(IntPtr window, IntPtr parameter);

        public WindowsActivity()
        {
            using (var process = Process.GetCurrentProcess())
                ownProcess = (uint)process.Id;
        }

        public AppIdentity Identify(IntPtr window)
        {
            if (window == IntPtr.Zero)
                return null;

            buffer.Clear();
            GetClassName(window, buffer, buffer.Capacity);
            string windowClass = buffer.ToString();
            if (IsShellClass(windowClass))
                return null;

            uint process;
            GetWindowThreadProcessId(window, out process);
            if (process == 0 || process == ownProcess)
                return null;

            string path = ProcessPath(process);
            if (path == null)
                return IdentifyFromSnapshot(process);

            if (String.Equals(Path.GetFileName(path), "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                string childPath = null;
                EnumChildWindows(window, delegate(IntPtr child, IntPtr parameter)
                {
                    uint childProcess;
                    GetWindowThreadProcessId(child, out childProcess);
                    if (childProcess == 0 || childProcess == process)
                        return true;

                    childPath = ProcessPath(childProcess);
                    return childPath == null;
                }, IntPtr.Zero);
                if (childPath == null)
                    return null;

                path = childPath;
            }

            AppIdentity identity;
            if (apps.TryGetValue(path, out identity))
                return identity;

            string executable = Path.GetFileNameWithoutExtension(path);
            if (IsIgnoredExecutable(executable))
                return null;

            string name = executable;
            try
            {
                var version = FileVersionInfo.GetVersionInfo(path);
                if (!String.IsNullOrWhiteSpace(version.FileDescription))
                    name = version.FileDescription;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            return CacheIdentity(path, path, name);
        }

        public IntPtr FindFullscreenOnOtherMonitor(IntPtr foregroundWindow)
        {
            if (GetSystemMetrics(SmCMonitors) <= 1)
                return IntPtr.Zero;

            IntPtr fgMonitor = IntPtr.Zero;
            if (foregroundWindow != IntPtr.Zero)
            {
                fgMonitor = MonitorFromWindow(foregroundWindow, MonitorDefaultToNearest);
                Rect fgRect;
                MonitorInfo fgInfo;
                if (fgMonitor != IntPtr.Zero &&
                    GetWindowRect(foregroundWindow, out fgRect) &&
                    TryGetMonitorInfo(fgMonitor, out fgInfo) &&
                    CoversMonitor(fgRect, fgInfo.Monitor))
                {
                    return IntPtr.Zero;
                }
            }

            IntPtr found = IntPtr.Zero;
            var coveredMonitors = new HashSet<IntPtr>();
            EnumWindows(delegate(IntPtr window, IntPtr parameter)
            {
                if (window == IntPtr.Zero || window == foregroundWindow)
                    return true;
                if (!IsWindowVisible(window) || IsIconic(window))
                    return true;

                int exStyle = GetWindowLong(window, GwlExStyle);
                if ((exStyle & WsExToolWindow) != 0)
                    return true;

                int cloaked;
                if (DwmGetWindowAttribute(window, DwmwaCloaked, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;

                uint process;
                GetWindowThreadProcessId(window, out process);
                if (process == 0 || process == ownProcess)
                    return true;

                buffer.Clear();
                GetClassName(window, buffer, buffer.Capacity);
                string windowClass = buffer.ToString();
                if (IsShellClass(windowClass) || windowClass == "Windows.UI.Core.CoreWindow")
                    return true;

                Rect rect;
                if (!GetWindowRect(window, out rect))
                    return true;
                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;
                if (width <= 0 || height <= 0)
                    return true;

                IntPtr monitor = MonitorFromWindow(window, MonitorDefaultToNull);
                if (monitor == IntPtr.Zero || monitor == fgMonitor || coveredMonitors.Contains(monitor))
                    return true;

                MonitorInfo info;
                if (!TryGetMonitorInfo(monitor, out info))
                    return true;

                if (CoversMonitor(rect, info.Monitor))
                {
                    found = window;
                    return false;
                }

                long monitorArea = (long)(info.Monitor.Right - info.Monitor.Left) * (info.Monitor.Bottom - info.Monitor.Top);
                long windowArea = (long)width * height;
                if (monitorArea > 0 && windowArea * 2 >= monitorArea)
                    coveredMonitors.Add(monitor);

                return true;
            }, IntPtr.Zero);

            return found;
        }

        private AppIdentity IdentifyFromSnapshot(uint process)
        {
            string exeName = ProcessImageNameFromSnapshot(process);
            if (String.IsNullOrWhiteSpace(exeName))
                return null;

            string cacheKey = "snapshot:" + exeName;
            AppIdentity identity;
            if (apps.TryGetValue(cacheKey, out identity))
                return identity;

            string executable = Path.GetFileNameWithoutExtension(exeName);
            if (IsIgnoredExecutable(executable) ||
                String.Equals(executable, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                return null;

            return CacheIdentity(cacheKey, exeName, executable);
        }

        private AppIdentity CacheIdentity(string cacheKey, string hashSource, string name)
        {
            // Keep paths, which may contain account names, out of the journal.
            string key;
            using (var hash = SHA256.Create())
                key = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(hashSource.ToUpperInvariant())));
            var identity = new AppIdentity(key, name.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim());

            if (apps.Count >= 256)
                apps.Clear();
            apps[cacheKey] = identity;
            return identity;
        }

        private static bool IsShellClass(string windowClass)
        {
            return windowClass == "Progman" || windowClass == "WorkerW" ||
                windowClass == "Shell_TrayWnd" || windowClass == "Shell_SecondaryTrayWnd";
        }

        private static bool IsIgnoredExecutable(string executable)
        {
            return String.Equals(executable, "LockApp", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(executable, "LogonUI", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryGetMonitorInfo(IntPtr monitor, out MonitorInfo info)
        {
            info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            return GetMonitorInfo(monitor, ref info);
        }

        private static bool CoversMonitor(Rect window, Rect monitor)
        {
            return window.Left <= monitor.Left + FullscreenTolerance &&
                window.Top <= monitor.Top + FullscreenTolerance &&
                window.Right >= monitor.Right - FullscreenTolerance &&
                window.Bottom >= monitor.Bottom - FullscreenTolerance;
        }

        private static string ProcessImageNameFromSnapshot(uint processId)
        {
            IntPtr snapshot = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
            if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
                return null;

            try
            {
                var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf(typeof(ProcessEntry32)) };
                if (!Process32First(snapshot, ref entry))
                    return null;

                do
                {
                    if (entry.ProcessId == processId)
                        return entry.ExeFile;
                }
                while (Process32Next(snapshot, ref entry));
                return null;
            }
            finally
            {
                CloseHandle(snapshot);
            }
        }

        private string ProcessPath(uint process)
        {
            IntPtr handle = OpenProcess(0x1000, false, process);
            if (handle == IntPtr.Zero)
                return null;

            try
            {
                buffer.Clear();
                int size = buffer.Capacity;
                return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        public static TimeSpan InputIdle()
        {
            var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            return GetLastInputInfo(ref input)
                ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - input.Tick))
                : TimeSpan.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput
        {
            public uint Size;
            public uint Tick;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public Rect Monitor;
            public Rect Work;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry32
        {
            public uint Size;
            public uint Usage;
            public uint ProcessId;
            public IntPtr DefaultHeapId;
            public uint ModuleId;
            public uint Threads;
            public uint ParentProcessId;
            public int PriorityClassBase;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string ExeFile;
        }

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        internal static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module,
            WinEvent callback, uint process, uint thread, uint flags);

        [DllImport("user32.dll")]
        internal static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int size);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindow callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr window, EnumWindow callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LastInput input);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint process);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll")]
        private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry32 entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry32 entry);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }

    internal sealed class GamepadActivity
    {
        private const uint JoyReturnAll = 0x000000FF;
        private readonly long[] xinputSignatures = new long[4];
        private readonly bool[] xinputConnected = new bool[4];
        private readonly long[] joySignatures = new long[8];
        private readonly bool[] joyConnected = new bool[8];
        private bool xinputUnavailable;
        private bool winmmUnavailable;
        private DateTime lastActivityUtc = DateTime.MinValue;

        public TimeSpan Idle(DateTime now)
        {
            bool changed = false;
            if (!xinputUnavailable)
                changed |= PollXInput();
            if (!winmmUnavailable)
                changed |= PollWinMm();

            if (changed)
                lastActivityUtc = now;

            if (lastActivityUtc == DateTime.MinValue || now < lastActivityUtc)
                return TimeSpan.MaxValue;

            return now - lastActivityUtc;
        }

        private bool PollXInput()
        {
            bool changed = false;
            try
            {
                for (uint slot = 0; slot < 4; slot++)
                {
                    XInputState state;
                    if (XInputGetState(slot, out state) == 0)
                    {
                        long signature = Signature(state.Gamepad);
                        if (xinputConnected[slot] && signature != xinputSignatures[slot])
                            changed = true;
                        xinputConnected[slot] = true;
                        xinputSignatures[slot] = signature;
                    }
                    else
                    {
                        xinputConnected[slot] = false;
                    }
                }
            }
            catch (DllNotFoundException) { xinputUnavailable = true; }
            catch (EntryPointNotFoundException) { xinputUnavailable = true; }
            return changed;
        }

        private bool PollWinMm()
        {
            bool changed = false;
            try
            {
                uint count = joyGetNumDevs();
                if (count > 8)
                    count = 8;

                var info = new JoyInfoEx
                {
                    Size = (uint)Marshal.SizeOf(typeof(JoyInfoEx)),
                    Flags = JoyReturnAll
                };
                for (uint slot = 0; slot < count; slot++)
                {
                    if (joyGetPosEx(slot, ref info) == 0)
                    {
                        long signature = Signature(info);
                        if (joyConnected[slot] && signature != joySignatures[slot])
                            changed = true;
                        joyConnected[slot] = true;
                        joySignatures[slot] = signature;
                    }
                    else
                    {
                        joyConnected[slot] = false;
                    }
                }
            }
            catch (DllNotFoundException) { winmmUnavailable = true; }
            catch (EntryPointNotFoundException) { winmmUnavailable = true; }
            return changed;
        }

        // Quantize analog sticks and triggers so resting stick drift does not look like active input.
        private static long Signature(XInputGamepad pad)
        {
            long hash = pad.Buttons;
            hash = (hash * 31) ^ (pad.LeftTrigger >> 4);
            hash = (hash * 31) ^ (pad.RightTrigger >> 4);
            hash = (hash * 31) ^ ((pad.ThumbLX + 32768) >> 12);
            hash = (hash * 31) ^ ((pad.ThumbLY + 32768) >> 12);
            hash = (hash * 31) ^ ((pad.ThumbRX + 32768) >> 12);
            hash = (hash * 31) ^ ((pad.ThumbRY + 32768) >> 12);
            return hash;
        }

        private static long Signature(JoyInfoEx info)
        {
            long hash = info.Buttons;
            hash = (hash * 31) ^ info.POV;
            hash = (hash * 31) ^ (info.Xpos >> 11);
            hash = (hash * 31) ^ (info.Ypos >> 11);
            hash = (hash * 31) ^ (info.Zpos >> 11);
            hash = (hash * 31) ^ (info.Rpos >> 11);
            return hash;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputGamepad
        {
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short ThumbLX;
            public short ThumbLY;
            public short ThumbRX;
            public short ThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputState
        {
            public uint PacketNumber;
            public XInputGamepad Gamepad;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JoyInfoEx
        {
            public uint Size;
            public uint Flags;
            public uint Xpos;
            public uint Ypos;
            public uint Zpos;
            public uint Rpos;
            public uint Upos;
            public uint Vpos;
            public uint Buttons;
            public uint ButtonNumber;
            public uint POV;
            public uint Reserved1;
            public uint Reserved2;
        }

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetState(uint userIndex, out XInputState state);

        [DllImport("winmm.dll")]
        private static extern uint joyGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern uint joyGetPosEx(uint joyId, ref JoyInfoEx info);
    }

    internal static class DualMonitorPolicy
    {
        internal static readonly TimeSpan GamepadActiveWindow = TimeSpan.FromSeconds(15);
        internal static readonly TimeSpan KeyboardMouseFocusGrace = TimeSpan.FromSeconds(10);

        public static IntPtr ResolveActiveWindow(
            IntPtr foregroundWindow,
            IntPtr otherMonitorFullscreenWindow,
            TimeSpan keyboardMouseIdle,
            TimeSpan gamepadIdle)
        {
            if (otherMonitorFullscreenWindow == IntPtr.Zero)
                return foregroundWindow;

            if (foregroundWindow == IntPtr.Zero)
                return otherMonitorFullscreenWindow;

            if (gamepadIdle <= GamepadActiveWindow && gamepadIdle <= keyboardMouseIdle)
                return otherMonitorFullscreenWindow;

            if (keyboardMouseIdle >= KeyboardMouseFocusGrace)
                return otherMonitorFullscreenWindow;

            return foregroundWindow;
        }

        public static TimeSpan EffectiveIdle(TimeSpan keyboardMouseIdle, TimeSpan gamepadIdle)
        {
            return gamepadIdle < keyboardMouseIdle ? gamepadIdle : keyboardMouseIdle;
        }
    }
}
