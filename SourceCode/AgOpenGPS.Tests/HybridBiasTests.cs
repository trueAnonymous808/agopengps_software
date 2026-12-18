using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class HybridBiasTests
    {
        [Test]
        public void BiasLearnsUpToTenDegrees()
        {
            double b = 0;
            for (int i = 0; i < 2000; i++) b = CHybridBias.Clamp(CHybridBias.Learn(b, 7, 0.1, 5));
            Assert.That(b, Is.EqualTo(7).Within(0.05));
        }

        [Test]
        public void BiasClampedAtTen()
        {
            double b = 0;
            for (int i = 0; i < 2000; i++) b = CHybridBias.Clamp(CHybridBias.Learn(b, 15, 0.1, 5));
            Assert.That(b, Is.EqualTo(10));
            Assert.That(CHybridBias.Clamp(-30), Is.EqualTo(-10));
        }

        [Test]
        public void LearnMovesByDtOverTau()
        {
            Assert.That(CHybridBias.Learn(0, 5, 1, 5), Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void ClampNaNIsZero()
        {
            Assert.That(CHybridBias.Clamp(double.NaN), Is.EqualTo(0));
        }

        // a learning run at 10 Hz with the wheels and the roll given per time; the steadiness from the 1 s history
        private static double LearnRun(System.Func<double, double> wheelsAt, double rollDeg, out bool everWide)
        {
            double b = 0;
            everWide = false;
            var steady = new CWheelSteady();
            for (int i = 0; i < 2000; i++)
            {
                double t = i * 0.1, w = wheelsAt(t);
                steady.Add(t, w);
                if (CHybridBias.CanLearn(w, b, rollDeg, steady.IsSteady(t, w), out bool wide))
                {
                    everWide |= wide;
                    b = CHybridBias.Clamp(CHybridBias.Learn(b, -w, 0.1, CHybridBias.Tau(false, wide)));
                }
            }
            return b;
        }

        [Test]
        public void WideBranchLearnsOnLevelGroundWithSteadyWheels()
        {
            // the sensor zero 7 degrees off: driving straight the wheels read -7, the real angle is 0
            Assert.That(LearnRun(t => -7, 0.5, out bool wide), Is.EqualTo(7).Within(0.05));
            Assert.That(wide, Is.True);
            // no roll sensor counts as level
            Assert.That(LearnRun(t => -7, 88888, out _), Is.EqualTo(7).Within(0.05));
        }

        [Test]
        public void WideBranchDoesNotLearnOnASlope()
        {
            // crabbed 7 degrees uphill on a 4 degree slope: not a sensor zero
            Assert.That(CHybridBias.CanLearn(7, 0, 4, true, out _), Is.False);
            Assert.That(CHybridBias.CanLearn(7, 0, -4, true, out _), Is.False);
            Assert.That(LearnRun(t => 7, 4, out _), Is.EqualTo(0));
        }

        [Test]
        public void WideBranchDoesNotLearnFromMovingWheels()
        {
            // the wheels swinging (a steering transient): never within 0.5 deg of 1 s before
            Assert.That(LearnRun(t => 5 + t % 4, 0, out _), Is.EqualTo(0));   // 1 deg/s, 5 to 9 deg, over and over
            var steady = new CWheelSteady();
            steady.Add(0, 6);
            steady.Add(0.5, 6.5);
            Assert.That(steady.IsSteady(0.5, 6.5), Is.False);   // no reading 1 s back yet
            steady.Add(1.0, 7.0);
            Assert.That(steady.IsSteady(1.0, 7.0), Is.False);   // 1 deg in 1 s
            steady.Add(2.0, 7.2);
            Assert.That(steady.IsSteady(2.0, 7.2), Is.True);
            Assert.That(CHybridBias.CanLearn(7, 0, 0, false, out _), Is.False);
        }

        [Test]
        public void TheNarrowBranchIsUnchangedAndNeverQuickLearnsWide()
        {
            // straight ahead as corrected: learns whatever the roll and the steadiness
            Assert.That(CHybridBias.CanLearn(2, 0, 6, false, out bool wide), Is.True);
            Assert.That(wide, Is.False);
            Assert.That(CHybridBias.CanLearn(-13, 10, 6, false, out _), Is.True);
            Assert.That(CHybridBias.CanLearn(20, 0, 0, true, out _), Is.False);
            Assert.That(CHybridBias.CanLearn(-15, 0, 0, true, out _), Is.False);
            Assert.That(CHybridBias.Tau(true, false), Is.EqualTo(1.0));
            Assert.That(CHybridBias.Tau(true, true), Is.EqualTo(5.0));
            Assert.That(CHybridBias.Tau(false, false), Is.EqualTo(5.0));
        }

        [Test]
        public void AZeroChangeShiftsTheBiasSoStraightStaysStraight()
        {
            // +300 counts at 100 counts/deg: the reading rises by 3 deg at the same wheel position (both firmware
            // branches add wasOffset / cpd); the effective angle is reading + bias, so the bias drops by 3
            Assert.That(CHybridBias.AfterZeroChange(5, 1000, 1300, 100), Is.EqualTo(2).Within(1e-9));
            Assert.That(CHybridBias.AfterZeroChange(0, 1300, 1000, 100), Is.EqualTo(3).Within(1e-9));
            Assert.That(CHybridBias.AfterZeroChange(-9, 0, 500, 100), Is.EqualTo(-10));   // clamped
            Assert.That(CHybridBias.AfterZeroChange(1, 0, 0, 100), Is.EqualTo(1));
        }

        [Test]
        public void TheSimulatorDoesNotLoadTheRealVehiclesBias()
        {
            Assert.That(CHybridBias.Loaded(true, 6.5), Is.EqualTo(0));
            Assert.That(CHybridBias.Loaded(false, 6.5), Is.EqualTo(6.5));
            Assert.That(CHybridBias.Loaded(false, 30), Is.EqualTo(10));
        }

        [Test]
        public void TheBiasIsSavedOnlyIntoTheProfileItWasLearntOn()
        {
            Assert.That(CHybridBias.MaySave(false, true, "Old", "New", 0, 5), Is.False);
            Assert.That(CHybridBias.MaySave(false, true, "New", "New", 0, 5), Is.True);
            Assert.That(CHybridBias.MaySave(true, true, "New", "New", 0, 5), Is.False);     // simulator
            Assert.That(CHybridBias.MaySave(false, false, "New", "New", 0, 5), Is.False);   // nothing learnt
            Assert.That(CHybridBias.MaySave(false, true, "New", "New", 5, 5.01), Is.False); // no real change
        }

        [Test]
        public void AFailingSaveDoesNotThrowAndIsNotRetriedEveryFix()
        {
            double last = -1e9;
            int calls = 0;
            string logged = null;
            System.Action save = () => { calls++; throw new System.IO.IOException("disk"); };
            Assert.DoesNotThrow(() => CHybridBias.SaveEvery(ref last, 100, 60, save, m => logged = m));
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(logged, Does.Contain("disk"));
            CHybridBias.SaveEvery(ref last, 100.1, 60, save, m => logged = m);
            CHybridBias.SaveEvery(ref last, 159, 60, save, m => logged = m);
            Assert.That(calls, Is.EqualTo(1));
            CHybridBias.SaveEvery(ref last, 161, 60, save, m => logged = m);
            Assert.That(calls, Is.EqualTo(2));
        }
    }
}
