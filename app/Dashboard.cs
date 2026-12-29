using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
        internal static readonly Color Muted = Color.FromArgb(78, 94, 107);
        internal static readonly Color Accent = Color.FromArgb(0, 107, 96);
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
        private readonly Label status;
        private readonly UsageRing ring;
        private readonly UsageChart chart;
        private readonly TableLayoutPanel tables;
        private readonly Control appsCard;
        private readonly Control sessionsCard;
        private readonly Label appsHint;
        private readonly Label detailTitle;
        private readonly ListView apps;
        private readonly ListView sessions;
        private readonly Timer refresh;
        private List<IGrouping<string, Visit>> usage = new List<IGrouping<string, Visit>>();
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

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 10), RowCount = 4, ColumnCount = 1 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 83));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 192));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            Controls.Add(layout);

            var header = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 2, Margin = Padding.Empty };
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.Controls.Add(header, 0, 0);
            header.Controls.Add(LabelFor("Desktop Time Tracker", 21, true, Ink), 0, 0);
            status = LabelFor("", 10, true, Accent);
            status.TextAlign = ContentAlignment.MiddleRight;
            header.Controls.Add(status, 1, 0);

            var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            today = ActionButton("Today");
            today.Click += delegate { SetRange(1); };
            week = ActionButton("Last 7 days");
            week.Click += delegate { SetRange(7); };
            month = ActionButton("Last 30 days");
            month.Click += delegate { SetRange(30); };
            date = new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom, CustomFormat = "MMM d, yyyy", Width = 128,
                Margin = new Padding(9, 5, 0, 0), MinDate = new DateTime(2000, 1, 1),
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

            var overview = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Color.White, Padding = new Padding(16, 12, 16, 10), Margin = new Padding(0, 0, 0, 10) };
            overview.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 195));
            overview.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.Controls.Add(overview, 0, 1);
            ring = new UsageRing { Dock = DockStyle.Fill, Margin = Padding.Empty };
            overview.Controls.Add(ring, 0, 0);
            chart = new UsageChart { Dock = DockStyle.Fill };
            overview.Controls.Add(chart, 1, 0);

            tables = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            tables.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tables.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));
            layout.Controls.Add(tables, 0, 2);

            apps = MakeList("Apps ranked by time", "App", "Time");
            apps.SelectedIndexChanged += delegate
            {
                if (updating)
                    return;
                selectedAppKey = apps.SelectedItems.Count > 0 ? apps.SelectedItems[0].Tag as string : null;
                ShowSessions();
            };
            appsHint = LabelFor("Click an app to view history", 9, false, Muted);
            appsHint.TextAlign = ContentAlignment.MiddleRight;
            appsCard = MakeAppsCard(apps, appsHint);
            detailTitle = LabelFor("App history", 12, true, Ink);
            sessions = MakeList("App history", "Session started", "Time");
            sessionsCard = MakeSessionsCard(detailTitle, sessions, ClearSelection);
            sessionsCard.Visible = false;
            tables.Controls.Add(appsCard, 0, 0);
            tables.Controls.Add(sessionsCard, 1, 0);

            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty, WrapContents = false };
            var settings = ActionButton("Settings");
            settings.Click += delegate { OpenSettings(); };
            pause = ActionButton("Pause tracking");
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
            Shown += delegate { RefreshHistory(); refresh.Start(); };
        }

        internal UsageChart Chart { get { return chart; } }

        internal bool IsDetailVisible { get { return sessionsCard.Visible; } }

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

        public void RefreshHistory()
        {
            status.Text = getStatus();
            status.ForeColor = status.Text == "Tracking" ? Accent : Muted;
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
            today.BackColor = days == 1 && currentRange ? Color.FromArgb(223, 241, 237) : Color.White;
            week.BackColor = days == 7 && currentRange ? Color.FromArgb(223, 241, 237) : Color.White;
            month.BackColor = days == 30 && currentRange ? Color.FromArgb(223, 241, 237) : Color.White;

            DateTime firstDay = date.Value.Date.AddDays(1 - days);
            DateTime endDay = date.Value.Date.AddDays(1);
            List<Visit> visits;
            try
            {
                visits = read(firstDay.ToUniversalTime(), endDay.ToUniversalTime());
            }
            catch (IOException)
            {
                status.Text = "History unavailable";
                return;
            }
            catch (UnauthorizedAccessException)
            {
                status.Text = "History unavailable";
                return;
            }

            usage = visits.GroupBy(visit => visit.App.Key)
                .OrderByDescending(group => group.Sum(visit => (visit.End - visit.Start).Ticks))
                .ThenBy(group => group.First().App.Name).ToList();
            long[] appTicks = usage.Select(group => group.Sum(visit => (visit.End - visit.Start).Ticks)).ToArray();
            ring.SetTotals(appTicks);
            chart.SetRange(firstDay, days, visits);

            bool keepSelected = false;
            updating = true;
            apps.BeginUpdate();
            apps.Items.Clear();
            for (int index = 0; index < usage.Count; index++)
            {
                var group = usage[index];
                var item = Row(group.First().App.Name, new TimeSpan(appTicks[index]));
                item.UseItemStyleForSubItems = false;
                item.SubItems[0].ForeColor = UsageRing.AppColor(index);
                item.Tag = group.Key;
                apps.Items.Add(item);
                if (selectedAppKey != null && group.Key == selectedAppKey)
                {
                    item.Selected = true;
                    keepSelected = true;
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

            detailTitle.Text = group.First().App.Name + " history";
            sessions.BeginUpdate();
            sessions.Items.Clear();
            foreach (var visit in Enumerable.Reverse(Merge(group)))
                sessions.Items.Add(SessionRow(
                    visit.Start.ToLocalTime().ToString("MMM d, h:mm:ss tt", CultureInfo.CurrentCulture), visit.End - visit.Start));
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
                appsCard.Margin = new Padding(0, 0, 5, 0);
                sessionsCard.Margin = new Padding(5, 0, 0, 0);
                tables.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 49);
                tables.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 51);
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
            if (disposing && refresh != null)
                refresh.Dispose();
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

        private static ListViewItem SessionRow(string start, TimeSpan time)
        {
            string duration = time.TotalMinutes < 1
                ? Math.Max(1, (int)time.TotalSeconds) + " s"
                : FormatDuration(time);
            return new ListViewItem(new[] { start, duration }) { ToolTipText = start };
        }

        private static ListViewItem Row(string name, TimeSpan time)
        {
            return new ListViewItem(new[] { name, FormatDuration(time) }) { ToolTipText = name };
        }

        internal static Label LabelFor(string text, int size, bool bold, Color color)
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
                AutoSize = true, MinimumSize = new Size(0, 29), Text = text, FlatStyle = FlatStyle.Flat,
                BackColor = Color.White, ForeColor = Ink, Padding = new Padding(7, 0, 7, 0),
                Margin = new Padding(0, 2, 6, 2), UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(196, 207, 213);
            return button;
        }

        private static Control MakeAppsCard(ListView list, Label hint)
        {
            var card = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty,
                Padding = new Padding(12, 6, 12, 10), RowCount = 2, ColumnCount = 1
            };
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.Controls.Add(LabelFor("Apps", 12, true, Ink), 0, 0);
            header.Controls.Add(hint, 1, 0);
            card.Controls.Add(header, 0, 0);
            card.Controls.Add(list, 0, 1);
            return card;
        }

        private static Control MakeSessionsCard(Label title, ListView list, Action onClose)
        {
            var card = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty,
                Padding = new Padding(12, 6, 12, 10), RowCount = 2, ColumnCount = 1
            };
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
            header.Controls.Add(title, 0, 0);
            var close = new Button
            {
                Text = "×", FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Muted,
                Dock = DockStyle.Fill, Margin = new Padding(2, 3, 0, 3), Padding = Padding.Empty,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 11f, FontStyle.Regular),
                Cursor = Cursors.Hand, AccessibleName = "Close app history"
            };
            close.FlatAppearance.BorderSize = 0;
            close.Click += delegate { onClose(); };
            header.Controls.Add(close, 1, 0);
            card.Controls.Add(header, 0, 0);
            card.Controls.Add(list, 0, 1);
            return card;
        }

        private static ListView MakeList(string accessibleName, string first, string second)
        {
            var list = new ListView
            {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.None, ForeColor = Ink,
                Margin = Padding.Empty, ShowItemToolTips = true, AccessibleName = accessibleName
            };
            list.Columns.Add(first);
            list.Columns.Add(second, 99, HorizontalAlignment.Right);
            list.SizeChanged += delegate
            {
                float scale = list.CreateGraphicsDpi() / 96f;
                list.Columns[1].Width = (int)(100 * scale);
                list.Columns[0].Width = Math.Max((int)(70 * scale), list.ClientSize.Width - list.Columns[1].Width - (int)(21 * scale));
            };
            return list;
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
