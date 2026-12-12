using AgOpenGPS;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    // The IMU's roll is 88888 while there is none (or it stopped answering): the tuners that learn from the roll must
    // not take that for a slope.
    [TestFixture]
    public class RollSentinelTests
    {
        private const double NoImu = 88888;

        [Test]
        public void RollZeroIgnoresTheMissingImu()
        {
            var t = new CRollZeroTune();
            // passes both ways over 40 cells, no IMU all along
            for (int pass = 0; pass < 6; pass++)
            {
                bool back = pass % 2 == 1;
                for (double n = 0; n < 400; n += 0.5)
                    t.AddSample(0, back ? 400 - n : n, back ? System.Math.PI : 0, NoImu, true);
            }
            Assert.That(t.Recommend(0, out double zero), Is.EqualTo(TuneVerdict.Collecting));
            Assert.That(zero, Is.EqualTo(0));
        }

        [Test]
        public void SideHillIgnoresImuDropouts()
        {
            var t = new CSideHillTune();
            // a real slope: 0.3° of wheel per degree of roll needed, factor set 0.3 (right) - with the IMU gone every fifth fix
            for (int i = 0; i < 4000; i++)
            {
                double roll = (i % 200) / 20.0 - 5;            // -5..+5°
                bool gone = i % 5 == 0;
                t.AddSample(0, i * 0.5, gone ? NoImu : roll, -0.3 * roll, 0, true);
            }
            t.Measure(out double slope, out double fit, out double spread);
            Assert.That(slope, Is.EqualTo(-0.3).Within(0.01), "the slope of the real readings");
            Assert.That(spread, Is.LessThan(20), "the roll seen spans the slope, not the missing IMU");
            Assert.That(t.Recommend(0.3, 0, 1, out double factor), Is.EqualTo(TuneVerdict.Good), "factor " + factor);
        }
    }
}
