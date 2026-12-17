using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AgOpenGPS.Tests
{
    /// <summary>The quicker point-in-polygon and the coverage patches' boxes give exactly what the old code gave.</summary>
    public class GeometrySpeedupTests
    {
        // the point-in-polygon test as it was
        private static bool OldInPolygon(List<vec3> polygon, vec3 testPoint)
        {
            bool result = false;
            int j = polygon.Count - 1;
            for (int i = 0; i < polygon.Count; i++)
            {
                if ((polygon[i].easting < testPoint.easting && polygon[j].easting >= testPoint.easting)
                    || (polygon[j].easting < testPoint.easting && polygon[i].easting >= testPoint.easting))
                {
                    if (polygon[i].northing + (testPoint.easting - polygon[i].easting)
                        / (polygon[j].easting - polygon[i].easting) * (polygon[j].northing - polygon[i].northing)
                        < testPoint.northing)
                    {
                        result = !result;
                    }
                }
                j = i;
            }
            return result;
        }

        [Test]
        public void PointInPolygonIsUnchanged()
        {
            var rnd = new Random(3);
            for (int p = 0; p < 300; p++)
            {
                // a star shaped field with points on a coarse grid now and then (equal eastings: the edge cases)
                int n = rnd.Next(0, 60);
                var poly = new List<vec3>();
                var poly2 = new List<vec2>();
                for (int i = 0; i < n; i++)
                {
                    double a = 2 * Math.PI * i / Math.Max(1, n), r = 50 + rnd.NextDouble() * 100;
                    double e = r * Math.Sin(a), nn = r * Math.Cos(a);
                    if (rnd.Next(4) == 0) { e = Math.Round(e / 10) * 10; nn = Math.Round(nn / 10) * 10; }
                    poly.Add(new vec3(e, nn, 0));
                    poly2.Add(new vec2(e, nn));
                }
                for (int t = 0; t < 200; t++)
                {
                    double e = (rnd.NextDouble() - 0.5) * 360, nn = (rnd.NextDouble() - 0.5) * 360;
                    if (rnd.Next(4) == 0) { e = Math.Round(e / 10) * 10; nn = Math.Round(nn / 10) * 10; }
                    var tp = new vec3(e, nn, 0);
                    bool old = OldInPolygon(poly, tp);
                    Assert.That(poly.IsPointInPolygon(tp), Is.EqualTo(old));
                    Assert.That(poly.IsPointInPolygon(new vec2(e, nn)), Is.EqualTo(old));
                    Assert.That(poly2.IsPointInPolygon(new vec2(e, nn)), Is.EqualTo(old));
                    Assert.That(poly2.IsPointInPolygon(tp), Is.EqualTo(old));
                }
            }
        }

        // the drawing's test: any third point from index 1 inside every plane
        private static bool AnySampledInside(List<vec3> patch, double[] f)
        {
            for (int i = 1; i < patch.Count; i += 3)
            {
                double e = patch[i].easting, n = patch[i].northing;
                if (f[0] * e + f[1] * n + f[3] <= 0) continue;
                if (f[4] * e + f[5] * n + f[7] <= 0) continue;
                if (f[16] * e + f[17] * n + f[19] <= 0) continue;
                if (f[20] * e + f[21] * n + f[23] <= 0) continue;
                if (f[8] * e + f[9] * n + f[11] <= 0) continue;
                if (f[12] * e + f[13] * n + f[15] <= 0) continue;
                return true;
            }
            return false;
        }

        [Test, Explicit("timing: the old and the new ways side by side")]
        public void MeasureSpeedups()
        {
            var rnd = new Random(2);
            var w = new System.Diagnostics.Stopwatch();

            // a 3000 point field and 50 points tested (one fix of section control)
            var poly = new List<vec3>();
            for (int i = 0; i < 3000; i++)
            {
                double a = 2 * Math.PI * i / 3000, r = 400 + 30 * Math.Sin(a * 7);
                poly.Add(new vec3(r * Math.Sin(a), r * Math.Cos(a), 0));
            }
            var pts = new List<vec3>();
            for (int i = 0; i < 50; i++) pts.Add(new vec3(rnd.NextDouble() * 800 - 400, rnd.NextDouble() * 800 - 400, 0));
            int hits = 0;
            for (int round = 0; round < 2; round++)
            {
                w.Restart();
                for (int k = 0; k < 200; k++) foreach (vec3 p in pts) if (OldInPolygon(poly, p)) hits++;
                double oldMs = w.Elapsed.TotalMilliseconds / 200;
                w.Restart();
                for (int k = 0; k < 200; k++) foreach (vec3 p in pts) if (poly.IsPointInPolygon(p)) hits++;
                double newMs = w.Elapsed.TotalMilliseconds / 200;
                if (round == 1) TestContext.Out.WriteLine($"50 boundary tests a fix: old {oldMs:0.000} ms, new {newMs:0.000} ms ({hits})");
            }

            // 2400 patches (about 50 ha), a view that holds a tenth of them
            var patches = new List<List<vec3>>();
            for (int k = 0; k < 2400; k++)
            {
                var patch = new List<vec3> { new vec3(1, 2, 3) };
                double e = rnd.NextDouble() * 800 - 400, n = rnd.NextDouble() * 800 - 400;
                for (int s = 0; s < 62; s++) { patch.Add(new vec3(e - 6, n + s, 0)); patch.Add(new vec3(e + 6, n + s, 0)); }
                patches.Add(patch);
            }
            var f = new double[24];
            // the box -100..100 east and north as four planes (the far and near ones let all through)
            f[0] = -1; f[3] = 100; f[4] = 1; f[7] = 100; f[16] = 0; f[17] = 1; f[19] = 100; f[20] = 0; f[21] = -1; f[23] = 100; f[11] = 1; f[15] = 1;
            int drawn = 0;
            for (int round = 0; round < 2; round++)
            {
                w.Restart();
                for (int k = 0; k < 50; k++) foreach (var p in patches) if (AnySampledInside(p, f)) drawn++;
                double oldMs = w.Elapsed.TotalMilliseconds / 50;
                w.Restart();
                for (int k = 0; k < 50; k++) foreach (var p in patches) if (!CPatchBounds.OutsideFrustum(p, f) && AnySampledInside(p, f)) drawn++;
                double newMs = w.Elapsed.TotalMilliseconds / 50;
                if (round == 1) TestContext.Out.WriteLine($"culling 2400 patches a frame: old {oldMs:0.000} ms, new {newMs:0.000} ms ({drawn})");
            }
        }

        [Test]
        public void APatchLeftOutByItsBoxHadNoPointInView()
        {
            var rnd = new Random(5);
            int leftOut = 0;
            for (int k = 0; k < 3000; k++)
            {
                // a patch somewhere in a 2 km square, growing over several frames
                var patch = new List<vec3> { new vec3(10, 200, 30) };
                double e = (rnd.NextDouble() - 0.5) * 2000, n = (rnd.NextDouble() - 0.5) * 2000, h = rnd.NextDouble() * 6.28;
                var f = new double[24];
                for (int i = 0; i < 24; i++) f[i] = (rnd.NextDouble() - 0.5) * 2;
                for (int i = 0; i < 24; i += 4) f[i + 3] = (rnd.NextDouble() - 0.5) * 1500;
                for (int frame = 0; frame < 5; frame++)
                {
                    for (int s = 0; s < 20; s++)
                    {
                        e += Math.Sin(h);
                        n += Math.Cos(h);
                        patch.Add(new vec3(e - 3 * Math.Cos(h), n + 3 * Math.Sin(h), 0));
                        patch.Add(new vec3(e + 3 * Math.Cos(h), n - 3 * Math.Sin(h), 0));
                    }
                    if (CPatchBounds.OutsideFrustum(patch, f))
                    {
                        leftOut++;
                        Assert.That(AnySampledInside(patch, f), Is.False);
                    }
                    double cx = e + (rnd.NextDouble() - 0.5) * 200, cy = n + (rnd.NextDouble() - 0.5) * 200;
                    if (CPatchBounds.OutsideBox(patch, cx - 50, cx + 50, cy - 50, cy + 50))
                    {
                        for (int i = 1; i < patch.Count; i++)
                            Assert.That(patch[i].easting < cx - 50 || patch[i].easting > cx + 50 || patch[i].northing < cy - 50 || patch[i].northing > cy + 50);
                    }
                }
                // a patch emptied and filled again starts its box over
                patch.Clear();
                patch.Add(new vec3(1, 2, 3));
                patch.Add(new vec3(5000, 5000, 0));
                Assert.That(CPatchBounds.OutsideBox(patch, 4990, 5010, 4990, 5010), Is.False);
            }
            Assert.That(leftOut, Is.GreaterThan(100));   // the boxes do leave patches out
        }
    }
}
