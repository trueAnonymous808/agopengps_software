using AgOpenGPS.Core.Models;
using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>
    /// The field planner's basic geometry (the planner itself is CFieldPlanner): the boundary's straight sides, and
    /// how deep the turn into the next line reaches. Local east / north in metres, headings in radians clockwise
    /// from north as in CYouTurn.
    /// </summary>
    public static class CFieldPlan
    {
        /// <summary>Boundary edges shorter than this are not a field side to follow.</summary>
        public const double MinEdgeM = 10;

        /// <summary>
        /// The closed boundary with only the points that matter (Douglas-Peucker): no point of the original is
        /// further than toleranceM from the result. Split at the point furthest from the first one.
        /// </summary>
        public static List<vec2> Simplify(IList<vec2> ring, double toleranceM)
        {
            int n = ring.Count;
            if (n < 4) return new List<vec2>(ring);
            int far = 0;
            double best = -1;
            for (int i = 1; i < n; i++)
            {
                double d = Dist2(ring[0], ring[i]);
                if (d > best) { best = d; far = i; }
            }
            var keep = new bool[n];
            keep[0] = keep[far] = true;
            Mark(ring, 0, far, toleranceM, keep);
            Mark(ring, far, n, toleranceM, keep);   // n: back to point 0
            var result = new List<vec2>();
            for (int i = 0; i < n; i++) if (keep[i]) result.Add(ring[i]);
            return result;
        }

        // keep the points between from and to (to may be n: point 0 again) further than tol from their chord
        private static void Mark(IList<vec2> ring, int from, int to, double tol, bool[] keep)
        {
            var stack = new Stack<(int, int)>();
            stack.Push((from, to));
            while (stack.Count > 0)
            {
                (int a, int b) = stack.Pop();
                if (b - a < 2) continue;
                vec2 pa = ring[a], pb = ring[b % ring.Count];
                int worst = -1;
                double max = tol;
                for (int i = a + 1; i < b; i++)
                {
                    double d = SegmentDistance(pa, pb, ring[i]);
                    if (d > max) { max = d; worst = i; }
                }
                if (worst < 0) continue;
                keep[worst] = true;
                stack.Push((a, worst));
                stack.Push((worst, b));
            }
        }

        private static double Dist2(vec2 a, vec2 b) => (a.easting - b.easting) * (a.easting - b.easting) + (a.northing - b.northing) * (a.northing - b.northing);

        private static double SegmentDistance(vec2 a, vec2 b, vec2 p)
        {
            double de = b.easting - a.easting, dn = b.northing - a.northing;
            double len2 = de * de + dn * dn;
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((p.easting - a.easting) * de + (p.northing - a.northing) * dn) / len2)) : 0;
            double e = a.easting + t * de - p.easting, n = a.northing + t * dn - p.northing;
            return Math.Sqrt(e * e + n * n);
        }

        /// <summary>
        /// How deep the turn into the next line reaches along the lines (m): from the furthest point forward back
        /// to the deeper of where it leaves and where it joins the line. A wide turn (offset at least the wide
        /// minimum) is two quarter turns; else the omega, or the one-sided omega when allowed, whichever is deeper.
        /// </summary>
        public static double TurnDepth(double offsetM, double radiusM, double sigma, bool oneSided)
        {
            if (!(radiusM > 0)) return 0;
            if (double.IsNaN(sigma) || !(sigma > 0)) sigma = 1.0 / (radiusM * radiusM);   // a gentle default
            if (CTurnShape.UseWideTurn(offsetM, radiusM, sigma, true))
            {
                List<vec3> quarter = CTurnShape.CcTurn(Math.PI / 2, radiusM, sigma, 0.2, false);
                return quarter == null ? radiusM : quarter[quarter.Count - 1].northing;
            }
            double depth = Depth(CTurnShape.Omega(offsetM, radiusM, sigma, 0.2, false));
            if (oneSided) depth = Math.Max(depth, Depth(CTurnShape.OneSidedOmega(offsetM, radiusM, sigma, 0.2, false)));
            return depth > 0 ? depth : 2.5 * radiusM;   // no smooth shape: about what the Dubins path takes
        }

        /// <summary>
        /// The U-turn strip's depth the turns need (m, before rounding up to whole implement widths): the turn line's
        /// distance from the boundary, the implement's hold-back, and the turn itself.
        /// </summary>
        public static double StripNeed(double turnLineM, double insetM, double turnDepthM)
        {
            return Positive(turnLineM) + Positive(insetM) + Positive(turnDepthM);
        }

        private static double Positive(double v) => v > 0 && !double.IsInfinity(v) ? v : 0;

        private static double Depth(List<vec3> shape)
        {
            if (shape == null || shape.Count == 0) return 0;
            double max = 0, min = 0;
            foreach (vec3 p in shape)
            {
                max = Math.Max(max, p.northing);
                min = Math.Min(min, p.northing);
            }
            return max - min;
        }
    }
}
