using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AgOpenGPS.Tests
{
    public class FieldPlannerTests
    {
        private static PlanSetup Setup(PlanTestField f, double swath, double radius, PlanHeadland hd, PlanOrder order)
        {
            return new PlanSetup
            {
                Fence = f.Fence,
                Obstacles = f.Obstacles,
                SwathM = swath,
                RadiusM = radius,
                TurnLineM = 3,
                InsetM = 2,
                Headland = hd,
                Order = order,
                Near = f.Fence[0],
            };
        }

        // ---------------- geometry ----------------

        [Test]
        public void Inset_RectangleAllAround()
        {
            var r = CPlanGeometry.Inset(PlanTestFields.Poly(0, 0, 100, 0, 100, 50, 0, 50), 10);
            Assert.That(r, Is.Not.Null);
            Assert.That(CPlanGeometry.Area(r), Is.EqualTo(80 * 30).Within(1e-6));
        }

        [Test]
        public void Inset_EndsOnly()
        {
            // the east and west sides (edges 1 and 3) moved in, the long sides not
            var r = CPlanGeometry.Inset(PlanTestFields.Poly(0, 0, 100, 0, 100, 50, 0, 50), new double[] { 0, 12, 0, 12 });
            Assert.That(CPlanGeometry.Area(r), Is.EqualTo(76 * 50).Within(1e-6));
            Assert.That(r.Min(p => p.easting), Is.EqualTo(12).Within(1e-9));
            Assert.That(r.Max(p => p.easting), Is.EqualTo(88).Within(1e-9));
        }

        [Test]
        public void Inset_InnerCornerIsRounded()
        {
            // an L: the headland pass goes round the inner corner, so the line inside it does too
            var l = PlanTestFields.Poly(0, 0, 100, 0, 100, 40, 40, 40, 40, 100, 0, 100);
            var r = CPlanGeometry.Inset(l, 10);
            Assert.That(r, Is.Not.Null);
            // every point of the moved line is at least 10 m from the boundary, and the inner corner's arc 10 m from it
            foreach (vec2 p in CPlanGeometry.Densify(r, 1))
            {
                double d = double.MaxValue;
                for (int i = 0; i < l.Count; i++) d = Math.Min(d, CPlanGeometry.SegmentDistance(l[i], l[(i + 1) % l.Count], p.easting, p.northing));
                Assert.That(d, Is.GreaterThanOrEqualTo(10 - 1e-6));
                Assert.That(d, Is.LessThan(10 * Math.Sqrt(2) + 1e-6));
            }
            // the arc is on the field side of the corner (the inner corner is at 40,40; the field lies below and left of it)
            Assert.That(r.Any(p => CPlanGeometry.Dist(p, new vec2(40, 40)) < 10.1 && p.easting < 39.5 && p.northing < 39.5), Is.True);
        }

        [Test]
        public void Inset_TooWideIsNull()
        {
            Assert.That(CPlanGeometry.Inset(PlanTestFields.Poly(0, 0, 100, 0, 100, 30, 0, 30), 16), Is.Null);
        }

        [Test]
        public void Inset_NegativeGrowsAndRounds()
        {
            var sq = PlanTestFields.Poly(0, 0, 10, 0, 10, 10, 0, 10);
            var r = CPlanGeometry.Inset(sq, -5);
            // a square grown by 5 with round corners: 100 + 4*50 + 25 pi (the arcs are drawn with chords: a little less)
            Assert.That(CPlanGeometry.Area(r), Is.EqualTo(100 + 200 + 25 * Math.PI).Within(3));
        }

        [Test]
        public void Inset_ClockwiseRingIsTurned()
        {
            var cw = PlanTestFields.Poly(0, 0, 0, 50, 100, 50, 100, 0);
            var r = CPlanGeometry.Inset(CPlanGeometry.Ccw(cw), 10);
            Assert.That(CPlanGeometry.Area(r), Is.EqualTo(80 * 30).Within(1e-6));
        }

        [Test]
        public void Clip_HoleSplitsTheLine()
        {
            var outer = PlanTestFields.Poly(0, 0, 100, 0, 100, 100, 0, 100);
            var hole = PlanTestFields.Poly(40, 40, 60, 40, 60, 60, 40, 60);
            var t = CPlanGeometry.Clip(new List<IList<vec2>> { outer, hole }, new vec2(50, 0), 0);
            Assert.That(t, Is.EqualTo(new List<double> { 0, 40, 60, 100 }).Within(1e-9));
        }

        // ---------------- turns ----------------

        [Test]
        public void BlockOrder_MatchesTheAlternatingSkip()
        {
            // the program's alternating skip 3: the first block 0..5, then 6..10, 11..15 ...
            var order = CFieldPlanner.BlockOrder(3, 16);
            Assert.That(order, Is.EqualTo(new List<int> { 0, 3, 1, 4, 2, 5, 8, 6, 9, 7, 10, 13, 11, 14, 12, 15 }));
        }

        [Test]
        public void BlockOrder_StopsWhereTheFieldEnds()
        {
            var order = CFieldPlanner.BlockOrder(3, 8);
            Assert.That(order.Distinct().Count(), Is.EqualTo(order.Count));
            Assert.That(order.All(i => i >= 0 && i < 8), Is.True);
            Assert.That(order.Take(6), Is.EqualTo(new[] { 0, 3, 1, 4, 2, 5 }));
        }

        [Test]
        public void BlockSkip_SmallerMoveIsAUTurn()
        {
            int k = CFieldPlanner.BlockSkip(3, 6, double.NaN);
            Assert.That(CTurnShape.UseWideTurn((k - 1) * 3, 6, 1.0 / 36, true), Is.True);
            Assert.That(CTurnShape.UseWideTurn((k - 2) * 3, 6, 1.0 / 36, true), Is.False);
        }

        [Test]
        public void WideU_EndsOnTheLine()
        {
            var u = CFieldPlanner.WideU(20, 6, 1.0 / 36, Math.PI / 2, false);
            vec3 last = u[u.Count - 1];
            Assert.That(last.easting, Is.EqualTo(20).Within(0.05));
            Assert.That(Math.Abs(Math.Cos(last.heading) + 1), Is.LessThan(1e-6));   // heading south
            var l = CFieldPlanner.WideU(20, 6, 1.0 / 36, Math.PI / 2, true);
            Assert.That(l[l.Count - 1].easting, Is.EqualTo(-20).Within(0.05));
        }

        [Test]
        public void EndNeed_SquareEndIsTheTurnsDepth()
        {
            var omega = CTurnShape.Omega(3, 6, 1.0 / 36, 0.2, false);
            double depth = omega.Max(p => p.northing);
            double need = CFieldPlanner.EndNeed(omega, 0, Math.PI / 2, 3, 2);
            Assert.That(need, Is.EqualTo(3 + 2 + depth).Within(1e-9));
        }

        [Test]
        public void EndNeed_SkewedEndNeedsMore()
        {
            var omega = CTurnShape.Omega(3, 6, 1.0 / 36, 0.2, false);
            double square = CFieldPlanner.EndNeed(omega, 0, Math.PI / 2, 3, 2);
            double skew = Math.Max(CFieldPlanner.EndNeed(omega, 0, Math.PI / 2 + 0.5, 3, 2), CFieldPlanner.EndNeed(omega, 0, Math.PI / 2 - 0.5, 3, 2));
            // the need is square to the end: along the passes (where the turn starts) it is more
            Assert.That(skew / Math.Cos(0.5), Is.GreaterThan(square + 0.5));
        }

        // ---------------- plans ----------------

        [Test]
        public void Candidates_RectangleRunsAlongTheLongSide()
        {
            var f = PlanTestFields.All().First(x => x.Name == "Rectangle");
            var c = CFieldPlanner.Candidates(Setup(f, 6, 6.5, PlanHeadland.Ends, PlanOrder.NextPass));
            Assert.That(c.Count, Is.GreaterThan(1));
            Assert.That(Math.Abs(Math.Cos(c[0].Heading)), Is.LessThan(1e-6), "east-west passes: fewer turns");
            Assert.That(c[0].AlongSide, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void Candidates_TurnedFieldFollowsItsSide()
        {
            var f = PlanTestFields.All().First(x => x.Name == "Turned37");
            var c = CFieldPlanner.Candidates(Setup(f, 6, 6.5, PlanHeadland.Ends, PlanOrder.NextPass));
            // the long side runs at 90 - 37 = 53 degrees (clockwise from north)
            Assert.That(CFieldPlanner.AngleBetweenLines(c[0].Heading, 53 * Math.PI / 180), Is.LessThan(1e-6));
        }

        [Test]
        public void Plan_AllAroundHasNoSidePassesAndRings()
        {
            var f = PlanTestFields.All().First(x => x.Name == "Rectangle");
            var r = CFieldPlanner.Plan(Setup(f, 6, 6.5, PlanHeadland.AllAround, PlanOrder.NextPass), Math.PI / 2);
            Assert.That(r.Ok, Is.True);
            Assert.That(r.SideStart + r.SideFar, Is.EqualTo(0));
            Assert.That(r.Rings, Is.GreaterThan(0));
            Assert.That(r.RingLines.Count, Is.EqualTo(r.Rings));
            Assert.That(r.HeadlandM, Is.EqualTo(r.Rings * 6).Within(1e-9));
        }

        [Test]
        public void Plan_BlocksUseUTurnsAndAShallowerStrip()
        {
            var f = PlanTestFields.All().First(x => x.Name == "Rectangle");
            var next = CFieldPlanner.Plan(Setup(f, 3, 6, PlanHeadland.Ends, PlanOrder.NextPass), Math.PI / 2);
            var blocks = CFieldPlanner.Plan(Setup(f, 3, 6, PlanHeadland.Ends, PlanOrder.Blocks), Math.PI / 2);
            Assert.That(next.Wide, Is.False);
            Assert.That(blocks.Wide, Is.True);
            Assert.That(blocks.Skip, Is.GreaterThan(2));
            // the U-turns need no omega room: fewer side passes than the next-pass plan
            Assert.That(blocks.SideStart + blocks.SideFar, Is.LessThanOrEqualTo(next.SideStart + next.SideFar));
            Assert.That(blocks.HeadlandM, Is.LessThanOrEqualTo(next.HeadlandM));
        }

        [Test]
        public void Plan_LeftoverAtStartMovesTheFirstPass()
        {
            var f = PlanTestFields.All().First(x => x.Name == "Rectangle");
            var s = Setup(f, 7, 6.5, PlanHeadland.Ends, PlanOrder.NextPass);
            s.SidePasses = false;
            var far = CFieldPlanner.Plan(s, Math.PI / 2);
            s.LeftoverAtStart = true;
            var start = CFieldPlanner.Plan(s, Math.PI / 2);
            Assert.That(far.LeftoverM, Is.GreaterThan(0.1));
            Assert.That(Math.Abs(start.Lanes[0].Cross - far.Lanes[0].Cross), Is.EqualTo(far.LeftoverM).Within(1e-9));
        }

        [Test]
        public void Plan_ChosenSidesWithoutTheEndsIsAProblem()
        {
            var f = PlanTestFields.All().First(x => x.Name == "Rectangle");
            var s = Setup(f, 6, 6.5, PlanHeadland.Chosen, PlanOrder.NextPass);
            s.ChosenSides.Add(0);   // the south side only: the passes east-west end on the east and west sides
            var r = CFieldPlanner.Plan(s, Math.PI / 2);
            Assert.That(r.Problems, Does.Contain("Field ends without headland: the turns there will not fit"));
        }

        // ---------------- every test field ----------------

        private static IEnumerable<TestCaseData> Matrix()
        {
            foreach (PlanTestField f in PlanTestFields.All())
                foreach (var imp in PlanTestFields.Implements)
                    foreach (PlanHeadland hd in new[] { PlanHeadland.Ends, PlanHeadland.AllAround, PlanHeadland.Auto })
                        foreach (PlanOrder order in new[] { PlanOrder.NextPass, PlanOrder.Blocks })
                            yield return new TestCaseData(f, imp.name, imp.swath, imp.radius, hd, order).SetName($"Plan_{f.Name}_{imp.name}_{hd}_{order}");
        }

        [TestCaseSource(nameof(Matrix))]
        public void Plan_EveryFieldWorks(PlanTestField f, string implement, double swath, double radius, PlanHeadland hd, PlanOrder order)
        {
            PlanSetup s = Setup(f, swath, radius, hd, order);
            List<PlanResult> c = CFieldPlanner.Candidates(s);
            if ((f.Name == "Tiny" && (swath >= 9 || hd != PlanHeadland.Ends)) || (f.Name == "NarrowStrip" && hd == PlanHeadland.AllAround))
            {
                Assert.Pass("too small for this implement: " + (c.Count == 0 ? "no plan" : c[0].Problems.FirstOrDefault()));
                return;
            }
            Assert.That(c.Count, Is.GreaterThan(0), "no plan");
            PlanResult r = c[0];
            Assert.That(r.Ok, Is.True);

            double missed = CPlanCheck.MissedM2(s, r);
            List<TurnCheck> turns = CPlanCheck.Turns(s, r);
            int bad = turns.Count(t => !t.Fits && !t.OneSided && !t.Break && !t.Bare);
            int breaks = turns.Count(t => t.Break);
            int oneSided = turns.Count(t => t.OneSided);
            string line = $"{f.Name,-14}{implement,-11}{hd,-10}{order,-9} hd {r.Heading * 180 / Math.PI,5:0}° lanes {r.MainLanes,3}+{r.SideStart}/{r.SideFar} "
                + $"headland {r.HeadlandM,5:0.0} m ({r.Rings}) turns {turns.Count,4} bad {bad,3} one-sided {oneSided,3} missed {missed,7:0.0} m² "
                + $"min {r.Minutes,6:0.0} as {r.Headland} breaks {breaks} bare {r.BareEnds} skip {r.Skip} manual {r.BlockManualLanes} {string.Join("; ", r.Problems)}";
            TestContext.Out.WriteLine(line);
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "planreport-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".txt"), line + Environment.NewLine);
            foreach (TurnCheck t in turns.Where(t => !t.Fits && !t.OneSided && !t.Break && !t.Bare).Take(4))
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "planreport-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".txt"), $"   bad turn {t.FromLane}->{t.ToLane} {(t.PlusEnd ? "+" : "-")} at {t.At.easting:0.0},{t.At.northing:0.0} short {t.StartShortM:0.00}" + Environment.NewLine);

            // what the plan says it leaves out (tips too short for a pass) may stay uncovered, nothing more
            Assert.That(missed, Is.LessThan(Math.Max(1, 0.001 * r.FieldHa * 10000) + r.LeftOutM2), "uncovered area");
            // the plan says how many turns do not fit; the default plan (Auto headland, next pass) has none
            Assert.That(bad, Is.EqualTo(r.BadTurns), "turns that do not fit, not counted by the plan");
            if (hd == PlanHeadland.Auto && order == PlanOrder.NextPass) Assert.That(bad, Is.EqualTo(0), "turns that do not fit");
        }
    }
}
