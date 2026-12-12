using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Tests
{
    public class TurnShapeTests
    {
        private const double R = 8, Step = 0.2;
        private static readonly double Sigma = CTurnShape.Sharpness(25, 3, 3, R);

        [Test]
        public void TurnSpeed_TakesTheFasterOfNowAndLastTurn()
        {
            Assert.That(CTurnShape.TurnSpeedMs(5, 12), Is.EqualTo(12 / 3.6).Within(1e-9));
        }

        [Test]
        public void TurnSpeed_ClampsAStop()
        {
            Assert.That(CTurnShape.TurnSpeedMs(0, double.NaN), Is.EqualTo(1.5));
        }

        [Test]
        public void TurnSpeed_ClampsFast()
        {
            Assert.That(CTurnShape.TurnSpeedMs(40, 30), Is.EqualTo(6));
        }

        [Test]
        public void Sharpness_MatchesTheBicycleModel()
        {
            double d = Math.Atan(3.0 / 8), c = Math.Cos(d);
            Assert.That(CTurnShape.Sharpness(20, 2.5, 3, 8), Is.EqualTo(0.7 * 20 * Math.PI / 180 / (2.5 * 3 * c * c)).Within(1e-12));
        }

        [Test]
        public void Sharpness_InvalidIsNaN()
        {
            Assert.That(double.IsNaN(CTurnShape.Sharpness(20, 2.5, 0, 8)), Is.True);
            Assert.That(double.IsNaN(CTurnShape.Sharpness(20, 2.5, 3, double.NaN)), Is.True);
        }

        [TestCase(90)]
        [TestCase(180)]
        public void CcTurn_EndsOnHeadingWithinLimits(double deg)
        {
            var p = CTurnShape.CcTurn(deg * Math.PI / 180, R, Sigma, Step, false);
            Assert.That(p[p.Count - 1].heading, Is.EqualTo(deg * Math.PI / 180).Within(0.001));
            AssertLimits(p, Step);
        }

        [Test]
        public void CcTurn_SmallAngleHasNoArc()
        {
            double th = 0.5 * (1 / R) * (1 / R) / Sigma;   // below kmax^2/sigma
            var p = CTurnShape.CcTurn(th, R, Sigma, Step / 10, false);
            double peak = Enumerable.Range(0, p.Count - 2).Max(i => Math.Abs(CTurnShape.CurvatureAt(p, i)));
            Assert.That(peak, Is.EqualTo(Math.Sqrt(th * Sigma)).Within(0.03 * Math.Sqrt(th * Sigma)));
            Assert.That(peak, Is.LessThan(0.99 / R));
            AssertLimits(p, Step / 10);
        }

        [Test]
        public void CcTurn_LeftMirrorsRight()
        {
            var r = CTurnShape.CcTurn(Math.PI / 2, R, Sigma, Step, false);
            var l = CTurnShape.CcTurn(Math.PI / 2, R, Sigma, Step, true);
            Assert.That(l[l.Count - 1].easting, Is.EqualTo(-r[r.Count - 1].easting).Within(1e-9));
            Assert.That(l[l.Count - 1].northing, Is.EqualTo(r[r.Count - 1].northing).Within(1e-9));
        }

        [Test]
        public void CcTurn_InvalidIsNull()
        {
            Assert.That(CTurnShape.CcTurn(Math.PI, R, double.NaN, Step, false), Is.Null);
            Assert.That(CTurnShape.CcTurn(Math.PI, 0, Sigma, Step, false), Is.Null);
        }

        [TestCase(45)]
        [TestCase(90)]
        [TestCase(135)]
        public void WidePiece_EndsStraightOnTheAngle(double deg)
        {
            var p = CTurnShape.WidePiece(deg * Math.PI / 180, R, Sigma, Step, false);
            Assert.That(p[p.Count - 1].heading, Is.EqualTo(deg * Math.PI / 180).Within(0.001));
            Assert.That(CTurnShape.CurvatureAt(p, p.Count - 2), Is.EqualTo(0).Within(1e-6));
            AssertLimits(p, Step);
        }

        [TestCase(20)]
        [TestCase(160)]
        public void WidePiece_RejectsObliqueAngles(double deg)
        {
            Assert.That(CTurnShape.WidePiece(deg * Math.PI / 180, R, Sigma, Step, false), Is.Null);
        }

        [Test]
        public void Place_MovesAndTurnsTheShape()
        {
            var p = CTurnShape.Place(new List<vec3> { new vec3(0, 0, 0), new vec3(0, 1, 0) }, new vec3(10, 20, Math.PI / 2));
            Assert.That(p[1].easting, Is.EqualTo(11).Within(1e-9));
            Assert.That(p[1].northing, Is.EqualTo(20).Within(1e-9));
            Assert.That(p[1].heading, Is.EqualTo(Math.PI / 2).Within(1e-9));
        }

        private static double Side(List<vec3> p, bool left) => left ? -p[p.Count - 1].easting : p[p.Count - 1].easting;

        [TestCase(0.2)]
        [TestCase(1.0)]
        [TestCase(1.6)]
        public void Omega_EndsOnTheNextTrackReversed(double dOverR)
        {
            var p = CTurnShape.Omega(dOverR * R, R, Sigma, Step, false);
            Assert.That(Side(p, false), Is.EqualTo(dOverR * R).Within(0.001));
            Assert.That(Math.Abs(Math.Cos(p[p.Count - 1].heading - Math.PI) - 1), Is.LessThan(1e-6));
            AssertLimits(p, Step);
        }

        [Test]
        public void Omega_CoversTheBandAbove2R()
        {
            double d = 0.5 * (2 * R + CTurnShape.WideMinOffset(R, Sigma));   // between 2R and dWide
            Assert.That(d, Is.GreaterThan(2 * R));
            var p = CTurnShape.Omega(d, R, Sigma, Step, false);
            Assert.That(p, Is.Not.Null);
            Assert.That(Side(p, false), Is.EqualTo(d).Within(0.001));
            AssertLimits(p, Step);
        }

        [Test]
        public void Omega_LeftMirrorsRight()
        {
            var r = CTurnShape.Omega(10, R, Sigma, Step, false);
            var l = CTurnShape.Omega(10, R, Sigma, Step, true);
            Assert.That(Side(l, true), Is.EqualTo(Side(r, false)).Within(0.001));
        }

        [Test]
        public void Omega_OutOfRangeIsNull()
        {
            Assert.That(CTurnShape.Omega(CTurnShape.WideMinOffset(R, Sigma) + 1, R, Sigma, Step, false), Is.Null);
        }

        // the one-sided omega: into the next line without a bulge to the boundary side (no reversing)
        [TestCase(0.3, false)]
        [TestCase(1.0, false)]
        [TestCase(1.5, false)]
        [TestCase(1.0, true)]
        public void OneSidedOmega_EndsOnTheNextTrackReversed(double dOverR, bool left)
        {
            var p = CTurnShape.OneSidedOmega(dOverR * R, R, Sigma, Step, left);
            Assert.That(p, Is.Not.Null);
            Assert.That(Side(p, left), Is.EqualTo(dOverR * R).Within(0.001));
            Assert.That(Math.Abs(Math.Cos(p[p.Count - 1].heading - Math.PI) - 1), Is.LessThan(1e-6));
            AssertLimits(p, Step);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OneSidedOmega_NeverGoesToTheBoundarySide(bool left)
        {
            var p = CTurnShape.OneSidedOmega(1.0 * R, R, Sigma, Step, left);
            // nothing on the far side of the line the turn starts from
            Assert.That(p.Min(v => left ? -v.easting : v.easting), Is.GreaterThan(-1e-6));
            // the plain omega for the same gap does bulge there (why this one exists)
            var o = CTurnShape.Omega(1.0 * R, R, Sigma, Step, left);
            Assert.That(o.Min(v => left ? -v.easting : v.easting), Is.LessThan(-0.5));
        }

        [Test]
        public void OneSidedOmega_TooWideIsNull()
        {
            Assert.That(CTurnShape.OneSidedOmega(3 * R, R, Sigma, Step, false), Is.Null);
            Assert.That(CTurnShape.OneSidedOmega(-1, R, Sigma, Step, false), Is.Null);
        }

        [Test]
        public void WideMinOffset_IsAbove2R()
        {
            Assert.That(CTurnShape.WideMinOffset(R, Sigma), Is.GreaterThan(2 * R));
        }

        [Test]
        public void WideMinOffset_TendsTo2R()
        {
            Assert.That(CTurnShape.WideMinOffset(R, 1e6), Is.EqualTo(2 * R).Within(0.01));
        }

        [Test]
        public void UseWideTurn_MovesTheSwitchOnlyWhenSmooth()
        {
            double d = 0.5 * (2 * R + CTurnShape.WideMinOffset(R, Sigma));
            Assert.That(CTurnShape.UseWideTurn(d, R, Sigma, true), Is.False);
            Assert.That(CTurnShape.UseWideTurn(d, R, Sigma, false), Is.True);
            Assert.That(CTurnShape.UseWideTurn(d, R, double.NaN, true), Is.True);
        }

        [Test]
        public void PieceAngle_SquareHeadlandIs90()
        {
            Assert.That(CTurnShape.PieceAngle(0, Math.PI / 2, false), Is.EqualTo(Math.PI / 2).Within(1e-9));
            Assert.That(CTurnShape.PieceAngle(0, 3 * Math.PI / 2, false), Is.EqualTo(Math.PI / 2).Within(1e-9));
        }

        [Test]
        public void PieceAngle_ObliqueHeadland()
        {
            Assert.That(CTurnShape.PieceAngle(0, Math.PI / 3, false), Is.EqualTo(Math.PI / 3).Within(1e-9));
            Assert.That(CTurnShape.PieceAngle(0, Math.PI / 3, true), Is.EqualTo(2 * Math.PI / 3).Within(1e-9));
        }

        [Test]
        public void SigmaLatch_HoldsTheValueWhileTheTurnIsBuilt()
        {
            var latch = new CTurnSigmaLatch();
            double live = 0.01;
            Assert.That(latch.Get(0, () => live), Is.EqualTo(0.01));
            live = 0.05;                                            // the speed changed between build frames
            Assert.That(latch.Get(1, () => live), Is.EqualTo(0.01));
            Assert.That(latch.Get(2, () => live), Is.EqualTo(0.01));
            Assert.That(latch.Get(0, () => live), Is.EqualTo(0.05)); // a new build starts fresh
        }

        [Test]
        public void SigmaLatch_FirstUseOutsidePhaseZeroComputes()
        {
            var latch = new CTurnSigmaLatch();
            Assert.That(latch.Get(1, () => 0.02), Is.EqualTo(0.02));
        }

        [TestCase(90)]
        [TestCase(45)]
        [TestCase(135)]
        public void PushWidePiece_KeepsTheEndAlongTheTurnLine(double deg)
        {
            // a straight turn line ahead, running in the direction the piece ends in; pushed forward until it touches
            double th = deg * Math.PI / 180, step = R * 0.1;
            Func<vec3, bool> isOut = p => p.northing * Math.Sin(th) - p.easting * Math.Cos(th) > 30;
            var piece = CTurnShape.Place(CTurnShape.WidePiece(th, R, Sigma, step, false), new vec3(0, 0, 0));
            var kept = CTurnShape.PushWidePiece(piece, 0, isOut, false);
            Assert.That(kept[kept.Count - 1].heading, Is.EqualTo(th).Within(0.5 * Math.PI / 180));
            Assert.That(Math.Abs(CTurnShape.CurvatureAt(kept, kept.Count - 2)), Is.LessThanOrEqualTo(Sigma * step));
            Assert.That(kept.Count(p => isOut(p)), Is.LessThanOrEqualTo(3), "only the very end may reach over the line");
        }

        // curvature never above 1/R (+1%), curvature changing no faster than sigma (+5%), straight at both ends
        private static void AssertLimits(List<vec3> p, double step)
        {
            int last = p.Count - 2;
            if (glm.Distance(p[last], p[last + 1]) < step / 2) last--;   // a short closing segment says little
            double prev = 0;
            for (int i = 0; i <= last; i++)
            {
                double k = CTurnShape.CurvatureAt(p, i);
                Assert.That(Math.Abs(k), Is.LessThanOrEqualTo(1.01 / R), "curvature at " + i);
                Assert.That(Math.Abs(k - prev), Is.LessThanOrEqualTo(1.05 * Sigma * step + 1e-9), "sharpness at " + i);
                prev = k;
            }
            Assert.That(Math.Abs(CTurnShape.CurvatureAt(p, last)), Is.LessThanOrEqualTo(Sigma * step), "not straight at the end");
        }
    }
}
