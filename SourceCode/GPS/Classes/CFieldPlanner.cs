using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS
{
    /// <summary>Where the headland goes: at the field ends only (the U-turn strip), all around, or on chosen sides.</summary>
    // Auto: the U-turn strip at the ends where that works for the direction, else the headland all around
    public enum PlanHeadland { Ends = 0, AllAround = 1, Chosen = 2, Auto = 3 }

    /// <summary>The work order: into the next line every turn (skip 0), or in blocks with U-turns only.</summary>
    public enum PlanOrder { NextPass = 0, Blocks = 1 }

    /// <summary>What the farmer chose and what the machine is: the planner's input.</summary>
    public sealed class PlanSetup
    {
        public List<vec2> Fence;                                  // the outer boundary
        public List<List<vec2>> Obstacles = new List<List<vec2>>(); // inner boundaries not driven through

        public double SwathM = 6, RadiusM = 6, Sigma = double.NaN;
        public double TurnLineM = 3, InsetM;                     // the turn line from the boundary, the implement hold-back
        public bool UOnly, OneSided = true;
        public double WorkKmh = 8, TurnKmh = 10;

        public PlanHeadland Headland = PlanHeadland.Ends;
        public int Rings;                                         // headland passes; 0 = as many as the turns need
        public HashSet<int> ChosenSides = new HashSet<int>();     // Chosen: the sides (CFieldPlanner.Sides) with a headland
        public bool AroundObstacles = true;                       // a headland around the inner boundaries too

        public PlanOrder Order = PlanOrder.NextPass;
        public bool SidePasses = true;                            // Ends: leave passes at the field sides so the turn fits

        public vec2 Near;                                         // the tractor: the work starts on its side
        public bool StartFar;                                     // start on the other side
        public bool LeftoverAtStart;                              // the narrow last pass at the start side instead of the far one
        public double ExtraEndM;                                  // more headland than the turns' shape says (m): where the checked turns came short

        public PlanSetup Copy()
        {
            var c = (PlanSetup)MemberwiseClone();
            c.ChosenSides = new HashSet<int>(ChosenSides);
            return c;
        }
    }

    /// <summary>One pass across the field: its index from the start side, centre line offset and the pieces inside the work area.</summary>
    public sealed class PlanLane
    {
        public int Index;
        public double Cross;                                      // centre line, across (m, to the right of the heading)
        public bool IsSide;                                       // a side pass left for later (Ends)
        public List<double> Pieces = new List<double>();          // along-line distances in pairs (from the axis origin)
    }

    /// <summary>The plan for one heading: the passes, the headland and the figures to compare plans by.</summary>
    public sealed class PlanResult
    {
        public double Heading;                                    // 0..pi
        public PlanHeadland Headland;                             // the headland this plan has (never Auto)
        public int AlongSide = -1;                                // the side (CFieldPlanner.Sides) the passes run along, -1 none
        public List<PlanLane> Lanes = new List<PlanLane>();
        public int MainLanes, SideStart, SideFar;
        public int DirC = 1;                                      // +1: the passes go to the right of the heading, -1 left
        public vec2 FirstA, FirstB;                               // the first main pass across the whole field (the AB line)

        public List<vec2> Fence;                                  // the simplified boundary (counter-clockwise)
        public List<vec2> WorkArea;                               // inside the headland (where the main passes are worked)
        public List<List<vec2>> ObstacleAreas = new List<List<vec2>>(); // the inner boundaries grown by their headland
        public double[] SideHeadlandM;                            // per side of Fence: the headland depth there (m)
        public bool[] IsEnd;                                      // per side of Fence: the passes run into it
        public int Rings;                                         // headland passes (AllAround / Chosen), strip passes (Ends)
        public double HeadlandM;                                  // headland depth (m)
        public double EndNeedM;                                   // what the turns need at the ends (m, before whole passes)
        public List<List<vec2>> RingLines = new List<List<vec2>>(); // centre lines of the headland passes (closed)

        public bool Wide;                                         // the turns are U-turns (else omega)
        public int Skip = 1;                                      // lines moved per turn (rowSkipsWidth): 1 next pass, k blocks
        public int BlockManualLanes;                              // Blocks: passes at the far side the pattern does not reach
        public double LeftoverM;                                  // how much the narrow last pass hangs over (0..swath)

        public int Turns, ShortPieces, SplitLanes, BareEnds, Breaks;
        public double LeftOutM2;                                  // pass pieces too short to drive (tips): worked with the headland
        public int BadTurns = -1;                                 // turns that do not fit, checked on the field (-1: not checked)
        public List<vec2> BarePoints = new List<vec2>();          // pass ends on a side without headland (no room to turn)
        public List<vec2> BreakPoints = new List<vec2>();         // where the next pass does not start beside this one (drive by hand)
        internal List<List<vec2>> ObstacleRings = new List<List<vec2>>(); // the inner boundaries (simplified)
        internal List<double[]> ObstacleGrow = new List<double[]>();      // their headland per side (m, negative: out)
        public double WorkM, TurnM, HeadlandWorkM, Minutes, FieldHa, HeadlandHa, OverlapHa;
        public List<string> Problems = new List<string>();        // English; translated where shown
        public bool Ok => MainLanes > 0 && WorkArea != null;
    }

    /// <summary>
    /// The field planner the way the big makers do it, but automatic: every pass direction is laid out and compared
    /// (turns, distance, time - Fendt's wayline generator), the headland at the ends, all around or on chosen sides
    /// (Deere, CNH, Claas) deep enough for the actual turn at each side's angle, the side passes the omega needs, and
    /// the block order with U-turns only (Trimble / Topcon). Pure geometry: local east / north (m), headings in radians
    /// clockwise from north as in CYouTurn.
    /// </summary>
    public static class CFieldPlanner
    {
        /// <summary>The boundary is followed to this tolerance (m) for the plan's geometry.</summary>
        public const double ToleranceM = 0.5;

        /// <summary>Pieces shorter than this many implement widths (and at least 20 m) are short pieces (point rows).</summary>
        public const double ShortPieceSwaths = 4;

        /// <summary>The boundary's sides for the planner (counter-clockwise, simplified): side i runs from point i to i + 1.</summary>
        public static List<vec2> Sides(IList<vec2> fence)
        {
            if (fence == null || fence.Count < 3) return new List<vec2>();
            return CPlanGeometry.Ccw(CFieldPlan.Simplify(CPlanGeometry.Ccw(fence), ToleranceM));
        }

        private static double Sigma(PlanSetup s) =>
            double.IsNaN(s.Sigma) || !(s.Sigma > 0) ? 1.0 / (s.RadiusM * s.RadiusM) : s.Sigma;

        /// <summary>The block pattern's skip: the smallest k (at least 2) whose smaller move (k - 1 passes) is a U-turn.</summary>
        public static int BlockSkip(double swathM, double radiusM, double sigma)
        {
            if (!(swathM > 0.1)) return 2;
            if (double.IsNaN(sigma) || !(sigma > 0)) sigma = 1.0 / (radiusM * radiusM);
            for (int k = 2; k < 200; k++)
                if (CTurnShape.UseWideTurn((k - 1) * swathM, radiusM, sigma, true)) return k;
            return 200;
        }

        /// <summary>
        /// The order the program's alternating skip (SkipMode.Alternative, skip k) drives the passes in, starting at
        /// pass 0 and moving to higher ones: k, then k - 1 back, k ... turning the same way for 2k - 1 turns, then the
        /// other way. Stops where the next move leaves the field or meets a worked pass.
        /// </summary>
        public static List<int> BlockOrder(int k, int lanes)
        {
            var order = new List<int>();
            if (lanes <= 0) return order;
            order.Add(0);
            if (k < 2) { for (int i = 1; i < lanes; i++) order.Add(i); return order; }
            var seen = new HashSet<int> { 0 };
            int pos = 0, dir = 1, move = k, turnSkips = 2 * k - 1;
            bool previousBig = false;
            for (int guard = 0; guard < lanes * 4; guard++)
            {
                int next = pos + dir * move;
                if (next < 0 || next >= lanes || seen.Contains(next)) break;
                order.Add(next);
                seen.Add(next);
                pos = next;
                bool flip = false;
                if (--turnSkips == 0) { flip = true; turnSkips = 2 * k - 1; }
                else move = (previousBig = !previousBig) ? k - 1 : k;
                // the travel heading turns round every pass: the same turn side moves back, a flipped side moves on
                if (!flip) dir = -dir;
            }
            return order;
        }

        // ---------------- turn shapes (local frame: start at the origin heading north, + east to the right) ----------------

        /// <summary>
        /// A U-turn the way the program drives it on the field end: a piece turning until it runs along the turn line,
        /// straight along it, and a piece turning the rest of the half turn, ending on the line offsetM to the turn side.
        /// pieceRad: the first piece's angle (pi/2 for a square end). Null if the pieces alone reach past the line.
        /// </summary>
        public static List<vec3> WideU(double offsetM, double radiusM, double sigma, double pieceRad, bool turnLeft)
        {
            if (!(pieceRad >= CTurnShape.MinPieceAngle - 1e-9) || !(pieceRad <= CTurnShape.MaxPieceAngle + 1e-9)) pieceRad = Math.PI / 2;
            List<vec3> a = CTurnShape.CcTurn(pieceRad, radiusM, sigma, 0.5, turnLeft);
            List<vec3> b = CTurnShape.CcTurn(Math.PI - pieceRad, radiusM, sigma, 0.5, turnLeft);
            if (a == null || b == null) return null;
            vec3 aEnd = a[a.Count - 1];
            List<vec3> bPlaced = CTurnShape.Place(b, aEnd);
            double side = turnLeft ? -1 : 1;
            double reached = side * bPlaced[bPlaced.Count - 1].easting;
            double sinH = Math.Abs(Math.Sin(aEnd.heading));
            if (sinH < 1e-6) return null;
            double straight = (offsetM - reached) / sinH;
            if (straight < -1e-6) return null;
            var path = new List<vec3>(a);
            int steps = (int)Math.Ceiling(straight / 0.5);
            for (int i = 1; i <= steps; i++)
            {
                double d = Math.Min(straight, i * 0.5);
                path.Add(new vec3(aEnd.easting + d * Math.Sin(aEnd.heading), aEnd.northing + d * Math.Cos(aEnd.heading), aEnd.heading));
            }
            vec3 last = path[path.Count - 1];
            List<vec3> b2 = CTurnShape.Place(b, last);
            for (int i = 1; i < b2.Count; i++) path.Add(b2[i]);
            return path;
        }

        /// <summary>
        /// The turn shapes the program may drive into a line offsetM away: the U-turn when the gap allows it (or U-only),
        /// else the omega and, at the field sides, the one-sided omega. Wide: the first is a U-turn.
        /// </summary>
        public static List<List<vec3>> TurnShapes(PlanSetup s, double offsetM, double travelHeading, double edgeHeading, bool turnLeft, out bool wide)
        {
            double sigma = Sigma(s);
            var shapes = new List<List<vec3>>();
            wide = s.UOnly || CTurnShape.UseWideTurn(offsetM, s.RadiusM, sigma, true);
            if (wide)
            {
                double piece = double.IsNaN(edgeHeading) ? Math.PI / 2 : CTurnShape.PieceAngle(travelHeading, edgeHeading, turnLeft);
                // whole degrees: the shapes are kept and used again
                piece = Math.Round(piece * 180 / Math.PI) * Math.PI / 180;
                List<vec3> u = Cached("U", offsetM, s.RadiusM, sigma, piece, turnLeft, () => WideU(offsetM, s.RadiusM, sigma, piece, turnLeft))
                    ?? Cached("U", offsetM, s.RadiusM, sigma, Math.PI / 2, turnLeft, () => WideU(offsetM, s.RadiusM, sigma, Math.PI / 2, turnLeft));
                if (u != null) shapes.Add(u);
                return shapes;
            }
            List<vec3> omega = Cached("O", offsetM, s.RadiusM, sigma, 0, turnLeft, () => CTurnShape.Omega(offsetM, s.RadiusM, sigma, 0.5, turnLeft));
            if (omega != null) shapes.Add(omega);
            if (s.OneSided)
            {
                List<vec3> one = Cached("1", offsetM, s.RadiusM, sigma, 0, turnLeft, () => CTurnShape.OneSidedOmega(offsetM, s.RadiusM, sigma, 0.5, turnLeft));
                if (one != null) shapes.Add(one);
            }
            return shapes;
        }

        // the turn shapes take a while (the omega is found by bisection): each one is made once
        private static readonly Dictionary<string, List<vec3>> shapeCache = new Dictionary<string, List<vec3>>();

        private static List<vec3> Cached(string kind, double offset, double radius, double sigma, double piece, bool left, Func<List<vec3>> make)
        {
            string key = kind + "|" + offset.ToString("R") + "|" + radius.ToString("R") + "|" + sigma.ToString("R") + "|" + piece.ToString("R") + "|" + left;
            lock (shapeCache)
            {
                if (shapeCache.TryGetValue(key, out List<vec3> hit)) return hit;
            }
            List<vec3> made = make();
            lock (shapeCache)
            {
                if (shapeCache.Count > 2000) shapeCache.Clear();
                shapeCache[key] = made;
            }
            return made;
        }

        /// <summary>
        /// How deep (m, square to the end) the headland must be for this turn at an end at edgeHeading: the turn line's
        /// distance, the implement's hold-back to the headland line, and how far the turn reaches toward the end.
        /// </summary>
        public static double EndNeed(List<vec3> shape, double travelHeading, double edgeHeading, double turnLineM, double insetM)
        {
            if (shape == null || shape.Count == 0) return double.NaN;
            double a = edgeHeading - travelHeading;
            // the end's normal in the turn's frame, pointing back into the field
            double ne = Math.Cos(a), nn = -Math.Sin(a);
            if (nn > 0) { ne = -ne; nn = -nn; }
            if (Math.Abs(nn) < 1e-6) return double.NaN;   // the end runs along the line: no end
            double min = 0;
            foreach (vec3 p in shape) min = Math.Min(min, ne * p.easting + nn * p.northing);
            return Math.Max(0, turnLineM) + Math.Max(0, insetM) * Math.Abs(nn) - min;
        }

        // ---------------- the plan ----------------

        /// <summary>The plan for every direction worth showing, best (least time) first: at most max, at least 8° apart.</summary>
        public static List<PlanResult> Candidates(PlanSetup s, int max = 5)
        {
            var all = new List<PlanResult>();
            List<vec2> sides = Sides(s.Fence);
            if (sides.Count < 3 || !(s.SwathM > 0.1)) return all;
            var headings = new List<double>();
            for (int d = 0; d < 180; d++) headings.Add(d * Math.PI / 180);
            for (int i = 0; i < sides.Count; i++)
            {
                vec2 p = sides[i], q = sides[(i + 1) % sides.Count];
                if (CPlanGeometry.Dist(p, q) < CFieldPlan.MinEdgeM) continue;
                headings.Add(LineHeading(Math.Atan2(q.easting - p.easting, q.northing - p.northing)));
            }
            foreach (double h in headings) all.Add(PlanAuto(s, h, sides));
            var good = all.Where(r => r.Ok).OrderBy(r => r.Minutes).ThenByDescending(r => r.AlongSide >= 0).ToList();
            var picked = new List<PlanResult>();
            int look = max * CheckedPerShown;
            foreach (PlanResult r in good)
            {
                if (picked.Any(p => AngleBetweenLines(p.Heading, r.Heading) < 8 * Math.PI / 180)) continue;
                // along a field side beats a few degrees off it unless that is clearly quicker: straight edges, no wedges
                if (r.AlongSide < 0 && good.Any(a => a.AlongSide >= 0 && AngleBetweenLines(a.Heading, r.Heading) < 8 * Math.PI / 180
                    && a.Minutes <= r.Minutes * 1.02 + 0.2 && !picked.Contains(a))) continue;
                picked.Add(r);
                if (picked.Count >= look) break;
            }
            // the best ones checked turn by turn on the field (and deeper where they came short): the order again
            List<PlanResult> checkedList = picked.Select(r => Checked(s, r, sides)).Where(r => r.Ok)
                .OrderBy(r => r.Minutes).ThenByDescending(r => r.AlongSide >= 0).ToList();
            var shown = new List<PlanResult>();
            foreach (PlanResult r in checkedList)
            {
                if (shown.Any(p => AngleBetweenLines(p.Heading, r.Heading) < 8 * Math.PI / 180)) continue;
                shown.Add(r);
                if (shown.Count >= max) break;
            }
            return shown;
        }

        /// <summary>How many directions are checked turn by turn for each one shown.</summary>
        public const int CheckedPerShown = 3;

        /// <summary>
        /// The plan with its turns checked on the field. Where they come short, planned again with that much more
        /// headland (twice at most); the turns that still do not fit count as driven by hand.
        /// </summary>
        private static PlanResult Checked(PlanSetup s, PlanResult r, List<vec2> sides)
        {
            if (!r.Ok) return r;
            PlanResult best = Scored(s, r);
            PlanSetup now = s;
            for (int k = 0; k < 2 && best.BadTurns > 0; k++)
            {
                if (s.Headland != PlanHeadland.Ends && s.Headland != PlanHeadland.Auto && s.Rings > 0) break;   // the farmer set the headland
                double more = s.SwathM;
                List<TurnCheck> bad = CPlanCheck.Turns(s, best).Where(IsBad).ToList();
                var shorts = bad.Select(t => t.StartShortM).Where(v => !double.IsNaN(v) && v > 0).ToList();
                if (shorts.Count == bad.Count && shorts.Count > 0) more = shorts.Max() + 0.3;
                PlanSetup next = now.Copy();
                // a little more headland, not a lot: a deep one costs more than the few turns it saves
                next.ExtraEndM = Math.Min(now.ExtraEndM + more, Math.Max(2 * s.SwathM, 2 * s.RadiusM));
                if (next.ExtraEndM <= now.ExtraEndM + 1e-6) break;
                PlanResult again = PlanAuto(next, r.Heading, sides);
                if (!again.Ok) break;
                again = Scored(next, again);
                if (again.BadTurns >= best.BadTurns || again.Minutes >= best.Minutes) break;
                best = again;
                now = next;
            }
            return best;
        }

        /// <summary>A turn that does not fit and is not one the plan already counts (by hand, bare side).</summary>
        public static bool IsBad(TurnCheck t) => !t.Fits && !t.OneSided && !t.Break && !t.Bare;

        private static PlanResult Scored(PlanSetup s, PlanResult r)
        {
            if (r.BadTurns >= 0) return r;
            r.BadTurns = CPlanCheck.Turns(s, r).Count(IsBad);
            if (r.BadTurns > 0)
            {
                r.Minutes += ManualMinutes * r.BadTurns;
                r.Problems.Add("Some turns do not fit: drive those by hand, or pick another direction");
            }
            return r;
        }

        /// <summary>The plan for one heading.</summary>
        public static PlanResult Plan(PlanSetup s, double heading)
        {
            List<vec2> sides = Sides(s.Fence);
            return Checked(s, PlanAuto(s, heading, sides), sides);
        }

        // Auto: the strip at the ends; when passes would end on sides without it, or turns lead out of the field, the
        // headland all around instead (if that is better)
        private static PlanResult PlanAuto(PlanSetup s, double heading, List<vec2> sides)
        {
            if (s.Headland != PlanHeadland.Auto) return Plan(s, heading, sides);
            PlanSetup ends = s.Copy();
            ends.Headland = PlanHeadland.Ends;
            PlanResult a = Plan(ends, heading, sides);
            if (a.Ok && a.BareEnds + a.Breaks == 0) return a;
            PlanSetup around = s.Copy();
            around.Headland = PlanHeadland.AllAround;
            PlanResult b = Plan(around, heading, sides);
            if (!b.Ok) return a;
            if (!a.Ok) return b;
            int ma = a.BareEnds + a.Breaks, mb = b.BareEnds + b.Breaks;
            return mb < ma || (mb == ma && b.Minutes < a.Minutes) ? b : a;
        }

        private static PlanResult Plan(PlanSetup s, double heading, List<vec2> sides)
        {
            heading = LineHeading(heading);
            var r = new PlanResult { Heading = heading, Fence = sides, Headland = s.Headland };
            if (sides.Count < 3 || !(s.SwathM > 0.1) || !(s.RadiusM > 0)) { r.Problems.Add("A field boundary is needed"); return r; }
            double swath = s.SwathM, sigma = Sigma(s);
            int n = sides.Count;
            double se = Math.Sin(heading), cn = Math.Cos(heading);

            // which sides the passes run into (the ends) and the side the passes run along
            r.IsEnd = new bool[n];
            double bestAlong = 0;
            for (int i = 0; i < n; i++)
            {
                vec2 p = sides[i], q = sides[(i + 1) % n];
                double eh = Math.Atan2(q.easting - p.easting, q.northing - p.northing);
                r.IsEnd[i] = CTurnHeadland.IsEndEdge(eh, heading);
                double len = CPlanGeometry.Dist(p, q);
                if (len >= CFieldPlan.MinEdgeM && AngleBetweenLines(LineHeading(eh), heading) < 0.05 * Math.PI / 180 && len > bestAlong)
                {
                    bestAlong = len;
                    r.AlongSide = i;
                }
            }

            // the start side: across (+ to the right of the heading), the one nearer the tractor unless the other is asked
            Range(sides, heading, out double fMinC, out double fMaxC, out double fMinA, out double fMaxA);
            double nearC = Cross(s.Near, heading);
            bool fromMin = (nearC - fMinC <= fMaxC - nearC) != s.StartFar;
            r.DirC = fromMin ? 1 : -1;

            // the turns and what they need at each end
            r.Skip = s.Order == PlanOrder.Blocks ? BlockSkip(swath, s.RadiusM, sigma) : 1;
            double offset = r.Skip * swath;
            r.Wide = s.Order == PlanOrder.Blocks || s.UOnly || CTurnShape.UseWideTurn(offset, s.RadiusM, sigma, true);
            r.EndNeedM = 0;
            for (int i = 0; i < n; i++)
            {
                if (!r.IsEnd[i]) continue;
                vec2 p = sides[i], q = sides[(i + 1) % n];
                double eh = Math.Atan2(q.easting - p.easting, q.northing - p.northing);
                // the lanes run into this end going +along when the field's inside is back along them
                double nrmE = -(q.northing - p.northing), nrmN = q.easting - p.easting;
                bool plusEnd = nrmE * se + nrmN * cn < 0;
                double travel = plusEnd ? heading : heading + Math.PI;
                // the next pass is dirC across: to the right going +along with dirC +1
                bool left = (r.DirC * (plusEnd ? 1 : -1)) < 0;
                foreach (double off in s.Order == PlanOrder.Blocks ? new[] { r.Skip * swath, (r.Skip - 1) * swath } : new[] { swath })
                    foreach (bool l in s.Order == PlanOrder.Blocks ? new[] { true, false } : new[] { left })
                        foreach (List<vec3> shape in TurnShapes(s, off, travel, eh, l, out _))
                        {
                            double need = EndNeed(shape, travel, eh, s.TurnLineM, s.InsetM);
                            if (!double.IsNaN(need)) r.EndNeedM = Math.Max(r.EndNeedM, need);
                        }
            }
            if (!(r.EndNeedM > 0)) r.EndNeedM = CFieldPlan.StripNeed(s.TurnLineM, s.InsetM, CFieldPlan.TurnDepth(swath, s.RadiusM, sigma, s.OneSided));
            r.EndNeedM += Math.Max(0, s.ExtraEndM);

            // the omega's bulge to the sides (the start side away from the turn, the far side past the next line)
            SideRoom(s, r.Wide, out double roomStart, out double roomFar);
            double endDepth = CTurnHeadland.Width(r.EndNeedM, swath);
            int autoRings = (int)Math.Ceiling(Math.Max(r.EndNeedM, Math.Max(roomStart, roomFar)) / swath - 1e-6);

            // laid out once, and again with one more headland pass when the narrow last pass leaves too little room
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (!Lay(s, r, sides, heading, endDepth, Math.Max(1, autoRings + attempt), roomStart, roomFar, fMinC, fMaxC)) return r;
                if (s.Headland == PlanHeadland.Ends || s.Rings > 0) break;
                double outerFar = r.HeadlandM - (s.LeftoverAtStart ? 0 : r.LeftoverM);
                double outerStart = r.HeadlandM - (s.LeftoverAtStart ? r.LeftoverM : 0);
                if (outerFar + 1e-6 >= roomFar && outerStart + 1e-6 >= roomStart) break;
            }
            if (s.Headland != PlanHeadland.Ends)
            {
                if (s.Rings > 0 && s.Rings * swath + 1e-6 < r.EndNeedM)
                    r.Problems.Add("The headland is narrower than the turns need: they start before its line");
                if (s.Headland == PlanHeadland.Chosen)
                {
                    int bare = 0;
                    for (int i = 0; i < n; i++) if (r.IsEnd[i] && r.SideHeadlandM[i] <= 0 && CPlanGeometry.Dist(sides[i], sides[(i + 1) % n]) >= CFieldPlan.MinEdgeM) bare++;
                    if (bare > 0) r.Problems.Add("Field ends without headland: the turns there will not fit");
                }
            }
            double shortM = Math.Max(20, ShortPieceSwaths * swath);
            foreach (PlanLane lane in r.Lanes)
            {
                if (lane.IsSide) continue;
                int pieces = lane.Pieces.Count / 2;
                if (pieces > 1) r.SplitLanes++;
                for (int k = 0; k < lane.Pieces.Count; k += 2)
                {
                    double len = lane.Pieces[k + 1] - lane.Pieces[k];
                    r.WorkM += len;
                    r.Turns++;
                    if (len < shortM) r.ShortPieces++;
                    // a pass that runs out on a side without headland: no room to turn there
                    for (int e = 0; e < 2; e++)
                    {
                        vec2 end = Point(heading, lane.Cross, lane.Pieces[k + e]);
                        if (OnBareSide(r, end)) { r.BareEnds++; r.BarePoints.Add(end); }
                    }
                }
            }
            r.Turns = Math.Max(0, r.Turns - 1);

            PlanLane firstMain = r.Lanes.FirstOrDefault(l => !l.IsSide);
            if (firstMain == null || r.MainLanes <= 0 || r.WorkM <= 0) { r.MainLanes = 0; r.Problems.Add("The field is too small for this plan"); return r; }
            r.FirstA = Point(heading, firstMain.Cross, fMinA);
            r.FirstB = Point(heading, firstMain.Cross, fMaxA);

            // the moves between the passes in the work order, and where the next pass does not start beside this one's end
            List<PlanLane> main = r.Lanes.Where(l => !l.IsSide && l.Pieces.Count >= 2).ToList();
            List<int> order = s.Order == PlanOrder.Blocks ? BlockOrder(r.Skip, main.Count) : Enumerable.Range(0, main.Count).ToList();
            for (int i = 0; i + 1 < order.Count; i++)
                foreach (int sgn in new[] { 1, -1 })
                    if (IsBreak(r, main[order[i]], main[order[i + 1]], sgn, out vec2 at)) { r.Breaks++; r.BreakPoints.Add(at); }

            // the turns' length: the next pass (omega or U), or the blocks' two moves
            double turnLen;
            if (s.Order == PlanOrder.Blocks)
            {
                turnLen = 0.5 * (PathLength(WideU(r.Skip * swath, s.RadiusM, sigma, Math.PI / 2, false)) + PathLength(WideU((r.Skip - 1) * swath, s.RadiusM, sigma, Math.PI / 2, false)));
                r.BlockManualLanes = main.Count - order.Count;
                if (r.BlockManualLanes > 0) r.Problems.Add("The blocks do not reach the last passes: drive those by hand");
            }
            else
            {
                List<List<vec3>> shapes = TurnShapes(s, swath, 0, double.NaN, false, out _);
                turnLen = shapes.Count > 0 ? PathLength(shapes[0]) : Math.PI * s.RadiusM + 2 * s.RadiusM;
                if (s.UOnly && !CTurnShape.UseWideTurn(swath, s.RadiusM, sigma, true))
                    r.Problems.Add("U-turns only: the next pass is too close for a U-turn - use the blocks");
            }
            r.TurnM = r.Turns * (double.IsNaN(turnLen) ? 0 : turnLen);

            // the headland's own work: the rings around, or the strip passes along the ends and the side passes
            if (s.Headland == PlanHeadland.Ends)
            {
                double ends = 0;
                for (int i = 0; i < n; i++) if (r.IsEnd[i]) ends += CPlanGeometry.Dist(sides[i], sides[(i + 1) % n]);
                r.HeadlandWorkM = ends * r.Rings;
                foreach (PlanLane l in r.Lanes.Where(l => l.IsSide))
                    for (int k = 0; k + 1 < l.Pieces.Count; k += 2) r.HeadlandWorkM += l.Pieces[k + 1] - l.Pieces[k];
            }
            else
            {
                for (int k = 0; k < r.Rings; k++)
                {
                    var d = new double[n];
                    for (int i = 0; i < n; i++) d[i] = r.SideHeadlandM[i] > 0 ? (k + 0.5) * swath : 0;
                    List<vec2> ring = CPlanGeometry.Inset(sides, d);
                    if (ring == null) continue;
                    r.RingLines.Add(ring);
                    r.HeadlandWorkM += CPlanGeometry.Perimeter(ring);
                }
            }

            double fieldM2 = CPlanGeometry.Area(sides);
            foreach (List<vec2> ob in s.Obstacles) if (ob != null && ob.Count >= 3) fieldM2 -= CPlanGeometry.Area(ob);
            r.FieldHa = fieldM2 / 10000;
            r.HeadlandHa = Math.Max(0, (CPlanGeometry.Area(sides) - CPlanGeometry.Area(r.WorkArea)) / 10000);
            // the narrow last pass hangs over the headland or the boundary by the leftover
            PlanLane lastLane = r.Lanes[r.Lanes.Count - 1];
            double lastLen = 0;
            for (int k = 0; k + 1 < lastLane.Pieces.Count; k += 2) lastLen += lastLane.Pieces[k + 1] - lastLane.Pieces[k];
            r.OverlapHa = r.LeftoverM * lastLen / 10000;

            double workMs = Math.Max(1, s.WorkKmh) / 3.6, turnMs = Math.Max(1, s.TurnKmh) / 3.6;
            // a pass end without room to turn and a move that is not beside the last pass: driven by hand, a few minutes each
            r.Minutes = ((r.WorkM + r.HeadlandWorkM) / workMs + r.TurnM / turnMs) / 60 + ManualMinutes * (r.BareEnds + r.Breaks);
            if (r.BareEnds > 0) r.Problems.Add(s.Headland == PlanHeadland.Ends
                ? "Passes end on field sides without U-turn strip: use the headland all around"
                : "Passes end on sides without headland: no room to turn there");
            if (r.Breaks > 0) r.Problems.Add("Some turns lead out of the field (inner corner): drive those by hand");
            if (r.LeftOutM2 > Math.Max(20, 0.0005 * fieldM2)) r.Problems.Add("Very short pass ends at the tips are left out: work them with the headland");
            if (r.SplitLanes > 0) r.Problems.Add("Some passes are cut in two (inner corner or obstacle)");
            return r;
        }

        /// <summary>What a pass end with no room to turn, or a move by hand, costs in the comparison (minutes).</summary>
        public const double ManualMinutes = 3.0;

        /// <summary>A main pass piece shorter than this many turn radii is left out (m: times the radius).</summary>
        public const double LeaveOutRadii = 2.0;

        // the headland per side, the work area, the inner boundaries' headland, and the lanes with their pieces
        private static bool Lay(PlanSetup s, PlanResult r, List<vec2> sides, double heading, double endDepth, int autoRings,
            double roomStart, double roomFar, double fMinC, double fMaxC)
        {
            int n = sides.Count;
            double swath = s.SwathM;
            r.SideHeadlandM = new double[n];
            r.Lanes.Clear();
            r.LeftOutM2 = 0;
            r.ObstacleAreas.Clear();
            r.ObstacleRings.Clear();
            r.ObstacleGrow.Clear();
            r.SideStart = r.SideFar = 0;
            if (s.Headland == PlanHeadland.Ends)
            {
                r.Rings = (int)Math.Round(endDepth / swath);
                r.HeadlandM = endDepth;
                for (int i = 0; i < n; i++) r.SideHeadlandM[i] = r.IsEnd[i] ? endDepth : 0;
            }
            else
            {
                r.Rings = s.Rings > 0 ? s.Rings : autoRings;
                r.HeadlandM = r.Rings * swath;
                for (int i = 0; i < n; i++)
                    r.SideHeadlandM[i] = s.Headland == PlanHeadland.AllAround || s.ChosenSides.Contains(i) ? r.HeadlandM : 0;
            }

            r.WorkArea = CPlanGeometry.Inset(sides, r.SideHeadlandM);
            if (r.WorkArea == null) { r.Problems.Add("The headland is too wide for this field"); return false; }

            // the inner boundaries with their headland (the strip at their ends, or the rings around)
            foreach (List<vec2> ob in s.Obstacles)
            {
                if (ob == null || ob.Count < 3) continue;
                List<vec2> o = CPlanGeometry.Ccw(CFieldPlan.Simplify(CPlanGeometry.Ccw(ob), ToleranceM));
                var grow = new double[o.Count];
                for (int i = 0; i < o.Count; i++)
                {
                    vec2 p = o[i], q = o[(i + 1) % o.Count];
                    bool end = CTurnHeadland.IsEndEdge(Math.Atan2(q.easting - p.easting, q.northing - p.northing), heading);
                    grow[i] = -(s.Headland == PlanHeadland.Ends ? (end ? endDepth : 0) : (s.AroundObstacles ? r.HeadlandM : 0));
                }
                r.ObstacleRings.Add(o);
                r.ObstacleGrow.Add(grow);
                r.ObstacleAreas.Add(CPlanGeometry.Inset(o, grow) ?? o);
            }

            // the lanes: across the whole field (Ends: the side passes are lanes) or inside the headland
            double minC, maxC;
            if (s.Headland == PlanHeadland.Ends) { minC = fMinC; maxC = fMaxC; }
            else Range(r.WorkArea, heading, out minC, out maxC, out _, out _);
            double width = maxC - minC;
            int lanes = Math.Max(1, (int)Math.Ceiling(width / swath - 1e-6));
            r.LeftoverM = lanes * swath - width;
            double startC = r.DirC > 0 ? minC : maxC;
            double first = startC + r.DirC * (0.5 * swath - (s.LeftoverAtStart ? r.LeftoverM : 0));

            // the side passes left for later: room for the turn beside the outermost main pass (the narrow last pass
            // hangs over by the leftover, so it gives that much less)
            if (s.Headland == PlanHeadland.Ends && s.SidePasses)
            {
                r.SideStart = (int)Math.Ceiling((roomStart + (s.LeftoverAtStart ? r.LeftoverM : 0)) / swath - 1e-3);
                r.SideFar = (int)Math.Ceiling((roomFar + (s.LeftoverAtStart ? 0 : r.LeftoverM)) / swath - 1e-3);
                if (r.SideStart + r.SideFar >= lanes) r.SideStart = r.SideFar = 0;
            }
            r.MainLanes = lanes - r.SideStart - r.SideFar;

            var area = new List<IList<vec2>> { r.WorkArea };
            area.AddRange(r.ObstacleAreas);
            var whole = new List<IList<vec2>> { sides };
            whole.AddRange(r.ObstacleAreas);
            for (int i = 0; i < lanes; i++)
            {
                var lane = new PlanLane { Index = i, Cross = first + r.DirC * i * swath };
                lane.IsSide = i < r.SideStart || i >= lanes - r.SideFar;
                List<double> t = CPlanGeometry.Clip(lane.IsSide ? whole : area, Point(heading, lane.Cross, 0), heading);
                // a main pass piece too short to turn into and out of (a tip of the field): left out, worked with the
                // headland (as the big makers' planners do)
                double tooShort = lane.IsSide ? 0.5 : Math.Max(0.5, LeaveOutRadii * s.RadiusM);
                for (int k = 0; k + 1 < t.Count; k += 2)
                {
                    double len = t[k + 1] - t[k];
                    if (len > tooShort) { lane.Pieces.Add(t[k]); lane.Pieces.Add(t[k + 1]); }
                    else if (!lane.IsSide && len > 0) r.LeftOutM2 += len * swath;
                }
                r.Lanes.Add(lane);
            }
            return true;
        }

        // true if the point is on a side of the boundary (or an inner boundary) that has no headland
        private static bool OnBareSide(PlanResult r, vec2 p)
        {
            const double tol = 0.05;
            List<vec2> f = r.Fence;
            for (int i = 0; i < f.Count; i++)
                if (r.SideHeadlandM[i] <= 0 && CPlanGeometry.SegmentDistance(f[i], f[(i + 1) % f.Count], p.easting, p.northing) < tol) return true;
            for (int j = 0; j < r.ObstacleRings.Count; j++)
            {
                List<vec2> o = r.ObstacleRings[j];
                for (int i = 0; i < o.Count; i++)
                    if (r.ObstacleGrow[j][i] >= 0 && CPlanGeometry.SegmentDistance(o[i], o[(i + 1) % o.Count], p.easting, p.northing) < tol) return true;
            }
            return false;
        }

        /// <summary>
        /// True if the turn from pass a into pass b at this end (sgn +1: the end the heading points to) does not stay in
        /// the headland: the straight line between the two pass ends, nudged toward the end, runs through the work area
        /// (an inner corner or a notch between them). The turn there is driven by hand.
        /// </summary>
        public static bool IsBreak(PlanResult r, PlanLane a, PlanLane b, int sgn, out vec2 at)
        {
            double h = r.Heading;
            double ea = sgn > 0 ? a.Pieces.Max() : a.Pieces.Min();
            double eb = sgn > 0 ? b.Pieces.Max() : b.Pieces.Min();
            vec2 pa = Point(h, a.Cross, ea), pb = Point(h, b.Cross, eb);
            at = pa;
            double chord = CPlanGeometry.Dist(pa, pb);
            double nudge = 1 + 0.1 * chord;
            for (int i = 1; i < 4; i++)
            {
                double f = i / 4.0;
                vec2 m = Point(h, a.Cross + (b.Cross - a.Cross) * f, ea + (eb - ea) * f + sgn * nudge);
                if (!CPlanGeometry.Contains(r.WorkArea, m.easting, m.northing)) continue;
                bool inObstacle = false;
                foreach (List<vec2> o in r.ObstacleAreas) if (CPlanGeometry.Contains(o, m.easting, m.northing)) { inObstacle = true; break; }
                if (!inObstacle) return true;
            }
            return false;
        }

        /// <summary>
        /// The room (m) the omega needs at the start side (its bulge away from the turn) and the far side (its loop past
        /// the next line), counted from the boundary to the edge of the nearest main pass: 0 for U-turns.
        /// </summary>
        public static void SideRoom(PlanSetup s, bool wide, out double start, out double far)
        {
            // the tractor on the outermost pass stays inside the turn line (else no turn is built there at all)
            double line = Math.Max(0, s.TurnLineM - s.SwathM / 2);
            start = far = line;
            if (wide || s.UOnly) return;
            double sigma = Sigma(s);
            List<vec3> omega = Cached("O", s.SwathM, s.RadiusM, sigma, 0, false, () => CTurnShape.Omega(s.SwathM, s.RadiusM, sigma, 0.5, false));
            if (omega == null) return;
            double away = -omega.Min(p => p.easting);
            double beyond = omega.Max(p => p.easting) - s.SwathM;
            start = Math.Max(0, away) + line;
            far = Math.Max(0, beyond) + line;
        }

        public static double PathLength(List<vec3> path)
        {
            if (path == null) return double.NaN;
            double s = 0;
            for (int i = 1; i < path.Count; i++)
            {
                double de = path[i].easting - path[i - 1].easting, dn = path[i].northing - path[i - 1].northing;
                s += Math.Sqrt(de * de + dn * dn);
            }
            return s;
        }

        // ---------------- small geometry ----------------

        /// <summary>The line's heading as 0..pi.</summary>
        public static double LineHeading(double h)
        {
            h %= Math.PI;
            if (h < 0) h += Math.PI;
            if (h >= Math.PI - 1e-12) h = 0;
            return h;
        }

        public static double AngleBetweenLines(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, Math.PI));

        public static void Range(IList<vec2> ring, double heading, out double minC, out double maxC, out double minA, out double maxA)
        {
            minC = minA = double.MaxValue;
            maxC = maxA = double.MinValue;
            foreach (vec2 p in ring)
            {
                double c = Cross(p, heading), a = Along(p, heading);
                minC = Math.Min(minC, c);
                maxC = Math.Max(maxC, c);
                minA = Math.Min(minA, a);
                maxA = Math.Max(maxA, a);
            }
        }

        public static double Cross(vec2 p, double h) => p.easting * Math.Cos(h) - p.northing * Math.Sin(h);
        public static double Along(vec2 p, double h) => p.easting * Math.Sin(h) + p.northing * Math.Cos(h);
        public static vec2 Point(double h, double cross, double along) =>
            new vec2(cross * Math.Cos(h) + along * Math.Sin(h), -cross * Math.Sin(h) + along * Math.Cos(h));
    }
}
