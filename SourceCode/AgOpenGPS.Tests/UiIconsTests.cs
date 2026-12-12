using NUnit.Framework;
using System.Drawing;

namespace AgOpenGPS.Tests
{
    public class UiIconsTests
    {
        private static int YellowInTopRight(Bitmap b)
        {
            int n = 0;
            for (int y = 0; y < b.Height * 3 / 10; y++)
                for (int x = b.Width * 7 / 10; x < b.Width; x++)
                {
                    Color c = b.GetPixel(x, y);
                    if (c.A > 200 && c.R > 230 && c.G > 170 && c.B < 60) n++;
                }
            return n;
        }

        private static Bitmap MakeAndSparkle(Bitmap src)
        {
            using (var g = Graphics.FromImage(src))
            using (var pen = new Pen(Color.FromArgb(40, 160, 60), 8))
                g.DrawArc(pen, 12, 8, 40, 40, 180, 180);
            return UiIcons.WithSparkles(src);
        }

        [Test]
        public void WithSparkles_KeepsSizeAndAddsYellow()
        {
            // a stand-in for the U-turn button picture: a green shape on a clear background
            using (var src = new Bitmap(64, 64))
            using (var result = MakeAndSparkle(src))
            {
                Assert.That(result.Size, Is.EqualTo(src.Size));
                Assert.That(YellowInTopRight(src), Is.EqualTo(0));
                Assert.That(YellowInTopRight(result), Is.GreaterThanOrEqualTo(20));
            }
        }
    }
}
