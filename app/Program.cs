using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace DesktopTimeTracker
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool background = Array.IndexOf(args, "--background") >= 0;
            bool firstInstance;
            using (var mutex = new Mutex(true, @"Local\DesktopTimeTracker", out firstInstance))
            {
                if (!firstInstance)
                {
                    if (!background)
                        TrackerWindow.ActivateExisting();
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    using (var tracker = new Tracker(background))
                        Application.Run(tracker);
                }
                catch (IOException exception)
                {
                    MessageBox.Show(exception.Message, "Desktop Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch (UnauthorizedAccessException exception)
                {
                    MessageBox.Show(exception.Message, "Desktop Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }

    internal static class AppIcon
    {
        internal static readonly Icon Value =
            Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
    }

    internal sealed class Tracker : ApplicationContext
    {
        private readonly string folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTimeTracker");
        private readonly ActivityClock clock = new ActivityClock();
        private readonly WindowsActivity windows = new WindowsActivity();
        private readonly GamepadActivity gamepad = new GamepadActivity();
        private readonly Queue<Visit> pending = new Queue<Visit>();
        private readonly History history;
        private readonly Func<IntPtr> foregroundWindow;
        private readonly Func<IntPtr, IntPtr> fullscreenWindow;
        private readonly Func<TimeSpan> inputIdle;
        private readonly Func<DateTime, TimeSpan> gamepadIdle;
        private readonly TrackerWindow messages;
        private readonly WindowsActivity.WinEvent onForeground;
        private readonly IntPtr hook;
        private readonly Timer timer;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private Dashboard dashboard;
        private IntPtr observedWindow;
        private AppIdentity observedApp;
        private bool manuallyPaused;
        private bool locked;
        private bool suspended;
        private bool disconnected;
        private bool idlePaused;
        private DateTime lastSample;
        private DateTime lastCheckpoint;
        private int idleMinutes;
        private string writeError;
        private bool droppedVisits;

        public Tracker(bool background, string dataFolder = null, Func<IntPtr> foregroundWindow = null,
            Func<IntPtr, IntPtr> fullscreenWindow = null, Func<TimeSpan> inputIdle = null,
            Func<DateTime, TimeSpan> gamepadIdle = null)
        {
            folder = dataFolder ?? folder;
            this.foregroundWindow = foregroundWindow ?? WindowsActivity.GetForegroundWindow;
            this.fullscreenWindow = fullscreenWindow ?? windows.FindFullscreenOnOtherMonitor;
            this.inputIdle = inputIdle ?? WindowsActivity.InputIdle;
            this.gamepadIdle = gamepadIdle ?? gamepad.Idle;
            history = new History(Path.Combine(folder, "history"));
            string idleFile = Path.Combine(folder, "idle.txt");
            if (File.Exists(idleFile))
                int.TryParse(File.ReadAllText(idleFile), out idleMinutes);

            messages = new TrackerWindow(ShowDashboard, SetSessionState, SetSuspended, StopTracking);
            onForeground = ForegroundChanged;
            hook = WindowsActivity.SetWinEventHook(WindowsActivity.ForegroundEvent,
                WindowsActivity.ForegroundEvent, IntPtr.Zero, onForeground, 0, 0, 0);

            menu = new ContextMenuStrip();
            menu.Items.Add("Open dashboard", null, delegate { ShowDashboard(); });
            var pause = menu.Items.Add("Pause tracking", null, delegate
            {
                TogglePause();
                RefreshDashboard();
            });
            menu.Opening += delegate { pause.Text = manuallyPaused ? "Resume tracking" : "Pause tracking"; };
            menu.Items.Add("Exit", null, delegate { ExitThread(); });

            tray = new NotifyIcon
            {
                Icon = AppIcon.Value,
                Text = "Desktop Time Tracker",
                ContextMenuStrip = menu,
                Visible = true
            };
            tray.DoubleClick += delegate { ShowDashboard(); };

            lastSample = lastCheckpoint = DateTime.UtcNow;
            timer = new Timer { Interval = 2000 };
            timer.Tick += delegate { Poll(); };
            Poll();
            timer.Start();
            if (!background)
                ShowDashboard();
        }

        private void RefreshDashboard()
        {
            if (dashboard != null && !dashboard.IsDisposed)
                dashboard.RefreshHistory();
        }

        private string Status()
        {
            if (writeError != null)
                return "History write failed. Retrying.";
            if (droppedVisits)
                return "Some activity could not be saved";
            if (manuallyPaused)
                return "Paused";
            if (locked || suspended || disconnected)
                return "Session inactive";
            if (idlePaused)
                return "Paused for inactivity";
            if (hook == IntPtr.Zero)
                return "Tracking with 2-second sampling";
            if (!messages.HasSessionNotifications)
                return "Tracking · lock notifications unavailable";
            return "Tracking";
        }

        private void ShowDashboard()
        {
            if (dashboard == null || dashboard.IsDisposed)
            {
                dashboard = new Dashboard(
                    delegate(DateTime from, DateTime to) { return history.Read(from, to, clock.Snapshot(DateTime.UtcNow)); },
                    Status, delegate { return manuallyPaused; }, TogglePause, folder,
                    idleMinutes, SaveIdle, Startup.Enabled, Startup.Set);
            }

            if (dashboard.WindowState == FormWindowState.Minimized)
                dashboard.WindowState = FormWindowState.Normal;
            dashboard.Show();
            dashboard.Activate();
        }

        private void TogglePause()
        {
            manuallyPaused = !manuallyPaused;
            Poll();
        }

        private void SaveIdle(int minutes)
        {
            File.WriteAllText(Path.Combine(folder, "idle.txt"), minutes.ToString());
            idleMinutes = minutes;
            Poll();
        }

        private void SetSessionState(int change)
        {
            if (change == 7)
                locked = true;
            else if (change == 8)
                locked = false;
            else if (change == 2 || change == 4)
                disconnected = true;
            else if (change == 1 || change == 3)
                disconnected = false;
            else
                return;

            Poll();
        }

        private void SetSuspended(bool value)
        {
            suspended = value;
            Poll();
        }

        private void ForegroundChanged(IntPtr handle, uint kind, IntPtr window, int objectId,
            int childId, uint thread, uint eventTick)
        {
            if (objectId != 0 || childId != 0)
                return;

            DateTime now = DateTime.UtcNow;
            uint delay = unchecked((uint)Environment.TickCount - eventTick);
            if (now < lastSample || now - lastSample > TimeSpan.FromSeconds(45))
            {
                Poll();
                return;
            }

            DateTime switched = delay <= 10000 ? now.AddMilliseconds(-delay) : now;
            Sample(window, switched > lastSample ? switched : lastSample);
        }

        private void Poll()
        {
            DateTime now = DateTime.UtcNow;
            // Discard unobserved time if the process or system was suspended, or the clock moved.
            if (now < lastSample || now - lastSample > TimeSpan.FromSeconds(45))
            {
                Save(clock.Observe(null, lastSample));
                lastCheckpoint = now;
            }

            Sample(foregroundWindow(), now);
            if (now - lastCheckpoint >= TimeSpan.FromSeconds(30))
            {
                Save(clock.Checkpoint(now));
                lastCheckpoint = now;
            }

            WritePending();
        }

        private void Sample(IntPtr window, DateTime now)
        {
            idlePaused = false;
            if (manuallyPaused || locked || suspended || disconnected)
            {
                Save(clock.Observe(null, now));
                observedWindow = IntPtr.Zero;
            }
            else
            {
                TimeSpan keyboardMouseIdle = inputIdle();
                TimeSpan controllerIdle = gamepadIdle(now);
                IntPtr active = DualMonitorPolicy.ResolveActiveWindow(
                    window, fullscreenWindow(window), keyboardMouseIdle, controllerIdle);

                if (active != observedWindow)
                {
                    observedWindow = active;
                    observedApp = windows.Identify(active);
                }

                if (idleMinutes > 0)
                {
                    TimeSpan idle = DualMonitorPolicy.EffectiveIdle(keyboardMouseIdle, controllerIdle);
                    var limit = TimeSpan.FromMinutes(idleMinutes);
                    if (idle > limit)
                    {
                        idlePaused = true;
                        DateTime cutoff = now - (idle - limit);
                        Save(clock.Observe(null, cutoff));
                        lastSample = now;
                        return;
                    }
                }

                Save(clock.Observe(active == IntPtr.Zero ? null : observedApp, now));
            }

            lastSample = now;
        }

        private void Save(Visit visit)
        {
            if (visit == null)
                return;

            if (pending.Count == 1000)
            {
                pending.Dequeue();
                droppedVisits = true;
            }

            pending.Enqueue(visit);
            WritePending();
        }

        private void WritePending()
        {
            while (pending.Count > 0)
            {
                try
                {
                    history.Append(pending.Peek());
                    pending.Dequeue();
                    writeError = null;
                }
                catch (IOException exception)
                {
                    writeError = exception.Message;
                    return;
                }
                catch (UnauthorizedAccessException exception)
                {
                    writeError = exception.Message;
                    return;
                }
            }
        }

        private void StopTracking()
        {
            Save(clock.Observe(null, DateTime.UtcNow));
            WritePending();
        }

        protected override void ExitThreadCore()
        {
            timer.Stop();
            StopTracking();
            if (writeError != null)
                MessageBox.Show("Recent activity could not be saved.\n\n" + writeError,
                    "Desktop Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (hook != IntPtr.Zero)
                    WindowsActivity.UnhookWinEvent(hook);
                messages.Dispose();
                timer.Dispose();
                tray.Dispose();
                menu.Dispose();
                if (dashboard != null)
                    dashboard.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "DesktopTimeTracker";

        public static bool Enabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(Name) != null;
        }

        public static void Set(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled)
                    key.SetValue(Name, "\"" + Application.ExecutablePath + "\" --background");
                else
                    key.DeleteValue(Name, false);
            }
        }
    }

    internal sealed class TrackerWindow : NativeWindow, IDisposable
    {
        private const string WindowName = "DesktopTimeTracker.BackgroundWindow";
        private const int ShowMessage = 0x8001;
        private readonly Action show;
        private readonly Action<int> session;
        private readonly Action<bool> suspend;
        private readonly Action stop;
        public readonly bool HasSessionNotifications;

        public TrackerWindow(Action show, Action<int> session, Action<bool> suspend, Action stop)
        {
            this.show = show;
            this.session = session;
            this.suspend = suspend;
            this.stop = stop;
            CreateHandle(new CreateParams { Caption = WindowName });
            HasSessionNotifications = WTSRegisterSessionNotification(Handle, 0);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == ShowMessage)
                show();
            else if (message.Msg == 0x02b1) // WM_WTSSESSION_CHANGE
                session(message.WParam.ToInt32());
            else if (message.Msg == 0x0218) // WM_POWERBROADCAST
            {
                int value = message.WParam.ToInt32();
                if (value == 4)
                    suspend(true);
                else if (value == 18 || value == 7)
                    suspend(false);
            }
            else if (message.Msg == 0x0011) // WM_QUERYENDSESSION
            {
                stop();
                message.Result = new IntPtr(1);
                return;
            }

            base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (HasSessionNotifications)
                WTSUnRegisterSessionNotification(Handle);
            DestroyHandle();
        }

        public static void ActivateExisting()
        {
            var window = FindWindow(null, WindowName);
            if (window != IntPtr.Zero)
                PostMessage(window, ShowMessage, IntPtr.Zero, IntPtr.Zero);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("wtsapi32.dll")]
        private static extern bool WTSRegisterSessionNotification(IntPtr window, int flags);

        [DllImport("wtsapi32.dll")]
        private static extern bool WTSUnRegisterSessionNotification(IntPtr window);
    }
}
