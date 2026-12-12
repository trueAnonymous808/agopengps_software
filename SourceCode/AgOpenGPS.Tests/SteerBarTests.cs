using AgOpenGPS;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    // The steer settings' bars hold whole steps: a value read in and written back must come out the same, or the
    // fully automatic tuning sees a change by hand and starts all its tuners again.
    [TestFixture]
    public class SteerBarTests
    {
        [Test]
        public void TenthsComeBackTheSame()
        {
            for (int k = 10; k <= 70; k++)
            {
                double v = System.Math.Round(k * 0.1, 1);
                Assert.That(SteerBar.FromBar(SteerBar.ToBar(v, 10), 10), Is.EqualTo(v), "hold " + v);
            }
        }

        [Test]
        public void HundredthsComeBackTheSame()
        {
            for (int k = 0; k <= 300; k++)
            {
                double v = System.Math.Round(k * 0.01, 2);
                Assert.That(SteerBar.ToBar(v, 100), Is.EqualTo(k), "no step lost to truncation at " + v);
                Assert.That(SteerBar.FromBar(SteerBar.ToBar(v, 100), 100), Is.EqualTo(v), "value " + v);
            }
        }

        [Test]
        public void FusionStepsComeBackTheSame()
        {
            // the IMU fusion bar: 0.002 a step
            for (int k = 1; k <= 200; k++)
            {
                double v = System.Math.Round(k * 0.002, 3);
                Assert.That(SteerBar.ToBar(v, 500), Is.EqualTo(k), "no step lost at " + v);
                Assert.That(SteerBar.FromBar(k, 500), Is.EqualTo(v), "step " + k);
            }
        }

        [Test]
        public void ABarValueGivesTheRoundedSetting()
        {
            Assert.That(SteerBar.FromBar(23, 10), Is.EqualTo(2.3));
            Assert.That(SteerBar.FromBar(29, 100), Is.EqualTo(0.29));
        }
    }
}
