using AgLibrary.Gnss;
using NUnit.Framework;

namespace AgLibrary.Tests.Gnss
{
    public class NmeaPositionTests
    {
        [TestCase("4807.038", true)]
        [TestCase("01131.000", true)]
        [TestCase("4807", true)]
        [TestCase("0000.0000", true)]
        [TestCase("07.038", true)]
        [TestCase("7.038", false)]
        [TestCase(".038", false)]
        [TestCase("4x07.038", false)]
        [TestCase("48.07.038", false)]
        [TestCase("4877.038", false)]
        [TestCase("99907.038", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void OnlyDegreesAndMinutes_AreAPosition(string text, bool good)
        {
            Assert.That(NmeaPosition.IsAngle(text), Is.EqualTo(good));
        }
    }
}
