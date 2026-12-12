using System;
using AgOpenGPS;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class TunerEdgeCaseTests
    {
        // A U-turn the driver ended by hand: autosteer came back much later, somewhere else. That is no U-turn to judge.
        [Test]
        public void UTurn_TakenOverByHand_IsNotJudged()
        {
            var t = new CUTurnTune();
            for (int turn = 0; turn < 6; turn++)
            {
                double n = turn * 1000;
                for (int i = 0; i < 20; i++) t.AddSample(0, n + i, 0, true, false);           // in the turn
                for (int i = 0; i < 200; i++) t.AddSample(0, n + 20 + i, 0.5, false, false);  // the driver drives 200 m
                for (int i = 0; i < 60; i++) t.AddSample(0, n + 220 + i * 0.5, 0.5, false, true);  // engaged again, 50 cm off
            }
            Assert.That(t.Turns, Is.EqualTo(0));
        }

        // The usual case still counts: a fix or two off the line right after the turn (the next line being picked up).
        [Test]
        public void UTurn_AFixOffLineRightAfter_StillJudged()
        {
            var t = new CUTurnTune();
            for (int i = 0; i < 20; i++) t.AddSample(0, i, 0, true, false);
            t.AddSample(0, 20.5, 0.3, false, false);
            for (int i = 0; i < 60; i++) t.AddSample(0, 21 + i * 0.5, 0.3, false, true);
            Assert.That(t.Turns, Is.EqualTo(1));
        }

        // A steer angle sensor in steps of 0.1°: most readings while held are the same, a few a step apart. The noise is
        // not zero, and the dead zone must not be cut to the minimum for it.
        [Test]
        public void DeadZone_SteppedSensor_NoiseIsNotZero()
        {
            var t = new CDeadZoneTune();
            var rnd = new Random(3);
            for (int i = 0; i < 600; i++)
            {
                double noise = 0.04 * Gauss(rnd);
                double reported = Math.Round((2.0 + noise) * 10) / 10;
                t.AddSample(i * 0.1, 2.0, reported, false, 8, true);
            }
            t.Measure(out double noiseDeg, out _, out double hunts, out int held);
            Assert.That(held, Is.GreaterThan(200));
            Assert.That(noiseDeg, Is.InRange(0.02, 0.08), "noise of the stepped readings");
            Assert.That(hunts, Is.LessThan(0.5), "one-step flips are noise, not the motor hunting");
            TuneVerdict v = t.Recommend(0.3, 5, 0.1, 5, 1, 10, out double zone, out int delay);
            Assert.That(zone, Is.GreaterThanOrEqualTo(0.1 - 1e-9));
            Assert.That(v, Is.Not.EqualTo(TuneVerdict.ZoneAboveNoise), "zone " + zone);
        }

        // Readings that never move while held tell nothing about the noise: no zone change from them.
        [Test]
        public void DeadZone_ReadingThatNeverMoves_LeavesTheZone()
        {
            var t = new CDeadZoneTune();
            for (int i = 0; i < 600; i++) t.AddSample(i * 0.1, 2.0, 2.0, false, 8, true);
            TuneVerdict v = t.Recommend(1.0, 5, 0.1, 5, 1, 10, out double zone, out _);
            Assert.That(zone, Is.EqualTo(1.0), "verdict " + v);
        }

        private static double Wanted(double t) => ((int)(t / 5)) % 2 == 0 ? 3 : -3;

        private static void Feed(CMotorTune tune, Func<double, double> reported, double from)
        {
            for (double t = from; t < from + 60; t += 0.1) tune.AddSample(t, Wanted(t), reported(t), 6, true);
        }

        // A steering with a long dead time (slow hydraulics) looks slow whatever the Kp: once a Kp swung, it must not
        // be raised back to it, or the Kp goes up and down for ever.
        [Test]
        public void Motor_AfterSwinging_KpIsNotRaisedBackToTheSwingingOne()
        {
            var tune = new CMotorTune();
            Feed(tune, t => Wanted(t) + 0.8 * Math.Sin(2 * Math.PI * 1.5 * t), 0);
            Assert.That(tune.Recommend(100, 25, out int kp, out _), Is.EqualTo(TuneVerdict.Oscillates));
            Assert.That(kp, Is.EqualTo(85));
            tune.Reset();   // as after every applied change

            Feed(tune, t => Wanted(t - 1.0), 100);   // looks slow now
            tune.Recommend(85, 25, out int up, out _);
            Assert.That(up, Is.LessThan(100), "raised back to the Kp that swung");
            tune.Reset();

            Feed(tune, t => Wanted(t - 1.0), 200);
            TuneVerdict v = tune.Recommend(99, 25, out int again, out _);
            Assert.That(again, Is.EqualTo(99), "verdict " + v);
        }

        [Test]
        public void Motor_ForgettingTheLimit_AllowsRaisingAgain()
        {
            var tune = new CMotorTune();
            Feed(tune, t => Wanted(t) + 0.8 * Math.Sin(2 * Math.PI * 1.5 * t), 0);
            tune.Recommend(100, 25, out _, out _);
            tune.Reset();
            tune.ForgetKpLimit();
            Feed(tune, t => Wanted(t - 1.0), 100);
            Assert.That(tune.Recommend(99, 25, out int kp, out _), Is.EqualTo(TuneVerdict.Slow));
            Assert.That(kp, Is.EqualTo(114));
        }

        private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
    }
}
