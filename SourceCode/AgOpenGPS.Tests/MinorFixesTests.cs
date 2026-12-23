using AgOpenGPS.Properties;
using NUnit.Framework;
using System;
using System.IO;

namespace AgOpenGPS.Tests
{
    // Small fixes after the clean-core round: the hand-set WAS zero, the profile switch, the Kalman resets, the
    // auto-tuner's take-over rule and pass-change window, and the rules the hybrid offset is saved by.
    public class MinorFixesTests
    {
        // ---- the program's source, for the call sites a form's wiring is made of (the forms cannot be built in a test) ----

        private static string Source(string relative)
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "GPS", "Forms", "FormGPS.cs"))) dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "the source folder was not found above the test assembly");
            return File.ReadAllText(Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar)));
        }

        // the next few lines from a marker (for a place that is not a method of its own)
        private static string After(string source, string marker, int lines)
        {
            int at = source.IndexOf(marker, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), marker + " not found");
            string[] all = source.Substring(at).Split('\n');
            return string.Join("\n", all, 0, Math.Min(lines, all.Length));
        }

        // the text of a method from its signature to its closing brace
        private static string Body(string source, string signature)
        {
            int at = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), signature + " not found");
            int open = source.IndexOf('{', at);
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}' && --depth == 0) return source.Substring(at, i - at + 1);
            }
            throw new AssertionException("no end of " + signature);
        }

        // ---- B: the WAS zero moved by hand ----

        [Test]
        public void AHandMovedZero_MovesTheBiasBackByTheSameAngleInAnyNumberOfSteps()
        {
            // a bar dragged through many small steps ends where one big step would
            double bias = 2;
            int zero = 100;
            for (int i = 0; i < 25; i++) { bias = CHybridBias.AfterZeroChange(bias, zero, zero + 2, 110); zero += 2; }
            Assert.That(bias, Is.EqualTo(CHybridBias.AfterZeroChange(2, 100, 150, 110)).Within(1e-9));
            Assert.That(bias, Is.EqualTo(2 - 50 / 110.0).Within(1e-9));
        }

        [Test]
        public void TheSteerFormShiftsTheBiasOnlyForAHandMovedBar()
        {
            string form = Source("GPS/Forms/Settings/FormSteer.cs");
            string handler = Body(form, "private void hsbarSteerAngleSensorZero_ValueChanged");
            Assert.That(handler, Does.Contain("HandWasZeroChanged"));
            Assert.That(handler, Does.Contain("wasZeroQuiet"));
            // values already written by the tuning (which shifted the bias in WriteSteerValues) are put on the bar quietly
            Assert.That(Body(form, "internal void ShowSteerValues"), Does.Contain("SetWasBarQuietly"));
            Assert.That(form, Does.Contain("SetWasOffset = wasOffset => SetWasBarQuietly"));
            string mpc = Source("GPS/Forms/FormGPS.SteerMpc.cs");
            Assert.That(Body(mpc, "public void HandWasZeroChanged"), Does.Contain("timerSim.Enabled"), "not shifted in the simulator");
        }

        // ---- C: the profile switch ----

        [Test]
        public void TheLearntBiasIsSavedIntoTheOldProfileBeforeTheSwitch()
        {
            string load = Body(Source("GPS/Forms/Profiles/FormLoadVehicleTool.cs"), "private void buttonLoad_Click");
            int bias = load.IndexOf("SaveHybridBiasForSwitch", StringComparison.Ordinal);
            int save = load.IndexOf("VehicleSettings.Default.Save()", StringComparison.Ordinal);
            int loadNew = load.IndexOf("VehicleSettings.Default.Load(_selectedVehicle)", StringComparison.Ordinal);
            Assert.That(bias, Is.GreaterThan(0));
            Assert.That(bias, Is.LessThan(save), "the bias goes in before the old profile is written");
            Assert.That(save, Is.LessThan(loadNew));
            // the profile-name check stays in the save
            Assert.That(Body(Source("GPS/Forms/FormGPS.SteerMpc.cs"), "private void SaveHybridBias()"), Does.Contain("CHybridBias.MaySave"));
        }

        // ---- D: Kalman ----

        [Test]
        public void TheDirectionResetByHand_OnlyResetsTheBlend()
        {
            string gui = Source("GPS/Forms/GUI.Designer.cs");
            Assert.That(gui, Does.Contain("ResetKalmanBlend()"));
            Assert.That(gui, Does.Not.Contain("RealignEstimatorHeading"), "the old heading must not overwrite the learnt IMU offset");
        }

        [Test]
        public void TheRealignUsesTheImuAsTheEstimatorStepDoes()
        {
            string est = Source("GPS/Forms/FormGPS.StateEstimator.cs");
            Assert.That(Body(est, "public void RealignEstimatorHeading"), Does.Contain("!ahrs.isDualAsIMU"));
            Assert.That(Body(est, "private void StepEstimator"), Does.Contain("!ahrs.isDualAsIMU"));
        }

        [Test]
        public void OpeningAField_ReseedsTheEstimator_AndClosingOnlyResetsTheBlend()
        {
            string form = Source("GPS/Forms/FormGPS.cs");
            Assert.That(Body(form, "public void JobNew()"), Does.Contain("ReseedStateEstimator()"));
            string close = Body(form, "public void JobClose()");
            Assert.That(close, Does.Contain("ResetKalmanBlend()"));
            Assert.That(close, Does.Not.Contain("estimator.Reset"), "what the estimator learnt about the vehicle stays");
            string est = Source("GPS/Forms/FormGPS.StateEstimator.cs");
            Assert.That(Body(est, "public void ReseedStateEstimator"), Does.Contain("estimator.ReseedPosition()"));
            Assert.That(Body(est, "public void ReseedStateEstimator"), Does.Contain("kalmanBlend.Reset()"));
            // and the estimator's own jump guard re-seeds instead of starting from nothing
            Assert.That(Body(Source("GPS/Classes/CStateEstimator.cs"), "public void Step(Inputs m)"), Does.Contain("ReseedPosition()"));
        }

        [Test]
        public void TheBlendStartsAgainFromZeroAfterAReset()
        {
            var b = new CKalmanBlend();
            double w = 0;
            for (double t = 0; t < 20; t += 0.1) w = b.Update(t, 0.01, 0.1, true);
            Assert.That(w, Is.GreaterThan(0.5));
            b.Reset();
            Assert.That(b.Weight, Is.EqualTo(0));
            Assert.That(b.Update(20.1, 0.01, 0.1, true), Is.EqualTo(0), "no step: it climbs from 0 at its own rate");
        }

        // ---- E: the auto-tuner ----

        // passes of 60 s, as in TunerGuardTests (shorter ones keep the distance figures short of a verdict)
        private static double Pass(CChangeVerifier v, double t, bool takeOver, double seconds = 60)
        {
            v.PassStart(t);
            for (double s = 0; s < seconds; s += 0.1)
            {
                v.Feed(t + s, 0.02 * Math.Sin(s), 8, false, true);
                if (takeOver && s >= seconds / 2 && s < seconds / 2 + 0.1) v.TakenOver(t + s);
            }
            return t + seconds + 10;
        }

        [Test]
        public void TheTakeOverRuleIsOneLookPerNewCount_AndEachLookGetsAFifthOfTheLimit()
        {
            // 3 of 4 taken over, none of 6 before: 0.7 % by chance - over 1 % / 5, not undone even at the first look
            var first = new CChangeVerifier();
            double t = 0;
            for (int i = 0; i < 6; i++) t = Pass(first, t, false);
            first.Begin(t, "Look-ahead");
            for (int i = 0; i < 4; i++) t = Pass(first, t, i != 1);
            Assert.That(first.Evaluate(t, out _, out _), Is.Not.EqualTo(ChangeVerdict.Worse));
            Assert.That(first.TakeOversRose, Is.False);

            // 4 of 5: 0.11 % - under 1 % / 5, undone at the first look
            var second = new CChangeVerifier();
            t = 0;
            for (int i = 0; i < 6; i++) t = Pass(second, t, false);
            second.Begin(t, "Look-ahead");
            for (int i = 0; i < 5; i++) t = Pass(second, t, i != 1);
            Assert.That(second.Evaluate(t, out _, out _), Is.EqualTo(ChangeVerdict.Worse));
            Assert.That(second.TakeOversRose, Is.True);
            Assert.That(second.Looks, Is.EqualTo(1));
        }

        [Test]
        public void EvaluatingAgainOnTheSameDataDoesNotCountAsAnotherLook()
        {
            double t;
            var again = new CChangeVerifier();
            t = 0;
            for (int i = 0; i < 6; i++) t = Pass(again, t, false);
            again.Begin(t, "Look-ahead");
            for (int i = 0; i < 2; i++) t = Pass(again, t, true);
            // the same data seen again and again (every few seconds in the program) is no look at all while it says nothing
            for (int k = 0; k < 20; k++) Assert.That(again.Evaluate(t, out _, out _), Is.EqualTo(ChangeVerdict.Pending));
            Assert.That(again.Looks, Is.EqualTo(0));
            t = Pass(again, t, true);
            Assert.That(again.Evaluate(t, out _, out _), Is.EqualTo(ChangeVerdict.Worse), "3 of 3 (0.195 %) is under 1 % / 5 at the first look");
        }

        // a trial looked at after each pass: T taken over, C clean (clean passes short, so the distance figures wait)
        private static ChangeVerdict LookAfterEachPass(CChangeVerifier v, string passes, out int worseAt)
        {
            double t = 0;
            for (int i = 0; i < 6; i++) t = Pass(v, t, false);
            v.Begin(t, "Look-ahead");
            worseAt = -1;
            ChangeVerdict last = ChangeVerdict.None;
            for (int i = 0; i < passes.Length; i++)
            {
                t = Pass(v, t, passes[i] == 'T', passes[i] == 'T' ? 60 : 30);
                last = v.Evaluate(t, out _, out _);
                if (last == ChangeVerdict.Worse) { worseAt = i; break; }
            }
            return last;
        }

        [Test]
        public void TheLimitIsSharedOverAtMostFiveLooks_TheFifthLookStillCounts()
        {
            Assert.That(CChangeVerifier.MaxLooks, Is.EqualTo(5));
            // looks: 2 of 3 (4.3 %), 2 of 4 (7.9 %), 3 of 5 (1.6 %), 4 of 6 (0.30 %), 5 of 7 (0.05 %): only the fifth is
            // under 1 % / 5
            var v = new CChangeVerifier();
            ChangeVerdict last = LookAfterEachPass(v, "TTCCTTT", out int worseAt);
            Assert.That(last, Is.EqualTo(ChangeVerdict.Worse));
            Assert.That(worseAt, Is.EqualTo(6));
            Assert.That(v.Looks, Is.EqualTo(5));
            Assert.That(v.TakeOversRose, Is.True);
        }

        [Test]
        public void AfterFiveLooksTheTakeOversNoLongerUndo()
        {
            // five looks used up on a calm trial (2 of 3 .. 2 of 7), then six take-overs in a row: 8 of 13 would be far
            // under 1 % / 5, but the limit is spent - the take-over rule looks at most five times
            var v = new CChangeVerifier();
            ChangeVerdict last = LookAfterEachPass(v, "TTCCCCCTTTTTT", out int worseAt);
            Assert.That(worseAt, Is.EqualTo(-1));
            Assert.That(last, Is.Not.EqualTo(ChangeVerdict.Worse));
            Assert.That(v.Looks, Is.EqualTo(5));
            Assert.That(v.TakeOversRose, Is.False);
        }

        // ---- every real line counted once in the take-over count ----

        // feeds a line held on autosteer from 'from' to 'to' (s)
        private static void HoldLine(CChangeVerifier v, double from, double to)
        {
            for (double s = from; s < to; s += 0.5) v.Feed(s, 0.02 * Math.Sin(s), 8, false, true);
        }

        [Test]
        public void ACleanLineAfterATakeOverAndAHandTurn_IsCountedOnce()
        {
            var v = new CChangeVerifier();
            v.PassStart(0);
            HoldLine(v, 0, 30);
            v.Reengaged(31, 0.1);          // taken over, autosteer back on the same line
            HoldLine(v, 31, 60);
            v.Reengaged(80, Math.PI);      // let go at the line end, turned by hand, back on the next line
            HoldLine(v, 80, 140);
            Assert.That(v.CountPasses(out int takenOver), Is.EqualTo(2));
            Assert.That(takenOver, Is.EqualTo(1));
        }

        [Test]
        public void AReturnLineThatIsTakenOverToo_IsCountedOnceAsTakenOver()
        {
            var v = new CChangeVerifier();
            v.PassStart(0);
            HoldLine(v, 0, 30);
            v.Reengaged(31, 0.1);
            v.Reengaged(80, Math.PI);      // the hand turn: a new line
            HoldLine(v, 80, 100);
            v.Reengaged(101, 0.2);         // taken over on the new line ...
            v.Reengaged(110, 0.1);         // ... and again on the same line: still one line
            HoldLine(v, 110, 140);
            Assert.That(v.CountPasses(out int takenOver), Is.EqualTo(2));
            Assert.That(takenOver, Is.EqualTo(2));
        }

        [Test]
        public void TheTakeOverShareIsUnbiased_WithAHandTurnAtEveryLineEnd()
        {
            // a farmer who turns by hand at every line end; the driver takes over on 30 % of the lines
            const double share = 0.3;
            int lines = 0, counted = 0, takenOver = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                var rnd = new Random(seed);
                var v = new CChangeVerifier();
                double t = 0;
                v.PassStart(t);
                for (int i = 0; i < 150; i++)
                {
                    HoldLine(v, t, t + 4);
                    if (rnd.NextDouble() < share) v.Reengaged(t + 4, 0.05);
                    HoldLine(v, t + 4, t + 10);
                    t += 10;
                    v.Reengaged(t, Math.PI);   // the next line
                }
                lines += 150;
                counted += v.CountPasses(out int to) - 1;   // the last one only just began
                takenOver += to;
            }
            Assert.That(counted, Is.EqualTo(lines), "every line once");
            Assert.That((double)takenOver / counted, Is.EqualTo(share).Within(0.03));
        }

        [Test]
        public void ATakeOverInAUTurn_MakesNoPhantomPass()
        {
            var v = new CChangeVerifier();
            v.PassStart(0);
            HoldLine(v, 0, 60);
            // the U-turn ends as autosteer comes back on: two pass starts in the same moment, one pass
            v.PassStart(70);
            v.Reengaged(70, double.NaN);
            HoldLine(v, 70, 130);
            Assert.That(v.CountPasses(out _), Is.EqualTo(2));
            // the U-turn finished by hand, autosteer back on 3 s later: still one pass
            v.PassStart(140);
            v.Reengaged(143, double.NaN);
            HoldLine(v, 143, 200);
            Assert.That(v.CountPasses(out _), Is.EqualTo(3));
            // a pass with driving in it is a pass, however short
            v.PassStart(210);
            HoldLine(v, 210, 213);
            v.PassStart(214);
            Assert.That(v.CountPasses(out int takenOver), Is.EqualTo(5));
            Assert.That(takenOver, Is.EqualTo(0));
        }

        [Test]
        public void TheProgramCountsEveryLineOnce()
        {
            string t = Body(Source("GPS/Forms/FormGPS.SteerAutoTune.cs"), "private void NoteTakeOver");
            Assert.That(t, Does.Contain("changeTrial.Reengaged("));
            Assert.That(t, Does.Not.Contain("countsAsPass"));
        }

        // ---- an undo: the look-ahead's lost-line data from the undone trial makes no raise that skips the checks ----

        // a run of 'metres' along the line while held, distance off it from offLine(along); a break after it
        private static double LookRun(CLookAheadTune look, double north, double metres, Func<double, double> offLine)
        {
            for (double s = 0; s <= metres; s += 0.1) look.AddSample(0, north + s, offLine(s), true);
            look.AddSample(0, north + metres, 0, false);
            return north + metres + 10;
        }

        private static double Lost(double s) => 0.5 * Math.Sin(s * Math.PI / 5);

        [Test]
        public void TheLostLineRunsOfAnUndoneTrialAloneMakeNoLostLineBypass()
        {
            var look = new CLookAheadTune();
            double n = LookRun(look, 0, 60, Lost);                                  // lost before the change (too little alone)
            n = LookRun(look, n, 50, s => 0.02 * Math.Sin(s));                       // held
            look.MarkTrialStart();                                                  // the change on trial
            n = LookRun(look, n, 150, Lost);                                        // the weave during the trial
            int all = look.Count;
            look.ResetKeepingLostLine();
            Assert.That(look.Count, Is.LessThan(all), "the held run goes");
            // the weave is still seen (a longer hold is suggested, through the simulation and the check) ...
            Assert.That(look.Recommend(3, 1, 7, out double hold), Is.EqualTo(TuneVerdict.Weaves));
            Assert.That(hold, Is.GreaterThan(3));
            // ... but the undone trial's runs do not make it a lost-line raise that skips both
            Assert.That(look.LosingLine, Is.False);

            // the line lost again after the undo: that is the tractor's own, the bypass is back
            LookRun(look, n, 60, Lost);
            look.Recommend(3, 1, 7, out _);
            Assert.That(look.LosingLine, Is.True);
        }

        [Test]
        public void AResetDuringTheTrialKeepsTheTrialMark()
        {
            var look = new CLookAheadTune();
            look.MarkTrialStart();
            look.Reset();                                                           // e.g. a WAS zero moved by hand
            LookRun(look, 0, 150, Lost);
            look.ResetKeepingLostLine();
            Assert.That(look.Recommend(3, 1, 7, out _), Is.EqualTo(TuneVerdict.Weaves));
            Assert.That(look.LosingLine, Is.False);
        }

        [Test]
        public void WithoutATrialTheLostLineRunsStillMakeTheBypass()
        {
            var look = new CLookAheadTune();
            LookRun(look, 0, 150, Lost);
            look.ResetKeepingLostLine();
            look.Recommend(3, 1, 7, out _);
            Assert.That(look.LosingLine, Is.True);
        }

        [Test]
        public void TheProgramMarksTheLookAheadWhenATrialBegins()
        {
            string apply = Source("GPS/Forms/FormGPS.SteerAutoApply.cs");
            Assert.That(After(apply, "changeTrial.Begin(secondsSinceStart, lastAllowedName);", 3), Does.Contain("lookAheadTune.MarkTrialStart()"));
        }

        // ---- a held sensor-zero undo ----

        private static SteerBaseline Values(int wasOffset, double rollZero, int kp = 50)
        {
            SteerBaseline b = SteerBaseline.Load("50;20;100;100;0;20;5;3;1;0;0;1;0;1");
            b.Kp = kp;
            b.WasOffset = wasOffset;
            b.RollZero = rollZero;
            return b;
        }

        [Test]
        public void AHeldZeroUndoPutsBackOnlyTheZero()
        {
            var u = new CHeldZeroUndo();
            u.Hold("Smart WAS", HeldValue.WasZero, Values(10, 0.5), Values(40, 0.5), "TractorA", 2, 3, false);
            Assert.That(u.Held, Is.True);
            // Kp changed since (another change, or by hand): only the zero goes back
            SteerBaseline undo = u.Take("TractorA", Values(40, 0.5, kp: 70));
            Assert.That(undo, Is.Not.Null);
            Assert.That(undo.WasOffset, Is.EqualTo(10));
            Assert.That(undo.Kp, Is.EqualTo(70));
            Assert.That(u.Held, Is.False);

            var roll = new CHeldZeroUndo();
            roll.Hold("Roll zero", HeldValue.RollZero, Values(10, 0.5), Values(10, 1.5), "TractorA", 2, 3, false);
            SteerBaseline r = roll.Take("TractorA", Values(10, 1.5));
            Assert.That(r.RollZero, Is.EqualTo(0.5));
            Assert.That(r.WasOffset, Is.EqualTo(10));
        }

        [Test]
        public void AHeldZeroUndoIsNeverWrittenIntoAnotherVehicle()
        {
            var u = new CHeldZeroUndo();
            u.Hold("Smart WAS", HeldValue.WasZero, Values(10, 0.5), Values(40, 0.5), "TractorA", 2, 3, false);
            Assert.That(u.Take("TractorB", Values(40, 0.5)), Is.Null);
            Assert.That(u.Held, Is.False, "dropped");
        }

        [Test]
        public void AHeldZeroUndoIsDroppedWhenTheZeroWasMovedSince()
        {
            var u = new CHeldZeroUndo();
            u.Hold("Smart WAS", HeldValue.WasZero, Values(10, 0.5), Values(40, 0.5), "TractorA", 2, 3, false);
            Assert.That(u.Take("TractorA", Values(25, 0.5)), Is.Null, "set by hand since: the hand's value stays");
        }

        [Test]
        public void TheProgramKeepsAHeldZeroUndoPastItsTrial_AndOnlyForItsVehicle()
        {
            string more = Source("GPS/Forms/FormGPS.SteerAutoMore.cs");
            string apply = Source("GPS/Forms/FormGPS.SteerAutoApply.cs");
            Assert.That(Body(more, "private void ApplyHeldUndoOnClose"), Does.Contain("SettleHeldZeroUndo(true)"));
            Assert.That(Body(more, "private bool ApplyHeldZeroUndo"), Does.Contain("heldZeroUndo.Take(RegistrySettings.vehicleProfileName"));
            // the trial's state cleared: the undo is carried out first (or waits for the pass change), never dropped
            Assert.That(Body(apply, "public void SetSteerAuto"), Does.Contain("SettleHeldZeroUndo(false)"));
            Assert.That(Body(apply, "public void TakeSteerBaselineNow"), Does.Contain("SettleHeldZeroUndo(false)"));
            Assert.That(Body(Source("GPS/Forms/FormGPS.SteerPasses.cs"), "public void StartAb"), Does.Contain("SettleHeldZeroUndo(false)"));
            Assert.That(Body(more, "private void NoteToolProfile"), Does.Contain("SettleHeldZeroUndo(true)"));
            // waiting with fully automatic off: carried out at the next pass change all the same
            Assert.That(After(Body(apply, "private void SteerAutoTick"), "if (!SteerAutoOn)", 4), Does.Contain("SettleHeldZeroUndo(false)"));
            // another vehicle loaded: gone, also without GPS (the switch itself settles it first)
            Assert.That(Body(apply, "private void NoteVehicleProfile"), Does.Contain("heldZeroUndo.Drop()"));
            Assert.That(Body(more, "public void BeforeProfileSwitch"), Does.Contain("SettleHeldZeroUndo(true)"));
        }

        [Test]
        public void TheProfileSwitchSettlesTheSteeringValuesBeforeTheOldProfileIsReplaced()
        {
            string load = Source("GPS/Forms/Profiles/FormLoadVehicleTool.cs");
            foreach (string button in new[] { "private void buttonLoad_Click", "private void buttonResetVehicle_Click", "private void buttonResetTool_Click" })
            {
                string body = Body(load, button);
                int hook = body.IndexOf("_formGPS.BeforeProfileSwitch()", StringComparison.Ordinal);
                int loadAt = body.IndexOf("Settings.Default.Load(", StringComparison.Ordinal);
                Assert.That(hook, Is.GreaterThan(0), button);
                Assert.That(hook, Is.LessThan(loadAt), button + ": before the new profile is loaded");
            }
        }

        // ---- per-implement values with a vehicle switch ----

        [Test]
        public void PerImplementValuesAreSavedUnderTheOldVehicleAndImplement_AndNotAgainAfterTheSwitch()
        {
            string more = Source("GPS/Forms/FormGPS.SteerAutoMore.cs");
            string sw = Body(more, "public void BeforeProfileSwitch");
            Assert.That(sw, Does.Contain("map[steerToolProfile] = CurrentSteerValues().Save()"));
            Assert.That(sw, Does.Contain("steerToolProfile = \"\""));
            // a vehicle loaded some other way: nothing saved under the old implement into the new vehicle (its values go
            // with the implement the new vehicle marked as theirs, or are taken as they are when it has no mark)
            Assert.That(Body(Source("GPS/Forms/FormGPS.SteerAutoApply.cs"), "private void NoteVehicleProfile"),
                Does.Contain("steerToolProfile = ToolTunes.OwnTool(ToolTunes.Read(Properties.VehicleSettings.Default.setSteerAuto_ToolTunes))"));
            // the sensor zeros belong to the vehicle: not put back with an implement's values
            string tool = Body(more, "private void NoteToolProfile");
            // (what it takes: AnotherImplement_BringsItsOwnTuning_ButTheTractorsSensorsStay)
            Assert.That(tool, Does.Match(@"values\.TakeTractorsOwn\(CurrentSteerValues\(\)\);\s+WriteSteerValues\(values\)"));
        }

        // ---- geometry calibration on good data only ----

        [Test]
        public void TheGeometryCalibrationLearnsOnlyOnGoodData()
        {
            string cal = Body(Source("GPS/Forms/FormGPS.SteerGeometryCal.cs"), "private void FeedSteerGeometryCalNow");
            Assert.That(cal, Does.Contain("bool goodFix = (FixDataGood && !rtkBridge.Active) || timerSim.Enabled;"));
        }

        [Test]
        public void ReseedingTheEstimatorKeepsWhatItLearntAboutTheVehicle()
        {
            const double L = 3.0, v = 2.5, dt = 0.1;
            var f = new CStateEstimator();
            var rnd = new Random(5);
            double Gauss() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            double t = 0, e = 0, n = 0, h = 0.3;
            void Drive(double seconds, double eShift)
            {
                for (double end = t + seconds; t < end; t += dt)
                {
                    double trueSteer = 4 * Math.Sin(0.15 * t) + 2 * Math.Sin(0.4 * t);
                    double hr = h;
                    h += v * Math.Tan(trueSteer * Math.PI / 180) / L * dt;
                    e += v * Math.Sin(hr) * dt;
                    n += v * Math.Cos(hr) * dt;
                    f.Step(new CStateEstimator.Inputs
                    {
                        T = t,
                        East = e + eShift + Gauss() * 0.01,
                        North = n + Gauss() * 0.01,
                        PositionSigmaM = 0.02,
                        SpeedMs = v + Gauss() * 0.05,
                        CourseRad = h + Gauss() * 0.01,
                        ImuHeadingRad = double.NaN,
                        DualHeadingRad = double.NaN,
                        SteerRad = (trueSteer - 1.5) * Math.PI / 180,
                        WheelbaseM = L
                    });
                }
            }
            Drive(240, 0);
            Assert.That(f.Ready, Is.True);
            double offset = f.SteerOffsetDeg, sigma = f.Sigma(CStateEstimator.SteerOff);
            Assert.That(offset, Is.EqualTo(1.5).Within(0.3));

            f.ReseedPosition();   // a new field: position and heading start again
            Assert.That(f.Started, Is.False);
            Drive(1, 0);
            Assert.That(f.Started, Is.True);
            Assert.That(f.SteerOffsetDeg, Is.EqualTo(offset).Within(0.1), "the steer offset stays");
            Assert.That(f.Sigma(CStateEstimator.SteerOff), Is.EqualTo(sigma).Within(sigma * 0.2));

            // a jump of a kilometre (a new origin): re-seeded by the estimator itself, the offset still there
            Drive(1, 1000);
            Drive(1, 1000);
            Assert.That(f.SteerOffsetDeg, Is.EqualTo(offset).Within(0.3));
        }

        [Test]
        public void AnUndoKeepsTheMotorLearnGatesWait()
        {
            var gate = new CMotorLearnGate();
            gate.MayLearn(100, true, 0.5);                           // the line is being lost
            Assert.That(gate.MayLearn(110, true, 0.0), Is.False, "20 s of quiet are asked");
            Assert.That(gate.MayLearn(125, true, 0.0), Is.True);
            string undo = Body(Source("GPS/Forms/FormGPS.SteerAutoMore.cs"), "private bool FinishTrial");
            Assert.That(undo, Does.Contain("keepLearnGate: true"));
            string reset = Body(Source("GPS/Forms/FormGPS.SteerAutoApply.cs"), "private void ResetAllTuners");
            Assert.That(reset, Does.Contain("if (!keepLearnGate) motorLearnGate.Reset()"));
        }

        [Test]
        public void ACooldownThatEndsInsideThePassChangeWindowDoesNotUseItUp()
        {
            Assert.That(CTunerGate.CooldownEndsInWindow(1.0, 0.5), Is.True, "ends 1 s from now, the window is open 2.5 s more");
            Assert.That(CTunerGate.CooldownEndsInWindow(2.6, 0.5), Is.False, "ends after the window");
            Assert.That(CTunerGate.CooldownEndsInWindow(0, CTunerGate.AfterTurnS + 0.1), Is.False, "no window open");
            Assert.That(CTunerGate.CooldownEndsInWindow(0, -1), Is.False);
            Assert.That(CTunerGate.CooldownEndsInWindow(0, double.NaN), Is.False, "no U-turn yet");
            Assert.That(CTunerGate.MayApply(true, false, 2), Is.True);
        }

        // ---- F1: the smoother resets ----

        [Test]
        public void TheSmootherForgetsItsOffsetOnReset()
        {
            var s = new CFixStepSmoother();
            s.Step(0, 4, true, 0, 0, 2, 0, out _, out _);
            s.Step(1, 1, false, 0.5, 0, 2, 0, out _, out _);   // a fix quality change with a step: an offset is kept
            s.Reset();
            Assert.That(s.OffsetM, Is.EqualTo(0));
            Assert.That(double.IsNaN(s.LastQualityChangeT), Is.True);
        }

        [Test]
        public void TheSmootherResetsOnGpsReInitAndOnFieldOpenAndClose()
        {
            string form = Source("GPS/Forms/FormGPS.cs");
            Assert.That(Body(form, "public void JobNew()"), Does.Contain("ResetFixSmoothingForField()"));
            Assert.That(Body(form, "public void JobClose()"), Does.Contain("ResetFixSmoothingForField()"));
            // the GPS position initialised again (the simulator switched on or off)
            string udp = Source("GPS/Forms/UDPComm.Designer.cs");
            Assert.That(Body(udp, "private void DisableSim()"), Does.Contain("ResetFixSmoothing()"));
            string controls = Source("GPS/Forms/Controls.Designer.cs");
            Assert.That(After(controls, "isGPSPositionInitialized = false;", 4), Does.Contain("ResetFixSmoothing()"));
            string fs = Body(Source("GPS/Forms/FormGPS.FixSmoothing.cs"), "public void ResetFixSmoothing()");
            Assert.That(fs, Does.Contain("fixSmoother.Reset()"));
        }

        // ---- F2: the rules the hybrid offset is saved by ----

        [Test]
        public void TheBiasIsSavedAtMostOnceAMinute()
        {
            double last = -1e9;
            int saves = 0;
            for (double t = 0; t < 600; t += 0.1)
                CHybridBias.SaveEvery(ref last, t, 60, () => saves++, null);
            Assert.That(saves, Is.EqualTo(10).Within(1), "10 minutes: about 10 saves");
            double l2 = 0;
            Assert.That(CHybridBias.SaveEvery(ref l2, 59.9, 60, () => { }, null), Is.False);
            Assert.That(CHybridBias.SaveEvery(ref l2, 60, 60, () => { }, null), Is.True);
        }

        [Test]
        public void TheBiasIsSavedOnlyForAChangeOfAtLeastFiveHundredthsOfADegree()
        {
            Assert.That(CHybridBias.MaySave(false, true, "T", "T", 1.00, 1.049), Is.False);
            Assert.That(CHybridBias.MaySave(false, true, "T", "T", 1.00, 1.051), Is.True);
            Assert.That(CHybridBias.MaySave(false, true, "T", "T", 1.00, 0.951), Is.False);
            Assert.That(CHybridBias.MaySave(false, true, "T", "T", 1.00, 0.94), Is.True);
        }

        [Test]
        public void TheBiasIsNeverSavedInTheSimulatorAndOnlyIntoItsOwnProfile()
        {
            Assert.That(CHybridBias.MaySave(true, true, "T", "T", 0, 8), Is.False);
            Assert.That(CHybridBias.MaySave(false, true, "T", "Other", 0, 8), Is.False);
            Assert.That(CHybridBias.MaySave(false, true, null, "T", 0, 8), Is.False, "learnt on no known profile");
            Assert.That(CHybridBias.MaySave(false, true, "", "", 0, 8), Is.True, "both unnamed: the same (default) profile");
            Assert.That(CHybridBias.MaySave(false, true, "", null, 0, 8), Is.True);
        }

        // ---- F3: the simplify flag in the XML file ----

        [Test]
        public void TheSimplifiedFlagSurvivesAnXmlSaveAndLoad()
        {
            string dir = Path.Combine(Path.GetTempPath(), "agog-flag-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "env.xml");
                var saved = new Settings { setSmart_SimplifiedV1 = true };
                AgLibrary.Settings.XmlSettingsHandler.SaveXMLFile(path, saved);
                var loaded = new Settings { setSmart_SimplifiedV1 = false };
                Assert.That(AgLibrary.Settings.XmlSettingsHandler.LoadXMLFile(path, loaded), Is.EqualTo(AgLibrary.Settings.LoadResult.Ok));
                Assert.That(loaded.setSmart_SimplifiedV1, Is.True);

                // and false stays false (an old file's advanced features are switched off once, then the flag keeps)
                var off = new Settings { setSmart_SimplifiedV1 = false };
                AgLibrary.Settings.XmlSettingsHandler.SaveXMLFile(path, off);
                var back = new Settings { setSmart_SimplifiedV1 = true };
                AgLibrary.Settings.XmlSettingsHandler.LoadXMLFile(path, back);
                Assert.That(back.setSmart_SimplifiedV1, Is.False);
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
