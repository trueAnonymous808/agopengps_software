using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class SteerAutoGuardTests
    {
        private static SteerBaseline Start() => new SteerBaseline
        {
            Kp = 20,
            MinPwm = 25,
            Cpd = 100,
            Ackermann = 100,
            WasOffset = 0,
            DeadZoneHeading = 10,
            DeadZoneDelay = 5,
            Hold = 4,
            SpeedFactor = 2,
            SideHill = 0.2
        };

        [Test]
        public void Baseline_SurvivesSavingAndLoading()
        {
            SteerBaseline b = SteerBaseline.Load(Start().Save());
            Assert.That(b, Is.Not.Null);
            Assert.That(b.Kp, Is.EqualTo(20));
            Assert.That(b.Cpd, Is.EqualTo(100));
            Assert.That(b.Hold, Is.EqualTo(4));
            Assert.That(b.SideHill, Is.EqualTo(0.2));
            Assert.That(b.DeadZoneDelay, Is.EqualTo(5));
        }

        [Test]
        public void Baseline_UnreadableTextGivesNone()
        {
            Assert.That(SteerBaseline.Load(""), Is.Null);
            Assert.That(SteerBaseline.Load("1;2;3"), Is.Null);
            Assert.That(SteerBaseline.Load("a;b;c;d;e;f;g;h;i;j"), Is.Null);
        }

        [Test]
        public void Guard_KeepsEveryValueNearItsStart()
        {
            SteerBaseline b = Start();
            Assert.That(CSteerAutoGuard.KpOk(b, 30), Is.True);
            Assert.That(CSteerAutoGuard.KpOk(b, 61), Is.True);    // three times (+1)
            Assert.That(CSteerAutoGuard.KpOk(b, 6), Is.False);     // less than a third
            Assert.That(CSteerAutoGuard.CpdOk(b, 125), Is.True);
            Assert.That(CSteerAutoGuard.CpdOk(b, 152), Is.False);
            Assert.That(CSteerAutoGuard.AckermannOk(b, 75), Is.True);
            Assert.That(CSteerAutoGuard.AckermannOk(b, 49), Is.False);
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, 950, 100), Is.True);   // 9.5°
            Assert.That(CSteerAutoGuard.WasOffsetOk(b, 1050, 100), Is.False);  // 10.5°
            Assert.That(CSteerAutoGuard.HoldOk(b, 12), Is.True);
            Assert.That(CSteerAutoGuard.HoldOk(b, 12.1), Is.False);
            Assert.That(CSteerAutoGuard.SpeedFactorOk(b, 0.66), Is.True);
            Assert.That(CSteerAutoGuard.SpeedFactorOk(b, 0.6), Is.False);
            Assert.That(CSteerAutoGuard.SideHillOk(b, 0.7), Is.True);
            Assert.That(CSteerAutoGuard.SideHillOk(b, 0.8), Is.False);
            Assert.That(CSteerAutoGuard.DeadZoneOk(b, 100), Is.True);
            Assert.That(CSteerAutoGuard.DeadZoneOk(b, 120), Is.False);
            Assert.That(CSteerAutoGuard.DelayOk(b, 9), Is.True);
            Assert.That(CSteerAutoGuard.DelayOk(b, 10), Is.False);
            Assert.That(CSteerAutoGuard.MinPwmOk(b, 65), Is.True);
            Assert.That(CSteerAutoGuard.MinPwmOk(b, 66), Is.False);
        }

        [Test]
        public void ScaleStep_NoiseIsLeft_ARealErrorIsNot_AlsoOnASensorOfFewCounts()
        {
            Assert.That(CSteerAutoGuard.ScaleStepWorth(110, 110), Is.False);
            Assert.That(CSteerAutoGuard.ScaleStepWorth(110, 113), Is.False);
            Assert.That(CSteerAutoGuard.ScaleStepWorth(110, 114), Is.True);
            Assert.That(CSteerAutoGuard.ScaleStepWorth(110, 100), Is.True);
            Assert.That(CSteerAutoGuard.ScaleStepWorth(10, 11), Is.True);   // one count is a tenth there
        }

        [Test]
        public void ZeroStep_OnlyWhenTheOlderAndTheNewerHalfBothAskForIt()
        {
            CSmartWAS Seen(double older, double newer)
            {
                var was = new CSmartWAS(null);
                was.Start();
                for (int i = 0; i < 400; i++) was.Record(older);
                for (int i = 0; i < 420; i++) was.Record(newer);
                return was;
            }
            Assert.That(Seen(1.0, 1.0).HalvesAgree(), Is.True);
            Assert.That(Seen(-1.0, -0.8).HalvesAgree(), Is.True);
            Assert.That(Seen(0.0, 1.0).HalvesAgree(), Is.False, "the last minutes only");
            Assert.That(Seen(-0.6, 0.6).HalvesAgree(), Is.False);
            Assert.That(new CSmartWAS(null).HalvesAgree(), Is.False);
        }
    }
}
