using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AgOpenGPS.Tests
{
    /// <summary>The turning lost to tyre slip: learnt from the heading, kept, and made up for in the steering loop.</summary>
    public class TurnShareTests
    {
        private const double L = 2.8;

        // drives weaving turns with a tractor that turns only share(angle, km/h) of what its wheels say
        private static void Teach(CTurnShare s, Func<double, double, double> real, double seconds, double t0 = 0, double zeroHeading = 350)
        {
            double h = zeroHeading;
            var past = new Queue<double>();
            for (int i = 0; i < seconds * 10; i++)
            {
                double t = t0 + i * 0.1, kmh = (i / 600) % 2 == 0 ? 4 : 10;
                double w = 20 * Math.Sin(i * 0.1 * 2 * Math.PI / 40);
                past.Enqueue(w);
                double acting = past.Count > 2 ? past.Dequeue() : 0;   // 0.2 s later
                double turn = acting * real(acting, kmh);
                h += kmh / 3.6 * Math.Tan(turn * Math.PI / 180) / L * 0.1 * 180 / Math.PI;
                s.Learn(t, w, ((h % 360) + 360) % 360, kmh / 3.6, L, true);
            }
        }

        [Test]
        public void TheShare_IsLearntBySideAndSpeed()
        {
            var s = new CTurnShare();
            Teach(s, (w, v) => v < 7 ? 0.9 : w > 0 ? 0.6 : 0.75, 1200);
            Assert.That(s.Measured(6, 10), Is.EqualTo(0.6).Within(0.06));
            Assert.That(s.Measured(-6, 10), Is.EqualTo(0.75).Within(0.06));
            Assert.That(s.Measured(6, 4), Is.EqualTo(0.9).Within(0.06));
        }

        [Test]
        public void AGoodTractor_StaysAsItIs()
        {
            var s = new CTurnShare();
            Assert.That(s.Turning(7, 9), Is.EqualTo(7), "nothing known: nothing changed");
            Assert.That(s.WheelsFor(7, 9), Is.EqualTo(7).Within(1e-5));
            Teach(s, (w, v) => 1, 1200);
            foreach (double w in new[] { -15.0, -5, 3, 10 })
                Assert.That(s.Turning(w, 8), Is.EqualTo(w).Within(Math.Abs(w) * 0.05));
        }

        [Test]
        public void ThereAndBack_IsTheSameAngle_AndGoesUpEvenly()
        {
            var s = new CTurnShare();
            Teach(s, (w, v) => Math.Abs(w) < 8 ? 0.55 : 0.9, 1200);
            double last = -99;
            for (double w = -30; w <= 30; w += 0.5)
            {
                double turning = s.Turning(w, 8);
                Assert.That(turning, Is.GreaterThan(last), "never the other way round");
                last = turning;
                Assert.That(s.WheelsFor(turning, 8), Is.EqualTo(w).Within(0.01));
            }
        }

        [Test]
        public void BadData_AndHeadingJumps_TeachNothing()
        {
            var s = new CTurnShare();
            string before = s.Save();
            for (int i = 0; i < 600; i++) s.Learn(i * 0.1, 8, i, 2, L, false);
            for (int i = 0; i < 600; i++) s.Learn(100 + i * 0.1, i % 10 < 5 ? 8 : -8, 0, 2, L, true);
            for (int i = 0; i < 600; i++) s.Learn(200 + i * 0.1, 8, double.NaN, 2, L, true);
            for (int i = 0; i < 600; i++) s.Learn(300 + i, 8, 0, 2, L, true);
            Assert.That(s.Save(), Is.EqualTo(before));
        }

        [Test]
        public void ItIsKept_AndRubbishIsRefused()
        {
            var s = new CTurnShare();
            Teach(s, (w, v) => 0.6, 900);
            var kept = new CTurnShare();
            kept.Load(s.Save());
            Assert.That(kept.Measured(6, 10), Is.EqualTo(s.Measured(6, 10)).Within(0.02));
            foreach (string bad in new[] { null, "", "abc", "0.1:5", s.Save().Replace("0.", "9."), s.Save() + " 1.00:0" })
            {
                kept.Load(bad);
                Assert.That(kept.Measured(6, 10), Is.EqualTo(1), bad);
            }
        }

        // the LQR loop holding the line under slow pushes; returns the rms distance off the line (cm)
        private static double Hold(CTurnShare s, double real, double kmh)
        {
            const double dt = 0.1, D = Math.PI / 180;
            var lqr = new CSteerLqr();
            int n = lqr.DelaySteps(0.35);
            var sent = new List<double>(new double[n]);
            var rnd = new Random(3);
            double x = 0, h = 0, w = 0, push = 0, v = kmh / 3.6, sum = 0;
            for (int i = 0; i < 6000; i++)
            {
                push += -push / 4 * dt + (rnd.NextDouble() - 0.5) * 0.5;
                var chain = new double[n];
                for (int k = 0; k < n; k++) chain[k] = (s == null ? sent[k] : s.Turning(sent[k], kmh)) * D;
                double u = lqr.Steer(x + (rnd.NextDouble() - 0.5) * 0.02, h, chain, v, L, 0.0, 0.5) / D;
                if (s != null) u = s.WheelsFor(u, kmh);
                double target = sent[n - 1];
                sent.Insert(0, u);
                sent.RemoveAt(n);
                w += Math.Max(-1.7, Math.Min(1.7, target - w));
                h += v * Math.Tan((w * real + push) * D) / L * dt;
                x += v * Math.Sin(h) * dt;
                sum += x * x;
            }
            return Math.Sqrt(sum / 6000) * 100;
        }

        [Test]
        public void TheLineIsHeldBetter_AndAWrongShareDoesNotSwing()
        {
            var s = new CTurnShare();
            Teach(s, (w, v) => 0.55, 1200);
            foreach (double kmh in new[] { 6.0, 9, 13 })
            {
                double plain = Hold(null, 0.55, kmh), made = Hold(s, 0.55, kmh);
                Assert.That(made, Is.LessThan(plain * 0.85), kmh + " km/h");
                // learnt on soft ground, now on hard: no worse than without
                Assert.That(Hold(s, 1, kmh), Is.LessThan(Hold(null, 1, kmh) * 1.05), kmh + " km/h on hard ground");
            }
        }
    }
}
