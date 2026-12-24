using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Tests
{
    // The hybrid on bumpy ground. A tractor on its tyres rocks sideways about once to twice a second; with the antenna
    // near 3 m up every degree swings it 5 cm, and the roll compensation, a little late, leaves a part of that in the
    // position. Stones jolt it and turn it a little.
    public partial class FieldTractorTests
    {
        internal sealed class Ground
        {
            public string Name;
            public double RollRmsDeg = 1.5, RollHz = 1.3, RollLateS = 0.05, StonesPerMin = 4, StoneDeg = 4, KickDeg = 0.4,
                NoiseM = 0.0025, NoiseDeg = 0.025, BandDeg = 0, SlipMs = 0, SlipDeg = 0, LaterKmh = 0, HeadErrDeg = 0;   // as the recordings of 19-21 Dec 2026 show them on the line
        }

        internal struct Rough { public double RmsCm, WorstCm, AskedDegS, WheelDegS, SlideMs; }

        internal static readonly Ground Recorded = new Ground { Name = "as recorded", RollRmsDeg = 0.2, StonesPerMin = 0 },
            Bumpy = new Ground { Name = "bumpy" },
            Clods = new Ground { Name = "clods and stones", RollRmsDeg = 2.5, RollLateS = 0.08, StonesPerMin = 12, StoneDeg = 6, KickDeg = 0.8 },
            Sliding = new Ground { Name = "slides 0.15 m/s", RollRmsDeg = 1, StonesPerMin = 0, SlipMs = 0.15 };

        internal static readonly Ground[] Grounds =
        {
            Recorded,
            new Ground { Name = "noisy sensors", RollRmsDeg = 0.2, StonesPerMin = 0, NoiseM = 0.008, NoiseDeg = 0.15 },
            Bumpy,
            Clods,
            new Ground { Name = "slides 0.05 m/s", RollRmsDeg = 0.2, StonesPerMin = 0, SlipMs = 0.05 },
            Sliding,
            new Ground { Name = "heading 0.7 off", RollRmsDeg = 0.2, StonesPerMin = 0, HeadErrDeg = 0.7 }
        };

        internal static Rough DriveRough(Plant p, Ground g, bool filtered, double kmh, double seconds, int seed)
        {
            // the ground's own dice: the same ground whatever helps
            var dice = new Random(seed);
            var noise = new Random(seed + 1000);
            double N(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
            const double dt = 0.01, height = 2.8;
            double w = 2 * Math.PI * g.RollHz, z = 0.2, kick = g.RollRmsDeg * Math.Sqrt(4 * z * w * w * w * dt);
            var set = new Set();
            var hybrid = new Hybrid(p, set, p.ZeroOff);
            for (int s = -1; s <= 1; s += 2)
                foreach (double a in new[] { 4.0, 8, 13, 22, 32 })
                {
                    double hh = 0;
                    for (int i = 0; i < 400; i++) { hh += kmh / 3.6 * Math.Tan(s * a * p.Share * D) / L * 0.1 / D; hybrid.Share.Learn(i * 0.1, s * a, hh, kmh / 3.6, L, true); }
                    hybrid.Share.Learn(1e6, double.NaN, 0, 0, L, false);
                }
            var centre = new CLineCentre();
            var play = new CPlayComp();
            var sway = new CSwayFilter();
            var dynamics = new CSteerDynamics();
            double analyzed = 0;
            var rolls = new Queue<double>();
            int late = (int)Math.Round(g.RollLateS / dt);
            double roll = 0, rollV = 0, x = 0, h = 0, wheel = 0, reading = -p.ZeroOff, turning = 0, push = 0, slip = 0, v = kmh / 3.6;
            double sent = reading, ss = 0, worst = 0, asked = 0, moved = 0;
            int n = 0, still = 0;
            for (double t = 0; t < seconds; t += 0.1)
            {
                // (from half the time on another speed, reached at 0.3 m/s²)
                if (g.LaterKmh > 0 && t > seconds / 2) v += Math.Max(-0.03, Math.Min(0.03, g.LaterKmh / 3.6 - v));
                double old = rolls.Count > late ? rolls.ElementAt(rolls.Count - 1 - late) : roll;
                double left = height * (Math.Sin(roll * D) - Math.Sin(old * D));
                double seen = x + left + N(noise) * g.NoiseM, head = h + g.HeadErrDeg * D + N(noise) * g.NoiseDeg * D;
                if (hybrid.Gate.Straight(t, head, out double rate) && Math.Abs(reading + hybrid.Bias) < 4)
                    hybrid.LearnBias(Math.Atan(rate * L / v) / D - reading, false, false);
                double shifted = (filtered ? sway.Apply(t, seen, head, v, true) : seen) + centre.Apply(t, true);
                centre.Learn(t, seen, true);
                double last = hybrid.Last, u = hybrid.Angle(t, shifted, filtered ? sway.Course(head, v) : head, reading, v);
                hybrid.Last = u;
                asked += Math.Abs(u - last);
                // the dead zone as set on the tractor: 0.1 degrees, after 5 fixes
                if (Math.Abs(u - reading) < 0.1 * CVehicleDeadZone.SpeedFactor(kmh)) still++; else still = 0;
                if (still <= 5) sent = play.Apply(u, dynamics.BacklashDeg);
                dynamics.AddSample(t, sent, reading, true);
                if (t - analyzed > 10) { analyzed = t; dynamics.Analyze(); }
                hybrid.Sent.Add(new[] { t, sent });
                push += -push * 0.1 / 2.5 + N(dice) * 0.0032 * p.Push;
                slip += -slip * 0.1 / 8 + N(dice) * 0.0025 * p.Push;
                if (dice.NextDouble() < g.StonesPerMin / 600)
                {
                    int side = dice.Next(2) * 2 - 1;
                    rollV += side * g.StoneDeg * w;
                    h += side * g.KickDeg * D;
                }
                for (int i = 0; i < 10; i++)
                {
                    rollV += (-w * w * roll - 2 * z * w * rollV) * dt + kick * N(dice);
                    roll += rollV * dt;
                    rolls.Enqueue(roll);
                    if (rolls.Count > 60) rolls.Dequeue();
                    double at = t + i * dt, r = Math.Max(-p.Rate, Math.Min(p.Rate, p.Gain * (hybrid.Asked(at - p.Dead) - reading)));
                    if (Math.Abs(hybrid.Asked(at - p.Dead) - reading) < g.BandDeg) r = 0;   // the motor does not start for less
                    reading += r * dt;
                    moved += Math.Abs(r) * dt;
                    double real = reading + p.ZeroOff;
                    wheel = Math.Max(real - p.Play / 2, Math.Min(real + p.Play / 2, wheel));
                    turning += (wheel * p.Share - turning) * dt / p.YawLag;
                    h += (v * Math.Tan(turning * D) / L + push) * dt;
                    x += (v * Math.Sin(h + g.SlipDeg * D) + slip + g.SlipMs) * dt;
                }
                if (t > (g.LaterKmh > 0 ? seconds / 2 : 20)) { ss += x * x; n++; worst = Math.Max(worst, Math.Abs(x)); }
            }
            return new Rough { RmsCm = Math.Sqrt(ss / n) * 100, WorstCm = worst * 100, AskedDegS = asked / seconds, WheelDegS = moved / seconds, SlideMs = sway.SlideMs };
        }

        private static Rough Mean(Plant p, Ground g, bool filtered, double kmh, int runs, double seconds)
        {
            var r = Enumerable.Range(1, runs).AsParallel().WithDegreeOfParallelism(6).Select(q => DriveRough(p, g, filtered, kmh, seconds, q)).ToList();
            return new Rough { RmsCm = r.Average(q => q.RmsCm), WorstCm = r.Average(q => q.WorstCm), AskedDegS = r.Average(q => q.AskedDegS), WheelDegS = r.Average(q => q.WheelDegS), SlideMs = r.Max(q => Math.Abs(q.SlideMs)) };
        }

        [TestCase(0), TestCase(1), TestCase(2)]
        public void OnTheRecordedGround_ItHoldsTheLineAsWell_AndCalmer(int plant)
        {
            Rough plain = Mean(Plants[plant], Recorded, false, 8.4, 6, 80), now = Mean(Plants[plant], Recorded, true, 8.4, 6, 80);
            Assert.That(now.RmsCm, Is.LessThan(plain.RmsCm + 0.2));
            Assert.That(now.AskedDegS, Is.LessThan(plain.AskedDegS * 0.9));
        }

        [TestCase(0), TestCase(1), TestCase(2)]
        public void OnBumpyGround_TheWheelsAreShakenFarLess(int plant)
        {
            Rough plain = Mean(Plants[plant], Bumpy, false, 8.4, 6, 80), now = Mean(Plants[plant], Bumpy, true, 8.4, 6, 80);
            Assert.That(now.AskedDegS, Is.LessThan(plain.AskedDegS * 0.65));
            Assert.That(now.RmsCm, Is.LessThan(plain.RmsCm + 1), "the price in accuracy stays small");
        }

        [TestCase(0), TestCase(1), TestCase(2)]
        public void SlidingSideways_ItStillHoldsTheLine(int plant)
        {
            Rough plain = Mean(Plants[plant], Sliding, false, 8.4, 6, 80), now = Mean(Plants[plant], Sliding, true, 8.4, 6, 80);
            Assert.That(plain.RmsCm, Is.GreaterThan(15), "without it the tractor runs beside the line");
            Assert.That(now.RmsCm, Is.LessThan(7));
        }

        // tyres creep sideways by an angle, not by so much a second: learnt slow, it holds when going faster
        [TestCase(0), TestCase(1), TestCase(2)]
        public void SlidingSideways_AnotherSpeedDoesNotThrowItOff(int plant)
        {
            foreach (double[] kmh in new[] { new[] { 5.0, 11 }, new[] { 11.0, 5 } })
            {
                Rough level = Mean(Plants[plant], new Ground { RollRmsDeg = 0.2, StonesPerMin = 0, LaterKmh = kmh[1] }, true, kmh[0], 6, 160);
                Rough slope = Mean(Plants[plant], new Ground { RollRmsDeg = 0.2, StonesPerMin = 0, SlipDeg = 3, LaterKmh = kmh[1] }, true, kmh[0], 6, 160);
                TestContext.Out.WriteLine("SPEED " + kmh[0] + " -> " + kmh[1] + ": level " + level.RmsCm.ToString("0.0") + "/" + level.WorstCm.ToString("0") + ", 3 degrees " + slope.RmsCm.ToString("0.0") + "/" + slope.WorstCm.ToString("0") + " cm");
                Assert.That(slope.RmsCm, Is.LessThan(level.RmsCm + 1));
            }
        }

        [TestCase(0), TestCase(1), TestCase(2)]
        public void StonesAreNotTakenForASlide(int plant) => Assert.That(Mean(Plants[plant], Clods, true, 8.4, 6, 80).SlideMs, Is.LessThan(0.1));

        // any tractor on any ground at any speed: whatever is drawn, it stays on the line, and the filter costs little
        [Test]
        public void OnRandomGround_ItNeverLeavesTheLine()
        {
            var lines = Enumerable.Range(60, 80).AsParallel().WithDegreeOfParallelism(6).Select(seed =>
            {
                var d = new Random(seed);
                double In(double from, double to) => from + d.NextDouble() * (to - from);
                Plant p = Plants[d.Next(Plants.Length)];
                var g = new Ground
                {
                    RollRmsDeg = In(0.1, 2.5),
                    RollHz = In(0.8, 2),
                    RollLateS = In(0, 0.1),
                    StonesPerMin = In(0, 12),
                    StoneDeg = In(1, 6),
                    KickDeg = In(0, 0.8),
                    NoiseM = In(0.002, 0.01),
                    NoiseDeg = In(0.02, 0.15),
                    BandDeg = In(0, 0.2),
                    SlipMs = In(-0.15, 0.15),
                    HeadErrDeg = In(-0.7, 0.7)
                };
                double kmh = In(3, 14);
                Rough plain = DriveRough(p, g, false, kmh, 90, seed), now = DriveRough(p, g, true, kmh, 90, seed);
                string text = "seed " + seed + " " + p.Name + " " + kmh.ToString("0.0") + " km/h slip " + g.SlipMs.ToString("0.00") + " roll " + g.RollRmsDeg.ToString("0.0")
                    + ": plain " + plain.RmsCm.ToString("0.0") + "/" + plain.WorstCm.ToString("0") + " filtered " + now.RmsCm.ToString("0.0") + "/" + now.WorstCm.ToString("0") + " cm";
                return new { Plain = plain, Now = now, Text = text };
            }).ToList();
            foreach (var l in lines.OrderByDescending(q => q.Now.RmsCm).Take(6)) TestContext.Out.WriteLine("RANDOM worst: " + l.Text);
            foreach (var l in lines.OrderByDescending(q => q.Now.RmsCm - q.Plain.RmsCm).Take(6)) TestContext.Out.WriteLine("RANDOM cost: " + l.Text);
            TestContext.Out.WriteLine("RANDOM mean: plain " + lines.Average(q => q.Plain.RmsCm).ToString("0.00") + " filtered " + lines.Average(q => q.Now.RmsCm).ToString("0.00"));
            Assert.That(lines.Max(q => q.Now.RmsCm), Is.LessThan(12));
            Assert.That(lines.Max(q => q.Now.WorstCm), Is.LessThan(30));
            Assert.That(lines.Average(q => q.Now.RmsCm), Is.LessThan(lines.Average(q => q.Plain.RmsCm)));
        }

        [Test, Explicit("compares with and without the filter on every ground, run by name")]
        public void CompareOnRoughGround()
        {
            foreach (Plant p in Plants.Take(3))
                foreach (Ground g in Grounds)
                {
                    TestContext.Out.WriteLine("ROUGH " + p.Name + ", " + g.Name + "   (rms / worst cm, asked / wheel deg/s, slide at 5, 8.4, 12 km/h)");
                    foreach (bool filtered in new[] { false, true })
                    {
                        string l = "ROUGH    " + (filtered ? "filtered" : "plain").PadRight(10);
                        foreach (double kmh in new[] { 5, 8.4, 12 })
                        {
                            Rough r = Mean(p, g, filtered, kmh, 6, 80);
                            l += (r.RmsCm.ToString("0.00") + "/" + r.WorstCm.ToString("0.0") + " " + r.AskedDegS.ToString("0.0") + "/" + r.WheelDegS.ToString("0.0") + " s" + r.SlideMs.ToString("0.00")).PadRight(28);
                        }
                        TestContext.Out.WriteLine(l);
                    }
                }
        }
    }

    public class SwayFilterTests
    {
        private const double Dt = 0.1;

        private static CSwayFilter Slid(double slideMs, out double t, out double x)
        {
            var f = new CSwayFilter();
            t = x = 0;
            for (int i = 0; i < 600; i++, t += Dt) { f.Apply(t, x, -0.02, 2, true); x += (2 * Math.Sin(-0.02) + slideMs) * Dt; if (Math.Abs(x) > 1) x = 0; }
            return f;
        }

        [Test]
        public void ASteadySlideIsLearnt_AndIsInTheCourse()
        {
            var f = Slid(0.04, out _, out _);   // held on the line by a heading of 0.02 rad against it
            Assert.That(f.SlideMs, Is.EqualTo(0.04).Within(0.005));
            Assert.That(f.Course(-0.02, 2), Is.EqualTo(0).Within(0.003));
        }

        [Test]
        public void AnotherLineAndABreakAreTakenAtOnce_AndOnlyALongBreakForgetsTheSlide()
        {
            var f = Slid(0.04, out double t, out double x);
            Assert.That(f.Apply(t, x + 3, 0, 2, true), Is.EqualTo(x + 3), "another line at once, not eased over to");
            Assert.That(f.SlideMs, Is.EqualTo(0.04).Within(0.005), "the line beside it lies on the same slope");

            f = Slid(0.04, out t, out x);
            Assert.That(f.Apply(t + 2, x + 0.1, 0, 2, true), Is.EqualTo(x + 0.1));
            Assert.That(f.SlideMs, Is.EqualTo(0.04).Within(0.005));
            Assert.That(f.Apply(t + 10, x + 0.1, 0, 2, true), Is.EqualTo(x + 0.1));
            Assert.That(f.SlideMs, Is.EqualTo(0));

            f = Slid(0.04, out t, out x);
            Assert.That(f.Apply(t, double.NaN, 0, 2, true), Is.NaN);
            Assert.That(f.Apply(t + Dt, 0.05, 0, 2, true), Is.EqualTo(0.05), "the bad one leaves nothing behind");
        }

        // learnt northwards leaning so far, a U-turn of 20 seconds, back southwards leaning so far
        [TestCase(6, -6, -0.04)]      // a slope: it pulls to the other side of the line now
        [TestCase(6, -3, -0.02)]      // less steep there
        [TestCase(0.5, -0.5, 0.04)]   // level ground: the implement pulls to the same side as before
        [TestCase(double.NaN, double.NaN, 0)]   // no roll: learnt anew
        public void AfterAUTurn_TheSlideIsWhatTheRollSays(double before, double after, double slide)
        {
            var f = new CSwayFilter();
            double t = 0, x = 0;
            for (int i = 0; i < 600; i++, t += Dt)
            {
                f.Lean(t, before);
                f.Apply(t, x, -0.02, 2, true, 0);
                x += (2 * Math.Sin(-0.02) + 0.04) * Dt;
            }
            for (int i = 0; i < 200; i++, t += Dt) f.Lean(t, after);
            Assert.That(f.Apply(t, 0.3, 0, 2, true, Math.PI), Is.EqualTo(0.3));
            Assert.That(f.SlideMs, Is.EqualTo(slide).Within(0.005));
            f.Lean(t + 200, after);
            f.Apply(t + 200, 0, 0, 2, true, Math.PI);
            Assert.That(f.SlideMs, Is.EqualTo(0), "minutes later it may be another field");
        }

        // steps of the fix, lost fixes, bad numbers, stops, other lines, in any order: always a sound answer near the measured one
        [Test]
        public void WhateverComesIn_TheAnswerIsSound()
        {
            for (int seed = 1; seed <= 300; seed++)
            {
                var d = new Random(seed);
                var f = new CSwayFilter();
                double t = 0, x = 0, h = 0, v = 2, step = 0;
                for (int i = 0; i < 4000; i++)
                {
                    int e = d.Next(400);
                    t += e == 0 ? 5 : e == 1 ? 0 : e == 2 ? -1 : 0.05 + 0.1 * d.NextDouble();
                    if (e == 3) step = (d.NextDouble() - 0.5) * 0.6;
                    if (e == 4) x += (d.NextDouble() - 0.5) * 10;
                    if (e == 5) h = (d.NextDouble() - 0.5) * 6;
                    if (e == 6) h = 0;
                    if (e == 7) v = d.NextDouble() * 6;
                    double off = e == 8 ? double.NaN : x + step + (d.NextDouble() - 0.5) * 0.05;
                    double head = e == 9 ? double.NaN : h, speed = e == 10 ? double.NaN : v;
                    if (d.Next(3) > 0) f.Lean(t, d.Next(50) == 0 ? double.NaN : (d.NextDouble() - 0.5) * 30);
                    double got = f.Apply(t, off, head, speed, d.Next(2) == 0, d.Next(50) == 0 ? double.NaN : seed % 2 == 0 ? 1 : d.NextDouble() * 6);
                    if (double.IsNaN(off)) Assert.That(got, Is.NaN);
                    else Assert.That(Math.Abs(got - off), Is.LessThanOrEqualTo(CSwayFilter.JumpM), "seed " + seed + " fix " + i);
                    Assert.That(Math.Abs(f.SlideMs), Is.LessThanOrEqualTo(CSwayFilter.MaxSlideMs), "seed " + seed + " fix " + i);
                    Assert.That(Math.Abs(f.Course(h, v) - h), Is.LessThan(0.71), "seed " + seed + " fix " + i);
                }
            }
        }

        // the corrections come back and the position steps 15 cm aside: no slide is made of it, and the answer is there within a second
        [Test]
        public void AStepOfTheFixIsNoSlide()
        {
            var f = new CSwayFilter();
            double most = 0, got = 0;
            for (int i = 0; i < 300; i++)
            {
                got = f.Apply(i * Dt, i < 100 ? 0 : 0.15, 0, 2, true);
                most = Math.Max(most, Math.Abs(f.SlideMs));
                if (i == 110) Assert.That(got, Is.EqualTo(0.15).Within(0.02));
            }
            Assert.That(most, Is.LessThan(0.02));
            Assert.That(got, Is.EqualTo(0.15).Within(0.005));
        }

        [Test]
        public void NothingIsLearntWhereItMayNot()
        {
            var f = new CSwayFilter();
            for (int i = 0; i < 100; i++) f.Apply(i * Dt, 0.1 * i * Dt, 0, 2, false);
            Assert.That(f.SlideMs, Is.EqualTo(0));
        }

        // a curve of points a metre apart, driven exactly: the filter must not make a distance or a slide of the bend
        [TestCase(12), TestCase(30), TestCase(100)]
        public void ABendIsNoSwayAndNoSlide(double radius)
        {
            var f = new CSwayFilter();
            var points = new List<vec2>();
            for (double a = 0; a < 6; a += 1 / radius) points.Add(new vec2(radius - radius * Math.Cos(a), radius * Math.Sin(a)));
            double most = 0;
            for (int k = 0; k * Dt * 2.3 / radius < 5; k++)
            {
                double a = k * Dt * 2.3 / radius, e = radius - radius * Math.Cos(a), n = radius * Math.Sin(a);
                int at = (int)Math.Floor(a * radius);
                vec2 p = points[at], q = points[at + 1];
                double de = q.easting - p.easting, dn = q.northing - p.northing, len = Math.Sqrt(de * de + dn * dn);
                double along = ((e - p.easting) * de + (n - p.northing) * dn) / len;
                var path = new List<vec2> { new vec2(p.easting + de / len * along, p.northing + dn / len * along) };
                for (int i = at + 1; i < at + 5 && i < points.Count; i++) path.Add(points[i]);
                CPathAhead.DropPointAtStart(path);
                double off = ((e - p.easting) * dn - (n - p.northing) * de) / len;
                double got = f.Apply(k * Dt, off, CPathAhead.Wrap(a - CPathAhead.StartHeading(path)), 2.3, true);
                most = Math.Max(most, Math.Abs(got - off));
            }
            Assert.That(most, Is.LessThan(0.015));
            Assert.That(Math.Abs(f.SlideMs), Is.LessThan(0.02));
        }
    }
}
