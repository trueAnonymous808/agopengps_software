using AgOpenGPS.Properties;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class SimplifySettingsTests
    {
        // An in-memory settings object, never loaded from or saved to disk.
        private static Settings AllOn()
        {
            var s = new Settings();
            s.setKalman_Position = true;
            s.setKalman_Mpc = true;
            s.setSteer_Smooth = true;
            s.setSteer_PlayComp = true;
            s.setPitGuard_Enabled = true;
            s.setSteerAuto_PerTool = true;
            s.setFieldLearn_On = true;
            s.setImplementKeep_On = true;
            s.setRtkBridge_Enabled = true;
            s.setRtkBridge_Exams = true;
            s.setTdcp_Mode = 2;
            s.setFixSmooth_On = false;
            s.setSteerAuto_Enabled = true;
            s.setGpsGuard_Enabled = true;
            s.setRecorder_On = true;
            s.setSteer_AdaptivePP = true;
            s.setSmart_SimplifiedV1 = false;
            return s;
        }

        [Test]
        public void TurnsOffAdvancedOnce()
        {
            var s = AllOn();
            Assert.That(CSimplifySettings.ApplyOnce(s), Is.True);

            Assert.That(s.setKalman_Position, Is.False);
            Assert.That(s.setKalman_Mpc, Is.False);
            Assert.That(s.setSteer_Smooth, Is.False);
            Assert.That(s.setSteer_PlayComp, Is.False);
            Assert.That(s.setPitGuard_Enabled, Is.False);
            Assert.That(s.setSteerAuto_PerTool, Is.False);
            Assert.That(s.setFieldLearn_On, Is.False);
            Assert.That(s.setImplementKeep_On, Is.False);
            Assert.That(s.setRtkBridge_Enabled, Is.False);
            Assert.That(s.setRtkBridge_Exams, Is.False);
            Assert.That(s.setTdcp_Mode, Is.EqualTo(0));
            Assert.That(s.setFixSmooth_On, Is.True);
            Assert.That(s.setSmart_SimplifiedV1, Is.True);

            Assert.That(s.setSteerAuto_Enabled, Is.True);
            Assert.That(s.setGpsGuard_Enabled, Is.True);
            Assert.That(s.setRecorder_On, Is.True);
            Assert.That(s.setSteer_AdaptivePP, Is.True);
        }

        [Test]
        public void SecondRunLeavesUserChoices()
        {
            var s = AllOn();
            s.setSmart_SimplifiedV1 = true;
            s.setSteer_Smooth = true;
            Assert.That(CSimplifySettings.ApplyOnce(s), Is.False);
            Assert.That(s.setSteer_Smooth, Is.True);
            Assert.That(s.setKalman_Position, Is.True);
        }

        [Test]
        public void ANewSettingsHasTheAdvancedFeaturesOff()
        {
            var s = new Settings();
            Assert.That(s.setKalman_Position, Is.False);
            Assert.That(s.setKalman_Mpc, Is.False);
            Assert.That(s.setSteer_Smooth, Is.False);
            Assert.That(s.setSteer_PlayComp, Is.False);
            Assert.That(s.setPitGuard_Enabled, Is.False);
            Assert.That(s.setSteerAuto_PerTool, Is.False);
            Assert.That(s.setFieldLearn_On, Is.False);
            Assert.That(s.setImplementKeep_On, Is.False);
            Assert.That(s.setRtkBridge_Enabled, Is.False);
            Assert.That(s.setRtkBridge_Exams, Is.False);
            Assert.That(s.setTdcp_Mode, Is.EqualTo(0));
            Assert.That(s.setFixSmooth_On, Is.True);
            Assert.That(s.setSmart_SimplifiedV1, Is.False);
        }

        // Reset() saves to disk, so the in-memory part it builds on is tested instead.
        [Test]
        public void AResetSettingsIsMarkedSimplified()
        {
            var s = Settings.CreateFresh();
            Assert.That(CSimplifySettings.ApplyOnce(s), Is.False);
        }
    }
}
