using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class FieldPlanTests
    {
        [Test]
        public void TurnDepth_OneSidedNeedsAtLeastTheOmega()
        {
            double sigma = CTurnShape.Sharpness(25, 3, 3, 8);
            double omega = CFieldPlan.TurnDepth(8, 8, sigma, false);
            double one = CFieldPlan.TurnDepth(8, 8, sigma, true);
            Assert.That(omega, Is.GreaterThan(8));
            Assert.That(one, Is.GreaterThanOrEqualTo(omega));
        }

        [Test]
        public void TurnDepth_WideIsAQuarterTurn()
        {
            double sigma = CTurnShape.Sharpness(25, 3, 3, 8);
            double d = CFieldPlan.TurnDepth(40, 8, sigma, true);
            Assert.That(d, Is.GreaterThan(8).And.LessThan(16));
        }

        [Test]
        public void StripNeed_AddsTheParts()
        {
            Assert.That(CFieldPlan.StripNeed(3, 1, 20), Is.EqualTo(24));
            Assert.That(CFieldPlan.StripNeed(-1, double.NaN, 20), Is.EqualTo(20));
        }
    }
}
