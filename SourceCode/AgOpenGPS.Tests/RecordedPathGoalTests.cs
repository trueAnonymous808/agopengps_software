using System.Collections.Generic;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class RecordedPathGoalTests
    {
        private static List<CRecPathPt> North(int metres)
        {
            var path = new List<CRecPathPt>();
            for (int n = 0; n <= metres; n++) path.Add(new CRecPathPt(0, n, 0, 5, false));
            return path;
        }

        [Test]
        public void MidPath_TheGoalLiesOnThePath()
        {
            vec2 goal = CRecordedPath.GoalPoint(North(50), 10, 11, new vec2(0, 10.4), true, 5);
            Assert.That(goal.easting, Is.EqualTo(0).Within(1e-9));
            Assert.That(goal.northing, Is.EqualTo(15.4).Within(1e-9));
        }

        [TestCase(true, 49, 49.6, 54.6)]
        [TestCase(false, 0, 0.4, -4.6)]
        public void AtTheEnd_TheGoalStaysTheSameDistanceAhead(bool forwards, int a, double at, double expected)
        {
            vec2 goal = CRecordedPath.GoalPoint(North(50), a, a + 1, new vec2(0, at), forwards, 5);
            Assert.That(goal.northing, Is.EqualTo(expected).Within(1e-9));
        }

        [Test]
        public void PastTheEnd_TheGoalIsStillAheadNotBehind()
        {
            vec2 near = CRecordedPath.GoalPoint(North(50), 49, 50, new vec2(0, 52), true, 5);
            vec2 far = CRecordedPath.GoalPoint(North(50), 49, 50, new vec2(0, 58), true, 5);
            Assert.That(near.northing, Is.EqualTo(57).Within(1e-9));
            Assert.That(far.northing, Is.EqualTo(63).Within(1e-9));
        }

        [Test]
        public void ADoubledLastPointDoesNotLoseTheDirection()
        {
            List<CRecPathPt> path = North(20);
            path.Add(new CRecPathPt(0, 20, 0, 5, false));
            vec2 goal = CRecordedPath.GoalPoint(path, 19, 20, new vec2(0, 19.5), true, 5);
            Assert.That(goal.easting, Is.EqualTo(0).Within(1e-9));
            Assert.That(goal.northing, Is.EqualTo(24.5).Within(1e-9));
        }
    }
}
