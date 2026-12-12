using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AgOpenGPS.Tests
{
    public class TrailedImplementTests
    {
        // the tractor's rear axle round a circle of radius r (right turn about the origin); the hitch h behind it, a
        // cart (tankM, 0: none) and the implement trailing as a trailer does (each axle drawn straight towards its hitch,
        // no slide); the working point d behind the implement's axle. Its radius once settled.
        private static double WorkingRadius(double r, double h, double tankM, double toolM, double d)
        {
            double Ang(double s) => s / r;   // heading 0 = north at the start, turning right
            (double E, double N) Axle(double a) => (r - r * Math.Cos(a), r * Math.Sin(a));
            (double E, double N) Dir(double a) => (Math.Sin(a), Math.Cos(a));
            var start = Axle(0);
            var dir0 = Dir(0);
            double he = start.E - dir0.E * h, hn = start.N - dir0.N * h;
            double ke = he - dir0.E * tankM, kn = hn - dir0.N * tankM;      // the cart's axle
            double pe = (tankM > 0 ? ke : he) - dir0.E * toolM, pn = (tankM > 0 ? kn : hn) - dir0.N * toolM;
            double we = 0, wn = 0;
            for (double s = 0; s < 6 * Math.PI * r; s += 0.01)
            {
                double a = Ang(s);
                var ax = Axle(a);
                var d0 = Dir(a);
                he = ax.E - d0.E * h;
                hn = ax.N - d0.N * h;
                void Trail(double toE, double toN, ref double xe, ref double xn, double len)
                {
                    double dx = toE - xe, dy = toN - xn, l = Math.Sqrt(dx * dx + dy * dy);
                    xe = toE - dx / l * len;
                    xn = toN - dy / l * len;
                }
                if (tankM > 0)
                {
                    Trail(he, hn, ref ke, ref kn, tankM);
                    Trail(ke, kn, ref pe, ref pn, toolM);
                }
                else Trail(he, hn, ref pe, ref pn, toolM);
                // the working point: d further back along the implement's middle
                double fe = tankM > 0 ? ke : he, fn = tankM > 0 ? kn : hn;
                double ue = pe - fe, un = pn - fn, ul = Math.Sqrt(ue * ue + un * un);
                we = pe + ue / ul * d;
                wn = pn + un / ul * d;
            }
            return Math.Sqrt((we - r) * (we - r) + wn * wn);
        }

        [TestCase(30.0, 1.0, 0.0, 6.0, 0.0)]
        [TestCase(15.0, 1.2, 0.0, 4.0, 1.0)]
        [TestCase(40.0, 1.0, 3.0, 5.0, 1.0)]   // a cart between (tow between tank)
        public void TheImplementRunsOnTheLinesRadius(double rLine, double h, double tank, double tool, double d)
        {
            double k = CTrailedImplement.RadiusTerm(h, tank, tool, d);
            double shift = CTrailedImplement.CurveShiftM(1 / rLine, k);   // a right turn
            Assert.That(shift, Is.GreaterThan(0), "the tractor runs outward: left in a right turn");
            // the tractor driven that much wider: the working point on the line's radius
            double tractorR = rLine + shift;
            Assert.That(WorkingRadius(tractorR, h, tank, tool, d), Is.EqualTo(rLine).Within(0.02));
            // and without the shift it cuts inside by about as much
            Assert.That(rLine - WorkingRadius(rLine, h, tank, tool, d), Is.EqualTo(shift).Within(0.05));
        }

        [Test]
        public void ALeftTurnTheOtherWayAndNothingOnAStraight()
        {
            double k = CTrailedImplement.RadiusTerm(1, 0, 6, 0);
            Assert.That(CTrailedImplement.CurveShiftM(-1 / 30.0, k), Is.EqualTo(-CTrailedImplement.CurveShiftM(1 / 30.0, k)).Within(1e-12));
            Assert.That(CTrailedImplement.CurveShiftM(0, k), Is.EqualTo(0));
            // a sharp corner of the line: never more than the limit
            Assert.That(CTrailedImplement.CurveShiftM(1 / 0.5, k), Is.EqualTo(CTrailedImplement.MaxShiftM));
        }

        [Test]
        public void OnASlopeTheTractorRunsUphillByWhatWasMeasured()
        {
            // 5 cm per degree, the right side 4 degrees down: 20 cm to the left (uphill)
            Assert.That(CTrailedImplement.SlopeShiftM(4, 5), Is.EqualTo(0.20).Within(1e-12));
            Assert.That(CTrailedImplement.SlopeShiftM(-3, 5), Is.EqualTo(-0.15).Within(1e-12));
            Assert.That(CTrailedImplement.SlopeShiftM(4, 0), Is.EqualTo(0), "not measured: nothing");
            Assert.That(CTrailedImplement.SlopeShiftM(double.NaN, 5), Is.EqualTo(0));
        }

        [Test]
        public void ItFindsTheLinesCurvature()
        {
            // a right arc of 25 m: points every metre, driving north then turning right
            var pts = new List<vec2>();
            for (double s = 0; s <= 60; s += 1) pts.Add(new vec2(25 - 25 * Math.Cos(s / 25), 25 * Math.Sin(s / 25)));
            Assert.That(CTrailedImplement.MeanCurvature(pts, 30, 8, 4), Is.EqualTo(1 / 25.0).Within(0.002));
            // and the same driven the other way: a left turn
            pts.Reverse();
            Assert.That(CTrailedImplement.MeanCurvature(pts, 30, 8, 4), Is.EqualTo(-1 / 25.0).Within(0.002));
        }
    }
}
