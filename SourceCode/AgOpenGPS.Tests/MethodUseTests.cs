using NUnit.Framework;
using System.Linq;

namespace AgOpenGPS.Tests
{
    /// <summary>The steering method's own settings are only compared where they change anything.</summary>
    public class MethodUseTests
    {
        [Test]
        public void InTheHybridOnAStraightLine_TheMpcsLookAheadChangesNothing()
        {
            var start = new FieldTractorTests.Start { Off = 0.01, Kmh = 8 };
            double near = FieldTractorTests.Drive(FieldTractorTests.Plants[2], new FieldTractorTests.Set { Horizon = 2 }, start, 60, 1).RmsCm;
            double far = FieldTractorTests.Drive(FieldTractorTests.Plants[2], new FieldTractorTests.Set { Horizon = 5 }, start, 60, 1).RmsCm;
            Assert.That(near, Is.EqualTo(far), "so it is not worth 32 passes");
        }

        [Test]
        public void TheSharpStylesOfTheLqrAreOne()
        {
            Assert.That(CMethodUse.StyleMovesLqr(4, 3, true, 0.5), Is.False, "the hybrid's lightest weight");
            Assert.That(CMethodUse.StyleMovesLqr(2, 1, false, 0.5), Is.False);
            Assert.That(CMethodUse.StyleMovesLqr(4, 5, true, 0.5), Is.True, "calmer again");
            for (int calm = 5; calm < 10; calm++) Assert.That(CMethodUse.StyleMovesLqr(calm, calm + 1, false, 0.3), Is.True, "calm " + calm);
        }

        [Test]
        public void ASayIsTakenFromTheLatestDriving()
        {
            var u = new CMethodUse(2);
            for (int i = 0; i < CMethodUse.MinFixes - 1; i++) u.Add(1, 0);
            Assert.That(u.Matters(0), Is.False, "too little driven to tell");
            u.Add(1, 0);
            Assert.That(u.Matters(0), Is.True);
            Assert.That(u.Matters(1), Is.False);
            // half an hour of straight lines after it
            for (int i = 0; i < 18000; i++) u.Add(0, 0);
            Assert.That(u.Matters(0), Is.False);
            u.Reset();
            Assert.That(u.Share(0), Is.Zero);
        }

        [Test]
        public void AdaptiveLookAhead_TellsWhichSettingHasASay()
        {
            var a = new CAdaptiveLookAhead();
            a.Adapt(0, 6, 2.5, 0.1, 0, 0, true);
            Assert.That(new[] { a.CurveUp, a.CurveDown, a.FloorUp, a.FloorDown, a.WeaveUp, a.WeaveDown }, Is.All.False, "a straight line, a quick steering, no weaving");

            a.Adapt(0.1, 6, 2.5, 0.1, 1 / 40.0, 0, true);
            Assert.That(a.CurveUp && a.CurveDown, Is.True, "a curve");

            a.Adapt(0.2, 3, 4, 0.6, 1 / 40.0, 0, true);
            Assert.That(a.FloorUp && a.FloorDown, Is.True, "a late steering");
            Assert.That(a.CurveUp || a.CurveDown, Is.False, "the dead time's floor holds, whatever the curve");

            double t = 1;
            for (int i = 0; i < 100; i++, t += 0.1) a.Adapt(t, 6, 2.5, 0.1, 0, (i / 20) % 2 == 0 ? 0.05 : -0.05, true);
            Assert.That(a.WeaveUp && a.WeaveDown, Is.True, "weaving");
        }

        [Test]
        public void EverySettingTriedInTurns_IsAskedWhetherItHasASay()
        {
            string s = System.IO.File.ReadAllText(System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "GPS", "Forms", "FormGPS.SteerPasses.cs"));
            var settings = s.Split('\n').Where(l => l.Contains("new MethodSetting { Name")).ToList();
            Assert.That(settings.Count, Is.EqualTo(6));
            Assert.That(settings, Is.All.Contains("HasSay ="));
            Assert.That(s, Does.Contain("!s.HasSay(old, now)) continue;"));
        }

        // Easy Drive saves nothing: every steering value written by the tuning code must look at it before a save
        [TestCase("FormGPS.SteerExtras.cs", "public void SetRollZero(")]
        [TestCase("FormGPS.SteerAutoApply.cs", "private void MoveOldSteerBaseline(")]
        [TestCase("Settings/FormSteer.cs", "private void btnVehicleReset_Click(")]
        public void SteeringValues_AreNotSavedInEasyDrive(string file, string method)
        {
            string s = System.IO.File.ReadAllText(System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "GPS", "Forms", file));
            string body = s.Substring(s.IndexOf(method, System.StringComparison.Ordinal));
            int guard = body.IndexOf("isEasyDriveMode", System.StringComparison.Ordinal);
            var save = System.Text.RegularExpressions.Regex.Match(body, @"(Default|vs)\.Save\(\)");
            Assert.That(save.Success, Is.True);
            Assert.That(guard, Is.InRange(0, save.Index));
        }

        [Test]
        public void TheRollZeroButton_GoesThroughTheGuardedWrite()
        {
            string s = System.IO.File.ReadAllText(System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "GPS", "Forms", "Settings", "FormSmartFeatures.cs"));
            Assert.That(s, Does.Contain("mf.SetRollZero(newRollZero);"));
            Assert.That(s, Does.Not.Contain("VehicleSettings.Default.Save()"));
        }
    }
}
