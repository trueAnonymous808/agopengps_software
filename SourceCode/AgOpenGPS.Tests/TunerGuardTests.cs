using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class TunerGuardTests
    {
        private static SteerBaseline Start() => new SteerBaseline
        {
            Kp = 30,
            MinPwm = 25,
            Cpd = 100,
            Ackermann = 100,
            WasOffset = 0,
            DeadZoneHeading = 10,
            DeadZoneDelay = 5,
            Hold = 3,
            SpeedFactor = 2,
            SideHill = 0.2,
            AcquireFactor = 1,
            FusionWeight = 0.1,
            PitRate = 2
        };

        [Test]
        public void WasZeroAllowedToTenDegrees()
        {
            SteerBaseline b = Start();
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, 1140, 114), Is.True);    // +10 deg
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, -1140, 114), Is.True);
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, 1197, 114), Is.False);   // +10.5 deg
        }

        [Test]
        public void KpOneThirdToThreeTimes()
        {
            SteerBaseline b = Start();
            Assert.That(CSteerAutoGuard.KpOk(b, 10), Is.True);
            Assert.That(CSteerAutoGuard.KpOk(b, 9), Is.False);
            Assert.That(CSteerAutoGuard.KpOk(b, 90), Is.True);
            Assert.That(CSteerAutoGuard.KpOk(b, 91), Is.True);    // the +1 rounding of the existing formula
            Assert.That(CSteerAutoGuard.KpOk(b, 92), Is.False);
            Assert.That(CSteerAutoGuard.KpFastOk(b, 10), Is.True);
            Assert.That(CSteerAutoGuard.KpFastOk(b, 9), Is.False);
            Assert.That(CSteerAutoGuard.KpFastOk(b, 91), Is.True);
            Assert.That(CSteerAutoGuard.KpFastOk(b, 92), Is.False);
        }

        [Test]
        public void MinPwmForty()
        {
            SteerBaseline b = Start();
            Assert.That(CSteerAutoGuard.MinPwmOk(b, 65), Is.True);
            Assert.That(CSteerAutoGuard.MinPwmOk(b, 66), Is.False);
            Assert.That(CSteerAutoGuard.MinPwmOk(b, -15), Is.True);
            Assert.That(CSteerAutoGuard.MinPwmOk(b, -16), Is.False);
        }

        [Test]
        public void CpdFiftyPercent()
        {
            SteerBaseline b = Start();
            Assert.That(CSteerAutoGuard.CpdOk(b, 150), Is.True);
            Assert.That(CSteerAutoGuard.CpdOk(b, 151), Is.True);    // the +1 rounding
            Assert.That(CSteerAutoGuard.CpdOk(b, 152), Is.False);
            Assert.That(CSteerAutoGuard.CpdOk(b, 50), Is.True);
            Assert.That(CSteerAutoGuard.CpdOk(b, 48), Is.False);
        }

        [Test]
        public void AckermannFifty()
        {
            SteerBaseline b = Start();
            Assert.That(CSteerAutoGuard.AckermannOk(b, 150), Is.True);
            Assert.That(CSteerAutoGuard.AckermannOk(b, 151), Is.False);
            Assert.That(CSteerAutoGuard.AckermannOk(b, 50), Is.True);
            Assert.That(CSteerAutoGuard.AckermannOk(b, 49), Is.False);
        }

        [Test]
        public void FactorsOneThirdToThree()
        {
            SteerBaseline b = Start();
            Assert.That(CSteerAutoGuard.HoldOk(b, 9), Is.True);
            Assert.That(CSteerAutoGuard.HoldOk(b, 9.1), Is.False);
            Assert.That(CSteerAutoGuard.HoldOk(b, 0.99), Is.True);
            Assert.That(CSteerAutoGuard.HoldOk(b, 0.9), Is.False);

            Assert.That(CSteerAutoGuard.SpeedFactorOk(b, 6), Is.True);
            Assert.That(CSteerAutoGuard.SpeedFactorOk(b, 6.1), Is.False);
            Assert.That(CSteerAutoGuard.SpeedFactorOk(b, 0.66), Is.True);
            Assert.That(CSteerAutoGuard.SpeedFactorOk(b, 0.6), Is.False);

            Assert.That(CSteerAutoGuard.AcquireOk(b, 3), Is.True);
            Assert.That(CSteerAutoGuard.AcquireOk(b, 3.1), Is.False);
            Assert.That(CSteerAutoGuard.AcquireOk(b, 0.33), Is.True);
            Assert.That(CSteerAutoGuard.AcquireOk(b, 0.3), Is.False);

            Assert.That(CSteerAutoGuard.FusionOk(b, 0.3), Is.True);
            Assert.That(CSteerAutoGuard.FusionOk(b, 0.31), Is.False);
            Assert.That(CSteerAutoGuard.FusionOk(b, 0.033), Is.True);
            Assert.That(CSteerAutoGuard.FusionOk(b, 0.03), Is.False);

            Assert.That(CSteerAutoGuard.PitRateOk(b, 6), Is.True);
            Assert.That(CSteerAutoGuard.PitRateOk(b, 6.1), Is.False);
            Assert.That(CSteerAutoGuard.PitRateOk(b, 0.66), Is.True);
            Assert.That(CSteerAutoGuard.PitRateOk(b, 0.6), Is.False);
        }

        [Test]
        public void AppliesOnlyAtPassChange()
        {
            Assert.That(CTunerGate.MayApply(true, false, double.NaN), Is.False);   // on the line, no turn seen
            Assert.That(CTunerGate.MayApply(true, false, 20), Is.False);           // long after a turn
            Assert.That(CTunerGate.MayApply(true, true, 1), Is.False);             // in a U-turn
            Assert.That(CTunerGate.MayApply(true, false, 2), Is.True);             // 2 s after the turn
            Assert.That(CTunerGate.MayApply(true, false, 4), Is.False);            // 4 s after
            Assert.That(CTunerGate.MayApply(true, false, -1), Is.False);
            Assert.That(CTunerGate.MayApply(false, false, double.NaN), Is.True);   // autosteer off
            Assert.That(CTunerGate.MayApply(false, true, double.NaN), Is.False);   // off but in a U-turn
        }

        // ---- the look-ahead tuner: weaving wide (losing the line) is its own evidence ----

        private static CLookAheadTune Weave(double amplitudeM)
        {
            var tune = new CLookAheadTune();
            // a weave of 8 m waves along 150 m of line
            for (double n = 0; n < 150; n += 0.25) tune.AddSample(0, n, amplitudeM * System.Math.Sin(2 * System.Math.PI * n / 8), true);
            return tune;
        }

        [Test]
        public void WeavingWideIsLosingTheLine()
        {
            CLookAheadTune wide = Weave(0.5);
            Assert.That(wide.Recommend(2, 1, 7, out double hold), Is.EqualTo(TuneVerdict.Weaves));
            Assert.That(hold, Is.EqualTo(2.5));
            Assert.That(wide.LosingLine, Is.True);

            CLookAheadTune narrow = Weave(0.05);
            Assert.That(narrow.Recommend(2, 1, 7, out hold), Is.EqualTo(TuneVerdict.Weaves));
            Assert.That(hold, Is.EqualTo(2.2));
            Assert.That(narrow.LosingLine, Is.False);

            // a later recommendation that is not a wide weave clears it
            wide.Reset();
            Assert.That(wide.Recommend(2, 1, 7, out _), Is.EqualTo(TuneVerdict.Collecting));
            Assert.That(wide.LosingLine, Is.False);
        }

        // ---- raises for a lost line that skip the simulated try-out: not a one-way ratchet ----

        [Test]
        public void LostLineRaisesSkipTheChecksAtMostTwiceUnlessTheWeaveShrinks()
        {
            var r = new CLostLineRaises();
            Assert.That(r.MayBypass(0.3), Is.True);
            r.Bypassed(0.3);
            Assert.That(r.MayBypass(0.3), Is.True);
            r.Bypassed(0.3);
            Assert.That(r.MayBypass(0.3), Is.False, "a third raise with the weave as wide: the simulation and the check again");
            Assert.That(r.MayBypass(0.2), Is.True, "the weave shrank since the last raise: the raises help");
            r.Bypassed(0.2);
            Assert.That(r.MayBypass(0.2), Is.False);
            r.Reset();
            Assert.That(r.MayBypass(0.3), Is.True);
        }

        [Test]
        public void ALostLineRaiseIsKeptOnlyWhileItIsNotMuchWorse()
        {
            Assert.That(CLostLineRaises.KeepDespiteWorse(2, 15), Is.True);
            Assert.That(CLostLineRaises.KeepDespiteWorse(2, 30), Is.False, "2 cm before, 30 cm after: undone");
            Assert.That(CLostLineRaises.KeepDespiteWorse(10, 20), Is.True);
            Assert.That(CLostLineRaises.KeepDespiteWorse(10, 21), Is.False);
        }

        [Test]
        public void AWeaveFromKpDoesNotDriveTheHoldToTheGuard()
        {
            // the weave comes from the motor (Kp, dead time), not from a short hold: as wide whatever the hold is. The
            // simulated try-out finds a longer hold no better, so only the bypassed raises can lengthen it.
            SteerBaseline b = Start();   // hold 3: the guard allows up to 9
            var tune = new CLookAheadTune();
            var raises = new CLostLineRaises();
            double hold = b.Hold;
            for (int round = 0; round < 30; round++)
            {
                tune.Reset();
                for (double n = 0; n < 150; n += 0.25) tune.AddSample(0, n, 0.3 * System.Math.Sin(2 * System.Math.PI * n / 8), true);
                TuneVerdict v = tune.Recommend(hold, 1, 20, out double newHold);
                if (v != TuneVerdict.Weaves || !tune.LosingLine || !CSteerAutoGuard.HoldOk(b, newHold)) break;
                if (!raises.MayBypass(tune.WeaveM)) continue;   // the simulation says no: the hold stays
                hold = newHold;
                raises.Bypassed(tune.WeaveM);
            }
            Assert.That(hold, Is.LessThan(5), "the hold climbed towards the guard for a weave it does not cause");
        }

        // ---- the change check: a pass the driver took over says nothing about the change ----

        // passes of 60 s at 8 km/h, 0.1 s apart; xte as given
        private static double Pass(CChangeVerifier v, double t, System.Func<double, double> xte, bool takeOver = false)
        {
            v.PassStart(t);
            for (double s = 0; s < 60; s += 0.1)
            {
                v.Feed(t + s, xte(s), 8, false, true);
                if (takeOver && s >= 30 && s < 30.1) v.TakenOver(t + s);
            }
            return t + 70;
        }

        [Test]
        public void ATakeOverPassInTheTrialIsNotCounted()
        {
            var v = new CChangeVerifier();
            double t = 0;
            for (int i = 0; i < 6; i++) t = Pass(v, t, s => 0.02 * System.Math.Sin(s));   // 2 cm before
            v.Begin(t, "Look-ahead");
            t = Pass(v, t, s => 0.02 * System.Math.Sin(s));
            // the driver grabs the wheel: half a metre off before autosteer lets go
            t = Pass(v, t, s => s < 25 ? 0.02 * System.Math.Sin(s) : 0.5, takeOver: true);
            t = Pass(v, t, s => 0.02 * System.Math.Sin(s));
            t = Pass(v, t, s => 0.02 * System.Math.Sin(s));
            ChangeVerdict verdict = v.Evaluate(t, out double before, out double after);
            Assert.That(verdict, Is.Not.EqualTo(ChangeVerdict.Worse), "after " + after.ToString("0.0") + " cm");
            Assert.That(verdict, Is.Not.EqualTo(ChangeVerdict.Pending));
            Assert.That(after, Is.LessThan(2.5));
        }

        [Test]
        public void ATrialWithOnlyTakeOverPassesWaitsForCleanOnes()
        {
            var v = new CChangeVerifier();
            double t = 0;
            // a driver who takes over often anyway (4 of 6 passes before the change)
            for (int i = 0; i < 6; i++) t = Pass(v, t, s => 0.02 * System.Math.Sin(s), takeOver: i < 4);
            v.Begin(t, "Look-ahead");
            for (int i = 0; i < 4; i++) t = Pass(v, t, s => s < 25 ? 0.02 * System.Math.Sin(s) : 0.5, takeOver: true);
            Assert.That(v.Evaluate(t, out _, out _), Is.EqualTo(ChangeVerdict.Pending), "judged on the take-over passes alone");
            for (int i = 0; i < 4; i++) t = Pass(v, t, s => 0.02 * System.Math.Sin(s));
            // the take-overs did not rise against before: judged on the clean passes, as good as before
            Assert.That(v.Evaluate(t, out _, out _), Is.Not.EqualTo(ChangeVerdict.Worse));
            Assert.That(v.TakeOversRose, Is.False);
        }

        [Test]
        public void AChangeAfterWhichTheDriverTakesOverIsUndone()
        {
            var v = new CChangeVerifier();
            double t = 0;
            for (int i = 0; i < 6; i++) t = Pass(v, t, s => 0.02 * System.Math.Sin(s));
            v.Begin(t, "Look-ahead");
            for (int i = 0; i < 5; i++)
                t = Pass(v, t, s => i != 1 && s >= 25 ? 0.5 : 0.02 * System.Math.Sin(s), takeOver: i != 1);
            // 4 of 5 passes taken over (none of 6 before): 0.11 % by chance, under 1 % / 5 - undone at once
            Assert.That(v.Evaluate(t, out _, out _), Is.EqualTo(ChangeVerdict.Worse));
            Assert.That(v.TakeOversRose, Is.True);
        }

        [Test]
        public void TwoTakeOversInThreePassesAreNotEnoughToUndo()
        {
            var v = new CChangeVerifier();
            double t = 0;
            for (int i = 0; i < 6; i++) t = Pass(v, t, s => 0.02 * System.Math.Sin(s));
            v.Begin(t, "Look-ahead");
            t = Pass(v, t, s => s < 25 ? 0.02 * System.Math.Sin(s) : 0.5, takeOver: true);
            t = Pass(v, t, s => 0.02 * System.Math.Sin(s));
            t = Pass(v, t, s => s < 25 ? 0.02 * System.Math.Sin(s) : 0.5, takeOver: true);
            // 2 of 3 (none of 6 before) happens by chance about 4 times in 100: not undone, also when the trial runs out
            Assert.That(v.Evaluate(t, out _, out _), Is.EqualTo(ChangeVerdict.Pending));
            Assert.That(v.Evaluate(t + CChangeVerifier.TimeoutS, out _, out _), Is.Not.EqualTo(ChangeVerdict.Worse));
            Assert.That(v.TakeOversRose, Is.False);
        }

        [Test]
        public void TakeOversAsOftenAsBeforeDoNotUndoTheChange()
        {
            var v = new CChangeVerifier();
            double t = 0;
            for (int i = 0; i < 6; i++) t = Pass(v, t, s => 0.02 * System.Math.Sin(s), takeOver: i % 3 == 0);   // 2 of 6
            v.Begin(t, "Look-ahead");
            for (int i = 0; i < 6; i++) t = Pass(v, t, s => 0.02 * System.Math.Sin(s), takeOver: i % 3 == 1);   // 2 of 6
            Assert.That(v.Evaluate(t, out _, out _), Is.Not.EqualTo(ChangeVerdict.Worse));
            Assert.That(v.TakeOversRose, Is.False);
        }

        [Test]
        public void AnUndoOfAnotherTunerKeepsTheLostLineRunsFromDuringTheTrialToo()
        {
            var look = new CLookAheadTune();
            double n = Run(look, 0, 60, s => 0.5 * System.Math.Sin(s * System.Math.PI / 5));    // lost before the change
            int lostBefore = look.Count;
            n = Run(look, n, 50, s => 0.02 * System.Math.Sin(s));                              // held
            int held = look.Count - lostBefore;
            Run(look, n, 60, s => 0.5 * System.Math.Sin(s * System.Math.PI / 5));               // lost during the trial
            int all = look.Count;
            look.ResetKeepingLostLine();
            Assert.That(look.Count, Is.EqualTo(all - held), "both lost runs kept, the held one dropped");
        }

        [Test]
        public void TheLostLineRowResetsOnlyForAPlainHoldChangeOrALookAheadUndo()
        {
            var r = new CLostLineRaises();
            r.HoldChanged(losingLine: true, bypassed: true, weaveM: 0.3);
            r.HoldChanged(losingLine: true, bypassed: false, weaveM: 0.3);   // the simulation accepted a raise for a lost line
            r.Undone(lookAhead: false);                                      // another tuner's change undone
            r.HoldChanged(losingLine: true, bypassed: true, weaveM: 0.3);
            Assert.That(r.MayBypass(0.3), Is.False, "two raises in the row: the row was kept");
            r.Undone(lookAhead: true);
            Assert.That(r.MayBypass(0.3), Is.True);
            r.HoldChanged(losingLine: true, bypassed: true, weaveM: 0.3);
            r.HoldChanged(losingLine: true, bypassed: true, weaveM: 0.3);
            r.HoldChanged(losingLine: false, bypassed: false, weaveM: 0.05);  // a plain hold change
            Assert.That(r.MayBypass(0.3), Is.True);
        }

        [Test]
        public void TheMotorGateStartsAfreshOnReset()
        {
            var gate = new CMotorLearnGate();
            gate.MayLearn(0, true, 1.0);
            Assert.That(gate.MayLearn(1, true, 0.01), Is.False);
            gate.Reset();
            Assert.That(gate.MayLearn(2, true, 0.01), Is.True);
        }

        // a minute at 10 Hz: the angle asked held for 2 s at a time, the wheels standing 1 deg short of it (what a motor
        // that does not start looks like); offLine gives the distance off the line, every fix counted as held
        private static double Drive(CMotorTune motor, CMotorLearnGate gate, double t, System.Func<double, double> offLine)
        {
            for (int i = 0; i < 600; i++, t += 0.1)
            {
                double asked = ((i / 20) % 2 == 0 ? 1 : -1) * 30;
                double wheel = asked - System.Math.Sign(asked) * 1.0;
                if (gate.MayLearn(t, true, offLine(t))) motor.AddSample(t, asked, wheel, 12, true);
            }
            return t;
        }

        [Test]
        public void MinPwmIsNotRaisedFromLosingTheLine()
        {
            var motor = new CMotorTune();
            var gate = new CMotorLearnGate();
            // weaving metres wide: the line being lost (some fixes still count as held)
            double t = Drive(motor, gate, 0, s => 3 * System.Math.Sin(s * 0.5));
            TuneVerdict verdict = motor.Recommend(30, 25, out _, out int pwm);
            Assert.That(verdict, Is.Not.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(25));

            // held again, a few cm off: after the quiet time the same wheels are learnt from
            motor.Reset();
            t = Drive(motor, gate, t, s => 0.02 * System.Math.Sin(s));
            Drive(motor, gate, t, s => 0.02 * System.Math.Sin(s));
            Assert.That(motor.Recommend(30, 25, out _, out pwm), Is.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(30));
        }

        [Test]
        public void TheRunUpToLosingTheLineIsForgottenToo()
        {
            var motor = new CMotorTune();
            var gate = new CMotorLearnGate();
            // the weave growing, still within LosingM: learnt from as it comes
            double t = Drive(motor, gate, 0, s => 0.2 * System.Math.Sin(s * 0.5));
            Assert.That(motor.Recommend(30, 25, out _, out _), Is.EqualTo(TuneVerdict.DeadBand), "the run-up alone is learnt from");
            // then the line is lost: the run-up was part of it
            gate.MayLearn(t, true, 1.0);
            if (gate.LossBegan) motor.Reset();
            Assert.That(motor.Recommend(30, 25, out _, out int pwm), Is.Not.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(25));
            Assert.That(gate.MayLearn(t + 0.1, true, 1.0), Is.False);
            Assert.That(gate.LossBegan, Is.False, "only once per loss");
        }

        // a run of 'metres' metres driven along the line while held, distance off it from offLine(along); a break after it
        private static double Run(CLookAheadTune look, double north, double metres, System.Func<double, double> offLine)
        {
            for (double s = 0; s <= metres; s += 0.1) look.AddSample(0, north + s, offLine(s), true);
            look.AddSample(0, north + metres, 0, false);
            return north + metres + 10;
        }

        [Test]
        public void AnUndoKeepsTheLostLineRunsOfTheLookAhead()
        {
            var look = new CLookAheadTune();
            double n = Run(look, 0, 150, s => 0.02 * System.Math.Sin(s));                       // held well
            n = Run(look, n, 120, s => 0.5 * System.Math.Sin(s * System.Math.PI / 5));        // the line being lost
            look.ResetKeepingLostLine();
            Assert.That(look.Count, Is.GreaterThan(0), "the lost line is kept");
            Run(look, n, 60, s => 0.02 * System.Math.Sin(s));
            Assert.That(look.Recommend(3, 1, 7, out double hold), Is.EqualTo(TuneVerdict.Weaves));
            Assert.That(look.LosingLine, Is.True);
            Assert.That(hold, Is.GreaterThan(3));
        }

        [Test]
        public void AnUndoDropsTheLookAheadRunsThatHeldTheLine()
        {
            var look = new CLookAheadTune();
            Run(look, 0, 200, s => 0.02 * System.Math.Sin(s));
            look.ResetKeepingLostLine();
            Assert.That(look.Count, Is.EqualTo(0));
        }

        [Test]
        public void TheMotorLearnsOnlyFromHeldFixes()
        {
            var gate = new CMotorLearnGate();
            Assert.That(gate.MayLearn(0, false, 0.01), Is.False);
            Assert.That(gate.MayLearn(0.1, true, 0.01), Is.True);
            Assert.That(gate.MayLearn(0.2, true, 0.5), Is.False);                         // being lost
            Assert.That(gate.MayLearn(0.3 + CMotorLearnGate.QuietS - 1, true, 0.01), Is.False);
            Assert.That(gate.MayLearn(0.3 + CMotorLearnGate.QuietS + 1, true, 0.01), Is.True);
        }

        [Test]
        public void ASensorZeroUndoWaitsForThePassChange()
        {
            // on the line (autosteer on, long after the turn): a zero's undo waits, any other undo is at once
            Assert.That(CTunerGate.UndoMayApply(true, true, false, 60), Is.False);
            Assert.That(CTunerGate.UndoMayApply(false, true, false, 60), Is.True);
            // in the U-turn it waits too; just after it, or with autosteer off, it goes
            Assert.That(CTunerGate.UndoMayApply(true, true, true, double.NaN), Is.False);
            Assert.That(CTunerGate.UndoMayApply(true, true, false, 1), Is.True);
            Assert.That(CTunerGate.UndoMayApply(true, false, false, 60), Is.True);
        }

        [Test]
        public void HeldUndo_OfTheSensorsScaleAndOthers_PutsBackJustThat_WhileItIsStillThere()
        {
            SteerBaseline V(int cpd, int ack, double lin, double gain)
            {
                var b = new SteerBaseline { Kp = 20, Cpd = cpd, Ackermann = ack, WasOffset = 50, RollZero = 1, AcquireFactor = 1, UTurnComp = 1 };
                b.Integral = b.KpFast = b.RollShift = 0;
                b.FusionWeight = 0.05;
                b.LinMiddle = lin;
                b.LinBig = 1;
                b.RollGain = gain;
                b.PitRate = 5;
                return b;
            }
            SteerBaseline Undo(HeldValue what, SteerBaseline before, SteerBaseline bad, SteerBaseline now)
            {
                var u = new CHeldZeroUndo();
                u.Hold("x", what, before, bad, "A", 2, 5, false);
                return u.Take("A", now);
            }
            SteerBaseline later = V(77, 80, 1, 1);
            later.Kp = 33;
            SteerBaseline back = Undo(HeldValue.WasScale, V(110, 100, 1, 1), V(77, 80, 1, 1), later);
            Assert.That(new[] { back.Cpd, back.Ackermann, back.Kp }, Is.EqualTo(new[] { 110, 100, 33 }));
            Assert.That(Undo(HeldValue.WasScale, V(110, 100, 1, 1), V(77, 80, 1, 1), V(90, 80, 1, 1)), Is.Null, "set by hand since");
            Assert.That(Undo(HeldValue.WasLinearity, V(110, 100, 1, 1), V(110, 100, 1.1, 1), V(110, 100, 1.1, 1)).LinMiddle, Is.EqualTo(1));
            Assert.That(Undo(HeldValue.RollCompensation, V(110, 100, 1, 1), V(110, 100, 1, 1.2), V(110, 100, 1, 1.2)).RollGain, Is.EqualTo(1));
        }

        [Test]
        public void TheMountingWarningComesForABigStepOrABigDriftSinceTheLastOne()
        {
            // 100 counts per degree
            Assert.That(CSteerAutoGuard.WasMountWarning(2.5, 250, 0, 100), Is.True);     // one big correction
            Assert.That(CSteerAutoGuard.WasMountWarning(0.5, 300, 250, 100), Is.False);  // a small step after a warning
            Assert.That(CSteerAutoGuard.WasMountWarning(0.5, 390, 250, 100), Is.False);  // 1.4 deg since the warning
            Assert.That(CSteerAutoGuard.WasMountWarning(0.5, 460, 250, 100), Is.True);   // 2.1 deg since the warning
        }
    }
}
