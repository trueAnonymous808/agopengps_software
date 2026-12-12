using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>
    /// The strip at the field ends where the U-turns are made, left unworked: the sections switch off at a straight
    /// line a whole number of implement widths from the field end and on again at the same line, so the strip can be
    /// worked later around the field without a gap or an overlap. Only the ends (the boundary across the lines) get
    /// a strip; the passes along the sides are worked as usual.
    /// </summary>
    public static class CTurnHeadland
    {
        /// <summary>Off the guidance line this far, the turn has begun (m).</summary>
        public const double DepartTolM = 0.10;

        /// <summary>A turn starting deeper than this is no headland turn (m).</summary>
        public const double MaxNeedM = 60;

        /// <summary>A boundary edge at least this steep to the lines is a field end (degrees).</summary>
        public const double EndEdgeMinDeg = 45;

        /// <summary>A turn may start this much deeper than the strip and still count as inside (m).</summary>
        public const double FitSlackM = 0.3;

        /// <summary>Each try that does not fit the strip is planned this much slower.</summary>
        public const double SlowerStep = 0.85;

        /// <summary>True if a turn starting this deep (m from the field end) starts inside the strip; always without a strip.</summary>
        public static bool Fits(double startDepthM, double widthM)
        {
            if (!(widthM > 0) || startDepthM == double.MaxValue || double.IsNaN(startDepthM)) return true;
            return startDepthM <= widthM + FitSlackM;
        }

        /// <summary>The next, slower turn speed to try (m/s); NaN when the slowest turn was already tried.</summary>
        public static double Slower(double plannedMs)
        {
            if (double.IsNaN(plannedMs) || plannedMs <= CTurnShape.MinSpeedMs + 1e-9) return double.NaN;
            return Math.Max(CTurnShape.MinSpeedMs, plannedMs * SlowerStep);
        }

        /// <summary>True if two line headings run the same way or opposite (within 10 degrees); NaN: no direction yet.</summary>
        public static bool IsParallel(double headingA, double headingB)
        {
            if (double.IsNaN(headingA) || double.IsNaN(headingB)) return true;
            return Math.Abs(Math.Sin(headingA - headingB)) < Math.Sin(10 * Math.PI / 180);
        }

        /// <summary>
        /// True if the line runs across the lines the strip was cut for (a pass in the strip: the strip does nothing).
        /// Only once the depth is set: before that the strip follows whatever line is chosen.
        /// </summary>
        public static bool IsAcross(double trackHeading, double stripHeading, bool depthSet)
        {
            return depthSet && !IsParallel(trackHeading, stripHeading);
        }

        /// <summary>
        /// The depth set by hand, one implement width more or less (delta passes); 0 = automatic again (the next
        /// turn sets it). Never deeper than a headland turn can be.
        /// </summary>
        public static double StepPasses(double needM, double swathM, int delta)
        {
            if (!(swathM > 0.1)) return needM;
            int passes = needM > 0 ? (int)Math.Round(Width(needM, swathM) / swathM) : 0;
            int next = Math.Max(0, passes + delta);
            if (next * swathM > MaxNeedM) return needM;
            return next * swathM;
        }

        /// <summary>The length of a path from the point at this index to its end (m).</summary>
        public static double PathLengthFrom(IList<vec3> path, int index)
        {
            if (path == null) return 0;
            double len = 0;
            for (int i = Math.Max(0, index); i < path.Count - 1; i++) len += Math.Sqrt(Dist2(path[i], path[i + 1]));
            return len;
        }

        /// <summary>The turn speed held under the strip's cap (NaN cap: no cap).</summary>
        public static double Capped(double speedMs, double capMs) => double.IsNaN(capMs) ? speedMs : Math.Min(speedMs, capMs);

        /// <summary>The smallest whole number of implement widths (at least one) that holds the turns. 0 before a turn was seen.</summary>
        public static double Width(double needM, double swathM)
        {
            if (!(needM > 0) || !(swathM > 0.1)) return 0;
            int k = Math.Max(1, (int)Math.Ceiling(needM / swathM - 1e-6));
            return k * swathM;
        }

        /// <summary>The deepest turn start seen so far; NaN, negative or too deep values are not turns at the field end.</summary>
        public static double Learn(double oldNeedM, double measuredM)
        {
            if (double.IsNaN(measuredM) || double.IsInfinity(measuredM) || measuredM <= 0 || measuredM > MaxNeedM) return oldNeedM;
            return Math.Max(oldNeedM, measuredM);
        }

        /// <summary>True if a boundary edge with this heading runs across the lines (a field end), not along them.</summary>
        public static bool IsEndEdge(double edgeHeading, double lineHeading)
        {
            double d = Math.Abs(Math.IEEERemainder(edgeHeading - lineHeading, Math.PI));   // 0 .. pi/2
            return d > EndEdgeMinDeg * Math.PI / 180.0;
        }

        /// <summary>The distance off a straight line through the start point with this heading.</summary>
        public static Func<vec3, double> StraightOffLine(vec3 start, double heading)
        {
            double sin = Math.Sin(heading), cos = Math.Cos(heading);
            return p => Math.Abs((p.easting - start.easting) * cos - (p.northing - start.northing) * sin);
        }

        /// <summary>The index of the last path point still on the line it comes in on.</summary>
        public static int DepartureIndex(IList<vec3> path, Func<vec3, double> offLine, double tol = DepartTolM)
        {
            if (path == null || path.Count == 0) return 0;
            for (int i = 1; i < path.Count; i++)
                if (offLine(path[i]) > tol) return i - 1;
            return path.Count - 1;
        }

        /// <summary>The distance from a point to the nearest part of an open polyline.</summary>
        public static double PolylineDistance(IList<vec3> line, vec3 p)
        {
            if (line == null || line.Count == 0) return double.MaxValue;
            if (line.Count == 1) return Math.Sqrt(Dist2(p, line[0]));
            double best = double.MaxValue;
            for (int i = 0; i < line.Count - 1; i++)
                best = Math.Min(best, SegmentDistance2(p, line[i], line[i + 1]));
            return Math.Sqrt(best);
        }

        private static double Dist2(vec3 a, vec3 b)
        {
            double de = a.easting - b.easting, dn = a.northing - b.northing;
            return de * de + dn * dn;
        }

        private static double SegmentDistance2(vec3 p, vec3 a, vec3 b)
        {
            double se = b.easting - a.easting, sn = b.northing - a.northing;
            double len2 = se * se + sn * sn;
            double t = len2 > 1e-12 ? ((p.easting - a.easting) * se + (p.northing - a.northing) * sn) / len2 : 0;
            if (t < 0) t = 0; else if (t > 1) t = 1;
            double de = p.easting - (a.easting + t * se), dn = p.northing - (a.northing + t * sn);
            return de * de + dn * dn;
        }
    }

    /// <summary>
    /// The U-turn strip of one field for one line heading: a point is in the strip if, going along the lines (either
    /// way), the first boundary it meets is a field end, no farther than the width measured square to that end. So
    /// the strip never reaches past a corner where the passes run on, and an oblique end gets the same depth.
    /// </summary>
    public class CTurnStrip
    {
        private double[] ae = new double[0], an = new double[0], be = new double[0], bn = new double[0];
        private bool[] isEnd = new bool[0];
        private double[] square = new double[0];   // |sin| of the edge to the lines: along-the-line to square-to-the-end
        private bool[] hasCut = new bool[0];       // this end edge has a cut line (the strip lies over it)
        private int[] fenceStart = new int[0], fenceCount = new int[0];
        private double dirE, dirN, width;
        private List<List<vec3>> fenceList = new List<List<vec3>>();

        /// <summary>The cut lines as pairs of points (for drawing).</summary>
        public List<vec3> CutPoints { get; } = new List<vec3>();

        /// <summary>True if there is a strip (a width and at least one cut line).</summary>
        public bool HasCut => CutPoints.Count > 0;

        public void Clear()
        {
            Build(new List<List<vec3>>(), 0, 0);
        }

        /// <summary>The fences (the outer one first, then the inner ones that are not driven through), the lines' heading and the depth.</summary>
        public void Build(IList<List<vec3>> fences, double lineHeading, double widthM)
        {
            fenceList = new List<List<vec3>>(fences);
            width = widthM;
            dirE = Math.Sin(lineHeading);
            dirN = Math.Cos(lineHeading);
            int total = 0;
            foreach (var f in fences) if (f.Count >= 3) total += f.Count;
            ae = new double[total]; an = new double[total]; be = new double[total]; bn = new double[total];
            isEnd = new bool[total]; square = new double[total]; hasCut = new bool[total];
            var starts = new List<int>();
            var counts = new List<int>();
            int s = 0;
            foreach (var f in fences)
            {
                if (f.Count < 3) continue;
                starts.Add(s);
                counts.Add(f.Count);
                for (int i = 0; i < f.Count; i++, s++)
                {
                    vec3 a = f[i], b = f[(i + 1) % f.Count];
                    ae[s] = a.easting; an[s] = a.northing; be[s] = b.easting; bn[s] = b.northing;
                    // the edge's own heading: a fence point's heading is averaged with the edge before it, so at a
                    // corner it lies between the end and the side and would bend the cut line
                    double edgeHeading = Math.Atan2(b.easting - a.easting, b.northing - a.northing);
                    bool isEdge = Math.Abs(b.easting - a.easting) + Math.Abs(b.northing - a.northing) > 1e-9;
                    isEnd[s] = isEdge && CTurnHeadland.IsEndEdge(edgeHeading, lineHeading);
                    square[s] = Math.Abs(Math.Sin(edgeHeading - lineHeading));
                }
            }

            fenceStart = starts.ToArray();
            fenceCount = counts.ToArray();

            CutPoints.Clear();
            if (!(width > 0)) return;
            for (int k = 0; k < total; k++)
            {
                if (!isEnd[k]) continue;
                // move the end along the lines, into the field, until it is the width away square to the end
                double inward = InwardSign(k);
                double along = width / square[k];
                double oe = dirE * inward * along, on = dirN * inward * along;
                double me = (ae[k] + be[k]) * 0.5 + oe, mn = (an[k] + bn[k]) * 0.5 + on;
                // only where the line, looking back from it, meets this end first (inside the field, nothing between)
                if (!InsideField(me, mn)) continue;
                int hit = FirstHit(me, mn, -inward, out double t);
                if (hit < 0 || !isEnd[hit] || Math.Abs(t * square[hit] - width) > 0.3) continue;
                CutPoints.Add(new vec3(ae[k] + oe, an[k] + on, 0));
                CutPoints.Add(new vec3(be[k] + oe, bn[k] + on, 0));
                hasCut[k] = true;
            }
        }

        /// <summary>
        /// How far ahead the cut line is, going along the lines the way that is nearer the travel heading (m): in the
        /// strip leaving it, the near line where the work starts; otherwise the line at the end ahead, negative once
        /// past it. NaN if there is no strip or the line runs out at a side.
        /// </summary>
        public double DistanceToCut(double e, double n, double travelHeading)
        {
            if (!HasCut) return double.NaN;
            // in the strip, leaving it: the line where the work starts is the near one, behind the field end left
            double outOf = DistanceOutOfStrip(e, n, travelHeading);
            if (outOf > 0) return outOf;
            int hit = FirstHit(e, n, AlongSign(travelHeading), out double t);
            if (hit < 0 || !isEnd[hit]) return double.NaN;
            return t - width / square[hit];
        }

        /// <summary>
        /// How far ahead the cut line of the field end behind is, going along the lines the way that is nearer the
        /// travel heading (m): where the line starts being worked when leaving the strip. Negative once out of it,
        /// NaN if there is no strip or a side is behind.
        /// </summary>
        public double DistanceOutOfStrip(double e, double n, double travelHeading)
        {
            if (!HasCut) return double.NaN;
            int hit = FirstHit(e, n, -AlongSign(travelHeading), out double t);
            if (hit < 0 || !isEnd[hit]) return double.NaN;
            return width / square[hit] - t;
        }

        // +1 if the travel heading is nearer the lines' heading, -1 if nearer the opposite way
        private double AlongSign(double travelHeading) => Math.Cos(travelHeading - Math.Atan2(dirE, dirN)) >= 0 ? 1 : -1;

        /// <summary>A line to work one field end's strip on: straight (two points, A and B) or a curve.</summary>
        public sealed class PassLine
        {
            public List<vec3> Points = new List<vec3>();
            public bool IsStraight;
        }

        /// <summary>
        /// One line per field end with a strip: half a swath in from the boundary, so the first pass has the
        /// implement's edge on the boundary and whole passes fill the strip up to the cut line. Straight ends give a
        /// straight line, others a curve along the end.
        /// </summary>
        public List<PassLine> EndPassLines(double swathM)
        {
            var lines = new List<PassLine>();
            if (!HasCut || !(swathM > 0)) return lines;
            double half = swathM * 0.5;

            for (int f = 0; f < fenceStart.Length; f++)
            {
                int s0 = fenceStart[f], n = fenceCount[f];
                // start after a segment without a cut, so a run is never split where the fence closes
                int first = -1;
                for (int i = 0; i < n; i++) if (!hasCut[s0 + i]) { first = i; break; }
                if (first < 0) continue;

                var run = new List<int>();
                for (int step = 1; step <= n; step++)
                {
                    int k = s0 + (first + step) % n;
                    if (hasCut[k]) { run.Add(k); continue; }
                    if (run.Count > 0) { AddPassLine(run, half, lines); run = new List<int>(); }
                }
                if (run.Count > 0) AddPassLine(run, half, lines);
            }
            return lines;
        }

        private void AddPassLine(List<int> run, double half, List<PassLine> lines)
        {
            // the corner pieces at either end turn away from the end: left out
            double ce = be[run[run.Count - 1]] - ae[run[0]], cn = bn[run[run.Count - 1]] - an[run[0]];
            double chordHeading = Math.Atan2(ce, cn);
            int lo = 0, hi = run.Count - 1;
            while (lo < hi && Off(run[lo], chordHeading) > 20) lo++;
            while (hi > lo && Off(run[hi], chordHeading) > 20) hi--;

            double startE = ae[run[lo]], startN = an[run[lo]], endE = be[run[hi]], endN = bn[run[hi]];
            double len = Math.Sqrt((endE - startE) * (endE - startE) + (endN - startN) * (endN - startN));
            if (len < 5) return;

            // straight if every point of the end is within half a metre of the line from its first to its last point
            double ue = (endE - startE) / len, un = (endN - startN) / len;
            bool straight = true;
            for (int i = lo; i <= hi && straight; i++)
                if (Math.Abs((ae[run[i]] - startE) * un - (an[run[i]] - startN) * ue) > 0.5) straight = false;

            var line = new PassLine { IsStraight = straight };
            if (straight)
            {
                // the left of the fence's direction is the field
                double oe = -un * half, on = ue * half;
                line.Points.Add(new vec3(startE + oe, startN + on, 0));
                line.Points.Add(new vec3(endE + oe, endN + on, 0));
            }
            else
            {
                for (int i = lo; i <= hi; i++)
                {
                    int k = run[i];
                    double se = be[k] - ae[k], sn = bn[k] - an[k];
                    double sl = Math.Sqrt(se * se + sn * sn);
                    if (sl < 1e-9) continue;
                    line.Points.Add(new vec3(ae[k] - sn / sl * half, an[k] + se / sl * half, 0));
                    if (i == hi) line.Points.Add(new vec3(be[k] - sn / sl * half, bn[k] + se / sl * half, 0));
                }
            }
            lines.Add(line);
        }

        // how far (degrees) segment k turns away from a heading
        private double Off(int k, double heading)
        {
            double h = Math.Atan2(be[k] - ae[k], bn[k] - an[k]);
            return Math.Abs(Math.IEEERemainder(h - heading, 2 * Math.PI)) * 180 / Math.PI;
        }

        /// <summary>True if the point is in the strip (left unworked).</summary>
        public bool InStrip(double e, double n)
        {
            return width > 0 && StartDepth(e, n) <= width;
        }

        /// <summary>How far, square to it, the field end the line runs into is (either way); MaxValue if a side comes first.</summary>
        public double StartDepth(double e, double n)
        {
            double best = double.MaxValue;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int hit = FirstHit(e, n, sign, out double t);
                if (hit >= 0 && isEnd[hit]) best = Math.Min(best, t * square[hit]);
            }
            return best;
        }

        // +1 or -1: which way along the lines goes into the field from end edge k (the fence's inward side is its left)
        private double InwardSign(int k)
        {
            double se = be[k] - ae[k], sn = bn[k] - an[k];
            // left normal of the edge direction (se, sn) is (-sn, se)
            return (-sn * dirE + se * dirN) >= 0 ? 1 : -1;
        }

        private bool InsideField(double e, double n)
        {
            if (fenceList.Count == 0 || !fenceList[0].IsPointInPolygon(new vec2(e, n))) return false;
            for (int i = 1; i < fenceList.Count; i++)
                if (fenceList[i].IsPointInPolygon(new vec2(e, n))) return false;
            return true;
        }

        // the first fence edge met going from the point along the lines (sign +1 forward, -1 back); -1 if none
        private int FirstHit(double e, double n, double sign, out double tBest)
        {
            double de = dirE * sign, dn = dirN * sign;
            tBest = double.MaxValue;
            int best = -1;
            for (int k = 0; k < ae.Length; k++)
            {
                double se = be[k] - ae[k], sn = bn[k] - an[k];
                double denom = de * sn - dn * se;
                if (Math.Abs(denom) < 1e-12) continue;
                double pe = ae[k] - e, pn = an[k] - n;
                double t = (pe * sn - pn * se) / denom;
                double u = (pe * dn - pn * de) / denom;
                if (t > 1e-9 && u >= -1e-9 && u <= 1 + 1e-9 && t < tBest) { tBest = t; best = k; }
            }
            return best;
        }
    }
}
