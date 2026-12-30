using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DesktopTimeTracker
{
    internal sealed class UsageRing : Control
    {
        private static readonly Color[] Colors =
        {
            Color.FromArgb(0, 107, 96), Color.FromArgb(37, 89, 149), Color.FromArgb(162, 78, 36),
            Color.FromArgb(107, 68, 133), Color.FromArgb(151, 96, 7)
        };
        private static readonly Color Other = Color.FromArgb(90, 104, 115);
        private static readonly Color Empty = Color.FromArgb(221, 230, 232);
        private readonly Font totalFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 18, FontStyle.Bold);
        private readonly Font captionFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 9, FontStyle.Regular);
        private long[] ticks = new long[0];
        private TimeSpan total;

        public UsageRing()
        {
            BackColor = Color.White;
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "Tracked time by app";
        }

        public static int PaletteCount { get { return Colors.Length; } }

        public static Color AppColor(int index)
        {
            return index < Colors.Length ? Colors[index] : Other;
        }

        public void SetTotals(long[] totals)
        {
            ticks = totals;
            total = TimeSpan.FromTicks(totals.Sum());
            AccessibleDescription = Dashboard.FormatDuration(total);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            Graphics graphics = args.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = graphics.DpiX / 96f;
            float diameter = Math.Min(143 * scale, Math.Min(Width, Height) - 18 * scale);
            if (diameter < 10)
                return;

            var bounds = new RectangleF((Width - diameter) / 2, (Height - diameter) / 2, diameter, diameter);
            using (var outline = new Pen(Empty, 10 * scale))
                graphics.DrawEllipse(outline, bounds);

            float start = -90;
            for (int index = 0; index < ticks.Length && index <= Colors.Length; index++)
            {
                long part = index == Colors.Length ? ticks.Skip(index).Sum() : ticks[index];
                float sweep = (float)((double)part / total.Ticks * 360);
                using (var segment = new Pen(AppColor(index), 10 * scale))
                {
                    float gap = ticks.Length > 1 ? Math.Min(2.5f, sweep / 5) : 0;
                    if (sweep > 0)
                        graphics.DrawArc(segment, bounds, start + gap / 2, sweep - gap);
                }
                start += sweep;
            }

            int middle = Height / 2;
            const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            string time = Dashboard.FormatDuration(total).Replace(" min", "m").Replace(" h ", "h ");
            TextRenderer.DrawText(graphics, time, totalFont,
                new Rectangle(0, middle - (int)(25 * scale), Width, (int)(32 * scale)), Dashboard.Ink, center);
            TextRenderer.DrawText(graphics, "Tracked time", captionFont,
                new Rectangle(0, middle + (int)(8 * scale), Width, (int)(20 * scale)), Dashboard.Muted, center);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                totalFont.Dispose();
                captionFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
