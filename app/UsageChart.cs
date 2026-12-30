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
        internal sealed class SlotSegment
        {
            public readonly int ColorIndex;
            public readonly string Name;
            public readonly double Minutes;

            public SlotSegment(int colorIndex, string name, double minutes)
            {
                ColorIndex = colorIndex;
                Name = name;
                Minutes = minutes;
            }
        }

        private static readonly Color GridLine = Color.FromArgb(234, 240, 242);
        private static readonly Color AxisLine = Color.FromArgb(216, 224, 228);
        private static readonly Color HoverColumn = Color.FromArgb(239, 246, 244);
        private static readonly Color TooltipBackground = Color.FromArgb(25, 37, 48);
        private static readonly Color TooltipDivider = Color.FromArgb(48, 64, 78);
        private static readonly Color TooltipMuted = Color.FromArgb(189, 204, 214);
        private readonly Font smallFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 8.25f, FontStyle.Regular);
        private readonly Font tooltipValueFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 8.75f, FontStyle.Bold);
        private DateTime first;
        private bool hourly;
        private double[] minutes = new double[0];
        private List<SlotSegment>[] segments = new List<SlotSegment>[0];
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

        internal IList<SlotSegment> GetSlotSegments(int index)
        {
            if (index < 0 || index >= segments.Length)
                return new SlotSegment[0];
            return segments[index];
        }

        internal void SetHoveredIndex(int index)
        {
            int next = index >= 0 && index < minutes.Length ? index : -1;
            if (hoveredIndex == next)
                return;
            hoveredIndex = next;
            Invalidate();
        }

        public void SetRange(DateTime start, int days, List<Visit> visits, List<AppIdentity> rankedApps)
        {
            first = start;
            hourly = days == 1;
            int count = hourly ? 24 : days;
            minutes = new double[count];
            segments = new List<SlotSegment>[count];

            int paletteCount = UsageRing.PaletteCount;
            int bucketCount = paletteCount + 1;
            var appBucket = new Dictionary<string, int>(StringComparer.Ordinal);
            var bucketNames = new string[bucketCount];
            bucketNames[paletteCount] = "Other";

            if (rankedApps != null)
            {
                for (int i = 0; i < rankedApps.Count; i++)
                {
                    int bucket = i < paletteCount ? i : paletteCount;
                    appBucket[rankedApps[i].Key] = bucket;
                    if (bucket < paletteCount)
                        bucketNames[bucket] = rankedApps[i].Name;
                }
            }

            for (int index = 0; index < count; index++)
            {
                DateTime localStart = hourly ? first.AddHours(index) : first.AddDays(index);
                DateTime localEnd = hourly ? localStart.AddHours(1) : localStart.AddDays(1);
                DateTime from = localStart.ToUniversalTime();
                DateTime to = localEnd.ToUniversalTime();

                var bucketMinutes = new double[bucketCount];
                double slotTotal = 0;

                foreach (var visit in visits)
                {
                    DateTime segmentStart = visit.Start > from ? visit.Start : from;
                    DateTime segmentEnd = visit.End < to ? visit.End : to;
                    if (segmentEnd > segmentStart)
                    {
                        double mins = (segmentEnd - segmentStart).TotalMinutes;
                        slotTotal += mins;
                        int bucket;
                        if (!appBucket.TryGetValue(visit.App.Key, out bucket))
                            bucket = paletteCount;
                        bucketMinutes[bucket] += mins;
                    }
                }

                minutes[index] = slotTotal;
                var slotSegments = new List<SlotSegment>();
                for (int bucket = 0; bucket < bucketCount; bucket++)
                {
                    if (bucketMinutes[bucket] > 0)
                    {
                        string name = bucketNames[bucket] ?? "Other";
                        slotSegments.Add(new SlotSegment(bucket, name, bucketMinutes[bucket]));
                    }
                }
                segments[index] = slotSegments;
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

            // Stacked bars and x-axis labels
            int labelHeight = (int)(22 * dpi);
            for (int index = 0; index < minutes.Length; index++)
            {
                if (minutes[index] > 0)
                {
                    float barHeight = (float)(minutes[index] / scaleMax * (plot.Height - 2 * dpi));
                    barHeight = Math.Max(barHeight, 2.5f * dpi);
                    float x = plot.Left + (index + 0.5f) * step - barWidth / 2f;
                    float y = plot.Bottom - barHeight;
                    float radius = Math.Min(3.5f * dpi, barWidth / 2f);
                    Color seamColor = index == hoveredIndex ? HoverColumn : Color.White;
                    DrawStackedBar(graphics, segments[index], minutes[index], x, y, barWidth, barHeight, radius, seamColor, dpi);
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

            if (hoveredIndex >= 0 && hoveredIndex < minutes.Length)
                DrawTooltip(graphics, plot, step, scaleMax, dpi);
        }

        private static void DrawStackedBar(Graphics graphics, List<SlotSegment> slotSegments, double slotTotal,
            float x, float y, float width, float height, float radius, Color seamColor, float dpi)
        {
            if (slotSegments == null || slotSegments.Count == 0 || slotTotal <= 0)
                return;

            using (var clipPath = RoundedTopBarPath(x, y, width, height, radius))
            {
                GraphicsState state = graphics.Save();
                graphics.SetClip(clipPath, CombineMode.Intersect);

                float currentBottom = y + height;
                float seamThickness = Math.Max(0.8f, 0.9f * dpi);
                for (int i = 0; i < slotSegments.Count; i++)
                {
                    SlotSegment seg = slotSegments[i];
                    float segHeight = (float)(seg.Minutes / slotTotal * height);
                    float segTop = i == slotSegments.Count - 1 ? y : Math.Max(y, currentBottom - segHeight);
                    float drawHeight = Math.Max(0.5f, currentBottom - segTop);

                    using (var brush = new SolidBrush(UsageRing.AppColor(seg.ColorIndex)))
                        graphics.FillRectangle(brush, x - 0.5f, segTop, width + 1f, drawHeight + 0.5f);

                    if (i < slotSegments.Count - 1 && segHeight >= 2.5f * dpi)
                    {
                        using (var seam = new Pen(seamColor, seamThickness))
                            graphics.DrawLine(seam, x - 0.5f, segTop, x + width + 0.5f, segTop);
                    }

                    currentBottom = segTop;
                }

                graphics.Restore(state);
            }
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

            var rows = new List<SlotSegment>(segments[hoveredIndex]);
            rows.Sort(delegate(SlotSegment a, SlotSegment b)
            {
                int byMinutes = b.Minutes.CompareTo(a.Minutes);
                return byMinutes != 0 ? byMinutes : a.ColorIndex.CompareTo(b.ColorIndex);
            });

            int padX = (int)(9 * dpi);
            int padY = (int)(6 * dpi);
            int gapY = (int)(2 * dpi);
            int dotSize = Math.Max(6, (int)(7 * dpi));
            int dotGap = (int)(6 * dpi);
            int colGap = (int)(12 * dpi);
            int maxNameWidth = (int)(130 * dpi);

            Size slotSize = TextRenderer.MeasureText(graphics, slotText, smallFont, Size.Empty, TextFormatFlags.NoPadding);
            Size valueSize = TextRenderer.MeasureText(graphics, valueText, tooltipValueFont, Size.Empty, TextFormatFlags.NoPadding);

            int boxWidth;
            int boxHeight;
            int rowHeight = Math.Max(slotSize.Height, (int)(14 * dpi));

            if (rows.Count == 0)
            {
                boxWidth = Math.Max(slotSize.Width, valueSize.Width) + padX * 2;
                boxHeight = slotSize.Height + valueSize.Height + gapY + padY * 2;
            }
            else
            {
                int headerWidth = slotSize.Width + colGap + valueSize.Width;
                int maxRowWidth = headerWidth;
                for (int i = 0; i < rows.Count; i++)
                {
                    Size nameSize = TextRenderer.MeasureText(graphics, rows[i].Name, smallFont, Size.Empty, TextFormatFlags.NoPadding);
                    Size durSize = TextRenderer.MeasureText(graphics, FormatSlotDuration(rows[i].Minutes), smallFont, Size.Empty, TextFormatFlags.NoPadding);
                    int w = dotSize + dotGap + Math.Min(nameSize.Width, maxNameWidth) + colGap + durSize.Width;
                    if (w > maxRowWidth)
                        maxRowWidth = w;
                }
                int headerHeight = Math.Max(slotSize.Height, valueSize.Height);
                int dividerGap = (int)(7 * dpi);
                int rowGap = (int)(2 * dpi);
                boxWidth = maxRowWidth + padX * 2;
                boxHeight = padY * 2 + headerHeight + dividerGap + rows.Count * rowHeight + Math.Max(0, rows.Count - 1) * rowGap;
            }

            float barCenterX = plot.Left + (hoveredIndex + 0.5f) * step;
            float barHeight = minutes[hoveredIndex] > 0
                ? Math.Max((float)(minutes[hoveredIndex] / scaleMax * (plot.Height - 2 * dpi)), 2.5f * dpi)
                : 0;
            float barTopY = plot.Bottom - barHeight;

            float minX = plot.Left + 2 * dpi;
            float maxX = Math.Max(minX, Width - boxWidth - 4 * dpi);
            float boxX = barCenterX - boxWidth / 2f;
            float boxY = barTopY - boxHeight - 7 * dpi;

            if (boxY < plot.Top)
            {
                // Place beside the bar when there is not enough vertical room above it
                float rightCandidate = barCenterX + step * 0.6f + 6 * dpi;
                float leftCandidate = barCenterX - step * 0.6f - boxWidth - 6 * dpi;
                if (rightCandidate <= maxX)
                    boxX = rightCandidate;
                else if (leftCandidate >= minX)
                    boxX = leftCandidate;
                boxY = Math.Max(2 * dpi, Math.Min(Height - boxHeight - 2 * dpi, plot.Top + 2 * dpi));
            }

            if (boxX < minX)
                boxX = minX;
            if (boxX > maxX)
                boxX = maxX;
            if (boxY < 2 * dpi)
                boxY = 2 * dpi;
            if (boxY + boxHeight > Height - 2 * dpi)
                boxY = Math.Max(2 * dpi, Height - boxHeight - 2 * dpi);

            var box = new RectangleF(boxX, boxY, boxWidth, boxHeight);
            using (var path = RoundedRect(box, 6 * dpi))
            using (var bg = new SolidBrush(TooltipBackground))
                graphics.FillPath(bg, path);

            int contentX = (int)boxX + padX;
            int contentWidth = boxWidth - padX * 2;

            if (rows.Count == 0)
            {
                var slotRect = new Rectangle(contentX, (int)boxY + padY, contentWidth, slotSize.Height);
                var valueRect = new Rectangle(contentX, slotRect.Bottom + gapY, contentWidth, valueSize.Height);
                TextRenderer.DrawText(graphics, slotText, smallFont, slotRect, TooltipMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(graphics, valueText, tooltipValueFont, valueRect, Color.White,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                return;
            }

            int headerH = Math.Max(slotSize.Height, valueSize.Height);
            int curY = (int)boxY + padY;
            var headerSlotRect = new Rectangle(contentX, curY, Math.Max(1, contentWidth - valueSize.Width - (int)(4 * dpi)), headerH);
            var headerValRect = new Rectangle(contentX, curY, contentWidth, headerH);
            TextRenderer.DrawText(graphics, slotText, smallFont, headerSlotRect, TooltipMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(graphics, valueText, tooltipValueFont, headerValRect, Color.White,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int divY = curY + headerH + (int)(3 * dpi);
            using (var divPen = new Pen(TooltipDivider, Math.Max(1f, dpi)))
                graphics.DrawLine(divPen, contentX, divY, contentX + contentWidth, divY);

            curY = divY + (int)(4 * dpi);
            int itemGap = (int)(2 * dpi);
            for (int i = 0; i < rows.Count; i++)
            {
                SlotSegment seg = rows[i];
                string durText = FormatSlotDuration(seg.Minutes);
                Size durSize = TextRenderer.MeasureText(graphics, durText, smallFont, Size.Empty, TextFormatFlags.NoPadding);

                float dotY = curY + (rowHeight - dotSize) / 2f;
                using (var dotBrush = new SolidBrush(UsageRing.AppColor(seg.ColorIndex)))
                    graphics.FillEllipse(dotBrush, contentX, dotY, dotSize, dotSize);

                int nameX = contentX + dotSize + dotGap;
                int nameW = Math.Max(1, contentX + contentWidth - durSize.Width - (int)(6 * dpi) - nameX);
                var nameRect = new Rectangle(nameX, curY, nameW, rowHeight);
                var durRect = new Rectangle(contentX + contentWidth - durSize.Width, curY, durSize.Width, rowHeight);

                TextRenderer.DrawText(graphics, seg.Name, smallFont, nameRect, Color.White,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(graphics, durText, smallFont, durRect, TooltipMuted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                curY += rowHeight + itemGap;
            }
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

        private static GraphicsPath RoundedTopBarPath(float x, float y, float width, float height, float radius)
        {
            var path = new GraphicsPath();
            if (radius < 1f || height <= radius)
            {
                path.AddRectangle(new RectangleF(x, y, width, height));
                return path;
            }
            float d = radius * 2f;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + width - d, y, d, d, 270, 90);
            path.AddLine(x + width, y + height, x, y + height);
            path.CloseFigure();
            return path;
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
