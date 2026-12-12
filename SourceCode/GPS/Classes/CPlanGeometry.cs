using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>
    /// Polygon helpers for the field planner: local east / north in metres. Rings are closed implicitly (the last
    /// point joins the first). Counter-clockwise (field on the left of each edge) is what the planner works with.
    /// </summary>
    public static class CPlanGeometry
    {
        /// <summary>Signed area (m²): positive when counter-clockwise.</summary>
        public static double SignedArea(IList<vec2> ring)
        {
            double a = 0;
            for (int i = 0, n = ring.Count; i < n; i++)
            {
                vec2 p = ring[i], q = ring[(i + 1) % n];
                a += p.easting * q.northing - q.easting * p.northing;
            }
            return a * 0.5;
        }

        public static double Area(IList<vec2> ring) => Math.Abs(SignedArea(ring));

        /// <summary>The ring counter-clockwise (a copy).</summary>
        public static List<vec2> Ccw(IList<vec2> ring)
        {
            var r = new List<vec2>(ring);
            if (SignedArea(r) < 0) r.Reverse();
            return r;
        }

        public static double Perimeter(IList<vec2> ring)
        {
            double s = 0;
            for (int i = 0, n = ring.Count; i < n; i++) s += Dist(ring[i], ring[(i + 1) % n]);
            return s;
        }

        public static double Dist(vec2 a, vec2 b)
        {
            double de = b.easting - a.easting, dn = b.northing - a.northing;
            return Math.Sqrt(de * de + dn * dn);
        }

        /// <summary>
        /// The ring moved in, each edge by its own distance (negative: out), so a headland can be all around, only at
        /// the ends or on chosen sides. Corners where the sides meet square-cut (the mitre) where that is exact, rounded
        /// where the moved edges part (an inner corner moved in, an outer corner moved out), as a headland pass drives
        /// it. Edges that the move swallows are dropped. Null when nothing is left or the result crosses itself (the
        /// field is too narrow somewhere for that headland). ring: counter-clockwise; dist: one per edge (i to i+1).
        /// </summary>
        public static List<vec2> Inset(IList<vec2> ring, IList<double> dist)
        {
            int n = ring.Count;
            if (n < 3 || dist.Count != n) return null;

            // one line per edge: its original ends, direction, left normal and distance
            var lines = new List<int>();
            var u = new vec2[n];
            var nrm = new vec2[n];
            for (int i = 0; i < n; i++)
            {
                vec2 p = ring[i], q = ring[(i + 1) % n];
                double len = Dist(p, q);
                if (len < 1e-6) continue;
                u[i] = new vec2((q.easting - p.easting) / len, (q.northing - p.northing) / len);
                nrm[i] = new vec2(-u[i].northing, u[i].easting);
                lines.Add(i);
            }

            // drop the lines whose moved edge turns back on itself (the move swallows them), one at a time
            for (int guard = 0; guard < n + 2; guard++)
            {
                if (lines.Count < 3) return null;
                int worst = -1;
                double worstLen = 0;
                int m = lines.Count;
                var start = new vec2[m];
                var end = new vec2[m];
                for (int k = 0; k < m; k++)
                {
                    int prev = lines[(k - 1 + m) % m], cur = lines[k], next = lines[(k + 1) % m];
                    start[k] = Joint(ring, n, prev, cur, u, nrm, dist, true);
                    end[k] = Joint(ring, n, cur, next, u, nrm, dist, false);
                }
                for (int k = 0; k < m; k++)
                {
                    int cur = lines[k];
                    double along = (end[k].easting - start[k].easting) * u[cur].easting + (end[k].northing - start[k].northing) * u[cur].northing;
                    if (along < -1e-6 && along < worstLen) { worstLen = along; worst = k; }
                }
                if (worst < 0) break;
                lines.RemoveAt(worst);
            }
            if (lines.Count < 3) return null;

            // the corners: square-cut, or rounded where the moved edges part
            var result = new List<vec2>();
            int count = lines.Count;
            for (int k = 0; k < count; k++)
            {
                int prev = lines[(k - 1 + count) % count], cur = lines[k];
                double cross = u[prev].easting * u[cur].northing - u[prev].northing * u[cur].easting;
                bool adjacent = (prev + 1) % n == cur;
                double d = dist[cur];
                if (adjacent && Math.Abs(dist[prev] - d) < 1e-9 && Math.Abs(d) > 1e-9 && cross * d < -1e-9)
                {
                    // round: an arc around the original corner from the one moved edge to the other
                    vec2 c = ring[cur];
                    double a0 = Math.Atan2(nrm[prev].northing, nrm[prev].easting), a1 = Math.Atan2(nrm[cur].northing, nrm[cur].easting);
                    double sweep = Math.IEEERemainder(a1 - a0, 2 * Math.PI);
                    int steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (10 * Math.PI / 180)));
                    // drawn round the outside of the arc (its tangents), so no point of it is nearer the corner than d
                    double step = sweep / steps, rOut = d / Math.Cos(step / 2);
                    result.Add(new vec2(c.easting + Math.Cos(a0) * d, c.northing + Math.Sin(a0) * d));
                    for (int s = 1; s <= steps; s++)
                    {
                        double a = a0 + step * (s - 0.5);
                        result.Add(new vec2(c.easting + Math.Cos(a) * rOut, c.northing + Math.Sin(a) * rOut));
                    }
                    result.Add(new vec2(c.easting + Math.Cos(a0 + sweep) * d, c.northing + Math.Sin(a0 + sweep) * d));
                }
                else
                {
                    vec2 j0 = Joint(ring, n, prev, cur, u, nrm, dist, true);
                    vec2 j1 = Joint(ring, n, prev, cur, u, nrm, dist, false);
                    result.Add(j1);
                    if (Dist(j0, j1) > 1e-6) result.Add(j0);
                }
            }
            result = Dedupe(result);
            if (result.Count < 3 || SignedArea(result) <= 0 || SelfIntersects(result)) return null;
            return result;
        }

        /// <summary>The ring moved in by the same distance all around (negative: out).</summary>
        public static List<vec2> Inset(IList<vec2> ring, double distM)
        {
            var d = new double[ring.Count];
            for (int i = 0; i < d.Length; i++) d[i] = distM;
            return Inset(ring, d);
        }

        // where moved line a meets moved line b (a before b): one point, or for (near) parallel lines the step between
        // them - forB picks b's end of the step, else a's
        private static vec2 Joint(IList<vec2> ring, int n, int a, int b, vec2[] u, vec2[] nrm, IList<double> dist, bool forB)
        {
            vec2 pa = Move(ring[a], nrm[a], dist[a]);
            vec2 pb = Move(ring[b], nrm[b], dist[b]);
            double cross = u[a].easting * u[b].northing - u[a].northing * u[b].easting;
            if (Math.Abs(cross) < 1e-6)
            {
                // parallel: a's moved end and b's moved start (the same corner when they were neighbours)
                vec2 aEnd = Move(ring[(a + 1) % n], nrm[a], dist[a]);
                return forB ? pb : aEnd;
            }
            double t = ((pb.easting - pa.easting) * u[b].northing - (pb.northing - pa.northing) * u[b].easting) / cross;
            return new vec2(pa.easting + u[a].easting * t, pa.northing + u[a].northing * t);
        }

        private static vec2 Move(vec2 p, vec2 nrm, double d) => new vec2(p.easting + nrm.easting * d, p.northing + nrm.northing * d);

        private static List<vec2> Dedupe(List<vec2> pts)
        {
            var r = new List<vec2>();
            foreach (vec2 p in pts)
                if (r.Count == 0 || Dist(r[r.Count - 1], p) > 1e-4) r.Add(p);
            while (r.Count > 1 && Dist(r[0], r[r.Count - 1]) <= 1e-4) r.RemoveAt(r.Count - 1);
            return r;
        }

        /// <summary>True if two edges that are not neighbours cross.</summary>
        public static bool SelfIntersects(IList<vec2> ring)
        {
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                vec2 a = ring[i], b = ring[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    if (SegmentsCross(a, b, ring[j], ring[(j + 1) % n])) return true;
                }
            }
            return false;
        }

        private static bool SegmentsCross(vec2 p1, vec2 p2, vec2 p3, vec2 p4)
        {
            double d1 = Orient(p3, p4, p1), d2 = Orient(p3, p4, p2), d3 = Orient(p1, p2, p3), d4 = Orient(p1, p2, p4);
            return ((d1 > 1e-9 && d2 < -1e-9) || (d1 < -1e-9 && d2 > 1e-9)) && ((d3 > 1e-9 && d4 < -1e-9) || (d3 < -1e-9 && d4 > 1e-9));
        }

        private static double Orient(vec2 a, vec2 b, vec2 c) => (b.easting - a.easting) * (c.northing - a.northing) - (b.northing - a.northing) * (c.easting - a.easting);

        /// <summary>True if the point is inside the ring (even-odd).</summary>
        public static bool Contains(IList<vec2> ring, double e, double n)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                vec2 a = ring[i], b = ring[j];
                if ((a.northing > n) != (b.northing > n)
                    && e < (b.easting - a.easting) * (n - a.northing) / (b.northing - a.northing) + a.easting)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// Where a line through origin with this heading is inside the area (the outer ring minus the holes, even-odd
        /// over all rings): along-line distances from origin, in pairs, in order.
        /// </summary>
        public static List<double> Clip(IList<IList<vec2>> rings, vec2 origin, double heading)
        {
            double se = Math.Sin(heading), cn = Math.Cos(heading);
            var hits = new List<double>();
            foreach (IList<vec2> ring in rings)
            {
                if (ring == null) continue;
                for (int i = 0; i < ring.Count; i++)
                {
                    vec2 p = ring[i], q = ring[(i + 1) % ring.Count];
                    double sp = (p.easting - origin.easting) * cn - (p.northing - origin.northing) * se;
                    double sq = (q.easting - origin.easting) * cn - (q.northing - origin.northing) * se;
                    if ((sp > 0) == (sq > 0)) continue;
                    double t = sp / (sp - sq);
                    double e = p.easting + t * (q.easting - p.easting), nn = p.northing + t * (q.northing - p.northing);
                    hits.Add((e - origin.easting) * se + (nn - origin.northing) * cn);
                }
            }
            hits.Sort();
            if (hits.Count % 2 == 1) hits.RemoveAt(hits.Count - 1);
            return hits;
        }

        /// <summary>The ring with a point at least every spacing metres (for lines the program drives and draws).</summary>
        public static List<vec2> Densify(IList<vec2> ring, double spacingM, bool closed = true)
        {
            var r = new List<vec2>();
            int n = ring.Count;
            int edges = closed ? n : n - 1;
            for (int i = 0; i < edges; i++)
            {
                vec2 p = ring[i], q = ring[(i + 1) % n];
                int steps = Math.Max(1, (int)Math.Ceiling(Dist(p, q) / spacingM));
                for (int s = 0; s < steps; s++)
                    r.Add(new vec2(p.easting + (q.easting - p.easting) * s / steps, p.northing + (q.northing - p.northing) * s / steps));
            }
            if (!closed && n > 0) r.Add(ring[n - 1]);
            return r;
        }

        /// <summary>Distance (m) from the point to the segment.</summary>
        public static double SegmentDistance(vec2 a, vec2 b, double e, double n)
        {
            double de = b.easting - a.easting, dn = b.northing - a.northing;
            double len2 = de * de + dn * dn;
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((e - a.easting) * de + (n - a.northing) * dn) / len2)) : 0;
            double x = a.easting + t * de - e, y = a.northing + t * dn - n;
            return Math.Sqrt(x * x + y * y);
        }
    }
}
