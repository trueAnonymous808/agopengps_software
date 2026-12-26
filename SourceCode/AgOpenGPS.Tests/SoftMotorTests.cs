using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// A steering motor that eases softly onto its angle: MPC and LQR planned with one longer dead time and the wheels at full
    /// speed after it, and swung the tractor by themselves. Here the program measures the motor while it drives.
    /// </summary>
    public partial class FieldTractorTests
    {
        internal struct Held { public double P95Cm, WorstCm, Busy, OverCm, SettleS, Delay, Answer; }

        internal static Plant RandomPlant(int seed, bool soft)
        {
            var r = new Random(seed);
            double In(double a, double b) => a + (b - a) * r.NextDouble();
            return new Plant
            {
                Name = seed.ToString(),
                Dead = In(0.1, 0.35),
                Gain = soft ? In(1.2, 2.6) : In(2.6, 8),
                Rate = In(8, 30),
                Share = In(0.65, 1),
                Play = In(0, 1),
                ZeroOff = In(-3, 3),
                Push = In(0.2, 0.7),
                YawLag = In(0.1, 0.25)
            };
        }

        /// <summary>From offM beside the line; the motor is measured on the way, as the program does it, and held is what comes after 200 s.</summary>
        internal static Held Season(Plant p, Set c, double kmh, double offM, int seed, CMotorMemory said = null, double lateS = 0, bool madeUpFor = true)
        {
            var rnd = new Random(seed);
            double G() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            double x = offM, h = 0, wheel = 0, reading = -p.ZeroOff, turning = 0, push = 0, slip = 0, v = kmh / 3.6;
            var hybrid = new Hybrid(p, c, p.ZeroOff) { Planned = 0.5 };
            if (said != null) hybrid.Motor = said;
            var gear = new CSteerDynamics();
            var kept = new CGearMemory();
            var centre = new CLineCentre();
            for (int s = -1; s <= 1; s += 2)
                foreach (double a in new[] { 4.0, 8, 13, 22, 32 })
                {
                    double hh = 0;
                    for (int i = 0; i < 400; i++) { hh += v * Math.Tan(s * a * p.Share * D) / L * 0.1 / D; hybrid.Share.Learn(i * 0.1, s * a, hh, v, L, true); }
                    hybrid.Share.Learn(1e6, double.NaN, 0, 0, L, false);
                }
            var age = new CPoseAge();
            var fixes = new Queue<double[]>();   // (place and heading on their way from the receiver)
            for (int i = 0; i < (int)Math.Round(lateS * 100); i++) fixes.Enqueue(new[] { x, h });
            double[] fix = { x, h };
            var off = new List<double>();
            double busy = 0, over = 0, settle = 0, again = double.NaN;
            for (double t = 0; t < 400; t += 0.1)
            {
                if (t >= 300 && double.IsNaN(again)) { again = t; x = offM * 2.5; fixes.Clear(); fix = new[] { x, h }; for (int i = 0; i < (int)Math.Round(lateS * 100); i++) fixes.Enqueue(fix); }    // coming onto it again, the motor known
                double seen = fix[0] + G() * 0.008, head = fix[1] + G() * 0.15 * D;
                if (hybrid.Gate.Straight(t, head, out double rate) && Math.Abs(reading + hybrid.Bias) < 4)
                    hybrid.LearnBias(Math.Atan(rate * L / v) / D - reading, false, false);
                double shifted = seen + centre.Apply(t, Math.Abs(seen) < 0.3);
                centre.Learn(t, seen, Math.Abs(seen) < 0.3);
                gear.AddSample(t, hybrid.Last, reading + G() * 0.03, true);
                if ((int)Math.Round(t * 10) % 100 == 99)
                {
                    gear.Analyze();
                    kept.Take(gear);
                    if (said == null) hybrid.Motor.Take(gear);
                    if (!double.IsNaN(kept.DelayS)) hybrid.Planned = Math.Min(1, CSteerDynamics.PlannedDelayS(kept.DelayS, kept.AnswerPerS));
                }
                double wheelsNow = hybrid.Turning(reading, kmh);
                age.Learn(t, wheelsNow, head / D, v, L, true);
                if (madeUpFor) age.CarryOn(ref shifted, ref head, wheelsNow, v, L, 0);
                double last = hybrid.Last, u = hybrid.Angle(t, shifted, head, reading, v);
                hybrid.Sent.Add(new[] { t, u });
                if (hybrid.Sent.Count > 60) hybrid.Sent.RemoveAt(0);
                push += -push * 0.1 / 2.5 + G() * 0.0032 * p.Push;
                slip += -slip * 0.1 / 8 + G() * 0.0025 * p.Push;
                for (int i = 0; i < 10; i++)
                {
                    double r = Math.Max(-p.Rate, Math.Min(p.Rate, p.Gain * (hybrid.Asked(t + i * 0.01 - p.Dead) - reading)));
                    reading += r * 0.01;
                    double real = reading + p.ZeroOff;
                    wheel = Math.Max(real - p.Play / 2, Math.Min(real + p.Play / 2, wheel));
                    turning += (wheel * p.Share - turning) * 0.01 / p.YawLag;
                    h += (v * Math.Tan(turning * D) / L + push) * 0.01;
                    x += (v * Math.Sin(h) + slip) * 0.01;
                    fixes.Enqueue(new[] { x, h });
                    fix = fixes.Dequeue();
                }
                if (t > 200 && double.IsNaN(again)) { off.Add(Math.Abs(x)); busy += Math.Abs(u - last); }
                if (!double.IsNaN(again)) { over = Math.Max(over, -Math.Sign(offM) * x); if (Math.Abs(x) > 0.15) settle = t - again; }
            }
            off.Sort();
            return new Held { P95Cm = off[off.Count * 95 / 100] * 100, WorstCm = off[off.Count - 1] * 100, Busy = busy / 100, OverCm = over * 100, SettleS = settle, Delay = hybrid.Motor.DelayS, Answer = hybrid.Motor.AnswerPerS };
        }

        /// <summary>A receiver whose place and heading come 0.2 s late: at 12 km/h the tractor swung 16 cm and more to either side.</summary>
        [TestCase(true), TestCase(false)]
        public void LatePositions_AreMadeUpFor(bool soft)
        {
            List<Held> All(double late, bool made) => Enumerable.Range(1, 10).AsParallel().AsOrdered().WithDegreeOfParallelism(6)
                .Select(i => Season(RandomPlant(i, soft), new Set(), 12, 1, i, null, late, made)).ToList();
            List<Held> old = All(0.2, false), now = All(0.2, true);
            Assert.That(old.Average(o => o.P95Cm), Is.GreaterThan(13), "the case is worth testing only when it swung");
            Assert.That(now.Average(o => o.P95Cm), Is.LessThan(11));
            Assert.That(now.Max(o => o.P95Cm), Is.LessThan(18));
            Assert.That(All(0, true).Average(o => o.P95Cm), Is.LessThan(All(0, false).Average(o => o.P95Cm) + 0.3), "a receiver that is not late");
        }

        [Test, Explicit("compares, run by name")]
        public void CompareLatePositions()
        {
            foreach (double late in new[] { 0, 0.1, 0.2, 0.3 })
                foreach (bool soft in new[] { true, false })
                    foreach (double kmh in new[] { 7.0, 12 })
                        foreach (bool made in new[] { false, true })
                        {
                            var all = Enumerable.Range(1, 13).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(2, Environment.ProcessorCount - 3)).Select(i => Season(RandomPlant(i, soft), new Set(), kmh, 1, i, null, late, made)).ToList();
                            var p = all.Select(a => a.P95Cm).OrderBy(a => a).ToList();
                            TestContext.Out.WriteLine($"late {late:0.0} {(soft ? "soft" : "firm")} {kmh,2} {(made ? "made up" : "as now "),-8} p95 mean {p.Average(),6:0.0} middle {p[6],5:0.0} worst {p.Last(),6:0.0} busy {all.Average(a => a.Busy),5:0.0} over {all.Average(a => a.OverCm),5:0}");
                        }
        }

        [Test, Explicit("compares, run by name")]
        public void CompareSoftMotors()
        {
            var sb = new StringBuilder();
            var plans = new[] { ("old", false, false), ("all", true, true) };
            foreach (bool soft in new[] { true, false })
                foreach (string method in new[] { "hybrid", "mpc", "lqr" })
                    foreach (var kmh in new[] { 5.0, 9.0, 14.0 })
                    {
                        sb.AppendLine((soft ? "soft " : "firm ") + method + " " + kmh);
                        foreach (var q in plans)
                        {
                            var c = new Set { MotorMpc = q.Item2, MotorLqr = q.Item2, Entry = q.Item3, OnlyMpc = method == "mpc", OnlyLqr = method == "lqr" };
                            var all = Enumerable.Range(1, 12).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(2, Environment.ProcessorCount - 3)).Select(i => Season(RandomPlant(i, soft), c, kmh, 1, i)).ToList();
                            var p = all.Select(a => a.P95Cm).OrderBy(a => a).ToList();
                            sb.AppendLine($"  {q.Item1,-5} p95 mean {p.Average(),6:0.0} worst {p.Last(),6:0.0} over20 {p.Count(a => a > 20),2}  busy {all.Average(a => a.Busy),5:0.0}  over {all.Average(a => a.OverCm),5:0} worst {all.Max(a => a.OverCm),5:0}  settle {all.Average(a => a.SettleS),5:0.0} worst {all.Max(a => a.SettleS),5:0.0}  motor {all.Average(a => a.Delay):0.00} s {all.Average(a => a.Answer):0.0}");
                        }
                    }
            System.IO.File.WriteAllText(System.IO.Path.Combine(TestContext.CurrentContext.WorkDirectory, "soft-motor.txt"), sb.ToString());
            TestContext.Out.WriteLine(sb.ToString());
        }

        private static List<Held> Seasons(bool soft, Set c, double kmh, int count, Func<Plant, CMotorMemory> said = null, bool madeUpFor = true) =>
            Enumerable.Range(1, count).AsParallel().AsOrdered().WithDegreeOfParallelism(6).Select(i =>
            {
                Plant p = RandomPlant(i, soft);
                return Season(p, c, kmh, 1, i, said?.Invoke(p), 0, madeUpFor);
            }).ToList();

        /// <summary>Swung by itself 20 cm and more to either side at 14 km/h, planned with one longer dead time.</summary>
        [Test]
        public void ASoftMotor_DoesNotSwingAtSpeed()
        {
            List<Held> old = Seasons(true, new Set { MotorMpc = false, MotorLqr = false }, 14, 12, null, false), now = Seasons(true, new Set(), 14, 12);
            Assert.That(old.Average(o => o.P95Cm), Is.GreaterThan(15), "the case is worth testing only when it swung");
            Assert.That(now.Average(o => o.P95Cm), Is.LessThan(10));
            Assert.That(now.Max(o => o.P95Cm), Is.LessThan(16));
            Assert.That(now.Average(o => o.OverCm), Is.LessThan(old.Average(o => o.OverCm)), "nor does it run farther over the line coming on");
        }

        /// <summary>MPC alone, and slower: no worse than it was.</summary>
        [TestCase(true, 6), TestCase(false, 6), TestCase(false, 12)]
        public void WithTheMotorKnown_NothingIsHeldWorse(bool soft, double kmh)
        {
            foreach (bool only in new[] { false, true })
            {
                List<Held> old = Seasons(soft, new Set { OnlyMpc = only, MotorMpc = false, MotorLqr = false }, kmh, 10, null, false), now = Seasons(soft, new Set { OnlyMpc = only }, kmh, 10);
                Assert.That(now.Average(o => o.P95Cm), Is.LessThan(old.Average(o => o.P95Cm) + 0.6), "only MPC: " + only);
                Assert.That(now.Average(o => o.Busy), Is.LessThan(old.Average(o => o.Busy) * 1.25), "only MPC: " + only);
            }
        }

        /// <summary>One measurement differs from the next: figures a third off, or no dead time seen, must not make it swing.</summary>
        [TestCase(0, 0.8), TestCase(1, 0.7), TestCase(1, 1.4), TestCase(1.5, 1)]
        public void TheMotorMeasuredWrong_StillHoldsTheLine(double deadTimes, double answerTimes)
        {
            CMotorMemory Wrong(Plant p)
            {
                var m = new CMotorMemory();
                m.Load(p.Dead * deadTimes, p.Gain * answerTimes);
                return m;
            }
            foreach (double kmh in new[] { 7.0, 13 })
            {
                List<Held> now = Seasons(true, new Set(), kmh, 10, Wrong);
                string what = kmh + " km/h: " + string.Join(" ", now.Select(o => o.P95Cm.ToString("0")));
                TestContext.Out.WriteLine(what);
                Assert.That(now.Average(o => o.P95Cm), Is.LessThan(12), what);
                Assert.That(now.Max(o => o.P95Cm), Is.LessThan(20), what);
            }
        }

        /// <summary>LQR alone from 1 and 2.5 m off: some never came onto the line, swinging 10 m to either side.</summary>
        [TestCase(6), TestCase(9), TestCase(14)]
        public void LqrAlone_ComesOntoTheLine(double kmh)
        {
            foreach (bool soft in new[] { true, false })
            {
                List<Held> now = Seasons(soft, new Set { OnlyLqr = true }, kmh, 12);
                Assert.That(now.Max(o => o.OverCm), Is.LessThan(200), "soft " + soft);
                Assert.That(now.Max(o => o.P95Cm), Is.LessThan(20), "soft " + soft);
            }
        }

        [Test]
        public void TheMotorIsMeasured_AndKept()
        {
            var gear = new CSteerDynamics();
            double wheel = 0;
            var asked = new List<double>();
            for (int i = 0; i < 1500; i++)
            {
                asked.Add(3 * Math.Sin(i * 0.13) + 2 * Math.Sin(i * 0.041));
                gear.AddSample(i * 0.1, asked[i], wheel, true);
                wheel += ((i >= 2 ? asked[i - 2] : 0) - wheel) * (1 - Math.Exp(-0.2));    // 0.2 s dead, then 2 1/s
            }
            gear.Analyze();
            Assert.That(gear.MotorDeadSteps, Is.EqualTo(2));
            Assert.That(gear.MotorAnswerPerS, Is.EqualTo(2).Within(0.2));
            var motor = new CMotorMemory();
            Assert.That(motor.Known || motor.Eases || motor.PlansMpc(0, 0), Is.False, "as before until it is measured");
            motor.Take(gear);
            Assert.That(motor.DelayS, Is.EqualTo(0.2).Within(1e-9));
            Assert.That(motor.PlansMpc(0.3, 0.05), Is.True);
            Assert.That(motor.PlansMpc(1.5, 0.05) || motor.PlansMpc(0.1, 0.5), Is.False, "coming on from afar");
            var again = new CMotorMemory();
            again.Load(motor.DelayS, motor.AnswerPerS);
            Assert.That(again.Moved(motor.DelayS, motor.AnswerPerS), Is.False);
            Assert.That(again.AnswerPerS, Is.EqualTo(motor.AnswerPerS).Within(1e-9));
            again.Load(double.NaN, double.NaN);
            Assert.That(again.Known, Is.False);
            again.Take(new CSteerDynamics());
            Assert.That(again.Known, Is.False, "nothing measured, nothing learnt");
        }

        [Test, Explicit("compares, run by name")]
        public void CompareSoftMotorsOnBends()
        {
            var sb = new StringBuilder();
            foreach (bool soft in new[] { true, false })
                foreach (var bend in new[] { ("straight", (Func<double, double>)(s => 0)), ("arc 18", Arc(18)), ("arc 40", Arc(40)), ("waves 25", Waves(25)), ("waves 60", Waves(60)) })
                    foreach (double kmh in new[] { 6.0, 11.0 })
                        foreach (bool known in new[] { false, true })
                        {
                            var o = Enumerable.Range(1, 16).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(2, Environment.ProcessorCount - 3))
                                .Select(i => DriveBend(RandomPlant(i, soft), bend.Item2, kmh, i, motorKnown: known)).ToList();
                            sb.AppendLine($"{(soft ? "soft" : "firm")} {bend.Item1,-9} {kmh,3} {(known ? "motor" : "old  ")} rms {o.Average(a => a.RmsCm),5:0.0} worst {o.Max(a => a.RmsCm),5:0.0}  beside {o.Average(a => Math.Abs(a.MeanCm)),4:0.0}  busy {o.Average(a => a.Busy),5:0.0} worst {o.Max(a => a.Busy),5:0.0}");
                        }
            TestContext.Out.WriteLine(sb.ToString());
        }
    }
}
