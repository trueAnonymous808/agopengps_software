using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class SteerAskedTests
    {
        [Test]
        public void WithAutosteerOff_TheWheelsStandWhereTheDriverHoldsThem()
        {
            var asked = new CSteerAsked();
            for (int i = 0; i < 20; i++) asked.Note(i * 0.1, -30, false, 1.5);
            asked.Note(2.0, -12, true, 1.5);   // switched on
            Assert.That(asked.At(1.95, 0), Is.EqualTo(1.5), "never sent: no turn on its way");
            Assert.That(asked.At(2.05, 0), Is.EqualTo(-12));
        }

        [Test]
        public void Steering_TheAnglesSentAreKeptForTheDeadTime()
        {
            var asked = new CSteerAsked();
            Assert.That(asked.At(5, 7), Is.EqualTo(7), "nothing yet");
            for (int i = 0; i <= 50; i++) asked.Note(i * 0.1, i, true, 99);
            Assert.That(asked.At(4.55, 0), Is.EqualTo(45));
            Assert.That(asked.At(0, 0), Is.EqualTo(30).Within(1), "two seconds are kept");
        }

        [Test]
        public void NoReading_TheAskedAngleStands()
        {
            var asked = new CSteerAsked();
            asked.Note(0, 3, false, double.NaN);
            Assert.That(asked.At(0, 0), Is.EqualTo(3));
        }
    }
}
