using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Windows.Forms;

namespace DesktopTimeTracker
{
    internal sealed class Dashboard : Form
    {
        internal static readonly Color Ink = Color.FromArgb(25, 37, 48);
        internal static readonly Color Muted = Color.FromArgb(92, 108, 120);
        internal static readonly Color Accent = Color.FromArgb(0, 107, 96);
        internal static readonly Color AccentSoft = Color.FromArgb(227, 243, 239);
        internal static readonly Color Border = Color.FromArgb(222, 230, 234);
        internal static readonly Color RowDivider = Color.FromArgb(238, 243, 245);
        internal static readonly Color RowSelected = Color.FromArgb(235, 245, 242);
        private static readonly Color Surface = Color.FromArgb(244, 247, 248);

        private readonly Func<DateTime, DateTime, List<Visit>> read;
        private readonly Func<string> getStatus;
        private readonly Func<bool> isPaused;
        private readonly Action togglePause;
        private readonly string dataFolder;
        private readonly Action<int> saveIdle;
        private readonly Func<bool> getStartup;
        private readonly Action<bool> setStartup;
        private readonly DateTimePicker date;
        private readonly Button today;
        private readonly Button week;
        private readonly Button month;
        private readonly Button pause;
        private readonly StatusPill status;
        private readonly UsageRing ring;
        private readonly UsageChart chart;
        private readonly TableLayoutPanel tables;
        private readonly CardPanel appsCard;
        private readonly CardPanel sessionsCard;
        private readonly Label appsHint;
        private readonly Label detailTitle;
        private readonly Label detailSummary;
        private readonly BufferedListView apps;
        private readonly BufferedListView sessions;
        private readonly Font regularFont;
        private readonly Font boldFont;
        private readonly Font smallFont;
        private readonly Timer refresh;
        private List<IGrouping<string, Visit>> usage = new List<IGrouping<string, Visit>>();
        private long totalTicks;
        private string selectedAppKey;
        private int days = 1;
        private int idleMinutes;
        private bool updating;
        private bool settingRange;
        private bool followToday = true;

        public Dashboard(Func<DateTime, DateTime, List<Visit>> read, Func<string> getStatus,
            Func<bool> isPaused, Action togglePause, string dataFolder, int idleMinutes,
            Action<int> saveIdle, Func<bool> getStartup, Action<bool> setStartup)
        {
            this.read = read;
            this.getStatus = getStatus;
            this.isPaused = isPaused;
            this.togglePause = togglePause;
            this.dataFolder = dataFolder;
            this.idleMinutes = idleMinutes;
            this.saveIdle = saveIdle;
            this.getStartup = getStartup;
            this.setStartup = setStartup;

            Text = "Desktop Time Tracker";
            Icon = AppIcon.Value;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(780, 580);
            ClientSize = new Size(946, 640);
            BackColor = Surface;
            ForeColor = Ink;
            Font = SystemFonts.MessageBoxFont;
            KeyPreview = true;

            regularFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 9.5f, FontStyle.Regular);
            boldFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 9.5f, FontStyle.Bold);
            smallFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 8.5f, FontStyle.Regular);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 12), RowCount = 4, ColumnCount = 1 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 198));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            Controls.Add(layout);

            var header = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 2, Margin = Padding.Empty };
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.Controls.Add(header, 0, 0);
            header.Controls.Add(LabelFor("Desktop Time Tracker", 20, true, Ink), 0, 0);

            status = new StatusPill { Anchor = AnchorStyles.Right, Margin = new Padding(0, 6, 0, 4) };
            header.Controls.Add(status, 1, 0);

            var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 2, 0, 0) };
            today = ActionButton("Today");
            today.Click += delegate { SetRange(1); };
            week = ActionButton("Last 7 days");
            week.Click += delegate { SetRange(7); };
            month = ActionButton("Last 30 days");
            month.Click += delegate { SetRange(30); };
            date = new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom, CustomFormat = "MMM d, yyyy", Width = 130,
                Margin = new Padding(8, 5, 0, 0), MinDate = new DateTime(2000, 1, 1),
                Value = DateTime.Today, MaxDate = DateTime.Today, AccessibleName = "History end date"
            };
            date.ValueChanged += delegate
            {
                if (settingRange)
                    return;
                followToday = date.Value.Date == DateTime.Today;
                RefreshHistory();
            };
            filters.Controls.Add(today);
            filters.Controls.Add(week);
            filters.Controls.Add(month);
            filters.Controls.Add(date);
            header.Controls.Add(filters, 0, 1);
            header.SetColumnSpan(filters, 2);

            var overview = new CardPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.White,
                Padding = new Padding(16, 12, 16, 10), Margin = new Padding(0, 0, 0, 12)
            };
            overview.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 198));
            overview.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.Controls.Add(overview, 0, 1);
            ring = new UsageRing { Dock = DockStyle.Fill, Margin = Padding.Empty };
            overview.Controls.Add(ring, 0, 0);
            chart = new UsageChart { Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0) };
            overview.Controls.Add(chart, 1, 0);

            tables = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            tables.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tables.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));
            layout.Controls.Add(tables, 0, 2);

            apps = MakeAppsList();
            apps.SelectedIndexChanged += delegate
            {
                if (updating)
                    return;
                selectedAppKey = apps.SelectedItems.Count > 0 ? apps.SelectedItems[0].Tag as string : null;
                ShowSessions();
            };

            appsHint = LabelFor("Click an app to view history", 8.5f, false, Muted);
            appsHint.TextAlign = ContentAlignment.MiddleRight;
            appsCard = MakeAppsCard(apps, appsHint);
            tables.Controls.Add(appsCard, 0, 0);

            detailTitle = LabelFor("App history", 11.5f, true, Ink);
            detailSummary = LabelFor("", 8.5f, false, Muted);
            detailSummary.TextAlign = ContentAlignment.MiddleRight;
            sessions = MakeSessionsList();
            sessionsCard = MakeSessionsCard(detailTitle, detailSummary, sessions, ClearSelection);
            sessionsCard.Visible = false;
            tables.Controls.Add(sessionsCard, 1, 0);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
                Margin = new Padding(0, 8, 0, 0), WrapContents = false
            };
            var settings = ActionButton("Settings");
            settings.Margin = new Padding(6, 2, 0, 2);
            settings.Click += delegate { OpenSettings(); };
            pause = ActionButton("Pause tracking");
            pause.Margin = new Padding(0, 2, 0, 2);
            pause.Click += delegate { this.togglePause(); RefreshHistory(); };
            footer.Controls.Add(settings);
            footer.Controls.Add(pause);
            layout.Controls.Add(footer, 0, 3);

            refresh = new Timer { Interval = 15000 };
            refresh.Tick += delegate
            {
                if (Visible && WindowState != FormWindowState.Minimized)
                    RefreshHistory();
            };
            DpiChanged += delegate { ApplyDpiMetrics(); };
            Shown += delegate { ApplyDpiMetrics(); RefreshHistory(); refresh.Start(); };
        }

        private void ApplyDpiMetrics()
        {
            float scale = this.CreateGraphicsDpi() / 96f;
            SetListRowHeight(apps, Math.Max(20, (int)Math.Round(30 * scale)));
            SetListRowHeight(sessions, Math.Max(20, (int)Math.Round(28 * scale)));
            status.RefreshMetrics();
            ResizeAppsColumns();
            ResizeSessionsColumns();
            ring.Invalidate();
            chart.Invalidate();
        }

        private static void SetListRowHeight(ListView list, int height)
        {
            if (list == null)
                return;
            ImageList previous = list.SmallImageList;
            if (previous != null && previous.ImageSize.Height == height)
                return;
            list.SmallImageList = new ImageList { ImageSize = new Size(1, height) };
            if (previous != null)
                previous.Dispose();
        }

        internal UsageChart Chart { get { return chart; } }

        internal bool IsDetailVisible { get { return sessionsCard.Visible; } }

        internal void SelectRange(int count)
        {
            SetRange(count);
        }

        internal void SelectApp(string key)
        {
            selectedAppKey = key;
            updating = true;
            foreach (ListViewItem item in apps.Items)
                item.Selected = key != null && String.Equals(item.Tag as string, key, StringComparison.Ordinal);
            updating = false;
            ShowSessions();
        }

        internal void ClearSelection()
        {
            selectedAppKey = null;
            updating = true;
            apps.SelectedItems.Clear();
            updating = false;
            ShowSessions();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape && sessionsCard.Visible)
            {
                ClearSelection();
                e.Handled = true;
            }
        }

        private void SetRange(int count)
        {
            settingRange = true;
            days = count;
            followToday = true;
            date.MaxDate = DateTime.Today;
            date.Value = DateTime.Today;
            settingRange = false;
            RefreshHistory();
        }

        private void StyleRangeButton(Button button, bool active)
        {
            button.BackColor = active ? AccentSoft : Color.White;
            button.ForeColor = active ? Accent : Ink;
            button.Font = active ? boldFont : regularFont;
            button.FlatAppearance.BorderColor = active ? Accent : Color.FromArgb(203, 214, 220);
        }

        public void RefreshHistory()
        {
            string currentStatus = getStatus();
            status.SetStatus(currentStatus, currentStatus == "Tracking");
            pause.Text = isPaused() ? "Resume tracking" : "Pause tracking";
            if (date.MaxDate.Date != DateTime.Today)
            {
                settingRange = true;
                date.MaxDate = DateTime.Today;
                if (followToday)
                    date.Value = DateTime.Today;
                settingRange = false;
            }
            bool currentRange = date.Value.Date == DateTime.Today;
            StyleRangeButton(today, days == 1 && currentRange);
            StyleRangeButton(week, days == 7 && currentRange);
            StyleRangeButton(month, days == 30 && currentRange);

            DateTime firstDay = date.Value.Date.AddDays(1 - days);
            DateTime endDay = date.Value.Date.AddDays(1);
            List<Visit> visits;
            try
            {
                visits = read(firstDay.ToUniversalTime(), endDay.ToUniversalTime());
            }
            catch (IOException)
            {
                status.SetStatus("History unavailable", false);
                return;
            }
            catch (UnauthorizedAccessException)
            {
                status.SetStatus("History unavailable", false);
                return;
            }

            usage = visits.GroupBy(visit => visit.App.Key)
                .OrderByDescending(group => group.Sum(visit => (visit.End - visit.Start).Ticks))
                .ThenBy(group => group.First().App.Name).ToList();
            long[] appTicks = usage.Select(group => group.Sum(visit => (visit.End - visit.Start).Ticks)).ToArray();
            totalTicks = appTicks.Sum();
            ring.SetTotals(appTicks);
            var rankedApps = new List<AppIdentity>(usage.Count);
            for (int index = 0; index < usage.Count; index++)
                rankedApps.Add(usage[index].First().App);
            chart.SetRange(firstDay, days, visits, rankedApps);

            bool keepSelected = false;
            updating = true;
            apps.BeginUpdate();
            apps.Items.Clear();
            if (usage.Count == 0)
            {
                var empty = new ListViewItem(new[] { "No activity in this range", "", "" });
                apps.Items.Add(empty);
            }
            else
            {
                for (int index = 0; index < usage.Count; index++)
                {
                    var group = usage[index];
                    double share = totalTicks > 0 ? (double)appTicks[index] / totalTicks : 0;
                    string shareText = FormatShare(share);
                    var item = new ListViewItem(new[] { group.First().App.Name, shareText, FormatDuration(new TimeSpan(appTicks[index])) });
                    item.ToolTipText = group.First().App.Name + " (" + shareText + ")";
                    item.Tag = group.Key;
                    apps.Items.Add(item);
                    if (selectedAppKey != null && group.Key == selectedAppKey)
                    {
                        item.Selected = true;
                        keepSelected = true;
                    }
                }
            }
            apps.EndUpdate();
            updating = false;

            if (!keepSelected)
                selectedAppKey = null;

            ShowSessions();
        }

        private void ShowSessions()
        {
            IGrouping<string, Visit> group = selectedAppKey == null
                ? null
                : usage.FirstOrDefault(item => item.Key == selectedAppKey);

            if (group == null)
            {
                UpdateDetailVisibility(false);
                sessions.BeginUpdate();
                sessions.Items.Clear();
                sessions.EndUpdate();
                return;
            }

            List<Visit> merged = Merge(group);
            long groupTicks = merged.Sum(visit => (visit.End - visit.Start).Ticks);
            detailTitle.Text = group.First().App.Name + " history";
            detailSummary.Text = merged.Count + (merged.Count == 1 ? " session · " : " sessions · ") +
                FormatDuration(new TimeSpan(groupTicks));

            sessions.BeginUpdate();
            sessions.Items.Clear();
            foreach (var visit in Enumerable.Reverse(merged))
            {
                DateTime localStart = visit.Start.ToLocalTime();
                DateTime localEnd = visit.End.ToLocalTime();
                TimeSpan duration = visit.End - visit.Start;
                string range = FormatSessionRange(localStart, localEnd, duration);
                sessions.Items.Add(SessionRow(range, duration));
            }
            sessions.EndUpdate();
            UpdateDetailVisibility(true);
        }

        private void UpdateDetailVisibility(bool show)
        {
            if (sessionsCard.Visible == show)
                return;

            tables.SuspendLayout();
            if (show)
            {
                appsCard.Margin = new Padding(0, 0, 6, 0);
                sessionsCard.Margin = new Padding(6, 0, 0, 0);
                tables.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 48);
                tables.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 52);
                sessionsCard.Visible = true;
                appsHint.Visible = false;
            }
            else
            {
                sessionsCard.Visible = false;
                appsCard.Margin = Padding.Empty;
                tables.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100);
                tables.ColumnStyles[1] = new ColumnStyle(SizeType.Absolute, 0);
                appsHint.Visible = true;
            }
            tables.ResumeLayout(true);
            ResizeAppsColumns();
            ResizeSessionsColumns();
        }

        private void ResizeAppsColumns()
        {
            if (apps == null || apps.Columns.Count < 3)
                return;
            float scale = apps.CreateGraphicsDpi() / 96f;
            int timeWidth = (int)(92 * scale);
            bool detailVisible = sessionsCard != null && sessionsCard.Visible;
            int shareWidth = (int)((detailVisible ? 105 : 150) * scale);
            int scrollbarPad = (int)(22 * scale);
            int nameWidth = Math.Max((int)(90 * scale), apps.ClientSize.Width - timeWidth - shareWidth - scrollbarPad);
            apps.Columns[0].Width = nameWidth;
            apps.Columns[1].Width = shareWidth;
            apps.Columns[2].Width = timeWidth;
        }

        private void ResizeSessionsColumns()
        {
            if (sessions == null || sessions.Columns.Count < 2)
                return;
            float scale = sessions.CreateGraphicsDpi() / 96f;
            int timeWidth = (int)(92 * scale);
            int scrollbarPad = (int)(22 * scale);
            sessions.Columns[1].Width = timeWidth;
            sessions.Columns[0].Width = Math.Max((int)(90 * scale), sessions.ClientSize.Width - timeWidth - scrollbarPad);
        }

        internal static List<Visit> Merge(IEnumerable<Visit> visits)
        {
            var merged = new List<Visit>();
            foreach (var visit in visits.OrderBy(item => item.Start))
            {
                int last = merged.Count - 1;
                if (last >= 0 && merged[last].End >= visit.Start)
                {
                    if (visit.End > merged[last].End)
                        merged[last] = new Visit(visit.App, merged[last].Start, visit.End);
                }
                else
                {
                    merged.Add(visit);
                }
            }
            return merged;
        }

        private void OpenSettings()
        {
            try
            {
                using (var dialog = new SettingsDialog(idleMinutes, getStartup(), dataFolder))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                        return;

                    if (dialog.IdleMinutes != idleMinutes)
                    {
                        saveIdle(dialog.IdleMinutes);
                        idleMinutes = dialog.IdleMinutes;
                    }
                    if (dialog.StartAtSignIn != getStartup())
                        setStartup(dialog.StartAtSignIn);
                    RefreshHistory();
                }
            }
            catch (IOException exception)
            {
                MessageBox.Show(this, exception.Message, "Settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (UnauthorizedAccessException exception)
            {
                MessageBox.Show(this, exception.Message, "Settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (SecurityException exception)
            {
                MessageBox.Show(this, exception.Message, "Settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (refresh != null)
                    refresh.Dispose();
                if (apps != null && apps.SmallImageList != null)
                    apps.SmallImageList.Dispose();
                if (sessions != null && sessions.SmallImageList != null)
                    sessions.SmallImageList.Dispose();
                regularFont.Dispose();
                boldFont.Dispose();
                smallFont.Dispose();
            }
            base.Dispose(disposing);
        }

        internal static string FormatDuration(TimeSpan time)
        {
            if (time.TotalHours >= 1)
                return (int)time.TotalHours + " h " + time.Minutes.ToString("00") + " min";
            if (time.TotalMinutes >= 1)
                return time.Minutes + " min";
            return time.Ticks > 0 ? "< 1 min" : "0 min";
        }

        private static string FormatShare(double share)
        {
            int pct = (int)Math.Round(share * 100);
            if (pct == 0 && share > 0)
                return "<1%";
            return pct + "%";
        }

        private static string FormatSessionRange(DateTime localStart, DateTime localEnd, TimeSpan duration)
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            if (duration.TotalMinutes < 1)
                return localStart.ToString("MMM d, h:mm:ss tt", culture);
            if (localStart.Date == localEnd.Date)
                return localStart.ToString("MMM d, h:mm tt", culture) + " – " + localEnd.ToString("h:mm tt", culture);
            return localStart.ToString("MMM d, h:mm tt", culture) + " – " + localEnd.ToString("MMM d, h:mm tt", culture);
        }

        private static ListViewItem SessionRow(string range, TimeSpan time)
        {
            string duration = time.TotalMinutes < 1
                ? Math.Max(1, (int)time.TotalSeconds) + " s"
                : FormatDuration(time);
            return new ListViewItem(new[] { range, duration }) { ToolTipText = range };
        }

        internal static Label LabelFor(string text, float size, bool bold, Color color)
        {
            return new Label
            {
                Text = text, ForeColor = color, AutoSize = true, AutoEllipsis = true, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular)
            };
        }

        internal static Button ActionButton(string text)
        {
            var button = new Button
            {
                AutoSize = true, MinimumSize = new Size(0, 30), Text = text, FlatStyle = FlatStyle.Flat,
                BackColor = Color.White, ForeColor = Ink, Padding = new Padding(9, 0, 9, 0),
                Margin = new Padding(0, 2, 6, 2), UseVisualStyleBackColor = false, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(203, 214, 220);
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(242, 246, 247);
            return button;
        }

        private CardPanel MakeAppsCard(ListView list, Label hint)
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty,
                Padding = new Padding(14, 8, 14, 10), RowCount = 2, ColumnCount = 1
            };
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.Controls.Add(LabelFor("Apps", 11.5f, true, Ink), 0, 0);
            header.Controls.Add(hint, 1, 0);

            card.Controls.Add(header, 0, 0);
            card.Controls.Add(list, 0, 1);
            return card;
        }

        private CardPanel MakeSessionsCard(Label title, Label summary, ListView list, Action onClose)
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty,
                Padding = new Padding(14, 8, 14, 10), RowCount = 2, ColumnCount = 1
            };
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
            header.Controls.Add(title, 0, 0);
            summary.Margin = new Padding(6, 0, 6, 0);
            header.Controls.Add(summary, 1, 0);

            var close = new Button
            {
                Text = "×", FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Muted,
                Dock = DockStyle.Fill, Margin = new Padding(2, 3, 0, 3), Padding = Padding.Empty,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 11f, FontStyle.Regular),
                Cursor = Cursors.Hand, AccessibleName = "Close app history"
            };
            close.FlatAppearance.BorderSize = 0;
            close.FlatAppearance.MouseOverBackColor = Color.FromArgb(236, 241, 243);
            close.Click += delegate { onClose(); };
            header.Controls.Add(close, 2, 0);

            card.Controls.Add(header, 0, 0);
            card.Controls.Add(list, 0, 1);
            return card;
        }

        private BufferedListView MakeAppsList()
        {
            var list = new BufferedListView
            {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.None, ForeColor = Ink,
                BackColor = Color.White, Margin = Padding.Empty, ShowItemToolTips = true, OwnerDraw = true,
                AccessibleName = "Apps ranked by time"
            };
            list.SmallImageList = new ImageList { ImageSize = new Size(1, 30) };
            list.Columns.Add("App");
            list.Columns.Add("Share", 140, HorizontalAlignment.Right);
            list.Columns.Add("Time", 92, HorizontalAlignment.Right);
            list.SizeChanged += delegate { ResizeAppsColumns(); };
            list.DrawColumnHeader += DrawHeader;
            list.DrawItem += delegate { };
            list.DrawSubItem += DrawAppsSubItem;
            return list;
        }

        private BufferedListView MakeSessionsList()
        {
            var list = new BufferedListView
            {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.None, ForeColor = Ink,
                BackColor = Color.White, Margin = Padding.Empty, ShowItemToolTips = true, OwnerDraw = true,
                AccessibleName = "App history"
            };
            list.SmallImageList = new ImageList { ImageSize = new Size(1, 28) };
            list.Columns.Add("Session");
            list.Columns.Add("Time", 92, HorizontalAlignment.Right);
            list.SizeChanged += delegate { ResizeSessionsColumns(); };
            list.DrawColumnHeader += DrawHeader;
            list.DrawItem += delegate { };
            list.DrawSubItem += DrawSessionsSubItem;
            return list;
        }

        private void DrawHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var bg = new SolidBrush(Color.White))
                e.Graphics.FillRectangle(bg, e.Bounds);
            using (var pen = new Pen(Border))
                e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            TextFormatFlags align = e.Header.TextAlign == HorizontalAlignment.Right
                ? TextFormatFlags.Right
                : TextFormatFlags.Left;
            var rect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, smallFont, rect, Muted, align | TextFormatFlags.VerticalCenter);
        }

        private void DrawAppsSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            bool isEmpty = e.Item.Tag == null;
            bool selected = !isEmpty && e.Item.Selected;
            using (var bg = new SolidBrush(selected ? RowSelected : Color.White))
                e.Graphics.FillRectangle(bg, e.Bounds);
            using (var divider = new Pen(RowDivider))
                e.Graphics.DrawLine(divider, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            if (isEmpty)
            {
                if (e.ColumnIndex == 0)
                    TextRenderer.DrawText(e.Graphics, e.SubItem.Text, regularFont,
                        new Rectangle(e.Bounds.X + 4, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height),
                        Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }

            float dpi = e.Graphics.DpiX / 96f;
            Color appColor = UsageRing.AppColor(e.ItemIndex);

            if (e.ColumnIndex == 0)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int dotSize = (int)(8 * dpi);
                int dotX = e.Bounds.X + (int)(6 * dpi);
                int dotY = e.Bounds.Y + (e.Bounds.Height - dotSize) / 2;
                using (var dotBrush = new SolidBrush(appColor))
                    e.Graphics.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);

                int textX = dotX + dotSize + (int)(8 * dpi);
                var textRect = new Rectangle(textX, e.Bounds.Y, Math.Max(0, e.Bounds.Right - textX - 4), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, selected ? boldFont : regularFont, textRect,
                    Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            else if (e.ColumnIndex == 1)
            {
                double share = 0;
                if (e.ItemIndex >= 0 && e.ItemIndex < usage.Count && totalTicks > 0)
                {
                    long ticks = usage[e.ItemIndex].Sum(visit => (visit.End - visit.Start).Ticks);
                    share = (double)ticks / totalTicks;
                }

                int pctWidth = (int)(36 * dpi);
                int barLeft = e.Bounds.X + (int)(4 * dpi);
                int barRight = e.Bounds.Right - pctWidth - (int)(8 * dpi);
                int barWidth = barRight - barLeft;
                if (barWidth >= (int)(20 * dpi))
                {
                    int barHeight = Math.Max(4, (int)(6 * dpi));
                    int barY = e.Bounds.Y + (e.Bounds.Height - barHeight) / 2;
                    using (var track = new SolidBrush(Color.FromArgb(232, 239, 241)))
                        e.Graphics.FillRectangle(track, barLeft, barY, barWidth, barHeight);
                    int fillWidth = Math.Max(share > 0 ? 2 : 0, (int)Math.Round(barWidth * share));
                    using (var fill = new SolidBrush(appColor))
                        e.Graphics.FillRectangle(fill, barLeft, barY, fillWidth, barHeight);
                }

                var pctRect = new Rectangle(e.Bounds.Right - pctWidth - (int)(4 * dpi), e.Bounds.Y, pctWidth, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, smallFont, pctRect,
                    Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            else
            {
                var rect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, selected ? boldFont : regularFont, rect,
                    Ink, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawSessionsSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            using (var bg = new SolidBrush(e.Item.Selected ? RowSelected : Color.White))
                e.Graphics.FillRectangle(bg, e.Bounds);
            using (var divider = new Pen(RowDivider))
                e.Graphics.DrawLine(divider, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            TextFormatFlags align = e.ColumnIndex == 1 ? TextFormatFlags.Right : TextFormatFlags.Left;
            var rect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, regularFont, rect,
                e.ColumnIndex == 1 ? Ink : Muted, align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class BufferedListView : ListView
    {
        public BufferedListView()
        {
            DoubleBuffered = true;
        }
    }

    internal sealed class CardPanel : TableLayoutPanel
    {
        public CardPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Dashboard.Border))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    internal sealed class StatusPill : Control
    {
        private readonly Font labelFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 9f, FontStyle.Bold);
        private string statusText = "";
        private bool active;

        public StatusPill()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AutoSize = false;
            Height = 26;
            Width = 96;
            BackColor = Color.FromArgb(244, 247, 248);
        }

        public void SetStatus(string text, bool isActive)
        {
            statusText = text ?? "";
            active = isActive;
            RefreshMetrics();
        }

        public void RefreshMetrics()
        {
            float dpi = this.CreateGraphicsDpi() / 96f;
            Size textSize = TextRenderer.MeasureText(statusText, labelFont);
            Width = Math.Max((int)(72 * dpi), textSize.Width + (int)(28 * dpi));
            Height = Math.Max((int)(24 * dpi), textSize.Height + (int)(8 * dpi));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float dpi = e.Graphics.DpiX / 96f;
            Color bg = active ? Dashboard.AccentSoft : Color.FromArgb(232, 237, 240);
            Color fg = active ? Dashboard.Accent : Dashboard.Muted;
            float radius = (Height - 1) / 2f;

            using (var path = PillPath(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), radius))
            using (var fill = new SolidBrush(bg))
                e.Graphics.FillPath(fill, path);

            float dot = 7 * dpi;
            using (var dotBrush = new SolidBrush(fg))
                e.Graphics.FillEllipse(dotBrush, 10 * dpi, (Height - dot) / 2f, dot, dot);

            var textRect = new Rectangle((int)(22 * dpi), 0, Width - (int)(28 * dpi), Height);
            TextRenderer.DrawText(e.Graphics, statusText, labelFont, textRect, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private static GraphicsPath PillPath(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 90, 180);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 180);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                labelFont.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static class ControlDpi
    {
        public static float CreateGraphicsDpi(this Control control)
        {
            using (var graphics = control.CreateGraphics())
                return graphics.DpiX;
        }
    }

    internal sealed class SettingsDialog : Form
    {
        private readonly ComboBox idle;
        private readonly CheckBox startup;
        private readonly int[] options = { 0, 2, 5, 10, 15 };
        public int IdleMinutes { get { return options[idle.SelectedIndex]; } }
        public bool StartAtSignIn { get { return startup.Checked; } }

        public SettingsDialog(int savedIdle, bool startAtSignIn, string dataFolder)
        {
            Text = "Settings";
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(430, 230);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), RowCount = 6, ColumnCount = 1 };
            Controls.Add(layout);
            layout.Controls.Add(Dashboard.LabelFor("Pause after keyboard or mouse inactivity", 10, true, Dashboard.Ink));
            idle = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 156, AccessibleName = "Idle timeout" };
            foreach (var option in options)
                idle.Items.Add(option == 0 ? "Off" : option + " minutes");
            idle.SelectedIndex = Math.Max(0, Array.IndexOf(options, savedIdle));
            layout.Controls.Add(idle);
            layout.Controls.Add(Dashboard.LabelFor("Leave off for controller play and video.", 9, false, Dashboard.Muted));
            startup = new CheckBox { Text = "Start tracking when I sign in", Checked = startAtSignIn, AutoSize = true };
            layout.Controls.Add(startup);
            var folder = new LinkLabel { Text = "Open local data folder", AutoSize = true, Margin = new Padding(3, 3, 3, 8) };
            folder.LinkClicked += delegate
            {
                try { Process.Start(new ProcessStartInfo(dataFolder) { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception exception)
                {
                    MessageBox.Show(this, exception.Message, "Local data folder", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            layout.Controls.Add(folder);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var save = Dashboard.ActionButton("Save");
            var cancel = Dashboard.ActionButton("Cancel");
            save.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = save;
            CancelButton = cancel;
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            layout.Controls.Add(buttons);
        }
    }
}
