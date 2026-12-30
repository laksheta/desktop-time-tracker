using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTimeTracker
{
    internal static class Checks
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string path = Path.Combine(Path.GetTempPath(), "DesktopTimeTracker-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            try
            {
                if (args.Length > 0 && args[0] == "--memory")
                {
                    using (var tracker = new Tracker(true, path))
                    using (var stop = new System.Windows.Forms.Timer { Interval = 25000 })
                    {
                        stop.Tick += delegate { tracker.ExitThread(); };
                        stop.Start();
                        Application.Run(tracker);
                    }
                }
                else
                {
                    CheckClock(path);
                    CheckDualMonitorPolicy();
                    CheckStackedChart();
                    if (args.Contains("--integration"))
                        CheckWindows(Path.Combine(path, "windows"));
                    if (args.Contains("--capture"))
                        CaptureDashboard(Path.Combine(path, "demo"), args.Contains("--month") ? 30 : 1);
                }
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
            finally
            {
                Directory.Delete(path, true);
            }
        }

        private static void CheckClock(string path)
        {
            var history = new History(path);
            var clock = new ActivityClock();
            var game = new AppIdentity("game", "Game");
            var discord = new AppIdentity("discord", "Discord");
            var start = new DateTime(2026, 6, 18, 10, 0, 0, DateTimeKind.Utc);
            Require(clock.Observe(game, start) == null, "first observation does not create a visit");
            history.Append(clock.Checkpoint(start.AddMinutes(30)));
            history.Append(clock.Observe(discord, start.AddMinutes(40)));
            history.Append(clock.Observe(game, start.AddMinutes(45)));
            history.Append(clock.Observe(null, start.AddMinutes(65)));
            Require(clock.Snapshot(start.AddMinutes(75)) == null, "paused time is omitted");

            var reload = new History(path);
            var visits = reload.Read(start, start.AddHours(2), null);
            Require(visits.Count == 3, "continued checkpoints join without joining separate visits");
            Require(Total(visits, game) == 60 * 60, "game shows 60 minutes");
            Require(Total(visits, discord) == 5 * 60, "Discord shows 5 minutes");
            Require(reload.Read(start.AddMinutes(35), start.AddMinutes(50), null).Count == 3,
                "selected range includes visits that cross its boundaries");

            DateTime midnight = start.Date.AddDays(1);
            history.Append(new Visit(game, midnight.AddSeconds(-10), midnight.AddSeconds(10)));
            File.AppendAllText(Path.Combine(path, midnight.AddDays(-1).ToString("yyyy-MM-dd") + ".tsv"), "partial");
            history.Append(new Visit(game, midnight, midnight.AddSeconds(1)));
            Require(Total(reload.Read(midnight, midnight.AddDays(1), null), game) == 11,
                "UTC midnight and interrupted rows");
            Console.WriteLine("PASS totals, separate visits, pause, reload, midnight, and interrupted records");
        }

        private static void CheckDualMonitorPolicy()
        {
            var edge = new IntPtr(100);
            var game = new IntPtr(200);

            Require(DualMonitorPolicy.ResolveActiveWindow(edge, IntPtr.Zero, TimeSpan.FromSeconds(30), TimeSpan.Zero) == edge,
                "single monitor or no fullscreen window keeps foreground app");
            Require(DualMonitorPolicy.ResolveActiveWindow(edge, game, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(1)) == game,
                "recent controller input credits fullscreen game on other monitor");
            Require(DualMonitorPolicy.ResolveActiveWindow(edge, game, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(45)) == edge,
                "active keyboard/mouse input on second monitor credits foreground app");
            Require(DualMonitorPolicy.ResolveActiveWindow(edge, game, TimeSpan.FromSeconds(12), TimeSpan.MaxValue) == edge,
                "idle keyboard/mouse without controller activity keeps focused app on second monitor");
            Require(DualMonitorPolicy.EffectiveIdle(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5)) == TimeSpan.FromSeconds(5),
                "controller activity prevents inactivity pause");
            Require(DualMonitorPolicy.EffectiveIdle(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(8)) == TimeSpan.FromMinutes(8),
                "effective idle uses most recent input source");
            Console.WriteLine("PASS dual-monitor fullscreen and controller activity policy");
        }

        private static void CheckStackedChart()
        {
            var apps = new List<AppIdentity>
            {
                new AppIdentity("a1", "App 1"),
                new AppIdentity("a2", "App 2"),
                new AppIdentity("a3", "App 3"),
                new AppIdentity("a4", "App 4"),
                new AppIdentity("a5", "App 5"),
                new AppIdentity("a6", "App 6")
            };
            DateTime day = new DateTime(2026, 6, 18, 0, 0, 0, DateTimeKind.Local);
            DateTime slotStart = day.AddHours(10).ToUniversalTime();
            var visits = new List<Visit>
            {
                new Visit(apps[0], slotStart, slotStart.AddMinutes(15)),
                new Visit(apps[2], slotStart.AddMinutes(15), slotStart.AddMinutes(25)),
                new Visit(apps[5], slotStart.AddMinutes(25), slotStart.AddMinutes(30))
            };

            using (var chart = new UsageChart())
            {
                chart.SetRange(day, 1, visits, apps);
                var segs = chart.GetSlotSegments(10);
                Require(segs.Count == 3, "stacked slot splits time across distinct apps");
                Require(segs[0].ColorIndex == 0 && segs[0].Name == "App 1" && Math.Abs(segs[0].Minutes - 15) < 0.01,
                    "first segment uses rank-0 color and minutes");
                Require(segs[1].ColorIndex == 2 && segs[1].Name == "App 3" && Math.Abs(segs[1].Minutes - 10) < 0.01,
                    "second segment uses rank-2 color and minutes");
                Require(segs[2].ColorIndex == UsageRing.PaletteCount && segs[2].Name == "Other" && Math.Abs(segs[2].Minutes - 5) < 0.01,
                    "sixth+ app rolls into Other bucket");
                Require(chart.GetSlotSegments(9).Count == 0, "empty slot has no segments");
            }
            Console.WriteLine("PASS stacked bar chart per-app split and Other bucket");
        }

        private static double Total(IEnumerable<Visit> visits, AppIdentity app)
        {
            return visits.Where(visit => visit.App.Key == app.Key).Sum(visit => (visit.End - visit.Start).TotalSeconds);
        }

        private static void CheckWindows(string path)
        {
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            using (var first = Process.Start(Path.Combine(folder, "ProbeA.exe")))
            using (var second = Process.Start(Path.Combine(folder, "ProbeB.exe")))
            {
                try
                {
                    IntPtr a = WaitForWindow(first);
                    IntPtr b = WaitForWindow(second);
                    var windows = new WindowsActivity();
                    var firstApp = windows.Identify(a);
                    var secondApp = windows.Identify(b);
                    Require(firstApp != null && secondApp != null && firstApp.Key != secondApp.Key, "identify both Windows apps");
                    IntPtr foreground = a;
                    DateTime start = DateTime.UtcNow;
                    DateTime lockedAt;
                    DateTime unlockedAt;
                    using (var tracker = new Tracker(true, path, delegate { return foreground; },
                        delegate { return IntPtr.Zero; }, delegate { return TimeSpan.Zero; },
                        delegate { return TimeSpan.MaxValue; }))
                    {
                        Pump(825);
                        foreground = b;
                        SendMessage(b, 0x8002, IntPtr.Zero, IntPtr.Zero);
                        Pump(640);
                        foreground = a;
                        SendMessage(a, 0x8002, IntPtr.Zero, IntPtr.Zero);
                        Pump(790);

                        IntPtr window = FindWindow(null, "DesktopTimeTracker.BackgroundWindow");
                        Require(window != IntPtr.Zero, "tracking window created");
                        SendMessage(window, 0x02b1, new IntPtr(7), IntPtr.Zero);
                        lockedAt = DateTime.UtcNow;
                        Pump(1350);
                        unlockedAt = DateTime.UtcNow;
                        SendMessage(window, 0x02b1, new IntPtr(8), IntPtr.Zero);
                        Pump(625);
                        SendMessage(window, 0x0011, IntPtr.Zero, IntPtr.Zero);
                    }

                    var visits = new History(Path.Combine(path, "history")).Read(start, DateTime.UtcNow, null);
                    double firstTime = Total(visits, firstApp);
                    double secondTime = Total(visits, secondApp);
                    Require(visits.Count(visit => visit.App.Key == firstApp.Key) >= 3, "two switches and a lock separate app A visits");
                    Require(firstTime >= 1.0 && firstTime < 2.8, "app A measured time across its visits");
                    Require(!visits.Any(visit => visit.Start < unlockedAt && visit.End > lockedAt),
                        "nothing recorded during the simulated lock");
                    Require(secondTime >= 0.45 && secondTime < 1.1, "quick app B visit captured below the sampling interval");
                    Console.WriteLine("PASS Windows foreground hook and lock message ({0:F2}s app A, {1:F2}s app B)",
                        firstTime, secondTime);

                    string dualPath = Path.Combine(path, "dual");
                    DateTime dualStart = DateTime.UtcNow;
                    using (var tracker = new Tracker(true, dualPath,
                        delegate { return b; },
                        delegate { return a; },
                        delegate { return TimeSpan.FromSeconds(4); },
                        delegate { return TimeSpan.FromSeconds(1); }))
                    {
                        Pump(450);
                        IntPtr window = FindWindow(null, "DesktopTimeTracker.BackgroundWindow");
                        if (window != IntPtr.Zero)
                            SendMessage(window, 0x0011, IntPtr.Zero, IntPtr.Zero);
                    }

                    var dualVisits = new History(Path.Combine(dualPath, "history")).Read(dualStart, DateTime.UtcNow, null);
                    double dualGameTime = Total(dualVisits, firstApp);
                    double dualBrowserTime = Total(dualVisits, secondApp);
                    Require(dualGameTime >= 0.35 && dualBrowserTime == 0,
                        "dual-monitor fullscreen game with controller activity is credited instead of focused browser");
                    Console.WriteLine("PASS dual-monitor controller integration ({0:F2}s game, {1:F2}s browser)",
                        dualGameTime, dualBrowserTime);
                }
                finally
                {
                    first.CloseMainWindow();
                    second.CloseMainWindow();
                }
            }
        }

        private static void CaptureDashboard(string path, int days)
        {
            var history = new History(path);
            var samples = new[] {
                new AppIdentity("game", "Hades II"), new AppIdentity("edge", "Microsoft Edge"),
                new AppIdentity("editor", "Visual Studio Code"), new AppIdentity("discord", "Discord"),
                new AppIdentity("explorer", "File Explorer")
            };
            DateTime today = DateTime.Today;
            int[,] durations = {
                { 42, 54, 91, 0, 13 }, { 65, 50, 80, 35, 5 }, { 72, 35, 95, 25, 10 },
                { 45, 35, 43, 20, 10 }, { 96, 73, 108, 52, 15 }, { 0, 36, 52, 20, 6 },
                { 45, 57, 23, 13, 8 }
            };
            for (int day = 0; day < 7; day++)
            {
                DateTime local = today.AddDays(day - 6).AddHours(10).AddMinutes(12 + day);
                for (int index = 0; index < samples.Length; index++)
                {
                    int minutes = durations[day, index];
                    if (minutes == 0)
                        continue;
                    DateTime from = local.ToUniversalTime();
                    history.Append(new Visit(samples[index], from, from.AddMinutes(minutes)));
                    local = local.AddMinutes(minutes + 12);
                }
            }

            var ranges = new List<Tuple<DateTime, DateTime>>();
            using (var dashboard = new Dashboard(
                delegate(DateTime from, DateTime to)
                {
                    ranges.Add(Tuple.Create(from, to));
                    return history.Read(from, to, null);
                },
                delegate { return "Tracking"; }, delegate { return false; }, delegate { },
                path, 0, delegate { }, delegate { return false; }, delegate { }))
            {
                dashboard.Show();
                foreach (int count in new[] { 1, 7, 30 })
                {
                    dashboard.SelectRange(count);
                    var range = ranges[ranges.Count - 1];
                    Require(range.Item1.ToLocalTime() == today.AddDays(1 - count) &&
                        range.Item2.ToLocalTime() == today.AddDays(1), "correct dashboard date range: " + count);
                }
                Console.WriteLine("PASS Today, Last 7 days, and Last 30 days range boundaries");
                dashboard.SelectRange(days);
                Pump(200);
                Require(!dashboard.IsDetailVisible, "app history panel stays hidden until an app is selected");
                dashboard.SelectApp("edge");
                Pump(100);
                Require(dashboard.IsDetailVisible, "selecting an app opens the app history panel");
                dashboard.ClearSelection();
                Pump(100);
                Require(!dashboard.IsDetailVisible, "clearing selection collapses the app history panel");

                dashboard.Chart.SetHoveredIndex(11);
                Require(dashboard.Chart.HoveredIndex == 11, "hover index updates on chart");
                Require(dashboard.Chart.FormatSlotLabel(11) == "11:00 – 12:00", "hourly hover label formats slot range");
                var slot11 = dashboard.Chart.GetSlotSegments(11);
                Require(slot11.Count == 2 && Math.Abs(slot11.Sum(s => s.Minutes) - 48.0) < 0.01,
                    "11:00 slot stacks two apps totaling 48 minutes");
                Require(dashboard.Chart.GetSlotSegments(12).Count == 3,
                    "12:00 slot stacks three apps");
                Require(UsageChart.FormatSlotDuration(0) == "No activity", "empty slot formats as No activity");
                Require(UsageChart.FormatSlotDuration(42) == "42 min", "active slot formats tracked duration");
                Console.WriteLine("PASS collapsible app history panel, stacked bars, and bar chart hover state");

                Pump(250);
                using (Graphics display = dashboard.CreateGraphics())
                using (var image = new Bitmap(dashboard.Width, dashboard.Height))
                {
                    image.SetResolution(display.DpiX, display.DpiY);
                    dashboard.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dashboard.png"), ImageFormat.Png);
                    Console.WriteLine("Captured dashboard at {0} × {1}, {2} DPI", image.Width, image.Height, display.DpiX);
                }
            }
        }

        private static IntPtr WaitForWindow(Process process)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < 5000)
            {
                process.Refresh();
                if (process.MainWindowHandle != IntPtr.Zero)
                    return process.MainWindowHandle;
                Pump(30);
            }
            throw new InvalidOperationException("The foreground test window did not open.");
        }

        private static void Pump(int milliseconds)
        {
            var timeout = Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                Thread.Sleep(8);
            }
            while (timeout.ElapsedMilliseconds < milliseconds);
        }

        private static void Require(bool condition, string check)
        {
            if (!condition)
                throw new InvalidOperationException("Failed check: " + check);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string window);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
