using NUnit.Framework;
using System;

namespace AgOpenGPS.Tests
{
    public class GearNotMovingTests
    {
        private static CSteerDynamics Gear(Func<double, double> wheels, double from = 0, CSteerDynamics gear = null)
        {
            gear = gear ?? new CSteerDynamics();
            for (int i = 0; i < CSteerDynamics.Capacity; i++) gear.AddSample(from + i * 0.1, 3 * Math.Sin(i * 0.05), wheels(i * 0.1), true);
            gear.Analyze();
            return gear;
        }

        [Test]
        public void WheelsThatDoNotMove_TellNoDeadTime()
        {
            CSteerDynamics gear = Gear(t => 0.4);
            Assert.That(gear.Moving, Is.GreaterThan(CSteerDynamics.MinMoving));
            Assert.That(gear.DelayS, Is.NaN);
            Assert.That(gear.Ready, Is.False);
        }

        [Test]
        public void TheVehicleKeepsItsDeadTime_WhenTheMotorStops()
        {
            var memory = new CGearMemory();
            memory.Load(0.3, 20, 20);
            CSteerDynamics gear = Gear(t => 3 * Math.Sin((t - 0.3) * 0.5));
            memory.Take(gear);
            Assert.That(memory.DelayS, Is.EqualTo(0.3).Within(0.05));
            Gear(t => 0.4, 1000, gear);
            for (int i = 0; i < CGearMemory.Keep; i++) memory.Take(gear);
            Assert.That(memory.DelayS, Is.EqualTo(0.3).Within(0.05));
        }
    }
}
