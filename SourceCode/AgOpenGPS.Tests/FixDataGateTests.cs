using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class FixDataGateTests
    {
        [Test]
        public void GoodOnlyOnSettledFixWithSmallOffset()
        {
            Assert.That(CFixDataGate.Good(true, 103.1, 100, 0.02, false), Is.True);
            Assert.That(CFixDataGate.Good(true, 102.9, 100, 0.02, false), Is.False);
            Assert.That(CFixDataGate.Good(true, 103.1, 100, 0.04, false), Is.False);
            Assert.That(CFixDataGate.Good(false, 103.1, 100, 0.02, false), Is.False);
            Assert.That(CFixDataGate.Good(true, 5, double.NaN, 0, false), Is.True);
        }

        [Test]
        public void SimulatorIsAlwaysGood()
        {
            Assert.That(CFixDataGate.Good(false, 1, 0.5, 5, true), Is.True);
        }

        [Test]
        public void TheLineTunersLearnOnlyFromGoodRawData()
        {
            Assert.That(CFixDataGate.TunersMayLearn(true, true), Is.True);
            Assert.That(CFixDataGate.TunersMayLearn(true, false), Is.False);
            Assert.That(CFixDataGate.TunersMayLearn(false, true), Is.False);
        }

        [Test]
        public void TheHeadingHoldLetsTheFusionBackAtAQuarterAfterAMinute()
        {
            var h = new CHeadingHold();
            Assert.That(h.FusionScale(0, false), Is.EqualTo(1));
            Assert.That(h.FusionScale(1, true), Is.EqualTo(0));
            Assert.That(h.FusionScale(60.9, true), Is.EqualTo(0));
            Assert.That(h.FusionScale(61.1, true), Is.EqualTo(0.25));
            Assert.That(h.FusionScale(200, true), Is.EqualTo(0.25));
            // good data again: full weight and the clock starts over
            Assert.That(h.FusionScale(201, false), Is.EqualTo(1));
            Assert.That(h.FusionScale(202, true), Is.EqualTo(0));
            Assert.That(h.FusionScale(261, true), Is.EqualTo(0));
            Assert.That(h.FusionScale(262.5, true), Is.EqualTo(0.25));
            h.Reset();
            Assert.That(h.FusionScale(263, true), Is.EqualTo(0));
        }
    }
}
