using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;

namespace AgOpenGPS.Tests
{
    public class LearningTests
    {
        // a trailed implement slides: the tractor is to run 20 cm beside the line, and it does so exactly. There is no error, so
        // there is nothing to learn; a push of 5 cm on top of it is learnt, and nothing but that
        [TestCase(0.0)]
        [TestCase(0.05)]
        public void WhatTheImplementWantsIsNotLearntAway(double push)
        {
            var f = new CFieldLearning();
            const double implement = 0.2;
            for (int fix = 0; fix < 600; fix++)
            {
                double shift = CFieldLearning.Together(f.ShiftAt(1, 1, 0), implement, 2.5, out double learnt);
                double tractor = push - shift;           // the steering holds the moved position on the line, the ground pushes it off
                f.Learn(1, 1, 0, tractor + shift - learnt);
            }
            Assert.That(f.ShiftAt(1, 1, 0), Is.EqualTo(push).Within(0.002));
        }

        // a push of 10 cm over 30 m, learnt over some passes as the program drives them (the shift from a little ahead, eased):
        // it still fades, and the shift never jumps at the edge of a place
        [TestCase(5.0)]
        [TestCase(10.0)]
        public void TheLearntShiftIsMovedOverEvenly(double kmh)
        {
            var f = new CFieldLearning();
            double v = kmh / 3.6, t = 0, first = 0, last = 0, jump = 0;
            for (int pass = 0; pass < 12; pass++)
            {
                f.EaseAnew();
                double sum = 0, before = 0;
                int n = 0;
                for (double y = 0; y < 150; y += v * 0.1, t += 0.1)
                {
                    double shift = f.Eased(t, f.ShiftAt(1, y + v * 0.8, 0));
                    jump = Math.Max(jump, Math.Abs(shift - before));
                    before = shift;
                    double off = (y > 60 && y < 90 ? 0.10 : 0) - shift;
                    f.Learn(1, y, 0, off);
                    if (y > 65 && y < 85) { sum += Math.Abs(off); n++; }
                }
                last = sum / n;
                if (pass == 0) first = last;
            }
            Assert.That(jump, Is.LessThanOrEqualTo(CFieldLearning.EaseMs * 0.1 + 1e-9));
            Assert.That(first, Is.GreaterThan(0.05));
            Assert.That(last, Is.LessThan(0.02));
        }

        [Test]
        public void TheTwoShiftsKeepTheLimitTogether()
        {
            Assert.That(CFieldLearning.Together(0.3, 2.4, 2.5, out double learnt), Is.EqualTo(2.5).Within(1e-9));
            Assert.That(learnt, Is.EqualTo(0.1).Within(1e-9));
            Assert.That(CFieldLearning.Together(-0.3, 3, 2.5, out learnt), Is.EqualTo(2.2).Within(1e-9));
            Assert.That(learnt, Is.EqualTo(-0.3).Within(1e-9));
        }

        [Test]
        public void ARepeatingErrorFadesOverAFewPasses()
        {
            // a slope pushes the tractor 10 cm right over one stretch, every pass the same way
            var f = new CFieldLearning();
            double heading = 0, lastError = 0;
            for (int pass = 0; pass < 8; pass++)
            {
                double sum = 0;
                int n = 0;
                for (double north = 0; north < 30; north += 0.25)   // 10 Hz at 9 km/h
                {
                    double shift = f.ShiftAt(1, north, heading);
                    double off = 0.10 - shift;                       // what the guidance, moved by the shift, leaves
                    f.Learn(1, north, heading, off);
                    sum += Math.Abs(off);
                    n++;
                }
                lastError = sum / n;
            }
            Assert.That(lastError, Is.LessThan(0.01), "still off after 8 passes");
            // the other way along the same place has learnt nothing
            Assert.That(f.ShiftAt(1, 10, Math.PI), Is.EqualTo(0));
        }

        [Test]
        public void WhatWasLearntIsKeptWithTheField()
        {
            var f = new CFieldLearning();
            for (int i = 0; i < 50; i++) f.Learn(100, 200, 0.3, 0.05);
            string path = Path.Combine(Path.GetTempPath(), "learn-" + Guid.NewGuid() + ".csv");
            try
            {
                f.Save(path);
                var g = new CFieldLearning();
                g.Load(path);
                Assert.That(g.Count, Is.EqualTo(1));
                Assert.That(g.ShiftAt(100.5, 200.5, 0.3), Is.EqualTo(f.ShiftAt(100, 200, 0.3)).Within(1e-4));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void ARecordingPlaysBackThroughTheEstimator()
        {
            // a recording of a tractor whose steer angle sensor reads 1.2 degrees short
            string folder = Path.Combine(Path.GetTempPath(), "rec-" + Guid.NewGuid());
            var rec = new CDriveRecorder();
            try
            {
                rec.Start(folder);
                var rnd = new Random(2);
                double e = 0, n = 0, h = 0.4, v = 2.5;
                int written = 0;
                for (double t = 0; t < 240; t += 0.1, written++)
                {
                    double steer = 4 * Math.Sin(0.15 * t) + 2 * Math.Sin(0.4 * t);
                    double hr = h;
                    h += v * Math.Tan(steer * Math.PI / 180) / 3.0 * 0.1;
                    e += v * Math.Sin(hr) * 0.1;
                    n += v * Math.Cos(hr) * 0.1;
                    rec.Write(new DriveRecord
                    {
                        T = t,
                        East = e + (rnd.NextDouble() - 0.5) * 0.02,
                        North = n + (rnd.NextDouble() - 0.5) * 0.02,
                        FixQuality = 4,
                        SpeedKmh = v * 3.6,
                        GpsHeadingDeg = h * 180 / Math.PI,
                        ImuHeadingDeg = double.NaN,
                        ImuRollDeg = double.NaN,
                        DualHeadingDeg = double.NaN,
                        WheelDeg = steer - 1.2,
                        AimDeg = steer - 1.2,
                        SentDeg = steer - 1.2,
                        OffLineCm = double.NaN,
                        Steering = true,
                        Method = "Hybrid",
                        WheelbaseM = 3.0
                    });
                }
                rec.Stop();
                List<DriveRecord> back = CDriveRecorder.Read(rec.FilePath);
                Assert.That(back.Count, Is.EqualTo(written));
                CDriveReplay.Findings found = CDriveReplay.Run(back);
                Assert.That(found.Estimator.SteerOffsetDeg, Is.EqualTo(1.2).Within(0.3));
            }
            finally
            {
                rec.Stop();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
