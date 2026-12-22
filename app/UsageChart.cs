using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopTimeTracker
{
    internal sealed class UsageChart : Control
    {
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

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            if (minutes.Length == 0)
                return;

            float dpi = args.Graphics.DpiX / 96f;
            int labelHeight = (int)(21 * dpi);
            int plotHeight = Math.Max(1, Height - 2 * labelHeight);
            float step = (float)Width / minutes.Length;
            float barWidth = Math.Max(2, Math.Min(step * 0.62f, 48 * dpi));
            double max = 1;
            foreach (double value in minutes)
                max = Math.Max(max, value);

            TextRenderer.DrawText(args.Graphics, hourly ? "By hour" : "By day", Font,
                new Rectangle(0, 0, Width, labelHeight), Dashboard.Muted);
            using (var bar = new SolidBrush(Dashboard.Accent))
            using (var line = new Pen(Color.FromArgb(220, 228, 231), dpi))
            {
                float baseline = Height - labelHeight;
                args.Graphics.DrawLine(line, 0, baseline, Width, baseline);
                for (int index = 0; index < minutes.Length; index++)
                {
                    float height = (float)(minutes[index] / max * (plotHeight - 5 * dpi));
                    if (minutes[index] > 0)
                        args.Graphics.FillRectangle(bar, (index + 0.5f) * step - barWidth / 2,
                            baseline - Math.Max(height, 2 * dpi), barWidth, Math.Max(height, 2 * dpi));

                    if (hourly ? index % 4 == 0 : minutes.Length <= 7 || index % 5 == 0)
                    {
                        string label = hourly ? index.ToString("00") + ":00" :
                            first.AddDays(index).ToString(minutes.Length <= 7 ? "ddd" : "MMM d");
                        int labelSpan = hourly ? 4 : (minutes.Length <= 7 ? 1 : 5);
                        var bounds = new Rectangle((int)(index * step), (int)baseline,
                            (int)(labelSpan * step), labelHeight);
                        TextRenderer.DrawText(args.Graphics, label, Font, bounds, Dashboard.Muted,
                            (hourly ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter);
                    }
                }
            }
        }
    }
}
