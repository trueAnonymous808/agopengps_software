using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace AgOpenGPS
{
    /// <summary>Small changes drawn on existing button pictures.</summary>
    public static class UiIcons
    {
        private static readonly Color Spark = Color.FromArgb(255, 200, 0);

        /// <summary>A copy of the picture with two yellow four-point stars in the top-right corner, as on the Smart features icon.</summary>
        public static Bitmap WithSparkles(Image src)
        {
            var bmp = new Bitmap(src.Width, src.Height);
            using (var g = Graphics.FromImage(bmp))
            using (var brush = new SolidBrush(Spark))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawImage(src, 0, 0, src.Width, src.Height);
                float w = src.Width, h = src.Height;
                g.FillPolygon(brush, Star(w * 0.84f, h * 0.15f, w * 0.14f));
                g.FillPolygon(brush, Star(w * 0.65f, h * 0.30f, w * 0.07f));
            }
            return bmp;
        }

        // a four-point star: long points up, down, left and right, short ones between them
        private static PointF[] Star(float cx, float cy, float r)
        {
            var pts = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                float len = i % 2 == 0 ? r : r * 0.32f;
                pts[i] = new PointF(cx + (float)Math.Sin(a) * len, cy - (float)Math.Cos(a) * len);
            }
            return pts;
        }
    }
}
