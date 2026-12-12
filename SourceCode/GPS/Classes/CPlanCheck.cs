using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS
{
    /// <summary>One turn of a plan driven on the field: where, and whether it fits.</summary>
    public sealed class TurnCheck
    {
        public int FromLane, ToLane;     // lane indexes (PlanLane.Index)
        public bool PlusEnd;             // at the end the heading points to
        public vec2 At;                  // where the turn leaves the pass
        public bool Fits;                // the planned turn fits: inside the turn line, starting past the headland line
        public bool OneSided;            // it does not, but the one-sided omega does
        public bool Break;               // the next pass does not start beside this one (inner corner): driven by hand
        public bool Bare;                // a pass ends on a side without headland here (the plan says so): no room to turn
        public double StartShortM;       // how far before the headland line it has to start (m, 0 when it fits)
        public List<vec3> Path;          // the turn that fits (or the planned one where it would have to start)
    }

    /// <summary>
    /// The plan checked the way the tractor would drive it: every turn placed as deep as the turn line lets it (the
    /// program pushes its turns to touch the line), and the coverage of the field by the passes and the headland.
    /// </summary>
    public static class CPlanCheck
    {
        public const double SlackM = CTurnHeadland.FitSlackM;
        public const double LineGiveM = 0.05;

        /// <summary>The turns between the passes in the plan's order, at both ends (the first pass may go either way).</summary>
        public static List<TurnCheck> Turns(PlanSetup s, PlanResult r)
        {
            var list = new List<TurnCheck>();
            if (r == null || !r.Ok) return list;
            // a few cm of give: a pass exactly on the turn line (tractor half a width in) still turns
            List<vec2> turnArea = CPlanGeometry.Inset(r.Fence, Math.Max(0.01, s.TurnLineM - LineGiveM));
            if (turnArea == null) return list;
            var noGo = new List<List<vec2>>();
            foreach (List<vec2> ob in s.Obstacles)
            {
                if (ob == null || ob.Count < 3) continue;
                List<vec2> o = CPlanGeometry.Ccw(CFieldPlan.Simplify(CPlanGeometry.Ccw(ob), CFieldPlanner.ToleranceM));
                noGo.Add(CPlanGeometry.Inset(o, -Math.Max(0.01, s.TurnLineM - LineGiveM)) ?? o);
            }
            bool Inside(double e, double n)
            {
                if (!CPlanGeometry.Contains(turnArea, e, n)) return false;
                foreach (List<vec2> o in noGo) if (CPlanGeometry.Contains(o, e, n)) return false;
                return true;
            }

            List<PlanLane> main = r.Lanes.Where(l => !l.IsSide && l.Pieces.Count >= 2).ToList();
            var moves = new List<(PlanLane, PlanLane)>();
            if (s.Order == PlanOrder.Blocks)
            {
                List<int> order = CFieldPlanner.BlockOrder(r.Skip, main.Count);
                for (int i = 0; i + 1 < order.Count; i++) moves.Add((main[order[i]], main[order[i + 1]]));
            }
            else
                for (int i = 0; i + 1 < main.Count; i++) moves.Add((main[i], main[i + 1]));

            foreach (var (a, b) in moves)
                foreach (int sgn in new[] { 1, -1 })
                {
                    if (CFieldPlanner.IsBreak(r, a, b, sgn, out vec2 at))
                    {
                        list.Add(new TurnCheck { FromLane = a.Index, ToLane = b.Index, PlusEnd = sgn > 0, At = at, Break = true });
                        continue;
                    }
                    TurnCheck t = Check(s, r, a, b, sgn, Inside);
                    if (t == null) continue;
                    if (!t.Fits && !t.OneSided && (IsBarePoint(r, a, sgn) || IsBarePoint(r, b, sgn))) t.Bare = true;
                    list.Add(t);
                }
            return list;
        }

        // the pass's end at this side is one the plan found on a side without headland
        private static bool IsBarePoint(PlanResult r, PlanLane l, int sgn)
        {
            vec2 end = CFieldPlanner.Point(r.Heading, l.Cross, sgn > 0 ? l.Pieces.Max() : l.Pieces.Min());
            foreach (vec2 p in r.BarePoints) if (CPlanGeometry.Dist(p, end) < 0.1) return true;
            return false;
        }

        private static TurnCheck Check(PlanSetup s, PlanResult r, PlanLane a, PlanLane b, int sgn, Func<double, double, bool> inside)
        {
            double h = r.Heading;
            double endA = sgn > 0 ? a.Pieces.Max() : a.Pieces.Min();
            double endB = sgn > 0 ? b.Pieces.Max() : b.Pieces.Min();
            double travel = sgn > 0 ? h : h + Math.PI;
            double delta = b.Cross - a.Cross;
            bool left = delta * sgn < 0;

            // the boundary the pass runs into at this end: its heading for the U-turn's pieces, its distance to start from
            double fenceAlong = double.NaN, edgeHeading = double.NaN;
            List<vec2> f = r.Fence;
            double se = Math.Sin(h), cn = Math.Cos(h);
            vec2 o = CFieldPlanner.Point(h, a.Cross, 0);
            for (int i = 0; i < f.Count; i++)
            {
                vec2 p = f[i], q = f[(i + 1) % f.Count];
                double sp = (p.easting - o.easting) * cn - (p.northing - o.northing) * se;
                double sq = (q.easting - o.easting) * cn - (q.northing - o.northing) * se;
                if ((sp > 0) == (sq > 0)) continue;
                double t = sp / (sp - sq);
                double along = (p.easting + t * (q.easting - p.easting) - o.easting) * se + (p.northing + t * (q.northing - p.northing) - o.northing) * cn;
                if (sgn * along < sgn * endA - 1e-6) continue;
                if (double.IsNaN(fenceAlong) || sgn * along < sgn * fenceAlong)
                {
                    fenceAlong = along;
                    edgeHeading = Math.Atan2(q.easting - p.easting, q.northing - p.northing);
                }
            }
            if (double.IsNaN(fenceAlong)) fenceAlong = endA + sgn * r.HeadlandM;

            List<List<vec3>> shapes = CFieldPlanner.TurnShapes(s, Math.Abs(delta), travel, edgeHeading, left, out _);
            var check = new TurnCheck { FromLane = a.Index, ToLane = b.Index, PlusEnd = sgn > 0, At = CFieldPlanner.Point(h, a.Cross, endA) };
            if (shapes.Count == 0) { check.StartShortM = double.NaN; return check; }

            double bestShort = double.MaxValue;
            for (int k = 0; k < shapes.Count; k++)
            {
                List<vec3> shape = Thin(shapes[k]);
                // the deepest start the turn line allows (inside: moved back from the boundary). Moved back far enough
                // it fits, so halving the range finds it (a few cm)
                double limit = Math.Abs(fenceAlong - endA) + 40;
                double hi;
                if (Fits(shape, h, a.Cross, fenceAlong, travel, inside)) hi = 0;
                else
                {
                    if (!Fits(shape, h, a.Cross, fenceAlong - sgn * limit, travel, inside)) continue;
                    double lo = 0;
                    hi = limit;
                    while (hi - lo > 0.04)
                    {
                        double mid = 0.5 * (lo + hi);
                        if (Fits(shape, h, a.Cross, fenceAlong - sgn * mid, travel, inside)) hi = mid; else lo = mid;
                    }
                }
                double start = fenceAlong - sgn * hi;
                List<vec3> path = CTurnShape.Place(shape, new vec3(CFieldPlanner.Point(h, a.Cross, start).easting, CFieldPlanner.Point(h, a.Cross, start).northing, travel));

                // the implement (held back) must be past the headland line when the turn starts, and still before it
                // on the next pass when the turn ends
                double startShort = Math.Max(0, sgn * endA - (sgn * start - s.InsetM));
                vec3 last = path[path.Count - 1];
                double endAlong = CFieldPlanner.Along(new vec2(last.easting, last.northing), h);
                double endShort = Math.Max(0, sgn * endB - (sgn * endAlong + s.InsetM));
                double shortM = Math.Max(startShort, endShort);
                if (shortM <= SlackM)
                {
                    if (k == 0) check.Fits = true; else check.OneSided = true;
                    check.Path = path;
                    check.StartShortM = 0;
                    return check;
                }
                if (shortM < bestShort) { bestShort = shortM; check.Path = path; }
            }
            check.StartShortM = bestShort == double.MaxValue ? double.NaN : bestShort;
            return check;
        }

        // the turn's points about every 0.25 m for the check (the shapes are kept, so are these)
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<List<vec3>, List<vec3>> thinned =
            new System.Runtime.CompilerServices.ConditionalWeakTable<List<vec3>, List<vec3>>();

        private static List<vec3> Thin(List<vec3> shape)
        {
            return thinned.GetValue(shape, full =>
            {
                var r = new List<vec3>();
                vec3 lastKept = full[0];
                r.Add(lastKept);
                for (int i = 1; i < full.Count - 1; i++)
                {
                    double de = full[i].easting - lastKept.easting, dn = full[i].northing - lastKept.northing;
                    if (de * de + dn * dn < 0.0625) continue;
                    lastKept = full[i];
                    r.Add(lastKept);
                }
                r.Add(full[full.Count - 1]);
                return r;
            });
        }

        private static bool Fits(List<vec3> shape, double h, double cross, double along, double travel, Func<double, double, bool> inside)
        {
            vec2 st = CFieldPlanner.Point(h, cross, along);
            double c = Math.Cos(travel), s = Math.Sin(travel);
            foreach (vec3 p in shape)
            {
                double e = st.easting + p.easting * c + p.northing * s;
                double n = st.northing - p.easting * s + p.northing * c;
                if (!inside(e, n)) return false;
            }
            return true;
        }

        /// <summary>
        /// The field area (m²) no pass and no headland pass covers, on a grid: the main passes inside the headland line
        /// (the sections switch there), the side passes, the headland passes along the boundary and around the inner
        /// boundaries. cellM: the grid (0 = about 0.5 m, coarser on big fields).
        /// </summary>
        public static double MissedM2(PlanSetup s, PlanResult r, double cellM = 0)
        {
            if (r == null || !r.Ok) return double.NaN;
            List<vec2> f = r.Fence;
            double area = CPlanGeometry.Area(f);
            if (!(cellM > 0)) cellM = Math.Max(0.5, Math.Sqrt(area) / 700);
            double minE = f.Min(p => p.easting), maxE = f.Max(p => p.easting), minN = f.Min(p => p.northing), maxN = f.Max(p => p.northing);
            var obstacles = s.Obstacles.Where(o => o != null && o.Count >= 3).Select(o => CPlanGeometry.Ccw(CFieldPlan.Simplify(CPlanGeometry.Ccw(o), CFieldPlanner.ToleranceM))).ToList();
            double swath = s.SwathM, h = r.Heading;
            PlanLane l0 = r.Lanes[0];
            double first = l0.Cross;
            double grow = r.Headland == PlanHeadland.Ends ? r.HeadlandM : (s.AroundObstacles ? r.HeadlandM : 0);

            double missed = 0;
            for (double n = minN + cellM / 2; n < maxN; n += cellM)
                for (double e = minE + cellM / 2; e < maxE; e += cellM)
                {
                    if (!CPlanGeometry.Contains(f, e, n)) continue;
                    bool inObstacle = false;
                    foreach (List<vec2> o in obstacles) if (CPlanGeometry.Contains(o, e, n)) { inObstacle = true; break; }
                    if (inObstacle) continue;
                    if (Covered(r, e, n, swath, h, first, obstacles, grow)) continue;
                    missed += cellM * cellM;
                }
            return missed;
        }

        // distance to the segment run on by ext at both ends (a headland pass goes on past the corner of its side)
        private static double BandDistance(vec2 a, vec2 b, double ext, double e, double n)
        {
            double len = CPlanGeometry.Dist(a, b);
            if (len < 1e-9) return CPlanGeometry.SegmentDistance(a, b, e, n);
            double ue = (b.easting - a.easting) / len, un = (b.northing - a.northing) / len;
            return CPlanGeometry.SegmentDistance(new vec2(a.easting - ue * ext, a.northing - un * ext), new vec2(b.easting + ue * ext, b.northing + un * ext), e, n);
        }

        private static bool Covered(PlanResult r, double e, double n, double swath, double h, double first, List<List<vec2>> obstacles, double grow)
        {
            var p = new vec2(e, n);
            double c = CFieldPlanner.Cross(p, h);
            int idx = (int)Math.Round((c - first) * r.DirC / swath);
            bool inLaneBand = idx >= 0 && idx < r.Lanes.Count && Math.Abs(c - r.Lanes[idx].Cross) <= swath / 2 + 1e-6;
            bool inObstacleArea = false;
            foreach (List<vec2> o in r.ObstacleAreas) if (CPlanGeometry.Contains(o, e, n)) { inObstacleArea = true; break; }

            // a main pass (sections on inside the headland line) or a side pass (the whole length)
            if (inLaneBand)
            {
                PlanLane lane = r.Lanes[idx];
                if (lane.IsSide && !inObstacleArea) return true;
                if (!lane.IsSide && !inObstacleArea && CPlanGeometry.Contains(r.WorkArea, e, n)) return true;
            }
            // the headland passes along the boundary
            List<vec2> f = r.Fence;
            for (int i = 0; i < f.Count; i++)
            {
                double depth = r.SideHeadlandM[i];
                if (depth <= 0) continue;
                if (BandDistance(f[i], f[(i + 1) % f.Count], 2 * depth, e, n) <= depth + 1e-6) return true;
            }
            // around the inner boundaries
            if (grow > 0)
                foreach (List<vec2> o in obstacles)
                    for (int i = 0; i < o.Count; i++)
                        if (CPlanGeometry.SegmentDistance(o[i], o[(i + 1) % o.Count], e, n) <= grow + 1e-6) return true;
            return false;
        }
    }
}
