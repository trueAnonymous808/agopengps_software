using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AgOpenGPS.Tests
{
    public class TurnHeadlandTests
    {
        // a closed fence through the corners, a point every metre, each heading the way to the next point
        // (counter-clockwise for the outer boundary, as the program keeps it: inward is to the left)
        private static List<vec3> Fence(params double[] corners)
        {
            var pts = new List<vec3>();
            int n = corners.Length / 2;
            for (int c = 0; c < n; c++)
            {
                double e0 = corners[2 * c], n0 = corners[2 * c + 1];
                double e1 = corners[2 * ((c + 1) % n)], n1 = corners[2 * ((c + 1) % n) + 1];
                double len = Math.Sqrt((e1 - e0) * (e1 - e0) + (n1 - n0) * (n1 - n0));
                double h = Math.Atan2(e1 - e0, n1 - n0);
                if (h < 0) h += 2 * Math.PI;
                int steps = (int)Math.Round(len);
                for (int s = 0; s < steps; s++)
                    pts.Add(new vec3(e0 + (e1 - e0) * s / steps, n0 + (n1 - n0) * s / steps, h));
            }
            return pts;
        }

        // 100 m wide, 200 m long, the lines run north
        private static List<vec3> Field() => Fence(0, 0, 100, 0, 100, 200, 0, 200);

        [Test]
        public void Width_RoundsUpToWholeImplementWidths()
        {
            Assert.That(CTurnHeadland.Width(14.5, 8), Is.EqualTo(16).Within(1e-9));
            Assert.That(CTurnHeadland.Width(16, 8), Is.EqualTo(16).Within(1e-9));
            Assert.That(CTurnHeadland.Width(17.4, 8), Is.EqualTo(24).Within(1e-9));
            Assert.That(CTurnHeadland.Width(3, 8), Is.EqualTo(8).Within(1e-9));
        }

        [Test]
        public void Width_NothingUntilATurnWasSeen()
        {
            Assert.That(CTurnHeadland.Width(0, 8), Is.EqualTo(0));
            Assert.That(CTurnHeadland.Width(12, 0), Is.EqualTo(0));
        }

        [Test]
        public void Learn_KeepsTheDeepestTurnStart()
        {
            Assert.That(CTurnHeadland.Learn(14.5, 12), Is.EqualTo(14.5));
            Assert.That(CTurnHeadland.Learn(14.5, 17.4), Is.EqualTo(17.4));
            Assert.That(CTurnHeadland.Learn(0, 9), Is.EqualTo(9));
        }

        [Test]
        public void Learn_IgnoresWhatIsNoHeadlandTurn()
        {
            Assert.That(CTurnHeadland.Learn(10, double.NaN), Is.EqualTo(10));
            Assert.That(CTurnHeadland.Learn(10, double.PositiveInfinity), Is.EqualTo(10));
            Assert.That(CTurnHeadland.Learn(10, -1), Is.EqualTo(10));
            Assert.That(CTurnHeadland.Learn(10, CTurnHeadland.MaxNeedM + 1), Is.EqualTo(10));
        }

        [Test]
        public void IsEndEdge_AcrossTheLinesOnly()
        {
            double north = 0, deg = Math.PI / 180;
            Assert.That(CTurnHeadland.IsEndEdge(90 * deg, north), Is.True);
            Assert.That(CTurnHeadland.IsEndEdge(270 * deg, north), Is.True);
            Assert.That(CTurnHeadland.IsEndEdge(60 * deg, north), Is.True);
            Assert.That(CTurnHeadland.IsEndEdge(0, north), Is.False);
            Assert.That(CTurnHeadland.IsEndEdge(180 * deg, north), Is.False);
            Assert.That(CTurnHeadland.IsEndEdge(30 * deg, north), Is.False);
            Assert.That(CTurnHeadland.IsEndEdge(200 * deg, north), Is.False);
        }

        [Test]
        public void DepartureIndex_LastPointStillOnTheLine()
        {
            // 10 m straight north, then bending away east
            var path = new List<vec3>();
            for (int i = 0; i <= 10; i++) path.Add(new vec3(50, 150 + i, 0));
            for (int i = 1; i <= 10; i++) path.Add(new vec3(50 + 0.05 * i * i, 160 + i, 0.1 * i));
            int k = CTurnHeadland.DepartureIndex(path, CTurnHeadland.StraightOffLine(path[0], 0));
            // 0.05*1=0.05 and 0.05*4=0.2: the second bent point is the first one off the line
            Assert.That(k, Is.EqualTo(11));
        }

        [Test]
        public void DepartureIndex_AlongACurvedLine()
        {
            // the guidance line bends gently; the path follows it, then leaves it
            var line = new List<vec3>();
            for (int i = 0; i <= 60; i++) line.Add(new vec3(0.002 * i * i, i, 0));
            var path = new List<vec3>();
            for (int i = 10; i <= 30; i++) path.Add(line[i]);
            for (int i = 1; i <= 5; i++) path.Add(new vec3(line[30 + i].easting + 0.5 * i, 30 + i, 0));
            int k = CTurnHeadland.DepartureIndex(path, p => CTurnHeadland.PolylineDistance(line, p));
            Assert.That(k, Is.EqualTo(20), "the bend of the line itself is not a departure");
        }

        [Test]
        public void Fits_StartInsideTheStripWithALittleSlack()
        {
            Assert.That(CTurnHeadland.Fits(14.4, 16), Is.True);
            Assert.That(CTurnHeadland.Fits(16.2, 16), Is.True);
            Assert.That(CTurnHeadland.Fits(17, 16), Is.False);
            Assert.That(CTurnHeadland.Fits(25.6, 0), Is.True, "no strip yet: every turn fits");
            Assert.That(CTurnHeadland.Fits(double.MaxValue, 16), Is.True, "not measurable: not refused");
        }

        [Test]
        public void Slower_StepsDownToTheSlowestTurn()
        {
            Assert.That(CTurnHeadland.Slower(4.0), Is.EqualTo(3.4).Within(1e-9));
            Assert.That(CTurnHeadland.Slower(CTurnShape.MinSpeedMs), Is.NaN, "no slower turn left");
            Assert.That(CTurnHeadland.Slower(CTurnShape.MinSpeedMs * 1.05), Is.EqualTo(CTurnShape.MinSpeedMs).Within(1e-9));
        }

        [Test]
        public void Capped_NeverFasterThanTheCap()
        {
            Assert.That(CTurnHeadland.Capped(4.5, 3.0), Is.EqualTo(3.0));
            Assert.That(CTurnHeadland.Capped(2.5, 3.0), Is.EqualTo(2.5));
            Assert.That(CTurnHeadland.Capped(4.5, double.NaN), Is.EqualTo(4.5));
        }


        private static bool Near(double a, double b) => Math.Abs(a - b) < 0.01;

        // an L: the lower left part is 40 m wide, the upper part 100 m; the step at 60 m ends the passes right of it
        private static List<vec3> LField() => Fence(0, 0, 40, 0, 40, 60, 100, 60, 100, 100, 0, 100);

        private static CTurnStrip Strip(List<vec3> fence, double width)
        {
            var s = new CTurnStrip();
            s.Build(new List<List<vec3>> { fence }, 0, width);
            return s;
        }

        [Test]
        public void Strip_CutsTheFieldEndsOnly()
        {
            CTurnStrip s = Strip(Field(), 16);
            Assert.That(s.InStrip(50, 100), Is.False, "middle of the field");
            Assert.That(s.InStrip(2, 100), Is.False, "a pass along the side is worked");
            Assert.That(s.InStrip(98, 100), Is.False, "the other side too");
            Assert.That(s.InStrip(50, 17), Is.False, "just past the line at the south end");
            Assert.That(s.InStrip(50, 190), Is.True, "north end");
            Assert.That(s.InStrip(50, 15), Is.True, "south end");
            Assert.That(s.InStrip(2, 195), Is.True, "the corner");
            Assert.That(s.InStrip(1, 3), Is.True, "the corner along the side");
        }

        [Test]
        public void Strip_EdgeIsAStraightLineAtTheWidth()
        {
            CTurnStrip s = Strip(Field(), 16);
            for (double e = 1; e < 100; e += 7)
            {
                Assert.That(s.InStrip(e, 183.5), Is.False, "worked just before the line at " + e);
                Assert.That(s.InStrip(e, 184.5), Is.True, "left for the turns just past it at " + e);
                Assert.That(s.InStrip(e, 16.5), Is.False, "south end at " + e);
                Assert.That(s.InStrip(e, 15.5), Is.True);
            }
        }

        [Test]
        public void Strip_NoOverhangPastAStep()
        {
            CTurnStrip s = Strip(LField(), 10);
            Assert.That(s.InStrip(35, 65), Is.False, "left of the step the passes run on to the south end");
            Assert.That(s.InStrip(39, 62), Is.False);
            Assert.That(s.InStrip(41, 62), Is.True, "right of the step the passes end at it");
            Assert.That(s.InStrip(45, 65), Is.True);
            Assert.That(s.InStrip(45, 71), Is.False);
            Assert.That(s.InStrip(35, 95), Is.True, "north end");
            Assert.That(s.InStrip(35, 5), Is.True, "south end");
        }

        [Test]
        public void Strip_CutLinesStayOverTheirOwnEnd()
        {
            List<vec3> cut = Strip(LField(), 10).CutPoints;
            Assert.That(cut.Count, Is.GreaterThan(0));
            foreach (vec3 p in cut)
            {
                bool south = Near(p.northing, 10) && p.easting > -0.01 && p.easting < 40.01;
                bool step = Near(p.northing, 70) && p.easting > 39.99 && p.easting < 100.01;
                bool north = Near(p.northing, 90) && p.easting > -0.01 && p.easting < 100.01;
                Assert.That(south || step || north, Is.True, "cut point at " + p.easting + ", " + p.northing);
            }
        }

        [Test]
        public void Strip_ObliqueEndMeasuredSquareToTheEnd()
        {
            // the north end rises 20 m over the 100 m: about 11 degrees off square to the lines
            CTurnStrip s = Strip(Fence(0, 0, 100, 0, 100, 120, 0, 100), 10);
            double along = 10 / Math.Cos(Math.Atan(0.2));   // 10.2 m along the line
            Assert.That(s.InStrip(50, 110 - along + 0.2), Is.True);
            Assert.That(s.InStrip(50, 110 - along - 0.2), Is.False);
        }

        [Test]
        public void StartDepth_ToTheEndTheLineRunsInto()
        {
            CTurnStrip s = Strip(LField(), 0);
            Assert.That(s.StartDepth(45, 65), Is.EqualTo(5).Within(0.01));
            Assert.That(s.StartDepth(35, 65), Is.EqualTo(35).Within(0.01), "the north end, not the step beside it");
            Assert.That(Strip(Field(), 0).StartDepth(50, 180), Is.EqualTo(20).Within(0.01));
        }

        [Test]
        public void PassLines_OnePerFieldEndHalfASwathIn()
        {
            List<CTurnStrip.PassLine> lines = Strip(Field(), 16).EndPassLines(8);
            Assert.That(lines.Count, Is.EqualTo(2));
            foreach (var l in lines)
            {
                Assert.That(l.IsStraight, Is.True);
                Assert.That(l.Points.Count, Is.EqualTo(2));
                double n = l.Points[0].northing;
                Assert.That(Near(n, 4) || Near(n, 196), Is.True, "half a swath in from the end, at " + n);
                Assert.That(l.Points[1].northing, Is.EqualTo(n).Within(0.01), "parallel to the end");
                Assert.That(Math.Abs(l.Points[1].easting - l.Points[0].easting), Is.GreaterThan(90), "along the whole end");
            }
        }

        [Test]
        public void PassLines_TheStepGetsItsOwn()
        {
            List<CTurnStrip.PassLine> lines = Strip(LField(), 10).EndPassLines(5);
            Assert.That(lines.Count, Is.EqualTo(3));
            var ns = new List<double>();
            foreach (var l in lines) ns.Add(Math.Round(l.Points[0].northing, 1));
            ns.Sort();
            Assert.That(ns, Is.EqualTo(new List<double> { 2.5, 62.5, 97.5 }));
        }

        [Test]
        public void PassLines_IrregularEndIsACurve()
        {
            // the north end bends in the middle
            List<CTurnStrip.PassLine> lines = Strip(Fence(0, 0, 100, 0, 100, 200, 50, 190, 0, 200), 16).EndPassLines(8);
            CTurnStrip.PassLine north = lines.Find(l => l.Points[0].northing > 100);
            Assert.That(north, Is.Not.Null);
            Assert.That(north.IsStraight, Is.False);
            Assert.That(north.Points.Count, Is.GreaterThan(10));
        }

        [Test]
        public void PassLines_NoneWithoutAStrip()
        {
            Assert.That(Strip(Field(), 0).EndPassLines(8).Count, Is.EqualTo(0));
        }

        [Test]
        public void Parallel_EitherWay()
        {
            double deg = Math.PI / 180;
            Assert.That(CTurnHeadland.IsParallel(10 * deg, 190 * deg), Is.True);
            Assert.That(CTurnHeadland.IsParallel(10 * deg, 15 * deg), Is.True);
            Assert.That(CTurnHeadland.IsParallel(10 * deg, 100 * deg), Is.False);
            Assert.That(CTurnHeadland.IsParallel(10 * deg, double.NaN), Is.True, "no strip direction yet");
        }

        [Test]
        public void DistanceToCut_AheadAlongTheLine()
        {
            CTurnStrip s = Strip(Field(), 16);
            Assert.That(s.DistanceToCut(50, 100, 0), Is.EqualTo(84).Within(0.01), "driving north: the line at 184");
            Assert.That(s.DistanceToCut(50, 100, Math.PI), Is.EqualTo(84).Within(0.01), "driving south: the line at 16");
            Assert.That(s.DistanceToCut(50, 100, 0.3), Is.EqualTo(84).Within(0.01), "a little off the line's heading");
            Assert.That(s.DistanceToCut(50, 190, 0), Is.EqualTo(-6).Within(0.01), "already past the line");
            Assert.That(Strip(LField(), 10).DistanceToCut(35, 65, 0), Is.EqualTo(25).Within(0.01));
            Assert.That(Strip(LField(), 10).DistanceToCut(35, 65, Math.PI), Is.EqualTo(55).Within(0.01), "past the step to the south end");
            Assert.That(Strip(Field(), 0).DistanceToCut(50, 100, 0), Is.NaN, "no strip");
        }

        [Test]
        public void DistanceToCut_LeavingTheStripIsTheNearLine()
        {
            CTurnStrip s = Strip(Field(), 16);
            Assert.That(s.DistanceToCut(50, 5, 0), Is.EqualTo(11).Within(0.01), "out of the south strip: the line starts at 16, not at the far end");
            Assert.That(s.DistanceToCut(50, 195, Math.PI), Is.EqualTo(11).Within(0.01), "out of the north strip");
            Assert.That(s.DistanceToCut(50, 5, Math.PI), Is.EqualTo(-11).Within(0.01), "into the south end: past its line");
        }

        [Test]
        public void DistanceOutOfStrip_SignedToTheLineBehind()
        {
            CTurnStrip s = Strip(Field(), 16);
            Assert.That(s.DistanceOutOfStrip(50, 4, 0), Is.EqualTo(12).Within(0.01));
            Assert.That(s.DistanceOutOfStrip(50, 20, 0), Is.EqualTo(-4).Within(0.01), "already out: negative");
            Assert.That(Strip(Field(), 0).DistanceOutOfStrip(50, 4, 0), Is.NaN);
        }

        [Test]
        public void PathLengthFrom_TheRestOfTheTurn()
        {
            var path = new List<vec3> { new vec3(0, 0, 0), new vec3(0, 10, 0), new vec3(10, 10, 0), new vec3(10, 0, 0) };
            Assert.That(CTurnHeadland.PathLengthFrom(path, 0), Is.EqualTo(30).Within(1e-9));
            Assert.That(CTurnHeadland.PathLengthFrom(path, 1), Is.EqualTo(20).Within(1e-9));
            Assert.That(CTurnHeadland.PathLengthFrom(path, 3), Is.EqualTo(0));
            Assert.That(CTurnHeadland.PathLengthFrom(path, -2), Is.EqualTo(30).Within(1e-9));
            Assert.That(CTurnHeadland.PathLengthFrom(null, 0), Is.EqualTo(0));
        }

        [Test]
        public void Strip_NoneWithoutAWidth()
        {
            CTurnStrip s = Strip(Field(), 0);
            Assert.That(s.HasCut, Is.False);
            Assert.That(s.InStrip(50, 199), Is.False);
        }

        // the headings as the program keeps them on a fence: each point the way from the one before to the one after
        private static List<vec3> Averaged(List<vec3> fence)
        {
            var pts = new List<vec3>();
            int n = fence.Count;
            for (int i = 0; i < n; i++)
            {
                vec3 prev = fence[(i + n - 1) % n], next = fence[(i + 1) % n];
                double h = Math.Atan2(next.easting - prev.easting, next.northing - prev.northing);
                if (h < 0) h += 2 * Math.PI;
                pts.Add(new vec3(fence[i].easting, fence[i].northing, h));
            }
            return pts;
        }

        [Test]
        public void Strip_CornerPointHeadingsDoNotBendTheCutLine()
        {
            // the east side leans out: the corner point's heading is between the end and the side
            CTurnStrip s = Strip(Averaged(Fence(0, 0, 100, 0, 120, 200, 0, 200)), 16);
            Assert.That(s.CutPoints.Count, Is.GreaterThan(0));
            foreach (vec3 p in s.CutPoints)
                Assert.That(Near(p.northing, 16) || Near(p.northing, 184), Is.True, "cut point at " + p.easting + ", " + p.northing);
            Assert.That(s.InStrip(100.3, 20), Is.False, "the side by the corner is worked past the cut line");
        }

        [Test]
        public void IsAcross_OnlyOnceTheStripIsSet()
        {
            Assert.That(CTurnHeadland.IsAcross(Math.PI / 2, 0, false), Is.False, "no depth yet: the strip follows the line");
            Assert.That(CTurnHeadland.IsAcross(Math.PI / 2, 0, true), Is.True);
            Assert.That(CTurnHeadland.IsAcross(Math.PI, 0, true), Is.False, "the same lines driven the other way");
            Assert.That(CTurnHeadland.IsAcross(Math.PI / 2, double.NaN, true), Is.False);
        }

        [Test]
        public void StepPasses_WholeImplementWidthsByHand()
        {
            Assert.That(CTurnHeadland.StepPasses(0, 8, 1), Is.EqualTo(8).Within(1e-9), "from automatic: one pass");
            Assert.That(CTurnHeadland.StepPasses(16, 8, 1), Is.EqualTo(24).Within(1e-9));
            Assert.That(CTurnHeadland.StepPasses(14.5, 8, -1), Is.EqualTo(8).Within(1e-9), "a learnt depth counts as its whole passes");
            Assert.That(CTurnHeadland.StepPasses(8, 8, -1), Is.EqualTo(0), "below one pass: automatic again");
            Assert.That(CTurnHeadland.StepPasses(0, 8, -1), Is.EqualTo(0));
            Assert.That(CTurnHeadland.StepPasses(56, 8, 1), Is.EqualTo(56).Within(1e-9), "never deeper than a headland turn can be");
            Assert.That(CTurnHeadland.StepPasses(16, 0, 1), Is.EqualTo(16), "no implement width: unchanged");
            Assert.That(CTurnHeadland.Width(CTurnHeadland.StepPasses(16, 8, 1), 8), Is.EqualTo(24).Within(1e-9), "the strip is exactly those passes");
        }
    }
}
