using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// The speed dependent Kp goes to the module with PGN 252, which the module writes to its EEPROM every time; and a
    /// broken measurement must never leave the state estimator with a NaN position for the guidance.
    /// </summary>
    public class SteerSafetyRound2Tests
    {
        [Test]
        public void SpeedKp_FirstOneAlwaysGoes()
        {
            Assert.That(CSpeedGain.WorthSending(50, -1, 50, 80), Is.True);
            Assert.That(CSpeedGain.WorthSending(50, -2, 50, 80), Is.True);
        }

        [Test]
        public void SpeedKp_SmallWanderingIsNotSent()
        {
            // slow 50, fast 80: a step of 7 Kp is needed between the band ends
            Assert.That(CSpeedGain.WorthSending(60, 60, 50, 80), Is.False);
            Assert.That(CSpeedGain.WorthSending(61, 60, 50, 80), Is.False);
            Assert.That(CSpeedGain.WorthSending(66, 60, 50, 80), Is.False);
            Assert.That(CSpeedGain.WorthSending(67, 60, 50, 80), Is.True);
        }

        [Test]
        public void SpeedKp_BandEndsAlwaysGo()
        {
            Assert.That(CSpeedGain.WorthSending(50, 52, 50, 80), Is.True);
            Assert.That(CSpeedGain.WorthSending(80, 79, 50, 80), Is.True);
        }

        [Test]
        public void SpeedKp_ADayOfWanderingSpeedSendsFewTimes()
        {
            // an hour at 7-13 km/h wandering every fix: only a handful of EEPROM writes, not thousands
            var rnd = new Random(1);
            int last = -1, sends = 0;
            double lastS = -1e9, speed = 10;
            for (double t = 0; t < 3600; t += 0.1)
            {
                speed = Math.Max(7, Math.Min(13, speed + (rnd.NextDouble() - 0.5) * 0.4));
                int kp = CSpeedGain.Kp(50, 80, speed);
                if (!CSpeedGain.WorthSending(kp, last, 50, 80) || t - lastS < 2) continue;
                last = kp;
                lastS = t;
                sends++;
            }
            Assert.That(sends, Is.LessThan(1000));
            Assert.That(sends, Is.GreaterThan(0));
        }

        private static CStateEstimator.Inputs Straight(double t, double east, double north)
        {
            return new CStateEstimator.Inputs
            {
                T = t,
                East = east,
                North = north,
                PositionSigmaM = 0.02,
                SpeedMs = 2.5,
                CourseRad = 0,
                ImuHeadingRad = double.NaN,
                DualHeadingRad = double.NaN,
                SteerRad = 0,
                WheelbaseM = 3
            };
        }

        [Test]
        public void Estimator_ABrokenPositionStartsItAgainInsteadOfNaN()
        {
            var f = new CStateEstimator();
            double e = 0, n = 0;
            for (int i = 0; i < 50; i++)
            {
                n += 0.25;
                f.Step(Straight(i * 0.1, e, n));
            }
            Assert.That(f.Started, Is.True);

            f.Step(Straight(5.0, double.NaN, n));
            if (f.Started)
                for (int i = 0; i < CStateEstimator.Count; i++)
                    Assert.That(double.IsNaN(f[i]) || double.IsInfinity(f[i]), Is.False, "state " + i);
        }
    }
}
