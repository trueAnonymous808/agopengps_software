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

        // the module's reading (degrees) for a sensor standing at these counts, the zero, 110 counts per degree and the left side's Ackermann
        private static double Reading(double sensorCounts, int zero, int ack)
        {
            double deg = (sensorCounts + zero) / 110;
            return deg < 0 ? deg * ack / 100 : deg;
        }

        [Test]
        public void ZeroButton_SensorTurnedToItsMiddle_StartsFromTheNewZero()
        {
            // as on the tractor of Dec 2026: zero at 3963, the wheels straight ahead read -3.3; the sensor is turned so
            // that straight ahead is its middle (0 counts), then the zero button is pressed
            const int old = 3963;
            double reading = Reading(0, old, 86);
            Assert.That(reading, Is.GreaterThan(30));
            int zero = old + CWasZeroMath.CountsToMove(reading, 0, 110, 86, 1);
            Assert.That(Reading(0, zero, 86), Is.EqualTo(0).Within(0.01));

            Assert.That(CHybridBias.AfterZeroButton(3.3, old, zero, 110, 86, 1, out bool moved), Is.EqualTo(0));
            Assert.That(moved, Is.True);
            // (moved along with the zero it would have stood at its limit: straight ahead taken for 10 degrees of turn)
            Assert.That(CHybridBias.AfterZeroChange(3.3, old, zero, 110, 86, 1), Is.EqualTo(10));
        }

        [Test]
        public void ZeroButton_SensorWhereItWas_KeepsWhatDrivingShowed()
        {
            // straight ahead reads -3.3, learnt from driving; the driver presses with the wheels 1.5 degrees off straight
            int zero = 500 + CWasZeroMath.CountsToMove(-1.8, 0, 110, 86, 1);
            double after = CHybridBias.AfterZeroButton(3.3, 500, zero, 110, 86, 1, out bool moved);
            Assert.That(moved, Is.False);
            Assert.That(after, Is.EqualTo(1.5).Within(0.05), "straight ahead reads -1.5 now");
        }

        [Test]
        public void ZeroButton_NothingLearntYet_TheZeroCounts()
        {
            int zero = CWasZeroMath.CountsToMove(12, 0, 110, 100, 1);
            Assert.That(CHybridBias.AfterZeroButton(0, 0, zero, 110, 100, 1, out _), Is.EqualTo(0));
        }

        [TestCase(-20.0)]
        [TestCase(20.0)]
        public void ZeroButton_OnePressIsEnough_OnEitherSide(double degrees)
        {
            double counts = degrees < 0 ? degrees / 0.86 * 110 : degrees * 110;
            int zero = CWasZeroMath.CountsToMove(Reading(counts, 0, 86), 0, 110, 86, 1);
            Assert.That(Reading(counts, zero, 86), Is.EqualTo(0).Within(0.01));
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
        public void ANewScale_MovesTheOffsetWithTheReading()
        {
            // straight ahead reads +3 (offset -3): at 1.5 times the counts per degree the same wheels read +2
            Assert.That(CHybridBias.AfterScaleChange(-3, 100, 150, 100, 80, 1), Is.EqualTo(-2).Within(1e-9));
            // on the left side the Ackermann too: -3 read at 100 % is -2.4 at 80 %
            Assert.That(CHybridBias.AfterScaleChange(3, 100, 100, 100, 80, 1), Is.EqualTo(2.4).Within(1e-9));
            Assert.That(CHybridBias.AfterScaleChange(3, 0, 100, 100, 100, 1), Is.EqualTo(3));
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

        // what the offset is learnt to in a bend of so many degrees per second (the heading in steps of 0.1 degrees, as the
        // IMU sends it), the sensor right
        private static double LearntInABend(double degPerS, bool twiceAFix)
        {
            var gate = new CTurnGate();
            var rnd = new System.Random(3);
            double bias = 0, wheels = System.Math.Atan(degPerS * System.Math.PI / 180 * 2.8 / 2.5) * 180 / System.Math.PI;
            for (int i = 0; i < 600; i++)
            {
                double heading = System.Math.Round((i * 0.1 * degPerS + 355 + (rnd.NextDouble() - 0.5) * 0.15) * 10) / 10 % 360;
                bool straight = gate.Straight(i * 0.1, heading * System.Math.PI / 180, out double turn);
                if (twiceAFix) Assert.That(gate.Straight(i * 0.1, heading * System.Math.PI / 180, out _), Is.False);
                if (straight) bias = CHybridBias.Learn(bias, System.Math.Atan(turn * 2.8 / 2.5) * 180 / System.Math.PI - wheels, 0.1, 5);
            }
            return bias;
        }

        [TestCase(0)]
        [TestCase(0.8)]
        [TestCase(-1.2)]
        [TestCase(1.5)]
        [TestCase(1.9)]
        [TestCase(3)]
        public void AGentleBendIsNoOffsetOfTheSensor(double degPerS)
        {
            Assert.That(LearntInABend(degPerS, false), Is.EqualTo(0).Within(0.35));
            Assert.That(LearntInABend(degPerS, true), Is.EqualTo(0).Within(0.35));
        }

        [Test]
        public void AJumpOfTheHeadingAndAGapTeachNothing()
        {
            var gate = new CTurnGate();
            for (int i = 0; i < 20; i++) gate.Straight(i * 0.1, 0, out _);
            Assert.That(gate.Straight(2.0, 0, out _), Is.True);
            Assert.That(gate.Straight(2.1, 0.02, out _), Is.False);     // 1 degree at once
            Assert.That(gate.Straight(4.0, 0.02, out _), Is.False);     // nothing came for two seconds
            Assert.That(gate.Straight(4.1, 0.02, out _), Is.False);
        }

        [Test]
        public void CalmDrivingTeachesSlowlyALastingChangeQuickly()
        {
            var pace = new CBiasPace();
            double tau = 0;
            for (int i = 0; i < 200; i++) tau = pace.Tau(i % 20 < 10 ? 0.6 : -0.6, 0.1, false, false);   // the wheels working about straight ahead
            Assert.That(tau, Is.EqualTo(CBiasPace.CalmS).Within(0.01));
            for (int i = 0; i < 60; i++) tau = pace.Tau(1.5, 0.1, false, false);                         // a slope: six seconds of it
            Assert.That(tau, Is.EqualTo(5).Within(0.01));
        }

        [Test]
        public void AfterASensorChangeAndOnTheWideBranchThePaceIsAsBefore()
        {
            var pace = new CBiasPace();
            Assert.That(pace.Tau(0, 0.1, true, false), Is.EqualTo(1));
            Assert.That(pace.Tau(0, 0.1, true, true), Is.EqualTo(5));
            Assert.That(pace.Tau(0, 0.1, false, true), Is.EqualTo(5));
        }
    }
}
