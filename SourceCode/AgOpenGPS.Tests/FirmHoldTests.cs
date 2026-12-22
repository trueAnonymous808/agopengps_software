using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    /// <summary>The hybrid's firmer hold of the line: closer on rough ground, and no swinging on a slow steering.</summary>
    public class FirmHoldTests
    {
        // the LQR alone within the distance the hybrid leaves to it, on a motor that turns the wheels by gain x error, late
        private static void Drive(double weight, double speedMs, double gain, double topDegS, double late, double start, double pushDegS,
            out double rmsCm, out double worstEndCm)
        {
            const double L = 2.8, D = Math.PI / 180;
            var lqr = new CSteerLqr { WeightSteer = weight };
            var rnd = new Random(7);
            int back = (int)Math.Round(late * 10), steps = lqr.DelaySteps(DeadTime(gain, late));
            var sent = new double[640];
            var chain = new double[steps];
            double x = start, h = 0, wheel = 0, push = 0, sq = 0;
            worstEndCm = 0;
            for (int i = 40; i < 640; i++)
            {
                for (int j = 0; j < steps; j++) chain[j] = sent[i - j - 1] * D;
                sent[i] = lqr.Steer(x, h, chain, speedMs, L, 0, 30 * D) / D;
                for (int k = 0; k < 5; k++)
                    wheel += Math.Max(-topDegS, Math.Min(topDegS, gain * (sent[i - back] - wheel))) * 0.02;
                push += -push * 0.1 + (rnd.NextDouble() - 0.5) * pushDegS;
                h += (speedMs / L * Math.Tan(wheel * D) + push * D) * 0.1;
                x += speedMs * Math.Sin(h) * 0.1;
                sq += x * x;
                if (i > 440) worstEndCm = Math.Max(worstEndCm, Math.Abs(x) * 100);
            }
            rmsCm = Math.Sqrt(sq / 600) * 100;
        }

        // what the program measures as the dead time: the lateness and a part of the wheels' slow coming
        private static double DeadTime(double gain, double late) => Math.Round(late + 0.55 / gain, 1);

        [Test]
        public void ItHoldsTheLineCloser_OnRoughGround()
        {
            foreach (int calm in new[] { 3, 5, 7 })
                foreach (double v in new[] { 2.0, 3.0, 4.0 })
                {
                    double dead = DeadTime(1.65, 0.2);
                    Drive(CSteerLqr.StyleWeight(calm, false, dead), v, 1.65, 7.5, 0.2, 0, 2, out double plain, out _);
                    Drive(CSteerLqr.StyleWeight(calm, true, dead), v, 1.65, 7.5, 0.2, 0, 2, out double firm, out _);
                    Assert.That(firm, Is.LessThan(plain * 0.92), "calm " + calm + ", " + v + " m/s");
                }
        }

        [Test]
        public void ItDoesNotSwing_WhateverTheSteeringAndTheSpeed()
        {
            foreach (int calm in new[] { 1, 3, 5, 7, 10 })
                foreach (var g in new[] { (2.7, 14.0, 0.2), (1.65, 7.5, 0.2), (1.5, 5.0, 0.2), (1.4, 5.0, 0.3), (1.2, 5.0, 0.3), (1.2, 5.0, 0.5), (1.0, 5.0, 0.7) })
                    foreach (double v in new[] { 1.0, 1.5, 2.3, 3.5, 5.0, 7.0 })
                    {
                        double weight = CSteerLqr.StyleWeight(calm, true, Math.Min(1, DeadTime(g.Item1, g.Item3)));   // (the program takes 1 s at most)
                        Drive(weight, v, g.Item1, g.Item2, g.Item3, 0.15, 0, out _, out double end);
                        Assert.That(end, Is.LessThan(2), "calm " + calm + ", motor " + g + ", " + v + " m/s, weight " + weight);
                    }
        }

        [Test]
        public void SwitchedOff_TheWeightIsAsBefore_AndFirmIsNeverCalmer()
        {
            Assert.That(CSteerLqr.StyleWeight(5, false, 0.4), Is.EqualTo(10));
            Assert.That(CSteerLqr.StyleWeight(1, false, 0.4), Is.EqualTo(6));
            for (int calm = 1; calm <= 10; calm++)
                foreach (double dead in new[] { 0.1, 0.3, 0.5, 0.8 })
                    Assert.That(CSteerLqr.StyleWeight(calm, true, dead), Is.LessThanOrEqualTo(CSteerLqr.StyleWeight(calm, false, dead)));
        }
    }
}
