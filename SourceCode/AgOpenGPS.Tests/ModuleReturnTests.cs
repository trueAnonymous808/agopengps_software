using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class ModuleReturnTests
    {
        [Test]
        public void TheValuesGoWithTheFirstAnswer_AndNotAgainWhileItAnswers()
        {
            var m = new CModuleReturn();
            Assert.That(m.Answered(5, true), Is.True);
            for (int i = 0; i < 100; i++) Assert.That(m.Answered(1, true), Is.False);
            Assert.That(m.Answered(CModuleReturn.SilentTicks, true), Is.False, "a short gap is no restart");
        }

        [Test]
        public void AfterASilence_TheyGoOnceMore()
        {
            var m = new CModuleReturn();
            m.Answered(0, true);
            Assert.That(m.Answered(CModuleReturn.SilentTicks + 1, true), Is.True);
            Assert.That(m.Answered(0, true), Is.False);
        }

        [Test]
        public void HeldBackInTheSimulator_TheyGoAfterIt()
        {
            var m = new CModuleReturn();
            Assert.That(m.Answered(0, false), Is.False);
            Assert.That(m.Answered(0, false), Is.False);
            Assert.That(m.Answered(0, true), Is.True);
        }
    }
}
