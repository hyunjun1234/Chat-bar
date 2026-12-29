using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ChatBar
{
    /// <summary>The same speech bubble as the macOS version (Sources/ChatBar/StatusIcon.swift), on an 18 by 18 grid.</summary>
    internal static class TrayIcons
    {
        public static Icon Create(ChatState state, int size)
        {
            using var bitmap = Draw(state, size);
            var handle = bitmap.GetHicon();
            try { return (Icon)Icon.FromHandle(handle).Clone(); }
            finally { DestroyIcon(handle); }
        }

        public static Bitmap Draw(ChatState state, int size)
        {
            var bitmap = new Bitmap(size, size);
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(size / 18f, size / 18f);

            var bubble = state == ChatState.Offline ? Color.FromArgb(153, 161, 171) : Color.FromArgb(18, 158, 79);
            using (var brush = new SolidBrush(bubble))
            {
                FillRounded(g, brush, 1, 1, 16, 13, 4);
                g.FillPolygon(brush, new[] { new PointF(4, 13), new PointF(4, 17.2f), new PointF(9, 13) });
            }
            FillRounded(g, Brushes.White, 4.5f, 4.7f, 9, 1.7f, 0.85f);
            FillRounded(g, Brushes.White, 4.5f, 8.3f, 6, 1.7f, 0.85f);

            if (state == ChatState.Unread)
            {
                // Clear a ring around the dot so it stands apart from the bubble.
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillEllipse(Brushes.Transparent, 8.5f, 8.5f, 10, 10);
                g.CompositingMode = CompositingMode.SourceOver;
                using var red = new SolidBrush(Color.FromArgb(230, 38, 31));
                g.FillEllipse(red, 9.5f, 9.5f, 8, 8);
            }
            return bitmap;
        }

        private static void FillRounded(Graphics g, Brush brush, float x, float y, float width, float height, float radius)
        {
            using var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + width - d, y, d, d, 270, 90);
            path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
            path.AddArc(x, y + height - d, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(brush, path);
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }
}
