using System;
using System.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    // The IMU started again on its own, or gone silent while the module sends its last heading on.
    public class ImuWatchTests
    {
        private sealed class Drive
        {
            public readonly CImuWatch W = new CImuWatch();
            public double T = 100, E, N, HeadingDeg, ImuZero = 40, UptimeMs = -1, SummaryAge = double.NaN;
            public double? Frozen;
            public int Restarts;

            public double Imu => Frozen ?? Math.Round(((HeadingDeg - ImuZero) % 360 + 360) % 360, 1);

            public CImuWatch.State Fix(double kmh, double turnDegS = 0, double dt = 0.1)
            {
                T += dt;
                HeadingDeg += turnDegS * dt;
                E += Math.Sin(HeadingDeg * Math.PI / 180) * kmh / 3.6 * dt;
                N += Math.Cos(HeadingDeg * Math.PI / 180) * kmh / 3.6 * dt;
                if (UptimeMs >= 0) UptimeMs += dt * 1000;
                var s = W.Step(T, Imu, UptimeMs, SummaryAge, E, N, Math.Abs(kmh), 2.5);
                if (s == CImuWatch.State.Restarted) Restarts++;
                return s;
            }

            public void Run(double seconds, double kmh, double turnDegS = 0)
            {
                for (int i = 0; i < seconds * 10; i++) Fix(kmh, turnDegS);
            }

            public Drive Started()
            {
                Run(5, 8);
                Restarts = 0;   // (the IMU's first heading is lined up too)
                return this;
            }
        }

        [Test]
        public void WorkingAndTurning_NothingIsSaid()
        {
            var d = new Drive().Started();
            for (int i = 0; i < 10; i++)
            {
                d.Run(20, 8);
                d.Run(6, 7, 30);       // a U-turn
                d.Run(20, 8);
                d.Run(9, -4, -20);     // backwards round a corner
                d.Run(5, 0);
            }
            Assert.That(d.Restarts, Is.EqualTo(0));
            Assert.That(d.W.Lost, Is.False);
        }

        [TestCase(100)]
        [TestCase(-35)]
        [TestCase(180)]
        public void TheImuRestartedOnItsOwn_IsSeenAtOnce(double by)
        {
            var d = new Drive().Started();
            d.ImuZero += by;
            Assert.That(d.Fix(8), Is.EqualTo(CImuWatch.State.Restarted));
            d.Run(10, 8);
            Assert.That(d.Restarts, Is.EqualTo(1), "told once");
        }

        [Test]
        public void TheModuleRestarted_WhileTheEngineWasCranked()
        {
            // the newer firmware: its time began again, a small jump counts too
            var d = new Drive { UptimeMs = 5000 }.Started();
            d.ImuZero += 12;
            d.UptimeMs = 900;
            Assert.That(d.Fix(0, 0, 8), Is.EqualTo(CImuWatch.State.Restarted));

            // the older one: a jump the tractor cannot have turned where it stood
            d = new Drive().Started();
            d.ImuZero += 120;
            Assert.That(d.Fix(0, 0, 8), Is.EqualTo(CImuWatch.State.Restarted));
        }

        [Test]
        public void AGapInTheFixes_IsNoRestart()
        {
            var d = new Drive { UptimeMs = 5000 }.Started();
            Assert.That(d.Fix(8, 15, 10), Is.EqualTo(CImuWatch.State.Ok), "the module ran on: the IMU counted the turn");
            d = new Drive().Started();
            Assert.That(d.Fix(8, 5, 10), Is.EqualTo(CImuWatch.State.Ok), "driven far enough to have turned");
        }

        [Test]
        public void TheImuComesLater_OrComesBack()
        {
            var w = new CImuWatch();
            for (int i = 0; i < 20; i++) Assert.That(w.Step(i * 0.1, double.NaN, -1, double.NaN, 0, i * 0.2, 7, 2.5), Is.EqualTo(CImuWatch.State.Ok));
            Assert.That(w.Step(2.0, 77.3, -1, double.NaN, 0, 4, 7, 2.5), Is.EqualTo(CImuWatch.State.Restarted));
        }

        [Test]
        public void TheLastHeadingSentOn_InATurn_IsLost_AndComesBack()
        {
            var d = new Drive().Started();
            d.Frozen = d.Imu;
            d.Run(20, 8);
            Assert.That(d.W.Lost, Is.False, "straight on an IMU may well show the same");
            d.Run(6, 8, 10);
            Assert.That(d.W.Lost, Is.True);
            Assert.That(d.Restarts, Is.EqualTo(0));
            d.Run(5, 8);
            Assert.That(d.W.Lost, Is.True, "stays so while nothing new comes");
            d.Frozen = null;
            Assert.That(d.Fix(8), Is.EqualTo(CImuWatch.State.Restarted));
            Assert.That(d.W.Lost, Is.False);
        }

        [Test]
        public void TheModulesSummaryMissing_IsSeenOnAStraightToo()
        {
            var d = new Drive { UptimeMs = 5000, SummaryAge = 0 }.Started();
            d.Frozen = d.Imu;
            d.Run(20, 8);
            Assert.That(d.W.Lost, Is.False, "the summary comes: the IMU is read");
            d.SummaryAge = 3;
            d.Run(6, 8);
            Assert.That(d.W.Lost, Is.True);
        }

        [Test]
        public void BackAndForthOnALine_OrStandingWithADriftingPosition_IsNotLost()
        {
            var d = new Drive().Started();
            d.Frozen = d.Imu;
            for (int i = 0; i < 6; i++) { d.Run(10, 6); d.Run(10, -6); }
            Assert.That(d.W.Lost, Is.False);
            for (int i = 0; i < 600; i++) { d.HeadingDeg += 9; d.N += 0.3 * Math.Cos(i * 0.05); d.E += 0.3 * Math.Sin(i * 0.05); d.Fix(0); }
            Assert.That(d.W.Lost, Is.False);
        }

        // north at 3 m/s: RTK for a while, the IMU started again at some point; how far beside the way the bridge ends
        private static double BridgeOffM(double restartS, double lossS, double endS)
        {
            var bridge = new CRtkBridge { MaxSeconds = 120, MaxErrorCm = 500 };
            double off = 0;
            for (int i = 0; i * 0.1 < endS; i++)
            {
                double t = i * 0.1, imu = t < restartS ? 355 : 255;
                if (Math.Abs(t - restartS) < 0.05) bridge.SensorRestarted(imu);
                bool rtk = t < lossS;
                if (rtk) bridge.Learn(t, 0, imu);
                bridge.Step(t, rtk, rtk ? 4 : 5, 0, 0.3 * i, 3, 0, imu, 0, 3, out double e, out _);
                if (!rtk) { Assert.That(bridge.Active, Is.True); off = Math.Max(off, Math.Abs(e)); }
            }
            return off;
        }

        [Test]
        public void TheRtkBridge_GoesOnStraight_WhenTheImuStartedAgain()
        {
            Assert.That(BridgeOffM(90, 95, 105), Is.LessThan(0.1), "just before the loss");
            Assert.That(BridgeOffM(60, 100, 110), Is.LessThan(0.1), "a while before it");
            Assert.That(BridgeOffM(95, 90, 105), Is.LessThan(0.1), "while it bridges");
        }

        [Test]
        public void ItIsWatchedOnEveryFix_BeforeTheHeading()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!Directory.Exists(Path.Combine(dir, "GPS", "Classes"))) dir = Path.GetDirectoryName(dir);
            string s = File.ReadAllText(Path.Combine(dir, "GPS/Forms/Position.designer.cs"));
            int watch = s.IndexOf("WatchImu();"), heading = s.IndexOf("switch (headingFromSource)");
            Assert.That(watch, Is.GreaterThan(0));
            Assert.That(watch, Is.LessThan(heading));
            Assert.That(watch, Is.LessThan(s.IndexOf("ApplyRtkBridge();")), "the bridge goes by the IMU too");
            Assert.That(File.ReadAllText(Path.Combine(dir, "GPS/Forms/FormGPS.ImuWatch.cs")), Does.Contain("rtkBridge.SensorRestarted("));
        }
    }
}
