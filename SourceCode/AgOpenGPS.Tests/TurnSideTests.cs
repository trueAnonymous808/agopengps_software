using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    // The side of the field the work moves to stays the same in back-and-forth work; the turn direction follows
    // from it and the way the tractor drives the line now.
    public class TurnSideTests
    {
        [Test]
        public void AutomaticTurnKeepsTheSide()
        {
            // the trigger flips both the turn direction and the heading way: the side stays
            bool side = CTurnSide.Side(isTurnLeft: false, headingSameWay: true);
            Assert.That(CTurnSide.Side(isTurnLeft: true, headingSameWay: false), Is.EqualTo(side));
        }

        [Test]
        public void ATurnFinishedByHandTurnsTheOtherWayNext()
        {
            // right turn going one way; the driver switches off mid-turn, finishes it by hand and drives back:
            // the next turn is to the left, away from the worked pass (not back onto it)
            bool side = CTurnSide.Side(isTurnLeft: false, headingSameWay: false);
            Assert.That(CTurnSide.TurnLeft(side, headingSameWay: true), Is.True);
        }

        [Test]
        public void StillGoingTheSameWayKeepsTheDirection()
        {
            // switched off mid-turn and back onto the old pass: same heading way, same turn as planned before
            bool side = CTurnSide.Side(isTurnLeft: false, headingSameWay: false);
            Assert.That(CTurnSide.TurnLeft(side, headingSameWay: false), Is.False);
        }
    }
}
