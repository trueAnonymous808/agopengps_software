using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// The U-turn path's segment: the two points found on the last fix may belong to a path since rebuilt (a manual turn,
    /// a rebuild at another speed), or one end may not have been found. Every fix threw an index error then.
    /// </summary>
    public class YouTurnSegmentTests
    {
        [TestCase(5, 6, 100, 5, 6)]        // found as it should be: unchanged
        [TestCase(7, 3, 100, 3, 7)]        // the closest two the other way round: in order
        [TestCase(-1, -1, 100, 0, 1)]      // nothing found: the start of the path
        [TestCase(150, 151, 40, 38, 39)]   // from an older, longer path: the last segment of this one
        [TestCase(39, 40, 40, 38, 39)]     // one past the end (the next point after the last)
        [TestCase(12, 12, 40, 12, 13)]     // both the same point
        [TestCase(0, 5, 2, 0, 1)]          // a path of two points
        public void TheSegmentStaysOnThePath(int a, int b, int count, int wantA, int wantB)
        {
            CYouTurn.KeepSegmentOnPath(ref a, ref b, count);
            Assert.That(a, Is.EqualTo(wantA));
            Assert.That(b, Is.EqualTo(wantB));
            Assert.That(a, Is.GreaterThanOrEqualTo(0));
            Assert.That(b, Is.LessThan(count));
        }
    }
}
