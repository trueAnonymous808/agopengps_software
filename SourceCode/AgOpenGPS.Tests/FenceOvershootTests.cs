using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// A driven boundary that ends a few metres past its start crosses its own first stretch: the small overshoot
    /// is cut off, never the field.
    /// </summary>
    public class FenceOvershootTests
    {
        private static double Area(CBoundaryList b)
        {
            double sum = 0;
            var f = b.fenceLine;
            for (int k = 0, m = f.Count - 1; k < f.Count; m = k++)
                sum += (f[m].easting + f[k].easting) * (f[m].northing - f[k].northing);
            return Math.Abs(sum * 0.5);
        }

        [Test]
        public void OvershootPastTheStartKeepsTheField()
        {
            var b = new CBoundaryList();
            // up the west side, along the north, down the east, back west along the south and past the start
            for (double n = -5; n <= 100; n += 5) b.fenceLine.Add(new vec3(0, n, 0));
            for (double e = 5; e <= 100; e += 5) b.fenceLine.Add(new vec3(e, 100, 0));
            for (double n = 95; n >= 0; n -= 5) b.fenceLine.Add(new vec3(100, n, 0));
            for (double e = 97; e >= -5; e -= 5) b.fenceLine.Add(new vec3(e, 2 - e * 0.02, 0));   // (not through a corner point)

            Assert.That(b.RemoveSelfIntersections(), Is.True);
            Assert.That(Area(b), Is.GreaterThan(9000));
        }

        [Test]
        public void ASmallKinkIsStillCutOff()
        {
            var b = new CBoundaryList();
            b.fenceLine.Add(new vec3(0, 0, 0));
            b.fenceLine.Add(new vec3(50, 0, 0));
            b.fenceLine.Add(new vec3(52, 2, 0));
            b.fenceLine.Add(new vec3(47, 2, 0));   // a little loop near the corner
            b.fenceLine.Add(new vec3(51, -1, 0));
            b.fenceLine.Add(new vec3(100, 0, 0));
            b.fenceLine.Add(new vec3(100, 100, 0));
            b.fenceLine.Add(new vec3(0, 100, 0));

            Assert.That(b.RemoveSelfIntersections(), Is.True);
            Assert.That(Area(b), Is.GreaterThan(9500));
        }
    }
}
