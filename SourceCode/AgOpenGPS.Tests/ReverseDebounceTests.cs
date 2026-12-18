using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class ReverseDebounceTests
    {
        [Test]
        public void HeldNineContraryUnchangedTenthFlips()
        {
            var d = new CReverseDebounce();
            for (int i = 0; i < 9; i++) Assert.That(d.Update(true, true, false), Is.False);
            Assert.That(d.Update(true, true, false), Is.True);
        }

        [Test]
        public void NotHeldFollowsDecisionAtOnce()
        {
            var d = new CReverseDebounce();
            Assert.That(d.Update(false, true, false), Is.True);
            Assert.That(d.Update(false, false, true), Is.False);
        }

        [Test]
        public void AgreeingFixResetsTheCount()
        {
            var d = new CReverseDebounce();
            for (int i = 0; i < 9; i++) d.Update(true, true, false);
            Assert.That(d.Update(true, false, false), Is.False);
            for (int i = 0; i < 9; i++) Assert.That(d.Update(true, true, false), Is.False);
            Assert.That(d.Update(true, true, false), Is.True);
        }
    }
}
