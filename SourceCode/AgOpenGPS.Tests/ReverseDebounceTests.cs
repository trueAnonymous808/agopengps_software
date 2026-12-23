using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class ReverseDebounceTests
    {
        [Test]
        public void HeldNineContraryUnchangedTenthFlips()
        {
            var d = new CReverseDebounce();
            for (int i = 0; i < 9; i++) Assert.That(d.Update(true, true, false), Is.False);
            Assert.That(d.Update(true, true, false), Is.True);
        }

        [Test]
        public void NotHeldFollowsDecisionAtOnce()
        {
            var d = new CReverseDebounce();
            Assert.That(d.Update(false, true, false), Is.True);
            Assert.That(d.Update(false, false, true), Is.False);
        }

        [Test]
        public void AgreeingFixResetsTheCount()
        {
            var d = new CReverseDebounce();
            for (int i = 0; i < 9; i++) d.Update(true, true, false);
            Assert.That(d.Update(true, false, false), Is.False);
            for (int i = 0; i < 9; i++) Assert.That(d.Update(true, true, false), Is.False);
            Assert.That(d.Update(true, true, false), Is.True);
        }

        // Dec 2026 field: reversing, then forwards while the corrections came late, the tractor leaning 3.3 degrees. The
        // antenna 3 m up is 17 cm beside the tractor; put on the wrong side for a second it moved the tractor 35 cm.
        [TestCase(true, false)]    // reversing, then forwards
        [TestCase(false, true)]    // forwards, then reversing
        public void ChangingDirectionWhileHeld_DoesNotThrowTheRollCorrectionOver(bool from, bool to)
        {
            const double imu = 5.6, lean = 0.17;
            var d = new CReverseDebounce();
            bool reverse = from;
            for (int i = 0; i < 30; i++)
            {
                bool moving = i < 10 ? from : to;                                  // which way it really goes
                double course = moving ? imu + Math.PI : imu;                      // the way the position moves
                reverse = d.Update(true, moving, reverse);
                double heading = d.Heading(reverse ? course + Math.PI : course, imu);
                double e = Math.Cos(-heading) * lean, n = Math.Sin(-heading) * lean;
                Assert.That(e, Is.EqualTo(Math.Cos(-imu) * lean).Within(0.001), "fix " + i);
                Assert.That(n, Is.EqualTo(Math.Sin(-imu) * lean).Within(0.001), "fix " + i);
            }
            Assert.That(reverse, Is.EqualTo(to));
        }
    }
}
