using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// What the auto-tuner learns from: the line held (not the metres of coming onto it), and a motor that stops short
    /// because it does not start for small errors (a minimum PWM, not a Kp, matter).
    /// </summary>
    public class LineSettleAndStuckMotorTests
    {
        [Test]
        public void ComingOntoTheLineIsNotHoldingIt()
        {
            var s = new CLineSettle();
            double north = 0, off = 1.2;
            int held = 0, fixes = 0;
            for (; off > 0.06; off *= 0.95, north += 0.25, fixes++)
                if (s.Update(0, north, off, true)) held++;
            Assert.That(held, Is.EqualTo(0), "the approach from 1.2 m counted as holding the line");
            for (int i = 0; i < 13; i++) Assert.That(s.Update(0, north += 0.25, 0.04, true), Is.False, "crossing it is not holding it yet");
            for (int i = 0; i < 5; i++) s.Update(0, north += 0.25, 0.04, true);
            Assert.That(s.Settled, Is.True, "stayed within 5 cm: on the line");
        }

        /// <summary>Coming on from the side the tractor crosses the line and runs over it: that is no weave of the line held.</summary>
        [Test]
        public void RunningOverTheLineWhileComingOntoItIsNotHoldingIt()
        {
            var s = new CLineSettle();
            double north = 0;
            int heldFarOff = 0;
            for (double way = 0; way < 40; way += 0.25)
                if (s.Update(0, north += 0.25, 2 * Math.Exp(-way / 6) * Math.Cos(way / 4), true) && Math.Exp(-way / 6) > 0.05) heldFarOff++;
            Assert.That(heldFarOff, Is.Zero);
            Assert.That(s.Settled, Is.True, "on the line in the end");
        }

        [Test]
        public void AJumpIsANewLine_ADriftIsNot()
        {
            var s = new CLineSettle();
            double north = 0;
            for (int i = 0; i < 20; i++) s.Update(0, north += 0.25, 0.01, true);
            // drifting off slowly (a setting that weaves wide) stays judged
            double off = 0.01;
            for (int i = 0; i < 100; i++) Assert.That(s.Update(0, north += 0.25, off += 0.01, true), Is.True);
            // the line moved by a pass: coming onto it again
            Assert.That(s.Update(0, north += 0.25, off + 3, true), Is.False);
        }

        [Test]
        public void ALineNudgedByTheDriverIsNoSteeringError()
        {
            var s = new CLineSettle();
            double north = 0;
            for (int i = 0; i < 20; i++) s.Update(0, north += 0.25, 0.01, true);
            s.LineMoved();
            // the first fix may still have the old distance: not taken for being on the new line
            Assert.That(s.Update(0, north += 0.25, 0.01, true), Is.False);
            Assert.That(s.Moved, Is.True);
            int held = 0;
            for (double off = 0.21; off > 0.05; off *= 0.95) if (s.Update(0, north += 0.25, off, true)) held++;
            Assert.That(held, Is.EqualTo(0), "20 cm by the driver's own hand counted as an error");
            Assert.That(s.Update(0, north += 0.25, 0.04, true), Is.True);
            Assert.That(s.Moved, Is.False);
        }

        [Test]
        public void ANudgeNeverReachedIsJudgedAfter30m()
        {
            var s = new CLineSettle();
            double north = 0;
            s.LineMoved();
            for (int i = 0; i < 119; i++) s.Update(0, north += 0.25, 0.2, true);
            Assert.That(s.Moved, Is.True);
            for (int i = 0; i < 3; i++) s.Update(0, north += 0.25, 0.2, true);
            Assert.That(s.Settled && !s.Moved, Is.True);
        }

        [Test]
        public void NeverSettlingIsStillJudgedAfter60m()
        {
            var s = new CLineSettle();
            double north = 0;
            bool any = false;
            for (int i = 0; i < 260; i++) any |= s.Update(0, north += 0.25, 0.3 * Math.Sin(i * 0.1) + 0.2, true);
            Assert.That(any, Is.True);
        }

        [Test]
        public void OffLineStartsAgain()
        {
            var s = new CLineSettle();
            double north = 0;
            for (int i = 0; i < 20; i++) s.Update(0, north += 0.25, 0.01, true);
            s.Update(0, north += 0.25, 0.01, false);
            Assert.That(s.Update(0, north += 0.25, 0.2, true), Is.False);
        }

        private static double Wanted(double t) => ((int)(t / 5)) % 2 == 0 ? 3 : -3;

        [Test]
        public void AMotorThatStopsShortWantsMoreMinimumPwm_NotMoreKp()
        {
            // late (starts moving only once the error has grown) and then standing half a degree short
            var tune = new CMotorTune();
            var rnd = new Random(1);
            double act = 0;
            for (double t = 0; t < 60; t += 0.1)
            {
                double e = Wanted(t - 0.6) - act;
                if (Math.Abs(e) > 0.5) act += Math.Sign(e) * Math.Min(Math.Abs(e) - 0.45, 3);   // moves only well away
                tune.AddSample(t, Wanted(t), act + (rnd.NextDouble() - 0.5) * 0.04, 6, true);
            }
            Assert.That(tune.StuckDegrees(), Is.GreaterThan(CMotorTune.StuckDeg));
            Assert.That(tune.Recommend(60, 10, out int kp, out int pwm), Is.EqualTo(TuneVerdict.DeadBand));
            Assert.That(kp, Is.EqualTo(60));
            Assert.That(pwm, Is.EqualTo(15));
        }

        [Test]
        public void StandingInsideTheDeadZoneIsByDesign()
        {
            var tune = new CMotorTune { DeadZoneDeg = 0.5 };
            double act = 0;
            for (double t = 0; t < 60; t += 0.1)
            {
                double e = Wanted(t) - act;
                if (Math.Abs(e) > 0.45) act += Math.Sign(e) * Math.Min(Math.Abs(e) - 0.42, 3);
                tune.AddSample(t, Wanted(t), act, 6, true);
            }
            Assert.That(tune.Recommend(60, 10, out _, out int pwm), Is.Not.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(10));
        }

        [Test]
        public void AWheelOnTheAngleIsNotStuck()
        {
            var tune = new CMotorTune();
            for (double t = 0; t < 60; t += 0.1) tune.AddSample(t, Wanted(t), Wanted(t - 0.2), 6, true);
            Assert.That(tune.StuckDegrees(), Is.LessThan(0.05));
        }
    }
}
