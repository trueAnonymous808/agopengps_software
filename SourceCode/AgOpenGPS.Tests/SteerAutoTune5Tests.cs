using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    public class SteerAutoTune5Tests
    {
        // the tractor rocks; the antenna, heightReal metres up, swings with it; the IMU tells the roll lateS late
        private static CRollTune Drive(double heightReal, double lateS, double seconds = 400, double rockDeg = 1.5)
        {
            var tune = new CRollTune();
            const double dt = 0.1;
            Func<double, double> roll = t => rockDeg * (Math.Sin(2 * Math.PI * 0.6 * t) * 0.6 + Math.Sin(2 * Math.PI * 1.3 * t + 1) * 0.3
                + Math.Sin(2 * Math.PI * 2.1 * t + 2) * 0.2);
            for (double t = 0; t < seconds; t += dt)
            {
                double phi = roll(t);
                // heading north: the right is east; a slow wander of the course besides the swing
                double east = 0.05 * Math.Sin(0.05 * t) + heightReal * Math.Sin(phi * Math.PI / 180);
                double north = 3 * t;
                double imu = roll(t - lateS);
                double corr = -Math.Sin(imu * Math.PI / 180) * 3.6;   // what the compensation set to 3.6 m applies
                tune.AddSample(t, east, north, 0, imu, corr, 10, true);
            }
            tune.Analyze();
            return tune;
        }

        [Test]
        public void RollTune_FindsTheDelayAndTheRealHeight()
        {
            CRollTune tune = Drive(3.0, 0.15);
            Assert.That(tune.Ready, Is.True);
            Assert.That(tune.ShiftS, Is.EqualTo(0.15).Within(0.03));
            Assert.That(tune.HeightM, Is.EqualTo(3.0).Within(0.2));
            TuneVerdict v = tune.Recommend(0, 1, 3.6, out double shift, out double gain);
            Assert.That(v, Is.EqualTo(TuneVerdict.Recommend));
            Assert.That(shift, Is.EqualTo(0.15).Within(0.03));
            Assert.That(gain, Is.EqualTo(3.0 / 3.6).Within(0.06));
        }

        [Test]
        public void RollTune_AGoodSetUpHasNothingToChange()
        {
            CRollTune tune = Drive(3.6, 0);
            TuneVerdict v = tune.Recommend(0, 1, 3.6, out _, out _);
            Assert.That(v, Is.EqualTo(TuneVerdict.Good));
        }

        [Test]
        public void RollTune_SaysNothingOnSmoothGround()
        {
            CRollTune tune = Drive(3.0, 0.15, rockDeg: 0.05);
            Assert.That(tune.Ready, Is.False);
            Assert.That(tune.Recommend(0, 1, 3.6, out _, out _), Is.EqualTo(TuneVerdict.Collecting));
        }

        [Test]
        public void Baseline_KeepsTheRollValues()
        {
            var b = new SteerBaseline
            {
                Kp = 50,
                MinPwm = 25,
                Cpd = 110,
                Ackermann = 100,
                WasOffset = 3,
                DeadZoneHeading = 10,
                DeadZoneDelay = 5,
                Hold = 3,
                SpeedFactor = 1,
                SideHill = 0,
                RollZero = 0,
                AcquireFactor = 1.5,
                Integral = 0,
                UTurnComp = 1,
                FusionWeight = 0.06,
                LinMiddle = 1,
                LinBig = 1,
                KpFast = 0,
                RollShift = 0.12,
                RollGain = 0.85
            };
            SteerBaseline back = SteerBaseline.Load(b.Save());
            Assert.That(back.HasExtras3, Is.True);
            Assert.That(back.RollShift, Is.EqualTo(0.12));
            Assert.That(back.RollGain, Is.EqualTo(0.85));
            // one stored before them: read, and known to lack them
            string old = string.Join(";", b.Save().Split(';'), 0, 18);
            Assert.That(SteerBaseline.Load(old).HasExtras3, Is.False);
        }
    }
}
