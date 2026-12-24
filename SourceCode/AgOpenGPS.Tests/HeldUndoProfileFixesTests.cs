using AgLibrary.Settings;
using AgOpenGPS.Properties;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;

namespace AgOpenGPS.Tests
{
    // Review round 2 re-check (M1-M5): a held sensor-zero undo waits for the Steer Wizard and the simulator and is not
    // taken into a new baseline, renaming the active vehicle keeps its steering values, the look-ahead's undone-trial
    // mark survives a second undo, and an environment file with one bad field is still simplified once.
    public class HeldUndoProfileFixesTests
    {
        private static string Source(string relative)
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "GPS", "Forms", "FormGPS.cs"))) dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "the source folder was not found above the test assembly");
            return File.ReadAllText(Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar)));
        }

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
            Assert.Fail("no closing brace for " + signature);
            return "";
        }

        private static SteerBaseline Values(int wasOffset, double rollZero, int kp = 50)
        {
            SteerBaseline b = SteerBaseline.Load("50;20;100;100;0;20;5;3;1;0;0;1;0;1");
            b.Kp = kp;
            b.WasOffset = wasOffset;
            b.RollZero = rollZero;
            return b;
        }

        // ---- M1: a held zero undo waits while the Steer Wizard is open or the simulator runs ----

        [Test]
        public void AHeldZeroUndoWaitsForTheWizardAndTheSimulator()
        {
            string more = Source("GPS/Forms/FormGPS.SteerAutoMore.cs");
            string settle = Body(more, "private void SettleHeldZeroUndo");
            Assert.That(settle, Does.Contain("SteerWizardOpen"));
            Assert.That(settle, Does.Contain("timerSim.Enabled"));
            // forced in the simulator (close, profile switch): the kept offset of the real tractor moves with its zero
            string apply = Body(more, "private bool ApplyHeldZeroUndo");
            Assert.That(apply, Does.Contain("CHybridBias.AfterZeroChange("));
            Assert.That(apply, Does.Contain("setAS_HybridBiasDeg"));
        }

        // ---- M2: a baseline taken while a zero undo is held has the old (good) zero ----

        [Test]
        public void ABaselineWhileAnUndoIsHeldHasTheOldZero()
        {
            var u = new CHeldZeroUndo();
            u.Hold("Smart WAS", HeldValue.WasZero, Values(10, 0.5), Values(40, 0.5), "TractorA", 2, 3, false);
            SteerBaseline b = u.WithOldZero("TractorA", Values(40, 0.5, kp: 70));
            Assert.That(b.WasOffset, Is.EqualTo(10));
            Assert.That(b.Kp, Is.EqualTo(70));
            Assert.That(u.Held, Is.True, "still waits for the pass change");

            // not applying (other vehicle, zero moved since, nothing held): the values now, unchanged
            Assert.That(u.WithOldZero("TractorB", Values(40, 0.5)).WasOffset, Is.EqualTo(40));
            Assert.That(u.WithOldZero("TractorA", Values(25, 0.5)).WasOffset, Is.EqualTo(25));
            Assert.That(new CHeldZeroUndo().WithOldZero("TractorA", Values(40, 0.5)).WasOffset, Is.EqualTo(40));

            var roll = new CHeldZeroUndo();
            roll.Hold("Roll zero", HeldValue.RollZero, Values(10, 0.5), Values(10, 1.5), "TractorA", 2, 3, false);
            Assert.That(roll.WithOldZero("TractorA", Values(10, 1.5)).RollZero, Is.EqualTo(0.5));
        }

        [Test]
        public void TheProgramTakesTheBaselineWithTheHeldUndosOldZero()
        {
            string apply = Source("GPS/Forms/FormGPS.SteerAutoApply.cs");
            foreach (string m in new[] { "public void SetSteerAuto", "public void TakeSteerBaselineNow" })
            {
                string body = Body(apply, m);
                Assert.That(body, Does.Contain("heldZeroUndo.WithOldZero("), m);
                Assert.That(body, Does.Not.Contain("SaveSteerBaseline(CurrentSteerValues())"), m);
            }
        }

        // ---- M3: renaming the active vehicle keeps its values; old profiles are not restored from a stale snapshot ----

        [Test]
        public void AnotherImplement_BringsItsOwnTuning_ButTheTractorsSensorsStay()
        {
            // kept with the drill before the steer angle sensor was calibrated again
            SteerBaseline drill = SteerBaseline.Load("40;20;110;86;3963;50;3;3.5;1.5;0.1;1.08;0.9;0;1;0.06;1.05;1.1;30;0.1;1.2;5");
            SteerBaseline now = SteerBaseline.Load("12;15;95;100;12;40;2;3;1.2;0.3;0.88;0.8;0.1;1.1;0.08;1;1;0;0.2;1.0;4");
            drill.TakeTractorsOwn(now);
            Assert.That(drill.Save(), Is.EqualTo("40;20;95;100;12;50;3;3.5;1.5;0.1;0.88;0.9;0;1;0.08;1;1;30;0.2;1;4"));

            // kept by an older version, without the later values: it does not write any of those
            SteerBaseline old = SteerBaseline.Load("40;20;110;86;3963;50;3;3.5;1.5;0.1");
            old.TakeTractorsOwn(now);
            Assert.That(old.Cpd, Is.EqualTo(95));
            Assert.That(old.HasExtras || old.HasExtras2, Is.False);
            Assert.That(new[] { old.RollShift, old.RollGain }, Is.EqualTo(new[] { now.RollShift, now.RollGain }), "written, they are the tractor's own again");
        }

        [Test]
        public void TheToolTunesKnowWhichImplementTheProfilesOwnValuesAreFor()
        {
            var map = new Dictionary<string, string> { ["Plough"] = "a", ["Drill"] = "b" };
            Assert.That(ToolTunes.OwnTool(map), Is.Null, "saved by older code: not known");
            ToolTunes.SetOwnTool(map, "Drill");
            Dictionary<string, string> back = ToolTunes.Read(ToolTunes.Write(map));
            Assert.That(ToolTunes.OwnTool(back), Is.EqualTo("Drill"));
            Assert.That(ToolTunes.Count(back), Is.EqualTo(2), "the mark is not an implement");
            Assert.That(back.ContainsKey("Drill") && back.ContainsKey("Plough"));
            ToolTunes.SetOwnTool(back, "");
            Assert.That(ToolTunes.OwnTool(back), Is.Null);
        }

        [Test]
        public void TheProgramAdoptsTheValuesOfAVehicleWhoseImplementIsNotKnown()
        {
            string apply = Source("GPS/Forms/FormGPS.SteerAutoApply.cs");
            string more = Source("GPS/Forms/FormGPS.SteerAutoMore.cs");
            Assert.That(Body(apply, "private void NoteVehicleProfile"), Does.Contain("ToolTunes.OwnTool("));
            Assert.That(Body(apply, "private void NoteVehicleProfile"), Does.Not.Contain("steerToolProfile = \"\""));
            Assert.That(Body(more, "private void NoteToolProfile"), Does.Contain("ToolTunes.SetOwnTool("));
            Assert.That(Body(more, "public void BeforeProfileSwitch"), Does.Contain("ToolTunes.SetOwnTool("));
            Assert.That(more, Does.Contain("ToolTunes.Count("));
        }

        [Test]
        public void RenamingTheActiveVehicleSettlesItsValuesFirst()
        {
            string rename = Body(Source("GPS/Forms/Profiles/FormLoadVehicleTool.cs"), "private void buttonRenameVehicle_Click");
            int hook = rename.IndexOf("_formGPS.BeforeProfileSwitch()", StringComparison.Ordinal);
            int bias = rename.IndexOf("_formGPS.SaveHybridBiasForSwitch()", StringComparison.Ordinal);
            int move = rename.IndexOf("File.Move(", StringComparison.Ordinal);
            Assert.That(hook, Is.GreaterThan(0));
            Assert.That(bias, Is.GreaterThan(0));
            Assert.That(hook, Is.LessThan(move));
            Assert.That(bias, Is.LessThan(move));
        }

        [Test]
        public void RenamingTheActiveVehicleWaitsForTheFieldAndClosesTheSteerForms()
        {
            string rename = Body(Source("GPS/Forms/Profiles/FormLoadVehicleTool.cs"), "private void buttonRenameVehicle_Click");
            int job = rename.IndexOf("_formGPS.isJobStarted", StringComparison.Ordinal);
            int close = rename.IndexOf("CloseSteerForms()", StringComparison.Ordinal);
            int hook = rename.IndexOf("_formGPS.BeforeProfileSwitch()", StringComparison.Ordinal);
            Assert.That(job, Is.GreaterThan(0));
            Assert.That(rename, Does.Contain("gStr.gsCloseFieldFirst"));
            Assert.That(job, Is.LessThan(hook));
            Assert.That(close, Is.GreaterThan(0));
            Assert.That(close, Is.LessThan(hook));
        }

        [Test]
        public void WithPerImplementValuesOffTheOwnMarkIsDropped()
        {
            string more = Source("GPS/Forms/FormGPS.SteerAutoMore.cs");
            string sw = Body(more, "public void BeforeProfileSwitch");
            // a comparison running: the method from before it goes back into the profile being left, not into the next one
            int stop = sw.IndexOf("StopAb(false)", StringComparison.Ordinal);
            Assert.That(stop, Is.GreaterThanOrEqualTo(0));
            Assert.That(stop, Is.LessThan(sw.IndexOf("SettleHeldZeroUndo(true)", StringComparison.Ordinal)));
            Assert.That(Body(Source("GPS/Forms/FormGPS.SteerAutoApply.cs"), "private void NoteVehicleProfile"), Does.Contain("undoneUntil.Clear()"),
                "what was no better on one tractor may be tried on another");
            int off = sw.IndexOf("if (!PerToolTuning)", StringComparison.Ordinal);
            Assert.That(off, Is.GreaterThan(0));
            Assert.That(sw.Substring(off, 120), Does.Contain("DropOwnToolMark()"));
            Assert.That(Body(more, "private void NoteToolProfile"), Does.Contain("DropOwnToolMark()"));
            Assert.That(Body(more, "private void DropOwnToolMark"), Does.Contain("ToolTunes.SetOwnTool(map, null)"));
        }

        [Test]
        public void EasyDriveLosesNoUndo_AndLeavesNothingOfItsOwnBehind()
        {
            string more = Source("GPS/Forms/FormGPS.SteerAutoMore.cs");

            // in: an undo still held goes into the profile while it is still saved; from the disk the bad value would come back
            string start = Body(Source("GPS/Forms/Field/FormEasyDrive.cs"), "private void btnStart_Click");
            int settle = start.IndexOf("mf.BeforeEasyDrive()", StringComparison.Ordinal);
            Assert.That(settle, Is.GreaterThanOrEqualTo(0));
            Assert.That(settle, Is.LessThan(start.IndexOf("mf.isEasyDriveMode = true", StringComparison.Ordinal)));
            string before = Body(more, "public void BeforeEasyDrive");
            foreach (string step in new[] { "StopAb(false)", "EndMethodTurns(true)", "SettleHeldZeroUndo(true)", "changeTrial.Forget()", "SaveHybridBiasForSwitch()" })
                Assert.That(before, Does.Contain(step));

            // out: all that the profile holds comes back live with it
            string close = Body(Source("GPS/Forms/Controls.Designer.cs"), "public async Task FileSaveEverythingBeforeClosingField");
            int stop = close.IndexOf("if (AbActive) StopAb(false)", StringComparison.Ordinal);
            int load = close.IndexOf("Properties.ToolSettings.Default.Load(", StringComparison.Ordinal);
            int back = close.IndexOf("SteerValuesAfterEasyDrive()", StringComparison.Ordinal);
            Assert.That(stop, Is.GreaterThanOrEqualTo(0));
            Assert.That(stop, Is.LessThan(load));
            Assert.That(back, Is.GreaterThan(load));
            string after = Body(more, "private void SteerValuesAfterEasyDrive");
            foreach (string live in new[] { "isStanleyUsed", "isMpcUsed", "isLqrUsed", "isHybridUsed", "ahrs.rollZero", "ahrs.fusionWeight", "gyd.sideHillCompFactor", "ReloadHybridBias()", "heldZeroUndo.Drop()" })
                Assert.That(after, Does.Contain(live));
        }

        [Test]
        public void OnCloseTheHeldUndoWaitsUntilTheCloseCanNoLongerBeCancelled()
        {
            string closing = Body(Source("GPS/Forms/FormGPS.cs"), "private async void FormGPS_FormClosing");
            int undo = closing.IndexOf("ApplyHeldUndoOnClose()", StringComparison.Ordinal);
            int bias = closing.IndexOf("SaveHybridBias()", StringComparison.Ordinal);
            int owned = closing.IndexOf("this.OwnedForms.Any()", StringComparison.Ordinal);
            int cancel = closing.IndexOf("if (choice == 1)", StringComparison.Ordinal);
            int shut = closing.IndexOf("await ShowSavingFormAndShutdown(choice)", StringComparison.Ordinal);
            Assert.That(undo, Is.GreaterThan(owned));
            Assert.That(undo, Is.GreaterThan(cancel));
            Assert.That(bias, Is.GreaterThan(undo));
            Assert.That(bias, Is.LessThan(shut));
        }

        // ---- M4: the undone-trial mark survives a second undo ----

        private static double LookRun(CLookAheadTune look, double north, double metres, Func<double, double> offLine)
        {
            for (double s = 0; s <= metres; s += 0.1) look.AddSample(0, north + s, offLine(s), true);
            look.AddSample(0, north + metres, 0, false);
            return north + metres + 10;
        }

        private static double Lost(double s) => 0.5 * Math.Sin(s * Math.PI / 5);

        [Test]
        public void AnUndoneTrialsRunsStayMarkedThroughTheNextUndo()
        {
            var look = new CLookAheadTune();
            double n = LookRun(look, 0, 50, s => 0.02 * Math.Sin(s));               // held
            look.MarkTrialStart();                                                  // Kp raise on trial
            n = LookRun(look, n, 150, Lost);                                        // its weave
            look.ResetKeepingLostLine();                                            // undone
            look.Recommend(3, 1, 7, out _);
            Assert.That(look.LosingLine, Is.False);

            look.MarkTrialStart();                                                  // the next change (motor) on trial
            LookRun(look, n, 50, s => 0.02 * Math.Sin(s));                           // held well
            look.ResetKeepingLostLine();                                            // undone too
            Assert.That(look.Recommend(3, 1, 7, out _), Is.EqualTo(TuneVerdict.Weaves));
            Assert.That(look.LosingLine, Is.False, "the first undone trial's weave alone makes no bypass");
        }

        // ---- M5: one bad field is not an unreadable file ----

        [Test]
        public void TheLoaderTellsAFieldErrorFromAnUnreadableFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "agog-read-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "env.xml");
                XmlSettingsHandler.SaveXMLFile(path, new Settings { setSmart_SimplifiedV1 = false });
                string text = File.ReadAllText(path);
                Assert.That(XmlSettingsHandler.LoadXMLFile(path, new Settings(), out bool whole), Is.EqualTo(LoadResult.Ok));
                Assert.That(whole, Is.True);

                // one field that does not parse
                string bad = System.Text.RegularExpressions.Regex.Replace(text,
                    "(<setting name=\"setSmart_SimplifiedV1\"[^>]*>\\s*<value>)[^<]*(</value>)", "${1}notabool${2}");
                Assert.That(bad, Is.Not.EqualTo(text), "the field was found in the file");
                File.WriteAllText(path, bad);
                Assert.That(XmlSettingsHandler.LoadXMLFile(path, new Settings(), out whole), Is.EqualTo(LoadResult.Failed));
                Assert.That(whole, Is.True, "read to the end: only one field failed");

                // cut off half way
                File.WriteAllText(path, text.Substring(0, text.Length / 2));
                Assert.That(XmlSettingsHandler.LoadXMLFile(path, new Settings(), out whole), Is.EqualTo(LoadResult.Failed));
                Assert.That(whole, Is.False);

                // cut off inside a value (the reader fails inside the field, then stops without throwing)
                int inValue = text.IndexOf("<value>", text.Length / 2, StringComparison.Ordinal) + "<value>".Length + 1;
                File.WriteAllText(path, text.Substring(0, inValue));
                Assert.That(XmlSettingsHandler.LoadXMLFile(path, new Settings(), out whole), Is.EqualTo(LoadResult.Failed));
                Assert.That(whole, Is.False, "cut inside a value");

                // NULs inside a value (power lost while writing), the rest of the file after them
                File.WriteAllText(path, text.Substring(0, inValue) + "\0\0\0\0" + text.Substring(inValue));
                Assert.That(XmlSettingsHandler.LoadXMLFile(path, new Settings(), out whole), Is.EqualTo(LoadResult.Failed));
                Assert.That(whole, Is.False, "NULs inside a value");
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void TheSimplificationRunsOverAFieldErrorButNeverSavesOverAnUnreadableFile()
        {
            var ok = new Settings { setSmart_SimplifiedV1 = false, setRtkBridge_Enabled = true };
            Assert.That(CSimplifySettings.ApplyOnStart(ok, LoadResult.Ok, true), Is.True, "saved");
            Assert.That(ok.setRtkBridge_Enabled, Is.False);

            var field = new Settings { setSmart_SimplifiedV1 = false, setRtkBridge_Enabled = true };
            Assert.That(CSimplifySettings.ApplyOnStart(field, LoadResult.Failed, true), Is.True, "one bad field: run and saved");
            Assert.That(field.setSmart_SimplifiedV1, Is.True);

            var unreadable = new Settings { setSmart_SimplifiedV1 = false, setRtkBridge_Enabled = true };
            Assert.That(CSimplifySettings.ApplyOnStart(unreadable, LoadResult.Failed, false), Is.False, "not saved");
            Assert.That(unreadable.setRtkBridge_Enabled, Is.True, "nothing switched off");
            Assert.That(unreadable.setSmart_SimplifiedV1, Is.True, "a later save does not write the flag false over the file");

            var done = new Settings { setSmart_SimplifiedV1 = true, setRtkBridge_Enabled = true };
            Assert.That(CSimplifySettings.ApplyOnStart(done, LoadResult.Ok, true), Is.False);
            Assert.That(done.setRtkBridge_Enabled, Is.True);
        }

        [Test]
        public void TheProgramSimplifiesByTheLoadOutcome()
        {
            string gps = Source("GPS/Forms/FormGPS.cs");
            Assert.That(gps, Does.Contain("CSimplifySettings.ApplyOnStart(Properties.Settings.Default, RegistrySettings.environmentLoadResult, RegistrySettings.environmentReadToEnd)"));
            Assert.That(Source("GPS/Properties/RegistrySettings.cs"), Does.Contain("environmentLoadResult = Properties.Settings.Default.Load(out environmentReadToEnd)"));
        }
    }
}
