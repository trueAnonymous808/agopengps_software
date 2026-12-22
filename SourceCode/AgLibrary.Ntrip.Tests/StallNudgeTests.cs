using System;
using NUnit.Framework;

namespace AgLibrary.Ntrip.Tests
{
    // A connection that hands corrections over only when something goes out.
    public class StallNudgeTests
    {
        private static StallNudge Quick(out double t)
        {
            var n = new StallNudge();
            for (t = 0; t < 10; t += 1) { n.Data(t); n.Data(t + 0.05); }
            t = 9.05;   // the last data
            return n;
        }

        [Test]
        public void QuickStreamGoneQuiet_IsNudgedSoon()
        {
            StallNudge n = Quick(out double t);
            Assert.That(n.Until(t + 1), Is.EqualTo(1.5).Within(1e-9));
            Assert.That(n.Until(t + 2.5), Is.EqualTo(0).Within(1e-9));
        }

        [Test]
        public void SlowStream_IsLeftAlone()
        {
            var n = new StallNudge();
            for (double t = 0; t < 100; t += 5) { n.Data(t); n.Data(t + 0.05); }
            Assert.That(n.Until(200), Is.EqualTo(double.PositiveInfinity));
        }

        [Test]
        public void Unanswered_ItStops_AndDataStartsItAgain()
        {
            StallNudge n = Quick(out double t);
            for (int i = 0; i < StallNudge.MaxInARow; i++)
            {
                t += StallNudge.QuietS;
                Assert.That(n.Until(t), Is.EqualTo(0).Within(1e-9));
                n.Nudged(t);
            }
            Assert.That(n.Until(t + 100), Is.EqualTo(double.PositiveInfinity));
            n.Data(t + 101);
            Assert.That(n.Until(t + 101), Is.EqualTo(StallNudge.QuietS).Within(1e-9));
        }

        /// <summary>The user's afternoon: data came only with a position report. Every 10 s without, about 2.5 s with.</summary>
        [Test]
        public void DataOnlyWithAReport_TheAgeStaysSmall()
        {
            StallNudge n = Quick(out double t);
            double worst = 0;
            for (int i = 0; i < 200; i++)
            {
                double wait = Math.Min(10, n.Until(t));
                worst = Math.Max(worst, wait);
                t += wait;
                n.Nudged(t);
                t += 0.2;
                n.Data(t);
            }
            Assert.That(worst, Is.LessThanOrEqualTo(2.5 + 1e-9));
        }
    }
}
