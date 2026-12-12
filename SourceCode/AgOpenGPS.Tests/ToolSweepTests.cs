using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AgOpenGPS.Tests
{
    public class ToolSweepTests
    {
        private const double R = 8.1;
        private static readonly double Sig = CTurnShape.Sharpness(25, 3, 2.8, 8.1);
        // the user's 8 m trailed seeder: hitch 1 m behind the rear axle, tool 2.5 m behind the hitch
        private static ToolGeometry User => new ToolGeometry { HitchLength = -1, IsTrailing = true, TrailingHitchLength = -2.5, Width = 8 };
        private static ToolGeometry Rigid(double hitch, double width) => new ToolGeometry { HitchLength = hitch, Width = width };
        private static List<vec3> Turn180(bool left = false) => CTurnShape.CcTurn(Math.PI, R, Sig, 0.05, left);

        [Test]
        public void Overhang_StraightPathIsZero()
        {
            var line = new List<vec3>();
            for (int i = 0; i <= 400; i++) line.Add(new vec3(0, i * 0.05, 0));
            Assert.That(CToolSweep.Overhang(line, User, 0), Is.EqualTo(0).Within(1e-6));
        }

        [Test]
        public void Overhang_UsersTrailedSeederOn180Turn()
        {
            Assert.That(CToolSweep.Overhang(Turn180(), User, 0), Is.EqualTo(3.67).Within(0.05));
        }

        [Test]
        public void Overhang_RigidRearSwingsOutMore()
        {
            double rigid = CToolSweep.Overhang(Turn180(), Rigid(-1, 8), 0);
            Assert.That(rigid, Is.EqualTo(4.06).Within(0.05));
            Assert.That(rigid, Is.GreaterThan(CToolSweep.Overhang(Turn180(), User, 0)));
        }

        [Test]
        public void Overhang_WidePieceIsHalfTheWidth()
        {
            var piece = CTurnShape.WidePiece(Math.PI / 2, R, Sig, 0.05, false);
            Assert.That(CToolSweep.Overhang(piece, Rigid(0, 8), 0), Is.EqualTo(4.0).Within(0.05));
        }

        [Test]
        public void Overhang_OffsetMirrors()
        {
            var plus = User; plus.Offset = 1;
            var minus = User; minus.Offset = -1;
            double right = CToolSweep.Overhang(Turn180(false), plus, 0);
            double left = CToolSweep.Overhang(Turn180(true), plus, 0);
            Assert.That(Math.Abs(right - left), Is.GreaterThan(0.5));
            Assert.That(CToolSweep.Overhang(Turn180(true), minus, 0), Is.EqualTo(right).Within(1e-6));
        }

        [Test]
        public void Overhang_TbtWithZeroTankEqualsTrailed()
        {
            var tbt = User; tbt.IsTBT = true; tbt.TankHitchLength = 0;
            Assert.That(CToolSweep.Overhang(Turn180(), tbt, 0), Is.EqualTo(CToolSweep.Overhang(Turn180(), User, 0)).Within(1e-6));
            tbt.TankHitchLength = -3;
            double o = CToolSweep.Overhang(Turn180(), tbt, 0);
            Assert.That(double.IsNaN(o) || double.IsInfinity(o), Is.False);
            Assert.That(o, Is.GreaterThan(0));
        }

        [Test]
        public void Overhang_FrontRigid_IsFinite()
        {
            double o = CToolSweep.Overhang(Turn180(), Rigid(2, 6), 0);
            Assert.That(double.IsNaN(o) || double.IsInfinity(o), Is.False);
            Assert.That(o, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void Overhang_WideBoom_AtLeastHalfWidth()
        {
            Assert.That(CToolSweep.TurnInset(Rigid(-1, 36), R, Sig, 36, true), Is.GreaterThanOrEqualTo(18));
        }

        [Test]
        public void Overhang_InvalidIsZero()
        {
            Assert.That(CToolSweep.Overhang(Turn180(), Rigid(-1, 0), 0), Is.EqualTo(0));
            Assert.That(CToolSweep.Overhang(Turn180(), Rigid(double.NaN, 8), 0), Is.EqualTo(0));
        }

        [Test]
        public void TurnInset_CoversTheWidePiece()
        {
            double inset = CToolSweep.TurnInset(User, R, Sig, 8, true);
            var piece = CTurnShape.WidePiece(Math.PI / 2, R, Sig, 0.05, false);
            Assert.That(inset, Is.GreaterThanOrEqualTo(CToolSweep.Overhang(piece, User, 0) - 1e-9));
            Assert.That(inset, Is.GreaterThanOrEqualTo(CToolSweep.Overhang(Turn180(), User, 0) - 1e-9));
        }

        [Test]
        public void TurnInset_NaNSigma_UsesCircles()
        {
            double a = CToolSweep.TurnInset(User, R, double.NaN, 8, true);
            Assert.That(a, Is.EqualTo(CToolSweep.TurnInset(User, R, CToolSweep.CircleSigma, 8, false)).Within(1e-9));
            Assert.That(double.IsNaN(a) || double.IsInfinity(a), Is.False);
        }

        [Test]
        public void InsetFor_OffOrKTurnIsZero()
        {
            Assert.That(CToolSweep.InsetFor(false, 0, () => 5), Is.EqualTo(0));
            Assert.That(CToolSweep.InsetFor(true, 1, () => 5), Is.EqualTo(0));
            Assert.That(CToolSweep.InsetFor(true, 0, () => 5), Is.EqualTo(5));
        }

        [Test]
        public void TurnInset_RigidRearSwingsOutOnTheWideTurnExit()
        {
            // 12 m rigid tool 3 m behind: on the exit piece the tractor turns away from the turn line and the tool's
            // rear corner swings out by sqrt(3^2 + 12^2) - 12 = 0.37 m beyond half the width; no omega (huge swath)
            Assert.That(CToolSweep.TurnInset(Rigid(-3, 12), 6, Sig, 500, true), Is.GreaterThan(6.25));
        }

        [Test]
        public void InsetChanged_IgnoresSmallDrift()
        {
            Assert.That(CToolSweep.InsetChanged(3.70, 3.68), Is.False);   // the learned steering rate moves it a little
            Assert.That(CToolSweep.InsetChanged(3.70, 0), Is.True);       // K-turn to U-turn, switch on
            Assert.That(CToolSweep.InsetChanged(0, 3.70), Is.True);
        }

        [Test]
        public void Push_SquareHeadlandIsTheInsetAlongTheTrack()
        {
            CToolSweep.Push(4, 0, Math.PI / 2, out double e, out double n);   // going north, turn line running east
            Assert.That(e, Is.EqualTo(0).Within(1e-9));
            Assert.That(n, Is.EqualTo(4).Within(1e-9));
        }

        [Test]
        public void Push_ObliqueHeadlandKeepsTheInsetSquareToTheLine()
        {
            // the turn line 30 deg off the track: pushed back 8 m along the track = 4 m square to the line
            CToolSweep.Push(4, Math.PI / 2, Math.PI / 2 + Math.PI / 6, out double e, out double n);
            Assert.That(e, Is.EqualTo(8).Within(1e-9));
            Assert.That(n, Is.EqualTo(0).Within(1e-9));
        }

        [Test]
        public void Push_NearlyParallelLineIsCapped()
        {
            CToolSweep.Push(4, 0, 0.01, out double e, out double n);
            Assert.That(Math.Sqrt(e * e + n * n), Is.EqualTo(8).Within(1e-9));   // at most twice the inset
        }

        private static List<vec3> North(double from, double to)
        {
            var line = new List<vec3>();
            for (double y = from; y <= to + 1e-9; y += 0.5) line.Add(new vec3(0, y, 0));
            return line;
        }

        [Test]
        public void CornerTrack_RigidToolCornersAreHalfTheWidthAside()
        {
            var corners = CToolSweep.CornerTrack(North(0, 20), Rigid(-1, 8), 0.2);
            Assert.That(corners.Count, Is.GreaterThan(100));
            foreach (var c in corners) Assert.That(Math.Abs(c.easting), Is.EqualTo(4).Within(1e-6));
        }

        [Test]
        public void CornerTrack_StartsWhereTheShapeStarts()
        {
            // the settling lead-in is not part of the track: the turn's own corners only (and the lead-out)
            var corners = CToolSweep.CornerTrack(North(0, 20), Rigid(-1, 8), 0.2);
            Assert.That(corners[0].northing, Is.EqualTo(-1).Within(0.05));
        }

        [Test]
        public void CornerTrack_LeadOutIsOnlyTheImplementLength()
        {
            // a long made-up straight after the turn would drift off the real next pass on curves: the implement's
            // own length behind the tractor is enough for it to come in line
            var corners = CToolSweep.CornerTrack(North(0, 20), Rigid(-1, 8), 0.2);
            double far = double.MinValue;
            foreach (var c in corners) far = Math.Max(far, c.northing);
            Assert.That(far, Is.LessThanOrEqualTo(20.05));
        }

        [Test]
        public void LateralSpan_IsAcrossTheTravel()
        {
            var path = new List<vec3> { new vec3(3, 0, 0), new vec3(-2, 5, 0), new vec3(7, 9, 0) };
            CToolSweep.LateralSpan(path, 0, out double min, out double max);
            Assert.That(min, Is.EqualTo(-2).Within(1e-9));
            Assert.That(max, Is.EqualTo(7).Within(1e-9));
        }

        // the turn line: a box, x -100..100, y -100..50; the tractor's turn spans x 90..99 (travel north)
        private static readonly List<List<vec3>> Box = new List<List<vec3>> { new List<vec3> {
            new vec3(-100, -100, 0), new vec3(100, -100, 0), new vec3(100, 50, 0), new vec3(-100, 50, 0) } };
        private static bool OutOfBox(vec2 p) => p.easting < -100 || p.easting > 100 || p.northing < -100 || p.northing > 50;
        private static double Short(List<vec2> pts, List<List<vec3>> lines, Func<vec2, bool> isOut, double min = -99, double max = 99)
            => CToolSweep.HoldBackShortfall(pts, lines, 0, min, max, 20, isOut);

        // the same with the corner cut as FixTurnLine does it: a 45 degree chamfer (100,47)-(97,50)
        private static readonly List<List<vec3>> Chamfer = new List<List<vec3>> { new List<vec3> {
            new vec3(-100, -100, 0), new vec3(100, -100, 0), new vec3(100, 47, 0), new vec3(97, 50, 0), new vec3(-100, 50, 0) } };
        private static bool OutOfChamfer(vec2 p) => OutOfBox(p) || p.easting + p.northing > 147;

        [Test]
        public void Shortfall_PastTheEndIsHowFarToHoldBack()
        {
            var pts = new List<vec2> { new vec2(0, 40), new vec2(0, 53), new vec2(10, 51) };
            Assert.That(Short(pts, Box, OutOfBox), Is.EqualTo(3).Within(1e-9));
        }

        [Test]
        public void Shortfall_InsideIsNothing()
        {
            var pts = new List<vec2> { new vec2(0, 40), new vec2(99, 49) };
            Assert.That(Short(pts, Box, OutOfBox), Is.EqualTo(0));
        }

        [Test]
        public void Shortfall_AlongTheSideIsNotTheTurnsDoing()
        {
            // the outermost pass: the implement edge beyond the side turn line, nowhere near the end
            var pts = new List<vec2> { new vec2(101.5, 0), new vec2(101.5, 30) };
            Assert.That(Short(pts, Box, OutOfBox, 90, 99), Is.EqualTo(0));
        }

        [Test]
        public void Shortfall_FieldCornerOnTheOutermostPassStillCounts()
        {
            // beyond the side turn line and 2 m past the end: measured where the tractor turns
            var pts = new List<vec2> { new vec2(101.5, 52) };
            Assert.That(Short(pts, Box, OutOfBox, 90, 99), Is.EqualTo(2).Within(1e-9));
        }

        [Test]
        public void Shortfall_ChamferedCornerShortOfTheEndIsNothing()
        {
            // beside the side turn line, short of the end: the chamfer reached out along itself must not count
            var pts = new List<vec2> { new vec2(100.5, 47) };
            Assert.That(Short(pts, Chamfer, OutOfChamfer, 90, 98), Is.EqualTo(0));
        }

        [Test]
        public void Shortfall_ChamferedCornerPastTheEndCounts()
        {
            // past the end beyond the chamfer: measured at the tractor's outermost x = 98, where the line is y = 49
            var pts = new List<vec2> { new vec2(100.5, 52) };
            Assert.That(Short(pts, Chamfer, OutOfChamfer, 90, 98), Is.EqualTo(3).Within(1e-9));
        }

        [Test]
        public void Shortfall_ObliqueEndIsMeasuredAlongTheTrack()
        {
            // the end line rises 1 in 2 to the east; 1 m above it at x = 10 is 1 m back along a north track
            var slant = new List<List<vec3>> { new List<vec3> {
                new vec3(-100, -100, 0), new vec3(100, -100, 0), new vec3(100, 100, 0), new vec3(-100, 0, 0) } };
            Func<vec2, bool> outside = p => p.northing > 50 + 0.5 * p.easting;
            var pts = new List<vec2> { new vec2(10, 56) };
            Assert.That(Short(pts, slant, outside), Is.EqualTo(1).Within(1e-9));
        }

        [Test]
        public void Shortfall_NaNRangeIsNothing()
        {
            var pts = new List<vec2> { new vec2(0, 53) };
            Assert.That(CToolSweep.HoldBackShortfall(pts, Box, 0, -99, 99, double.NaN, OutOfBox), Is.EqualTo(0));
            Assert.That(CToolSweep.HoldBackShortfall(pts, Box, 0, double.NaN, 99, 20, OutOfBox), Is.EqualTo(0));
        }

        [Test]
        public void CanHoldBackMore_OnlyWithRoomAheadOfTheTractor()
        {
            // the start of the turn 12 m ahead: 3 m more leaves 9 m, fine; 8 m more leaves 4 m, too close to trigger
            Assert.That(CToolSweep.CanHoldBackMore(false, 0, 12, 3), Is.True);
            Assert.That(CToolSweep.CanHoldBackMore(false, 0, 12, 8), Is.False);
            Assert.That(CToolSweep.CanHoldBackMore(false, 3, 50, 1), Is.False);   // 3 rounds done
            Assert.That(CToolSweep.CanHoldBackMore(true, 0, 50, 1), Is.False);    // built the old way
        }

        [Test]
        public void RestoreLastHoldBack_OnceWhenARoundFailed()
        {
            // a further hold-back that cannot be built: go back to the one that built, not to none at all
            Assert.That(CToolSweep.RestoreLastHoldBack(1, false), Is.True);
            Assert.That(CToolSweep.RestoreLastHoldBack(1, true), Is.False);
            Assert.That(CToolSweep.RestoreLastHoldBack(0, false), Is.False);
        }

        [Test]
        public void Judge_AFewCentimetresFits()
        {
            Assert.That(CToolSweep.Judge(0.08, true), Is.EqualTo(CToolSweep.TurnFit.Fits));
            Assert.That(CToolSweep.Judge(0, false), Is.EqualTo(CToolSweep.TurnFit.Fits));
        }

        [Test]
        public void Judge_ShortIsHeldBackMoreWhileItCanBe()
        {
            Assert.That(CToolSweep.Judge(0.5, true), Is.EqualTo(CToolSweep.TurnFit.HoldBackMore));
            Assert.That(CToolSweep.Judge(0.5, false), Is.EqualTo(CToolSweep.TurnFit.DoesNotFit));
        }

        [Test]
        public void HoldBack_DriveAroundOntoTheSameLineIsBuiltTheOldWay()
        {
            // back onto the same line past an island: the headland there lies the other way, the push would point away
            Assert.That(CToolSweep.HoldBackFails(true, true, true, true), Is.True);
        }

        [Test]
        public void HoldBack_AnEndNotFoundOnTheTurnLineIsBuiltTheOldWay()
        {
            Assert.That(CToolSweep.HoldBackFails(true, false, false, true), Is.True);
            Assert.That(CToolSweep.HoldBackFails(true, false, true, false), Is.True);
            Assert.That(CToolSweep.HoldBackFails(true, false, true, true), Is.False);
        }

        [Test]
        public void HoldBack_NoPushKeepsTheOldBehaviour()
        {
            // without a push nothing new may fail: the original builder ignored a missed end lookup
            Assert.That(CToolSweep.HoldBackFails(false, true, false, false), Is.False);
        }

        [Test]
        public void Push_NoInsetNoPush()
        {
            CToolSweep.Push(0, 1, 2, out double e, out double n);
            Assert.That(e, Is.EqualTo(0));
            Assert.That(n, Is.EqualTo(0));
            CToolSweep.Push(double.NaN, 1, 2, out e, out n);
            Assert.That(e, Is.EqualTo(0));
            Assert.That(n, Is.EqualTo(0));
        }
    }
}
