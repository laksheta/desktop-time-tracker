using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace DesktopTimeTracker
{
    internal sealed class UsageChart : Control
    {
        private static readonly Color GridLine = Color.FromArgb(234, 240, 242);
        private static readonly Color AxisLine = Color.FromArgb(216, 224, 228);
        private readonly Font smallFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 8.25f, FontStyle.Regular);
        private DateTime first;
        private bool hourly;
        private double[] minutes = new double[0];

        public UsageChart()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleName = "Tracked time by hour or day";
            AccessibleRole = AccessibleRole.Graphic;
            BackColor = Color.White;
        }

        public void SetRange(DateTime start, int days, List<Visit> visits)
        {
            first = start;
            hourly = days == 1;
            minutes = new double[hourly ? 24 : days];
            for (int index = 0; index < minutes.Length; index++)
            {
                DateTime localStart = hourly ? first.AddHours(index) : first.AddDays(index);
                DateTime localEnd = hourly ? localStart.AddHours(1) : localStart.AddDays(1);
                DateTime from = localStart.ToUniversalTime();
                DateTime to = localEnd.ToUniversalTime();

                foreach (var visit in visits)
                {
                    DateTime segmentStart = visit.Start > from ? visit.Start : from;
                    DateTime segmentEnd = visit.End < to ? visit.End : to;
                    if (segmentEnd > segmentStart)
                        minutes[index] += (segmentEnd - segmentStart).TotalMinutes;
                }
            }
            Invalidate();
        }

        private RectangleF PlotArea(float dpi)
        {
            float left = 38 * dpi;
            float right = Math.Max(left + 1, Width - 8 * dpi);
            float top = 26 * dpi;
            float bottom = Math.Max(top + 1, Height - 24 * dpi);
            return RectangleF.FromLTRB(left, top, right, bottom);
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            if (minutes.Length == 0)
                return;

            Graphics graphics = args.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float dpi = graphics.DpiX / 96f;
            RectangleF plot = PlotArea(dpi);
            if (plot.Width < 10 || plot.Height < 10)
                return;

            double rawMax = 0;
            foreach (double value in minutes)
                rawMax = Math.Max(rawMax, value);
            double scaleMax = NiceCeiling(rawMax);

            int headerHeight = (int)(22 * dpi);
            TextRenderer.DrawText(graphics, hourly ? "Activity by hour" : "Activity by day", Font,
                new Rectangle((int)plot.Left, 0, (int)plot.Width, headerHeight),
                Dashboard.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            float step = plot.Width / minutes.Length;
            float barWidth = Math.Max(3 * dpi, Math.Min(step * 0.62f, 44 * dpi));

            using (var gridPen = new Pen(GridLine, dpi))
            using (var axisPen = new Pen(AxisLine, dpi))
            {
                float midY = plot.Top + plot.Height / 2f;
                graphics.DrawLine(gridPen, plot.Left, plot.Top, plot.Right, plot.Top);
                graphics.DrawLine(gridPen, plot.Left, midY, plot.Right, midY);
                graphics.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

                DrawYAxisLabel(graphics, FormatCompact(scaleMax), plot.Top, plot.Left, dpi);
                DrawYAxisLabel(graphics, FormatCompact(scaleMax / 2.0), midY, plot.Left, dpi);
                DrawYAxisLabel(graphics, "0", plot.Bottom, plot.Left, dpi);
            }

            using (var barBrush = new SolidBrush(Dashboard.Accent))
            {
                int labelHeight = (int)(22 * dpi);
                for (int index = 0; index < minutes.Length; index++)
                {
                    if (minutes[index] > 0)
                    {
                        float barHeight = (float)(minutes[index] / scaleMax * (plot.Height - 2 * dpi));
                        barHeight = Math.Max(barHeight, 2.5f * dpi);
                        float x = plot.Left + (index + 0.5f) * step - barWidth / 2f;
                        float y = plot.Bottom - barHeight;
                        FillRoundedTopBar(graphics, barBrush, x, y, barWidth, barHeight, Math.Min(3.5f * dpi, barWidth / 2f));
                    }

                    if (hourly ? index % 4 == 0 : minutes.Length <= 7 || index % 5 == 0)
                    {
                        string label = hourly ? index.ToString("00") + ":00" :
                            first.AddDays(index).ToString(minutes.Length <= 7 ? "ddd" : "MMM d", CultureInfo.CurrentCulture);
                        int labelSpan = hourly ? 4 : (minutes.Length <= 7 ? 1 : 5);
                        var bounds = new Rectangle((int)(plot.Left + index * step), (int)plot.Bottom + (int)(2 * dpi),
                            (int)(labelSpan * step), labelHeight);
                        TextRenderer.DrawText(graphics, label, smallFont, bounds, Dashboard.Muted,
                            (hourly ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter);
                    }
                }
            }
        }

        private void DrawYAxisLabel(Graphics graphics, string text, float centerY, float plotLeft, float dpi)
        {
            int h = (int)(16 * dpi);
            var bounds = new Rectangle(0, (int)(centerY - h / 2f), (int)(plotLeft - 6 * dpi), h);
            TextRenderer.DrawText(graphics, text, smallFont, bounds, Dashboard.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        private static double NiceCeiling(double rawMax)
        {
            if (rawMax <= 1)
                return 1;
            if (rawMax <= 5)
                return 5;
            if (rawMax <= 15)
                return 15;
            if (rawMax <= 30)
                return 30;
            if (rawMax <= 60)
                return 60;
            if (rawMax <= 180)
                return Math.Ceiling(rawMax / 30.0) * 30.0;
            return Math.Ceiling(rawMax / 60.0) * 60.0;
        }

        private static string FormatCompact(double mins)
        {
            if (mins >= 60)
            {
                int hours = (int)(mins / 60);
                int rem = (int)Math.Round(mins - hours * 60);
                return rem > 0 ? hours + "h " + rem + "m" : hours + "h";
            }
            return Math.Max(1, (int)Math.Round(mins)) + "m";
        }

        private static void FillRoundedTopBar(Graphics graphics, Brush brush, float x, float y, float width, float height, float radius)
        {
            if (radius < 1f || height <= radius)
            {
                graphics.FillRectangle(brush, x, y, width, height);
                return;
            }
            float d = radius * 2f;
            using (var path = new GraphicsPath())
            {
                path.AddArc(x, y, d, d, 180, 90);
                path.AddArc(x + width - d, y, d, d, 270, 90);
                path.AddLine(x + width, y + height, x, y + height);
                path.CloseFigure();
                graphics.FillPath(brush, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                smallFont.Dispose();
            base.Dispose(disposing);
        }
    }
}
