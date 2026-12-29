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
        private static readonly Color HoverColumn = Color.FromArgb(239, 246, 244);
        private static readonly Color HoverBar = Color.FromArgb(0, 134, 120);
        private static readonly Color TooltipBackground = Color.FromArgb(25, 37, 48);
        private static readonly Color TooltipMuted = Color.FromArgb(189, 204, 214);
        private readonly Font smallFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 8.25f, FontStyle.Regular);
        private readonly Font tooltipValueFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 9f, FontStyle.Bold);
        private DateTime first;
        private bool hourly;
        private double[] minutes = new double[0];
        private int hoveredIndex = -1;

        public UsageChart()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleName = "Tracked time by hour or day";
            AccessibleRole = AccessibleRole.Graphic;
            BackColor = Color.White;
        }

        internal int HoveredIndex { get { return hoveredIndex; } }

        internal void SetHoveredIndex(int index)
        {
            int next = index >= 0 && index < minutes.Length ? index : -1;
            if (hoveredIndex == next)
                return;
            hoveredIndex = next;
            Invalidate();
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
            if (hoveredIndex >= minutes.Length)
                hoveredIndex = -1;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHoveredIndex(HitTestIndex(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHoveredIndex(-1);
        }

        internal int HitTestIndex(Point point)
        {
            if (minutes.Length == 0)
                return -1;

            float dpi = this.CreateGraphicsDpi() / 96f;
            RectangleF plot = PlotArea(dpi);
            if (plot.Width <= 0 || plot.Height <= 0)
                return -1;
            if (point.X < plot.Left || point.X > plot.Right || point.Y < plot.Top || point.Y > plot.Bottom)
                return -1;

            float step = plot.Width / minutes.Length;
            int index = (int)((point.X - plot.Left) / step);
            if (index < 0)
                return 0;
            return index >= minutes.Length ? minutes.Length - 1 : index;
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

            // Header title on left, hover hint on right
            int headerHeight = (int)(22 * dpi);
            TextRenderer.DrawText(graphics, hourly ? "Activity by hour" : "Activity by day", Font,
                new Rectangle((int)plot.Left, 0, (int)(plot.Width * 0.55f), headerHeight),
                Dashboard.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            string hint = hoveredIndex >= 0 ? FormatSlotLabel(hoveredIndex) + " · " + FormatSlotDuration(minutes[hoveredIndex]) : "Hover a bar for details";
            TextRenderer.DrawText(graphics, hint, smallFont,
                new Rectangle((int)(plot.Left + plot.Width * 0.4f), 0, (int)(plot.Width * 0.6f), headerHeight),
                hoveredIndex >= 0 ? Dashboard.Accent : Dashboard.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            float step = plot.Width / minutes.Length;
            float barWidth = Math.Max(3 * dpi, Math.Min(step * 0.62f, 44 * dpi));

            // Horizontal gridlines and y-axis scale labels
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

            // Hovered column highlight
            if (hoveredIndex >= 0 && hoveredIndex < minutes.Length)
            {
                float colX = plot.Left + hoveredIndex * step;
                using (var colBrush = new SolidBrush(HoverColumn))
                    graphics.FillRectangle(colBrush, colX, plot.Top, step, plot.Height);
            }

            // Bars and x-axis labels
            using (var barBrush = new SolidBrush(Dashboard.Accent))
            using (var hoverBarBrush = new SolidBrush(HoverBar))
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
                        Brush fill = index == hoveredIndex ? hoverBarBrush : barBrush;
                        FillRoundedTopBar(graphics, fill, x, y, barWidth, barHeight, Math.Min(3.5f * dpi, barWidth / 2f));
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

            if (hoveredIndex >= 0 && hoveredIndex < minutes.Length)
                DrawTooltip(graphics, plot, step, scaleMax, dpi);
        }

        private void DrawYAxisLabel(Graphics graphics, string text, float centerY, float plotLeft, float dpi)
        {
            int h = (int)(16 * dpi);
            var bounds = new Rectangle(0, (int)(centerY - h / 2f), (int)(plotLeft - 6 * dpi), h);
            TextRenderer.DrawText(graphics, text, smallFont, bounds, Dashboard.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        private void DrawTooltip(Graphics graphics, RectangleF plot, float step, double scaleMax, float dpi)
        {
            string slotText = FormatSlotLabel(hoveredIndex);
            string valueText = FormatSlotDuration(minutes[hoveredIndex]);

            Size slotSize = TextRenderer.MeasureText(graphics, slotText, smallFont, Size.Empty, TextFormatFlags.NoPadding);
            Size valueSize = TextRenderer.MeasureText(graphics, valueText, tooltipValueFont, Size.Empty, TextFormatFlags.NoPadding);
            int padX = (int)(9 * dpi);
            int padY = (int)(6 * dpi);
            int gapY = (int)(2 * dpi);
            int boxWidth = Math.Max(slotSize.Width, valueSize.Width) + padX * 2;
            int boxHeight = slotSize.Height + valueSize.Height + gapY + padY * 2;

            float barCenterX = plot.Left + (hoveredIndex + 0.5f) * step;
            float barHeight = minutes[hoveredIndex] > 0
                ? Math.Max((float)(minutes[hoveredIndex] / scaleMax * (plot.Height - 2 * dpi)), 2.5f * dpi)
                : 0;
            float barTopY = plot.Bottom - barHeight;

            float boxX = barCenterX - boxWidth / 2f;
            float minX = plot.Left + 2 * dpi;
            float maxX = Width - boxWidth - 4 * dpi;
            if (boxX < minX)
                boxX = minX;
            if (boxX > maxX)
                boxX = maxX;

            float boxY = barTopY - boxHeight - 7 * dpi;
            if (boxY < plot.Top)
            {
                // Place beside the bar if the bar is too tall for a top callout
                boxY = plot.Top + 4 * dpi;
                float rightCandidate = barCenterX + step * 0.6f + 6 * dpi;
                float leftCandidate = barCenterX - step * 0.6f - boxWidth - 6 * dpi;
                if (rightCandidate <= maxX)
                    boxX = rightCandidate;
                else if (leftCandidate >= minX)
                    boxX = leftCandidate;
            }

            var box = new RectangleF(boxX, boxY, boxWidth, boxHeight);
            using (var path = RoundedRect(box, 6 * dpi))
            using (var bg = new SolidBrush(TooltipBackground))
                graphics.FillPath(bg, path);

            var slotRect = new Rectangle((int)boxX + padX, (int)boxY + padY, boxWidth - padX * 2, slotSize.Height);
            var valueRect = new Rectangle((int)boxX + padX, slotRect.Bottom + gapY, boxWidth - padX * 2, valueSize.Height);
            TextRenderer.DrawText(graphics, slotText, smallFont, slotRect, TooltipMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(graphics, valueText, tooltipValueFont, valueRect, Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        internal string FormatSlotLabel(int index)
        {
            if (hourly)
            {
                int nextHour = (index + 1) % 24;
                return index.ToString("00") + ":00 – " + nextHour.ToString("00") + ":00";
            }
            return first.AddDays(index).ToString("ddd, MMM d", CultureInfo.CurrentCulture);
        }

        internal static string FormatSlotDuration(double totalMinutes)
        {
            if (totalMinutes <= 0)
                return "No activity";
            return Dashboard.FormatDuration(TimeSpan.FromMinutes(totalMinutes));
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

        private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                smallFont.Dispose();
                tooltipValueFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
