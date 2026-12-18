using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// Replays a drive recording (the recorder CSV) through the fix-step smoother.
    /// The CSV path comes from the AOG_REPLAY_CSV environment variable; no field data is kept in the repo.
    /// </summary>
    public class RecordingReplayTests
    {
        private struct Row { public double T, E, N, Kmh, HeadingRad; public int Fix; public double Age; public bool Rev; }

        private static List<Row> Load(string path)
        {
            var rows = new List<Row>();
            var lines = File.ReadAllLines(path);
            var head = lines[0].Split(';');
            int Col(string name) => Array.IndexOf(head, name);
            int cT = Col("t"), cE = Col("east"), cN = Col("north"), cF = Col("fix"), cA = Col("age"),
                cK = Col("kmh"), cR = Col("reverse"), cH = Col("gpsHeading");
            double P(string s) => double.Parse(s, CultureInfo.InvariantCulture);
            for (int i = 1; i < lines.Length; i++)
            {
                var f = lines[i].Split(';');
                if (f.Length <= cH || f[cT] == "" || f[cH] == "" || f[cE] == "" || f[cN] == "") continue;
                rows.Add(new Row
                {
                    T = P(f[cT]),
                    E = P(f[cE]),
                    N = P(f[cN]),
                    Fix = (int)P(f[cF]),
                    Age = f[cA] == "" ? 99 : P(f[cA]),
                    Kmh = P(f[cK]),
                    Rev = f[cR] == "1",
                    HeadingRad = P(f[cH]) * Math.PI / 180.0   // gpsHeading is in degrees
                });
            }
            return rows;
        }

        private static double Pct(List<double> v, double p)
        {
            if (v.Count == 0) return 0;
            v.Sort();
            return v[(int)Math.Min(v.Count - 1, Math.Floor(p * v.Count))];
        }

        [Test, Explicit("replays a recorder CSV given in AOG_REPLAY_CSV; prints aggregates")]
        public void ReplayHasNoStepAtQualityChanges()
        {
            string path = Environment.GetEnvironmentVariable("AOG_REPLAY_CSV");
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                Assert.Ignore("AOG_REPLAY_CSV is not set");

            var rows = Load(path);
            var s = new CFixStepSmoother();
            int gaps = 0, changes = 0, bigOut = 0, bigRaw = 0, jumps = 0, failed = 0;
            double worstOut = 0, worstRaw = 0;
            var offRtk = new List<double>();
            bool has = false;
            double pT = 0, pOE = 0, pON = 0, pRE = 0, pRN = 0; int pFix = 0;

            foreach (var r in rows)
            {
                bool rtk = r.Fix == 4 && r.Age <= 3.0;
                double speed = r.Kmh / 3.6 * (r.Rev ? -1 : 1);
                double prevO = s.OffsetM;
                s.Step(r.T, r.Fix, rtk, r.E, r.N, speed, r.HeadingRad, out double oE, out double oN);
                if (rtk) offRtk.Add(s.OffsetM);
                if (has)
                {
                    double dt = r.T - pT;
                    if (dt > 0 && dt <= 2.0)
                    {
                        double expE = speed * dt * Math.Sin(r.HeadingRad), expN = speed * dt * Math.Cos(r.HeadingRad);
                        double outDev = Math.Sqrt(Math.Pow(oE - pOE - expE, 2) + Math.Pow(oN - pON - expN, 2));
                        double rawDev = Math.Sqrt(Math.Pow(r.E - pRE - expE, 2) + Math.Pow(r.N - pRN - expN, 2));
                        if (Math.Sqrt(Math.Pow(oE - pOE, 2) + Math.Pow(oN - pON, 2)) > 1.0) bigOut++;
                        if (Math.Sqrt(Math.Pow(r.E - pRE, 2) + Math.Pow(r.N - pRN, 2)) > 1.0) bigRaw++;
                        if (r.Fix != pFix)
                        {
                            changes++;
                            worstRaw = Math.Max(worstRaw, rawDev);
                            if (s.TookJumpAtOnce) jumps++;
                            else
                            {
                                worstOut = Math.Max(worstOut, outDev);
                                // Allowed: 0.03 m plus the planned decay of an earlier offset during this step.
                                // 0.1 m/s of slack on the expected movement (the speed is only a measurement).
                                double tol = 0.03 + 0.1 * dt + (rtk ? Math.Max(CFixStepSmoother.MinDecayMs, CFixStepSmoother.DecayPerS * prevO) * dt : 0);
                                if (dt > 1.0) gaps++; else if (outDev >= tol) { failed++; TestContext.Out.WriteLine($"  fail {pFix}->{r.Fix} dt={dt:F2} v={speed:F2} dev={outDev:F3} rawDev={rawDev:F3} O={s.OffsetM:F3}"); }
                            }
                        }
                    }
                }
                has = true; pT = r.T; pOE = oE; pON = oN; pRE = r.E; pRN = r.N; pFix = r.Fix;
            }

            TestContext.Out.WriteLine($"rows={rows.Count} qualityChanges={changes} tookJumpAtOnce={jumps} changesAfterGapOver1s(not judged)={gaps}");
            TestContext.Out.WriteLine($"smoothed: largest step minus expected at a change={worstOut:F3} m, steps >1 m={bigOut}, changes >= 0.03 m={failed}");
            TestContext.Out.WriteLine($"raw:      largest step minus expected at a change={worstRaw:F3} m, steps >1 m={bigRaw}");
            TestContext.Out.WriteLine($"p95 |O| on RTK fix={Pct(offRtk, 0.95):F3} m, max={Pct(offRtk, 1.0):F3} m");

            Assert.That(failed, Is.EqualTo(0), "a quality change reached the output as a step of 0.03 m or more");
        }
    }
}
