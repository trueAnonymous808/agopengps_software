using NUnit.Framework;
using System;
using System.IO;

namespace AgOpenGPS.Tests
{
    // Review round 2, group S: every hand change of the WAS zero shifts the hybrid offset, the reset of the default
    // vehicle keeps the old profile's offset, the converted environment starts simplified, and a failed environment
    // load is never written over. Wiring checks on the program's source (the forms cannot be built in a test).
    public class SettingsFixesTests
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

        [Test]
        public void SteerWizardZeroChangeShiftsTheHybridOffset()
        {
            string wiz = Source("GPS/Forms/Settings/FormSteerWiz.cs");
            Assert.That(Body(wiz, "private void hsbarSteerAngleSensorZero_ValueChanged"), Does.Contain("mf.HandWasZeroChanged("));
            Assert.That(Body(wiz, "private void FormSteer_Load"), Does.Contain("wasZeroKnown"));
            string closing = Body(wiz, "private void FormSteer_FormClosing");
            int bias = closing.IndexOf("SaveHybridBiasForSwitch", StringComparison.Ordinal);
            int save = closing.IndexOf("VehicleSettings.Default.Save()", StringComparison.Ordinal);
            Assert.That(bias, Is.GreaterThanOrEqualTo(0));
            Assert.That(bias, Is.LessThan(save), "the offset is saved before the settings are");
        }

        [Test]
        public void SteerFormVehicleResetShiftsTheHybridOffset()
        {
            string form = Source("GPS/Forms/Settings/FormSteer.cs");
            string reset = Body(form, "private void btnVehicleReset_Click");
            int shift = reset.IndexOf("mf.HandWasZeroChanged(", StringComparison.Ordinal);
            int bias = reset.IndexOf("mf.SaveHybridBiasForSwitch()", StringComparison.Ordinal);
            int save = reset.IndexOf("VehicleSettings.Default.Save()", StringComparison.Ordinal);
            Assert.That(shift, Is.GreaterThanOrEqualTo(0));
            Assert.That(bias, Is.GreaterThan(shift));
            Assert.That(bias, Is.LessThan(save));
        }

        [Test]
        public void ResetDefaultVehicleKeepsTheOldOffsetAndStartsAtZero()
        {
            string tool = Source("GPS/Forms/Profiles/FormLoadVehicleTool.cs");
            string reset = Body(tool, "private void buttonResetVehicle_Click");
            int sw = reset.IndexOf("BeforeProfileSwitch()", StringComparison.Ordinal);
            int bias = reset.IndexOf("SaveHybridBiasForSwitch()", StringComparison.Ordinal);
            int save = reset.IndexOf("VehicleSettings.Default.Save()", StringComparison.Ordinal);
            int fresh = reset.IndexOf("new VehicleSettings()", StringComparison.Ordinal);
            Assert.That(bias, Is.GreaterThan(sw));
            Assert.That(save, Is.GreaterThan(bias));
            Assert.That(fresh, Is.GreaterThan(save), "the old profile is saved before the new one is written");
            Assert.That(reset, Does.Contain("_formGPS.ReloadHybridBias()"));
            Assert.That(Body(Source("GPS/Forms/FormGPS.SteerMpc.cs"), "public void ReloadHybridBias"), Does.Contain("mpcBiasLearned = false"));
        }

        [Test]
        public void ConvertedEnvironmentStartsSimplified()
        {
            string migration = Source("GPS/Classes/CSettingsMigration.cs");
            Assert.That(Body(migration, "public static LoadResult MigrateEnvironment"), Does.Contain("Settings.CreateFresh()"));
        }

        [Test]
        public void SimplifyOnceRunsOnlyWhenTheEnvironmentLoaded()
        {
            string gps = Source("GPS/Forms/FormGPS.cs");
            // the decision itself (one bad field vs an unreadable file) is CSimplifySettings.ApplyOnStart's, tested on its own
            int at = gps.IndexOf("CSimplifySettings.ApplyOnStart", StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0));
            string line = gps.Substring(at, 200);
            Assert.That(line, Does.Contain("environmentLoadResult"));
            Assert.That(Source("GPS/Properties/RegistrySettings.cs"), Does.Contain("environmentLoadResult = Properties.Settings.Default.Load(out environmentReadToEnd)"));
        }
    }
}
