using NUnit.Framework;
using System;
using System.IO;

namespace AgOpenGPS.Tests
{
    // Firmware review, steering interface (S6-S8): a WAS zero step as the firmware applies it (Ackermann on the left
    // side, the Fendt CANBUS offset 10 times finer, told in PGN 250 byte 6), and the motor tuner keeping
    // minimum PWM x 1.2 within high PWM (the firmware's low PWM is minimum PWM x 1.2).
    public class SteerInterfaceFixesTests
    {
        private static string Source(string relative)
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "GPS", "Forms", "FormGPS.cs"))) dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "the source folder was not found above the test assembly");
            return File.ReadAllText(Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar)));
        }

        // ---- S7: Ackermann after the offset ----

        [Test]
        public void ZeroStep_RightSideAndNoAckermann_IsOffsetPerCpd()
        {
            Assert.That(CWasZeroMath.ReadingAfter(1.0, 0, 50, 100, 100, 1), Is.EqualTo(1.5).Within(1e-9));
            Assert.That(CWasZeroMath.ReadingAfter(-1.0, 0, 50, 100, 100, 1), Is.EqualTo(-0.5).Within(1e-9));
            Assert.That(CWasZeroMath.CountsToMove(-1.5, 0, 100, 100, 1), Is.EqualTo(150));
        }

        [Test]
        public void ZeroStep_LeftSideWithAckermann_ReachesStraightAhead()
        {
            // the finding: Ackermann 80, straight ahead reads -1.5; offset/cpd counts (150) left it at -0.3
            Assert.That(CWasZeroMath.ReadingAfter(-1.5, 0, 150, 100, 80, 1), Is.EqualTo(-0.3).Within(1e-9));
            int counts = CWasZeroMath.CountsToMove(-1.5, 0, 100, 80, 1);
            Assert.That(counts, Is.EqualTo(188));   // 1.5 / 0.8 = 1.875 degrees before Ackermann
            Assert.That(CWasZeroMath.ReadingAfter(-1.5, 0, counts, 100, 80, 1), Is.EqualTo(0).Within(0.01));
        }

        [Test]
        public void ZeroStep_CrossingZero_IsAckermannOnlyOnTheLeftPart()
        {
            // -0.5 with Ackermann 50 is -1 before it; +2 degrees of counts end at +1 (no Ackermann on the right)
            Assert.That(CWasZeroMath.ReadingAfter(-0.5, 0, 200, 100, 50, 1), Is.EqualTo(1).Within(1e-9));
            Assert.That(CWasZeroMath.ReadingAfter(1, 0, -200, 100, 50, 1), Is.EqualTo(-0.5).Within(1e-9));
        }

        [Test]
        public void HybridOffset_MovesAsTheReadingDoes()
        {
            // straight ahead read -1.5 (offset +1.5); the zero step brings it to about 0: the offset goes to about 0
            Assert.That(CHybridBias.AfterZeroChange(1.5, 0, 188, 100, 80, 1), Is.EqualTo(0).Within(0.01));
            // without Ackermann and scale: the same as before
            Assert.That(CHybridBias.AfterZeroChange(5, 1000, 1300, 100, 100, 1),
                Is.EqualTo(CHybridBias.AfterZeroChange(5, 1000, 1300, 100)).Within(1e-9));
            Assert.That(CHybridBias.AfterZeroChange(-9, 0, 500, 100, 100, 1), Is.EqualTo(-10));   // clamped
        }

        // ---- S6: Fendt CANBUS offset x10 ----

        [Test]
        public void Fendt_ScaleTenFromPgn250()
        {
            Assert.That(CWasZeroMath.ScaleFromPgn250(0), Is.EqualTo(1));   // every other board: byte 6 is 0
            Assert.That(CWasZeroMath.ScaleFromPgn250(1), Is.EqualTo(1));
            Assert.That(CWasZeroMath.ScaleFromPgn250(10), Is.EqualTo(10));
            Assert.That(CWasZeroMath.ScaleFromPgn250(255), Is.EqualTo(100));
        }

        [Test]
        public void Fendt_ZeroStepAndHybridOffsetUseTheScale()
        {
            // a 1 degree step (before the Fendt map, 1.1 degrees read near 0) on a Fendt (CPD 80) is 800 counts; the
            // hybrid offset moves by what is read, not 10 times that
            Assert.That(CWasZeroMath.CountsToMove(-1.1, 0, 80, 100, 10), Is.EqualTo(800));
            Assert.That(CWasZeroMath.ReadingAfter(-1.1, 0, 800, 80, 100, 10), Is.EqualTo(0).Within(1e-9));
            Assert.That(CHybridBias.AfterZeroChange(1.1, 0, 800, 80, 100, 10), Is.EqualTo(0).Within(1e-9));
            Assert.That(CWasZeroMath.CountsPerDegree(80, 10), Is.EqualTo(800));
            Assert.That(CWasZeroMath.CountsPerDegree(80, 0), Is.EqualTo(80));
        }

        // ---- recheck A2: the Fendt WAS map (CANBUS outputWASFendt, slope 1.1 near 0, 1.22 further out) ----

        [Test]
        public void Fendt_ZeroStepFollowsTheFirmwareMap()
        {
            // 1 degree read is 1 / 1.1 degree of curve: 727 counts, not 800 (that overshot by 10 %)
            Assert.That(CWasZeroMath.CountsToMove(1, 0, 80, 100, 10), Is.EqualTo(-727));
            Assert.That(CWasZeroMath.ReadingAfter(1, 0, -727, 80, 100, 10), Is.EqualTo(0).Within(0.01));
            // further out the map's own points: 17.1 read is 15 degrees of curve
            Assert.That(CWasZeroMath.CountsToMove(17.1, 0, 80, 100, 10), Is.EqualTo(-12000));
            Assert.That(CWasZeroMath.ReadingAfter(0, 0, 800, 80, 100, 10), Is.EqualTo(1.1).Within(1e-9));
            Assert.That(CWasZeroMath.ReadingAfter(5.5, 0, 4000, 80, 100, 10), Is.EqualTo(11).Within(1e-9));
            // left side: the map after Ackermann (as the firmware): -5.5 read, Ackermann 80 -> -5 / 0.8 = -6.25 curve
            Assert.That(CWasZeroMath.CountsToMove(-5.5, 0, 80, 80, 10), Is.EqualTo(5000));
            // the map clamps at its ends, as multiMap does
            Assert.That(CWasZeroMath.ReadingAfter(60, 0, 800, 80, 100, 10), Is.EqualTo(60).Within(1e-9));
            // every other board: the map is 1:1, nothing changes
            Assert.That(CWasZeroMath.CountsToMove(1, 0, 80, 100, 1), Is.EqualTo(-80));
            Assert.That(CWasZeroMath.ReadingAfter(17.1, 0, 80, 80, 100, 1), Is.EqualTo(18.1).Within(1e-9));
        }

        // ---- recheck A1: Smart WAS and Invert WAS ----

        [Test]
        public void SmartWas_StepDirectionIsTheSameWithInvertWas()
        {
            // the firmware inverts before the angle leaves it and adds the offset +step/cpd in both mountings, so the
            // samples (the setpoint) need no flip: straight ahead read +1 needs -100 counts (cpd 100), inverted or not
            var was = new CSmartWAS(null);
            was.Start();
            for (int i = 0; i < 250; i++) was.Record(1.0);
            Assert.That(was.RecommendedOffset, Is.EqualTo(-1.0).Within(1e-9));
            Assert.That(CWasZeroMath.CountsToMove(-was.RecommendedOffset, 0, 100, 100, 1), Is.EqualTo(-100));

            string src = Source("GPS/Classes/CSmartWAS.cs");
            Assert.That(src, Does.Not.Contain("setArdSteer_setting0"), "the sample is flipped for Invert WAS again");
            Assert.That(src, Does.Contain("Record(steerAngleDegrees);"));
        }

        // ---- the slip of worked ground is no wrong sensor scale, whoever applies it ----

        [Test]
        public void Geometry_TheWindowOffersWhatTheAutomaticWouldDo()
        {
            foreach (string file in new[] { "GPS/Forms/FormGPS.SteerAutoApply.cs", "GPS/Forms/Settings/FormSmartFeatures.cs" })
            {
                string src = Source(file);
                Assert.That(src, Does.Match(@"RecommendedCpd\([^)]*LostTurningMadeUpFor\)"), file);
                Assert.That(src, Does.Match(@"RecommendedAckermann\([^)]*LostTurningMadeUpFor\)"), file);
                Assert.That(src, Does.Not.Match(@"Recommended(Cpd|Ackermann)\((?![^)]*LostTurningMadeUpFor)"), file);
            }
            Assert.That(Source("GPS/Forms/FormGPS.SteerExtras.cs"), Does.Contain("if (LostTurningMadeUpFor)"), "the linearity");
        }

        // ---- recheck A3: the WAS offset stays inside the settings range (-5000..5000) ----

        [Test]
        public void WasOffset_AutoStepBeyondTheRangeIsRefused()
        {
            var b = new SteerBaseline { WasOffset = 4500 };
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, 5000, 800), Is.True);
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, 5001, 800), Is.False);    // within 10 degrees, beyond the range
            Assert.That(CSteerAutoGuard.WasOffsetOk(new SteerBaseline { WasOffset = -4900 }, -5200, 800), Is.False);
        }

        [Test]
        public void WasOffset_ASensorMountedFarOffCentreCanBeZeroed()
        {
            // field, 2026-12-21: zero at 3963, the tuner wanted 4316-4368 and the old 4000 limit held it back
            var b = new SteerBaseline { WasOffset = 3754 };
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, 4368, 110), Is.True);
        }

        [Test]
        public void WasOffset_TheScrollbarsHaveTheTunersRange()
        {
            // a scrollbar narrower than the tuner would clamp the tuned zero when the window opens
            foreach (string form in new[] { "FormSteer", "FormSteerWiz" })
            {
                string src = Source("GPS/Forms/Settings/" + form + ".Designer.cs");
                Assert.That(src, Does.Contain("hsbarWasOffset.Maximum = " + CSteerAutoGuard.MaxWasOffsetCounts + ";"), form);
                Assert.That(src, Does.Contain("hsbarWasOffset.Minimum = -" + CSteerAutoGuard.MaxWasOffsetCounts + ";"), form);
            }
        }

        [Test]
        public void WasOffset_SmartZeroButtonClampsAndRefuses()
        {
            string steer = Source("GPS/Forms/Settings/FormSteer.cs");
            Assert.That(steer, Does.Not.Contain("hsbarWasOffset.Value += offsetCounts;"), "the button can leave the scrollbar range (throws)");
            Assert.That(steer, Does.Contain("Clamp(hsbarWasOffset, newOffset) != newOffset"));
            Assert.That(steer, Does.Contain("hsbarWasOffset.Value = newOffset;"));
        }

        [Test]
        public void ZeroStepWiring_UsesTheFirmwareFormulaEverywhere()
        {
            string udp = Source("GPS/Forms/UDPComm.Designer.cs");
            Assert.That(udp, Does.Contain("mc.SetWasOffsetScale(data[6], secondsSinceStart)"));
            string apply = Source("GPS/Forms/FormGPS.SteerAutoApply.cs");
            Assert.That(apply, Does.Contain("CWasZeroMath.CountsToMove(-offsetDeg, 0, now.Cpd, now.Ackermann, WasOffsetScale)"));
            Assert.That(apply, Does.Not.Contain("offsetDeg * now.Cpd"));
            Assert.That(apply, Does.Contain("CSteerAutoGuard.WasOffsetOk(b, now.WasOffset + counts, CWasZeroMath.CountsPerDegree(now.Cpd, WasOffsetScale))"));
            string mpc = Source("GPS/Forms/FormGPS.SteerMpc.cs");
            Assert.That(mpc, Does.Contain("CHybridBias.AfterZeroChange(mpcBiasDeg, before.WasOffset, after.WasOffset, after.Cpd, after.Ackermann, WasOffsetScale)"));
            string more = Source("GPS/Forms/FormGPS.SteerAutoMore.cs");
            Assert.That(more, Does.Contain("undo.Cpd, undo.Ackermann, WasOffsetScale)"));
            string steer = Source("GPS/Forms/Settings/FormSteer.cs");
            Assert.That(steer, Does.Contain("CWasZeroMath.CountsToMove(-recommendedOffset, 0,"));
        }

        // ---- S8: minimum PWM x 1.2 within high PWM ----

        [Test]
        public void MinPwmCap_IsTheLargestWithLowPwmWithinHigh()
        {
            Assert.That(CSteerAutoGuard.MinPwmCap(60), Is.EqualTo(50));   // 50 x 1.2 = 60
            Assert.That(CSteerAutoGuard.MinPwmCap(59), Is.EqualTo(49));
            Assert.That(CSteerAutoGuard.MinPwmCap(36), Is.EqualTo(30));
            Assert.That(CSteerAutoGuard.MinPwmCap(0), Is.EqualTo(0));
        }

        private static double Wanted(double t) => ((int)(t / 5)) % 2 == 0 ? 3 : -3;

        private static CMotorTune StopsShort()
        {
            var tune = new CMotorTune();
            for (double t = 0; t < 60; t += 0.1) tune.AddSample(t, Wanted(t), Wanted(t - 0.2) * (2.0 / 3), 6, true);
            return tune;
        }

        [Test]
        public void MotorTuner_RaisesMinPwmOnlyUpToHighPwmOver1_2()
        {
            // high PWM 36: the minimum may go to 30 at most (the firmware drives 1.2 x minimum for small errors)
            Assert.That(StopsShort().Recommend(15, 25, out _, out int pwm, 36), Is.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(30));
            Assert.That(StopsShort().Recommend(15, 28, out _, out pwm, 36), Is.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(30));   // +5 would be 33: held at 30
            TuneVerdict v = StopsShort().Recommend(15, 30, out _, out pwm, 36);
            Assert.That(v, Is.Not.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(30));
            // without a high PWM given: as before
            Assert.That(StopsShort().Recommend(15, 25, out _, out pwm), Is.EqualTo(TuneVerdict.DeadBand));
            Assert.That(pwm, Is.EqualTo(30));
        }

        [Test]
        public void MotorTunerWiring_PassesTheHighPwm()
        {
            string apply = Source("GPS/Forms/FormGPS.SteerAutoApply.cs");
            Assert.That(apply, Does.Contain("motorTune.Recommend(now.Kp, now.MinPwm, out int kp, out int pwm, Properties.VehicleSettings.Default.setAS_highSteerPWM)"));
            string smart = Source("GPS/Forms/Settings/FormSmartFeatures.cs");
            Assert.That(smart, Does.Contain("mf.motorTune.Recommend(kp, pwm, out newKp, out newMinPwm, Properties.VehicleSettings.Default.setAS_highSteerPWM)"));
        }
    }
}
