using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;

namespace AgOpenGPS.Tests
{
    // The implement hangs on the rear axle: the distance off a bend is the rear axle's, not the front axle's or the antenna's
    public class LineOffsetTests
    {
        private static List<vec3> Bend(double radius, double step)
        {
            var line = new List<vec3>();
            for (double s = 0; s < 60; s += step)
                line.Add(new vec3(radius - radius * Math.Cos(s / radius), radius * Math.Sin(s / radius), s / radius));
            return line;
        }

        [TestCase(true, 0.5)]
        [TestCase(true, 1.2)]
        [TestCase(true, 5)]
        [TestCase(false, 0.5)]
        [TestCase(false, 1.2)]
        [TestCase(false, 5)]
        public void OnABendTheRearAxleIsMeasuredWhereItIs(bool sameWay, double step)
        {
            const double radius = 30, wheelbase = 2.8, off = 0.2;
            List<vec3> line = Bend(radius, step);
            // the rear axle 0.2 m inside the bend, beside the place 31.3 m along it
            double at = 31.3 / radius, heading = sameWay ? at : at + Math.PI, r = radius - off;
            var rear = new vec3(radius - r * Math.Cos(at), r * Math.Sin(at), heading);
            var front = new vec3(rear.easting + Math.Sin(heading) * wheelbase, rear.northing + Math.Cos(heading) * wheelbase, heading);

            Assert.That(CLineOffset.Nearest(line, front, 0, line.Count - 1, out int fa, out int fb), Is.True);
            Assert.That(CLineOffset.RearPiece(line, rear, fa, fb, sameWay, out int a, out int b), Is.True);
            double d = CLineOffset.Distance(line[a], line[b], rear);
            // (the straight pieces between the points cut the bend a little)
            Assert.That(d, Is.EqualTo(off).Within(0.005 + step * step / (8 * radius)));
        }

        [Test]
        public void AtTheStartOfTheLineThereAreStillTwoPoints()
        {
            List<vec3> line = Bend(30, 1);
            Assert.That(CLineOffset.RearPiece(line, new vec3(0.1, -2, 0), 0, 1, true, out int a, out int b), Is.True);
            Assert.That((a, b), Is.EqualTo((0, 1)));
        }

        [Test]
        public void TheDistanceIsPositiveOnTheRight()
        {
            var a = new vec3(500000, 200000, 0);
            var b = new vec3(500000, 200010, 0);
            Assert.That(CLineOffset.Distance(a, b, new vec3(500000.5, 200003, 0)), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(CLineOffset.Distance(b, a, new vec3(500000.5, 200003, 0)), Is.EqualTo(-0.5).Within(1e-9));
            Assert.That(CLineOffset.Distance(a, a, b), Is.NaN);
        }

        // Stanley's integral moves the line; what it is made from is the distance as the driver sees it
        [TestCase(true)]
        [TestCase(false)]
        public void TheLineMovedToTheDriversRightLeavesTheTractorOnItsLeft(bool sameWay)
        {
            var a = CLineOffset.MovedRight(new vec3(0, 0, 0.7), sameWay, 0.1);
            var b = CLineOffset.MovedRight(new vec3(Math.Sin(0.7) * 50, Math.Cos(0.7) * 50, 0.7), sameWay, 0.1);
            double off = CLineOffset.Distance(a, b, new vec3(Math.Sin(0.7) * 20, Math.Cos(0.7) * 20, 0));
            Assert.That(sameWay ? off : -off, Is.EqualTo(-0.1).Within(1e-9));
        }

        // the wheel sensor 1 degree out, the integral on: Stanley as CGuidance drives an AB line, both ways
        [TestCase(true, 1)]
        [TestCase(false, 1)]
        [TestCase(true, -1)]
        [TestCase(false, -1)]
        public void StanleysIntegralBringsTheTractorOntoTheLineBothWays(bool sameWay, double sensorOutDeg)
        {
            const double wheelbase = 2.8, dt = 0.1, v = 8 / 3.6, gain = 0.5;
            var a = new vec3(0, -1000, 0);
            var b = new vec3(0, 3000, 0);
            double x = 0, y = 0, heading = sameWay ? 0 : Math.PI, wheels = 0, inty = 0, off = 0;
            for (double t = 0; t < 180; t += dt)
            {
                double Off(vec3 p, vec3 from, vec3 to) => (sameWay ? 1 : -1) * CLineOffset.Distance(from, to, p);
                off = Off(new vec3(x, y, 0), a, b);
                var front = new vec3(x + Math.Sin(heading) * wheelbase, y + Math.Cos(heading) * wheelbase, 0);
                double atFront = Off(front, CLineOffset.MovedRight(a, sameWay, inty), CLineOffset.MovedRight(b, sameWay, inty));
                double asked = -(Math.Atan(atFront / 2.9) + heading - (sameWay ? 0 : Math.PI));
                inty -= off * gain * 0.01;
                wheels += Math.Max(-0.03, Math.Min(0.03, (asked - wheels) * 0.3));
                x += v * Math.Sin(heading) * dt;
                y += v * Math.Cos(heading) * dt;
                heading += v / wheelbase * Math.Tan(wheels + glm.toRadians(sensorOutDeg)) * dt;
            }
            Assert.That(Math.Abs(off), Is.LessThan(0.01));
        }

        // a locked contour: only the end ahead lets go, not the one the tractor has just come from
        [TestCase(true, 0, 1, false)]
        [TestCase(true, 45, 46, false)]
        [TestCase(true, 48, 49, true)]
        [TestCase(false, 48, 49, false)]
        [TestCase(false, 0, 1, true)]
        public void ALockedContourEndsOnlyAheadOfTheTractor(bool sameWay, int a, int b, bool ended)
        {
            Assert.That(CContour.AtStripEnd(sameWay, a, b, 50), Is.EqualTo(ended));
            // with Stanley as with pure pursuit (Stanley drove on past the end, up to three widths)
            Assert.That(Source("GPS/Classes/CContour.cs").Split(new[] { "if (LetGoAtStripEnd(ptCount)) return;" }, StringSplitOptions.None).Length - 1, Is.EqualTo(2));
        }

        private static string Source(string relative)
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!Directory.Exists(Path.Combine(dir, "GPS", "Classes"))) dir = Path.GetDirectoryName(dir);
            return File.ReadAllText(Path.Combine(dir, relative));
        }

        [Test]
        public void StanleyAndTheContourMeasureTheRearAxle()
        {
            string stanley = Source("GPS/Classes/CGuidance.cs"), contour = Source("GPS/Classes/CContour.cs");
            Assert.That(stanley, Does.Contain("CLineOffset.RearPiece(curList, pivot,"));
            Assert.That(stanley, Does.Contain("CLineOffset.MovedRight(curPtA, mf.ABLine.isHeadingSameWay, inty)"));
            Assert.That(contour, Does.Not.Contain("mf.pn.fix"), "the antenna can sit metres from the axle");
            Assert.That(contour.Split(new[] { "sideHillCompFactor" }, StringSplitOptions.None).Length - 1, Is.EqualTo(2), "side-hill compensation with Stanley too");
        }
    }
}
