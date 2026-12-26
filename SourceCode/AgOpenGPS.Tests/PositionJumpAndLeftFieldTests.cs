using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace AgOpenGPS.Tests
{
    public class PositionJumpAndLeftFieldTests
    {
        private static FormGPS Program()
        {
            // (the painting and the contour only need these few parts of the window)
            var mf = (FormGPS)FormatterServices.GetUninitializedObject(typeof(FormGPS));
            void Set(string name, object value)
            {
                var f = typeof(FormGPS).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                Assert.That(f, Is.Not.Null, name);
                f.SetValue(mf, value);
            }
            var tool = (CTool)FormatterServices.GetUninitializedObject(typeof(CTool));
            tool.width = 3;
            tool.halfWidth = 1.5;
            Set("tool", tool);
            Set("fd", (CFieldData)FormatterServices.GetUninitializedObject(typeof(CFieldData)));
            Set("section", new[] { new CSection() });
            Set("patchSaveList", new List<List<vec3>>());
            // (the heading is kept in the core's model)
            Type coreType = typeof(FormGPS).GetProperty("AppCore").PropertyType;
            object core = FormatterServices.GetUninitializedObject(coreType);
            Set("<AppCore>k__BackingField", core);
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            coreType.GetField("<AppModel>k__BackingField", any).SetValue(core, FormatterServices.GetUninitializedObject(coreType.GetProperty("AppModel").PropertyType));
            return mf;
        }

        private static void At(FormGPS mf, double north)
        {
            mf.section[0].leftPoint = new vec2(-1.5, north);
            mf.section[0].rightPoint = new vec2(1.5, north);
            mf.secondsSinceStart += 0.1;
        }

        [TestCase(1), TestCase(0)]
        public void AJumpIsNotPainted(int pointsBefore)
        {
            FormGPS mf = Program();
            mf.avgSpeed = 10;
            var p = new CPatches(mf);
            At(mf, 0);
            p.TurnMappingOn(0);
            for (int i = 1; i <= pointsBefore; i++) { At(mf, i); p.AddMappingPoint(0); }
            At(mf, 5000);
            p.AddMappingPoint(0);
            At(mf, 5001);
            p.AddMappingPoint(0);
            Assert.That(mf.fd.workedAreaTotal, Is.EqualTo(3.0 * (pointsBefore + 1)).Within(1e-6), "only what was driven is worked");
            foreach (List<vec3> strip in p.patchList)
                for (int i = 3; i < strip.Count; i += 2)
                    Assert.That(Math.Abs(strip[i].northing - strip[i - 2].northing), Is.LessThan(2));
        }

        [Test]
        public void AWaySilentlyDrivenIsStillPainted()
        {
            Assert.That(CPatches.Jumped(25, 0.1, 10), Is.True);
            Assert.That(CPatches.Jumped(25, 8, 12), Is.False, "eight seconds without the receiver at 12 km/h");
            Assert.That(CPatches.Jumped(1, 0.1, 10), Is.False);
        }

        [Test]
        public void AutoSteerPressedRightAfterContour_HasItsStrip()
        {
            FormGPS mf = Program();
            var ct = new CContour(mf);
            var strip = new List<vec3>();
            for (int i = 0; i < 200; i++) strip.Add(new vec3(0, i, 0));
            ct.stripList.Add(strip);
            ct.isContourBtnOn = true;
            mf.secondsSinceStart = 0.1;
            ct.LookNow(new vec3(3, 100, 0));
            Assert.That(ct.ctList.Count, Is.GreaterThan(8), "found on the press of the button");

            ct.ctList.Clear();
            mf.isBtnAutoSteerOn = true;
            ct.LookNow(new vec3(3, 100, 0));
            Assert.That(ct.ctList.Count, Is.GreaterThan(8), "and with AutoSteer on already");
        }

        // seconds of driving out of the field at 9 km/h; how often it is said
        private static int Said(CLeftField l, double seconds, bool uTurns, bool startInside = true, bool busy = false)
        {
            int said = 0;
            for (double t = 0; t < 2; t += 0.1) l.ShouldSay(t, true, startInside, false, 9, uTurns);
            for (double t = 2; t < 2 + seconds; t += 0.1) if (l.ShouldSay(t, true, false, busy, 9, uTurns)) said++;
            return said;
        }

        [Test]
        public void SteeringOnOutsideTheField_IsSaid()
        {
            Assert.That(Said(new CLeftField(), 10, true), Is.Zero, "25 m out: the headland turn of a driver");
            Assert.That(Said(new CLeftField(), 14, true), Is.EqualTo(1));
            Assert.That(Said(new CLeftField(), 60, true), Is.EqualTo(5), "again every ten seconds");
            Assert.That(Said(new CLeftField(), 60, false), Is.EqualTo(1), "turned by hand: once");
            Assert.That(Said(new CLeftField(), 60, true, false), Is.Zero, "never was in the field");
            Assert.That(Said(new CLeftField(), 60, true, true, true), Is.Zero, "in a U-turn");
            var l = new CLeftField();
            Said(l, 20, true);
            Assert.That(l.ShouldSay(30, false, false, false, 9, true) || l.ShouldSay(60, false, false, false, 9, true), Is.False, "taken over");
        }
    }

    /// <summary>A tractor whose turning is seen later than its wheels: how much later comes out of the driving.</summary>
    public class PoseAgeTests
    {
        private static CPoseAge Drive(double lateS, int fixMs, double swingDeg = 6)
        {
            const double dt = 0.005, wheelbase = 2.7, v = 8 / 3.6;
            var rnd = new Random(5);
            double G() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            var age = new CPoseAge();
            var seen = new Queue<double>();
            double heading = 350;
            for (int i = 0; i < (int)Math.Round(lateS / dt); i++) seen.Enqueue(heading);
            for (int k = 0; k < 240 / dt; k++)
            {
                double t = k * dt, wheels = swingDeg * Math.Sin(0.9 * t) * (Math.Sin(t / 9) > 0 ? 1 : 0.1);
                heading += v * Math.Tan(wheels * Math.PI / 180) / wheelbase * 0.8 * dt * 180 / Math.PI;
                seen.Enqueue(heading);
                double now = seen.Dequeue();
                if ((int)Math.Round(t * 1000) % fixMs == 0) age.Learn(t, wheels, (now + 0.1 * G() + 720) % 360, v, wheelbase, true);
            }
            return age;
        }

        [Test]
        public void HowLateTheReceiverIs_ComesOut([Values(50, 100, 200)] int fixMs, [Values(0.3, 0.4)] double late) =>
            Assert.That(Drive(late, fixMs).LateS + CPoseAge.UsualS, Is.EqualTo(late).Within(0.04));

        [Test]
        public void OneAsUsual_IsLeftAlone([Values(50, 100, 200)] int fixMs, [Values(0, 0.1, 0.2)] double late) =>
            Assert.That(Drive(late, fixMs).LateS, Is.LessThan(0.02));

        [Test]
        public void StraightDrivingSaysNothing_AndForgetForgets()
        {
            Assert.That(Drive(0.3, 100, 0.2).LateS, Is.Zero);
            CPoseAge age = Drive(0.35, 100);
            age.Forget();
            Assert.That(age.LateS, Is.Zero);
        }

        [Test]
        public void CarriedOnByTheWheels()
        {
            CPoseAge age = Drive(0.4, 100);
            double off = 0.1, course = 0.05, was = off;
            age.CarryOn(ref off, ref course, 0, 3, 2.7, 0);
            Assert.That(off - was, Is.EqualTo(3 * Math.Sin(0.05) * age.LateS).Within(1e-9));
            Assert.That(course, Is.EqualTo(0.05).Within(1e-9));
            double bend = Math.Tan(8 * Math.PI / 180) / 2.7;
            off = course = 0;
            age.CarryOn(ref off, ref course, 8, 3, 2.7, bend);
            Assert.That(Math.Abs(off) + Math.Abs(course), Is.LessThan(1e-9), "round a bend on the line: still on it");
        }
    }
}
