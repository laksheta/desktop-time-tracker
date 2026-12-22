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
            if (windowClass == "Progman" || windowClass == "WorkerW" ||
                windowClass == "Shell_TrayWnd" || windowClass == "Shell_SecondaryTrayWnd")
                return null;

            uint process;
            GetWindowThreadProcessId(window, out process);
            if (process == 0 || process == ownProcess)
                return null;

            string path = ProcessPath(process);
            if (path == null)
                return null;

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
            if (String.Equals(executable, "LockApp", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(executable, "LogonUI", StringComparison.OrdinalIgnoreCase))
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

            // Keep paths, which may contain account names, out of the journal.
            string key;
            using (var hash = SHA256.Create())
                key = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
            identity = new AppIdentity(key, name.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim());

            if (apps.Count >= 256)
                apps.Clear();
            apps[path] = identity;
            return identity;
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
        private static extern bool EnumChildWindows(IntPtr window, EnumWindow callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LastInput input);

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint process);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
