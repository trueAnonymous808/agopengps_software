using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    /// <summary>The dead zone goes by the sensor's noise, not by the wheels the motor turns.</summary>
    public class DeadZoneNoiseTests
    {
        private static CDeadZoneTune Tune(double noise, double swing, double hz)
        {
            var tune = new CDeadZoneTune();
            var rnd = new Random(5);
            for (int i = 0; i < 600; i++)
            {
                double t = i * 0.1;
                double n = Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
                tune.AddSample(t, 0, swing * Math.Sin(2 * Math.PI * hz * t) + noise * n, false, 8, true);
            }
            return tune;
        }

        [TestCase(0.5)]
        [TestCase(1.0)]
        [TestCase(1.4)]
        public void WheelsTurningUnderAHeldAngle_AreNotNoise(double hz)
        {
            CDeadZoneTune tune = Tune(0.01, 0.3, hz);
            tune.Measure(out double noise, out _, out _, out _);
            Assert.That(noise, Is.LessThan(0.05));
            tune.Recommend(0.1, 5, 0.1, 5, 1, 10, out double zone, out _);
            Assert.That(zone, Is.EqualTo(0.1));
        }

        [TestCase(0.1)]
        [TestCase(0.2)]
        public void ANoisySensor_StillGetsItsZone(double sigma)
        {
            CDeadZoneTune tune = Tune(sigma, 0, 1);
            tune.Measure(out double noise, out _, out _, out _);
            Assert.That(noise, Is.EqualTo(sigma).Within(sigma * 0.15));
            tune.Recommend(0.1, 5, 0.1, 5, 1, 10, out double zone, out _);
            Assert.That(zone, Is.EqualTo(2 * sigma).Within(0.051));
        }
    }
}
