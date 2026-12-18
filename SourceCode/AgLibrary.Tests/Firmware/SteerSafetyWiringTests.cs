using NUnit.Framework;
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace AgLibrary.Tests.Firmware
{
    /// <summary>
    /// The steering safety of the Teensy firmwares as wired into each sketch (the logic itself: common/AogSteerSafety.h,
    /// host tests in FirmwareSource/tests/SteerSafetyTests.cpp). Reads the Config-O-Matic checkout next to this
    /// repository; skipped when it is not there.
    /// </summary>
    public class SteerSafetyWiringTests
    {
        private static string Root => Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "..", "..", "..", "..", "..", "..", "..", "AOGConfigOMatic", "FirmwareSource"));

        private static string Sketch(string relative)
        {
            string file = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(file)) Assert.Ignore("No Config-O-Matic checkout at " + Root);
            return File.ReadAllText(file);
        }

        private static readonly string[] SteerFiles =
        {
            "AIO_v4_Firmware/Autosteer.ino", "Autosteer_gps_teensy_v2_5/Autosteer.ino",
            "Keya_chriskinal/MAutosteer.ino", "AIO_v4_CANBUS_Firmware/AIO_v4_CANBUS_Firmware.ino",
        };

        [TestCaseSource(nameof(SteerFiles))]
        public void Watchdog_IsTimeBasedInEverySketch(string file)
        {
            string s = Sketch(file);
            Assert.That(s, Does.Contain("aogSteerTimedOut(steerValidMs, millis())"), "no time-based watchdog");
            // the time is taken where a PGN 254 lets the steering on (the watchdog reset)
            Assert.That(Regex.IsMatch(s, @"watchdogTimer = 0;[^\n]*\n\s*steerValidMs = millis\(\);"), "the 254 handler does not take the time");
        }

        [TestCase("AIO_v4_Firmware")]
        [TestCase("Autosteer_gps_teensy_v2_5")]
        [TestCase("Keya_chriskinal")]
        public void Was_FaultWindowAndSpeedCut(string sketch)
        {
            string s = Sketch(sketch + (sketch == "Keya_chriskinal" ? "/MAutosteer.ino" : "/Autosteer.ino"));
            Assert.That(s, Does.Contain("bool wasBad = aogWasReadBad(adc.lastReadOk, wasRaw, steerConfig.SingleInputWAS);"));
            // 3 bad reads in a row cut (AogWasFilter); a single bad read keeps the last angle
            Assert.That(s, Does.Contain("bool wasFault = wasFilter.update(wasBad);"));
            Assert.That(s, Does.Contain("AogWasFilter wasFilter;"));
            Assert.That(s, Does.Not.Contain("if (!wasFault)"), "the angle must be skipped on every bad read");
            Assert.That(s, Does.Contain("if (wasFault || aogSteerOutOfRange(steerAngleActual, gpsSpeed))"));
            string ads = Sketch(sketch + "/zADS1115.cpp");
            Assert.That(ads, Does.Contain("lastReadOk = sent == 0 && got == 2"));
            Assert.That(ads, Does.Contain("if (!lastReadOk) return -1;"));
        }

        [Test]
        public void Canbus_SpeedCutAndMeasuredAngleTo253()
        {
            string s = Sketch("AIO_v4_CANBUS_Firmware/AIO_v4_CANBUS_Firmware.ino");
            Assert.That(s, Does.Contain("if (gpsSpeed > AogMaxSteerKmh)"));
            Assert.That(s, Does.Contain("steerAngleMeasured = canCurveToAngle(estCurve);"));
            Assert.That(s, Does.Contain("int16_t sa = (int16_t)(steerAngleMeasured*100);"));
            Assert.That(s, Does.Not.Contain("int16_t sa = (int16_t)(steerAngleActual"));
            Assert.That(s, Does.Contain("PGN_250[6] = (Brand == 3 || Brand == 5) ? 10 : 0;"));
        }

        [Test]
        public void Canbus_ButtonOrCanCutOutStopsInTheSameLoop()
        {
            string s = Sketch("AIO_v4_CANBUS_Firmware/AIO_v4_CANBUS_Firmware.ino");
            Assert.That(Regex.IsMatch(s, @"if \(steerSwitch == 1\) watchdogTimer = WATCHDOG_FORCE_VALUE;\s*\n\s*if \(watchdogTimer < WATCHDOG_THRESHOLD\)"),
                "the steer switch is not forced off right before the drive");
        }

        [Test]
        public void Canbus_Mode3TextSays460800()
        {
            string s = Sketch("AIO_v4_CANBUS_Firmware/AIO_v4_CANBUS_Firmware.ino");
            Assert.That(s, Does.Not.Match(@"gpsMode == 3\) Serial\.println\(""Panda[^""]*115200"));
            Assert.That(Sketch("AIO_v4_CANBUS_Firmware/CAN_Service_Tool.ino"), Does.Not.Contain("GPS Panda @ 115200"));
        }

        [TestCase("AIO_v4_Firmware/Autosteer.ino")]
        [TestCase("Autosteer_gps_teensy_v2_5/Autosteer.ino")]
        public void SwitchMode_OpenSwitchWinsOverTheTablet(string file)
        {
            string s = Sketch(file);
            Assert.That(s, Does.Contain("if (guidanceStatus == 1 && !(steerConfig.SteerSwitch == 1 && reading == HIGH))"));
            Assert.That(s, Does.Contain("guidanceStatusChanged = false;"));
            Assert.That(s, Does.Contain("if (steerSwitch == 1) watchdogTimer = WATCHDOG_FORCE_VALUE;"));
        }

        [Test]
        public void Keya_EnableOnceCurrentWholeLinkWatchedNoRemoteReboot()
        {
            string bus = Sketch("Keya_chriskinal/MKeyaCANBUS.ino");
            // the enable once per engage; the disable only when steering is off (not on a 0 drive while engaged)
            Assert.That(bus, Does.Contain("bool engaged = watchdogTimer < WATCHDOG_THRESHOLD;"));
            Assert.That(bus, Does.Not.Contain("if (steerSpeed == 0)"));
            Assert.That(bus, Does.Contain("if (keyaEnable.onDrive(true, millis()))"));
            Assert.That(Regex.Matches(bus, @"keyaCommand\(keyaEnableCommand\)").Count, Is.EqualTo(1), "enable sent somewhere else too");
            Assert.That(Regex.Matches(bus, @"keyaCommand\(keyaDisableCommand\)").Count, Is.EqualTo(1), "disable sent somewhere else too");
            // the shutdown check: after a reported enable, 1 s of "disabled", every heartbeat
            Assert.That(bus, Does.Contain("keyaEnable.onHeartbeat(bitRead(KeyaBusReceiveData.buf[7], 0), millis())"));
            Assert.That(bus, Does.Contain("keyaEnable.neverReportedEnabled(millis())"));
            Assert.That(bus, Does.Contain("KeyaCurrentSensorReading = aogKeyaCurrent(KeyaBusReceiveData.buf);"));
            Assert.That(bus, Does.Contain("keyaLinkCheck();"));
            string main = Sketch("Keya_chriskinal/Keya_chriskinal.ino");
            Assert.That(main, Does.Contain("float KeyaCurrentSensorReading"));
            string steer = Sketch("Keya_chriskinal/MAutosteer.ino");
            Assert.That(steer, Does.Contain("#define REMOTE_PIN_REBOOTS 0"));
            Assert.That(steer, Does.Not.Match(@"if \(!remoteSwitch\)\s*\{\s*SCB_AIRCR"), "pin 37 low still restarts the module at once");
        }

        [Test]
        public void V25_Cmps14ReadDoesNotWaitForEver()
        {
            string s = Sketch("Autosteer_gps_teensy_v2_5/zHandlers.ino");
            Assert.That(s, Does.Not.Contain("while (Wire.available() < 3);"));
            Assert.That(Regex.Matches(s, @"Wire\.requestFrom\(CMPS14_ADDRESS, 3\) != 3").Count, Is.EqualTo(2));
            // a failed read sends no stale roll / pitch either
            Assert.That(Regex.Matches(s, @"itoa\(65535, imuHeading, 10\);\s*\n\s*itoa\(32767, imuRoll, 10\);[^\n]*\n\s*itoa\(32767, imuPitch, 10\);\s*\n\s*return;").Count,
                Is.EqualTo(2));
        }

        [TestCase("AIO_v4_Firmware/zHandlers.ino")]
        [TestCase("Autosteer_gps_teensy_v2_5/zHandlers.ino")]
        [TestCase("Keya_chriskinal/zHandlers.ino")]
        [TestCase("AIO_v4_CANBUS_Firmware/zHandlers.ino")]
        public void ImuStrings_HaveRoomForADualHeading(string file)
        {
            string s = Sketch(file);
            foreach (string name in new[] { "imuHeading", "imuRoll", "imuPitch", "imuYawRate" })
                Assert.That(s, Does.Contain("char " + name + "[12];"), name);
        }

        [TestCase("AIO_v4_Firmware/Autosteer.ino")]
        [TestCase("Autosteer_gps_teensy_v2_5/Autosteer.ino")]
        [TestCase("Keya_chriskinal/MAutosteer.ino")]
        [TestCase("AIO_v4_CANBUS_Firmware/AIO_v4_CANBUS_Firmware.ino")]
        public void Pgn252_KpOnlyStoredOnceSteeringIsOff(string file)
        {
            string s = Sketch(file);
            Assert.That(s, Does.Contain("memcpy(&before, &steerSettings, sizeof(Storage));"));
            Assert.That(s, Does.Contain("bool kpChanged = before.Kp != steerSettings.Kp;"));
            Assert.That(s, Does.Contain("before.Kp = steerSettings.Kp;"));
            Assert.That(s, Does.Contain("if (memcmp(&before, &steerSettings, sizeof(Storage)) != 0) { EEPROM.put(10, steerSettings); kpSave.saved(millis()); }"));
            Assert.That(s, Does.Contain("else if (kpChanged) kpSave.markDirty();"));
            // the deferred write: in the loop, only while steering is off (AogDeferredSave, at most once a minute)
            Assert.That(s, Does.Contain("AogDeferredSave kpSave;"));
            Assert.That(s, Does.Contain("if (kpSave.due(watchdogTimer < WATCHDOG_THRESHOLD, millis())) { EEPROM.put(10, steerSettings); kpSave.saved(millis()); }"));
        }

        [Test]
        public void Build_CopiesAndIgnoresTheSharedHeader()
        {
            string build = Sketch("build.ps1");
            Assert.That(build, Does.Contain("'AogSteerSafety.h'"));
            Assert.That(Sketch("tests/run-tests.ps1"), Does.Contain("'SteerSafetyTests'"));
            string ignore = Sketch(".gitignore");
            Assert.That(ignore, Does.Contain("*/AogSteerSafety.h"));
            Assert.That(ignore, Does.Contain("!common/AogSteerSafety.h"));
        }
    }
}
