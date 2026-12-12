using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>
    /// U-turn shapes whose curvature never jumps: every turn eases in along a clothoid (curvature growing linearly with
    /// distance), holds the full turn at 1/R and eases out the same way. The rate at which curvature may grow (the
    /// sharpness sigma, 1/m^2) comes from how fast the steering turns at the turn speed, so the tractor can actually
    /// follow the plan instead of running wide at every arc start.
    ///
    /// Shapes are built in a local frame: start at (0, 0) heading north (0), headings in radians clockwise as in
    /// CYouTurn (easting += sin, northing += cos); a right turn raises the heading, a left turn lowers it.
    /// Place() moves a shape onto a start pose. Pure geometry: values in, points out.
    /// </summary>
    public static class CTurnShape
    {
        public const double SteerMargin = 0.7;        // plan for 70% of what the steering can do: room for its lag
        public const double MinSpeedMs = 1.5;         // a stop at the headland must not plan an infinitely sharp turn
        public const double MaxSpeedMs = 6.0;
        public const double MinPieceAngle = 30 * Math.PI / 180;
        public const double MaxPieceAngle = 150 * Math.PI / 180;

        /// <summary>
        /// The speed (m/s) to plan the next turn for: the faster of now and the last turn's trigger speed, because the
        /// next turn is built while the tractor is still speeding up out of the headland. NaN previous: now only.
        /// </summary>
        public static double TurnSpeedMs(double currentKmh, double previousTriggerKmh)
        {
            double kmh = Math.Abs(currentKmh);
            if (double.IsNaN(kmh)) kmh = 0;
            if (!double.IsNaN(previousTriggerKmh)) kmh = Math.Max(kmh, Math.Abs(previousTriggerKmh));
            return Math.Max(MinSpeedMs, Math.Min(MaxSpeedMs, kmh / 3.6));
        }

        /// <summary>
        /// Sharpness sigma (1/m^2): how fast curvature may change per metre. Bicycle model k = tan(d)/wb, so
        /// dk/ds = (dd/dt) / (v wb cos^2 d), taken at the steering angle of the full turn, with the safety margin.
        /// NaN when an input is missing or not positive.
        /// </summary>
        public static double Sharpness(double steerRateDegS, double speedMs, double wheelbaseM, double radiusM)
        {
            if (!(steerRateDegS > 0) || !(speedMs > 0) || !(wheelbaseM > 0) || !(radiusM > 0)
                || double.IsInfinity(steerRateDegS) || double.IsInfinity(speedMs) || double.IsInfinity(wheelbaseM) || double.IsInfinity(radiusM))
                return double.NaN;
            double c = Math.Cos(Math.Atan(wheelbaseM / radiusM));
            return SteerMargin * steerRateDegS * Math.PI / 180 / (speedMs * wheelbaseM * c * c);
        }

        /// <summary>
        /// A turn through thetaRad: clothoid in, arc at 1/R, clothoid out. When the clothoids alone turn more than
        /// theta the arc is left out and the peak curvature lowered to sqrt(theta sigma). A point every step metres
        /// and the exact end point. Null on invalid input.
        /// </summary>
        public static List<vec3> CcTurn(double thetaRad, double radiusM, double sigma, double step, bool turnLeft)
        {
            if (!(thetaRad > 0) || !(radiusM > 0) || !(sigma > 0) || !(step > 0)
                || double.IsInfinity(thetaRad) || double.IsInfinity(radiusM) || double.IsInfinity(sigma) || double.IsInfinity(step))
                return null;

            double kp = 1.0 / radiusM;
            double lc, la;
            if (thetaRad <= kp * kp / sigma)
            {
                kp = Math.Sqrt(thetaRad * sigma);
                lc = kp / sigma;
                la = 0;
            }
            else
            {
                lc = kp / sigma;
                la = (thetaRad - kp * kp / sigma) / kp;
            }
            double total = 2 * lc + la;

            // heading after s metres (exact for the piecewise-linear curvature)
            double Heading(double s)
            {
                if (s <= lc) return 0.5 * sigma * s * s;
                if (s <= lc + la) return 0.5 * kp * lc + kp * (s - lc);
                double r = Math.Max(0, total - s);
                return thetaRad - 0.5 * sigma * r * r;
            }

            double sign = turnLeft ? -1 : 1;
            var pts = new List<vec3> { new vec3(0, 0, 0) };
            double sub = step / 20, e = 0, n = 0, at = 0, nextOut = step;
            while (at < total)
            {
                double ds = Math.Min(sub, total - at);
                double h = sign * Heading(at + ds / 2);
                e += ds * Math.Sin(h);
                n += ds * Math.Cos(h);
                at += ds;
                bool end = at >= total;
                if (end || at >= nextOut - 1e-9)
                {
                    // the closing point only if it is not a sliver right after the last regular one
                    if (!end || total - (nextOut - step) > 1e-6 || pts.Count == 1)
                        pts.Add(new vec3(e, n, Wrap(sign * Heading(at))));
                    else
                        pts[pts.Count - 1] = new vec3(e, n, Wrap(sign * Heading(at)));
                    nextOut += step;
                }
            }
            return pts;
        }

        /// <summary>
        /// One piece of a wide turn: a CC turn through thetaRad and then 2 steps straight on, so the kept piece ends
        /// straight along the turn line. Null outside 30..150 degrees (a very oblique headland keeps the old shape).
        /// </summary>
        public static List<vec3> WidePiece(double thetaRad, double radiusM, double sigma, double step, bool turnLeft)
        {
            if (!(thetaRad >= MinPieceAngle - 1e-9) || !(thetaRad <= MaxPieceAngle + 1e-9)) return null;
            var pts = CcTurn(thetaRad, radiusM, sigma, step, turnLeft);
            if (pts == null) return null;
            vec3 last = pts[pts.Count - 1];
            for (int i = 1; i <= 2; i++)
                pts.Add(new vec3(last.easting + i * step * Math.Sin(last.heading), last.northing + i * step * Math.Cos(last.heading), last.heading));
            return pts;
        }

        /// <summary>Sideways distance (m) of the end of a 90 degree CC turn from its start line; NaN on bad input.</summary>
        public static double LateralReach90(double radiusM, double sigma)
        {
            var p = CcTurn(Math.PI / 2, radiusM, sigma, 0.1, false);
            return p == null ? double.NaN : p[p.Count - 1].easting;
        }

        /// <summary>
        /// The smallest track gap (m) that two 90 degree CC pieces fit side by side in: below it a wide turn's pieces
        /// would overlap and the CC omega drives the turn instead. Tends to 2R for an infinitely quick steering.
        /// </summary>
        public static double WideMinOffset(double radiusM, double sigma)
        {
            return 2 * LateralReach90(radiusM, sigma);
        }

        /// <summary>
        /// Wide turn (two pieces joined along the turn line) or omega? Smooth turns switch at WideMinOffset, where
        /// the two CC pieces fit; otherwise (or without a valid sigma) at 2R as before.
        /// </summary>
        public static bool UseWideTurn(double turnOffset, double radiusM, double sigma, bool smooth)
        {
            if (smooth && sigma > 0 && !double.IsInfinity(sigma))
            {
                double wide = WideMinOffset(radiusM, sigma);
                if (!double.IsNaN(wide)) return turnOffset > wide;
            }
            return turnOffset > radiusM * 2.0;
        }

        /// <summary>
        /// The U-turn onto a track offsetM to the turn side, ending reversed: three CC turns - away by alpha, toward by
        /// pi + 2 alpha, away by alpha. alpha &gt; 0 is the classic omega bulb for small gaps, alpha = 0 a single 180
        /// degree turn, alpha &lt; 0 three turns all toward the track (up to two 90 degree turns back to back at -pi/2)
        /// for gaps just above 2R. alpha is found by bisection to 1 mm. Null if the gap is out of reach or bad input.
        /// </summary>
        public static List<vec3> Omega(double offsetM, double radiusM, double sigma, double step, bool turnLeft)
        {
            if (double.IsNaN(offsetM) || double.IsInfinity(offsetM)) return null;
            double lo = -Math.PI / 2, hi = Math.PI / 2;
            double fLo = OmegaOffset(lo, radiusM, sigma, turnLeft), fHi = OmegaOffset(hi, radiusM, sigma, turnLeft);
            if (double.IsNaN(fLo) || double.IsNaN(fHi)) return null;
            // the offset falls as alpha grows: the widest reach at -pi/2, the narrowest at +pi/2
            if (offsetM > fLo + 1e-4 || offsetM < fHi - 1e-4) return null;

            double alpha = 0;
            for (int i = 0; i < 60; i++)
            {
                alpha = 0.5 * (lo + hi);
                double f = OmegaOffset(alpha, radiusM, sigma, turnLeft);
                if (double.IsNaN(f)) return null;
                if (Math.Abs(f - offsetM) < 1e-4) break;
                if (f > offsetM) lo = alpha; else hi = alpha;
            }
            var path = OmegaPath(alpha, radiusM, sigma, step, turnLeft);
            if (path == null || Math.Abs(Side(path, turnLeft) - offsetM) > 1e-3) return null;
            return path;
        }

        /// <summary>
        /// The one-sided omega in the local frame (start at the origin heading north): into a line offsetM to the turn
        /// side, reversed, with no bulge to the other side - at the field side the boundary is there. One turn toward
        /// the turn side through pi + theta past the line, then a short turn back through theta onto it; it ends a
        /// little further back along the new line than it started. Null when the gap is wider than the first turn
        /// reaches (about 2R: the plain shapes do those) or not on the turn side.
        /// </summary>
        public static List<vec3> OneSidedOmega(double offsetM, double radiusM, double sigma, double step, bool turnLeft)
        {
            if (!(offsetM > 0) || double.IsInfinity(offsetM)) return null;
            double lo = 1e-4, hi = Math.PI / 2;
            double fLo = OneSidedOffset(lo, radiusM, sigma, turnLeft), fHi = OneSidedOffset(hi, radiusM, sigma, turnLeft);
            if (double.IsNaN(fLo) || double.IsNaN(fHi)) return null;
            // the offset falls as theta grows: the widest after a half turn, the narrowest after three quarters
            if (offsetM > fLo + 1e-4 || offsetM < fHi - 1e-4) return null;

            double theta = lo;
            for (int i = 0; i < 60; i++)
            {
                theta = 0.5 * (lo + hi);
                double f = OneSidedOffset(theta, radiusM, sigma, turnLeft);
                if (double.IsNaN(f)) return null;
                if (Math.Abs(f - offsetM) < 1e-4) break;
                if (f > offsetM) lo = theta; else hi = theta;
            }
            var path = OneSidedPath(theta, radiusM, sigma, step, turnLeft);
            if (path == null || Math.Abs(Side(path, turnLeft) - offsetM) > 1e-3) return null;
            return path;
        }

        private static double OneSidedOffset(double theta, double radiusM, double sigma, bool turnLeft)
        {
            var p = OneSidedPath(theta, radiusM, sigma, 0.5, turnLeft);
            return p == null ? double.NaN : Side(p, turnLeft);
        }

        private static List<vec3> OneSidedPath(double theta, double radiusM, double sigma, double step, bool turnLeft)
        {
            var path = new List<vec3> { new vec3(0, 0, 0) };
            foreach (var (angle, left) in new[] { (Math.PI + theta, turnLeft), (theta, !turnLeft) })
            {
                var piece = CcTurn(angle, radiusM, sigma, step, left);
                if (piece == null) return null;
                var placed = Place(piece, path[path.Count - 1]);
                for (int i = 1; i < placed.Count; i++) path.Add(placed[i]);
            }
            return path;
        }

        private static double OmegaOffset(double alpha, double radiusM, double sigma, bool turnLeft)
        {
            var p = OmegaPath(alpha, radiusM, sigma, 0.5, turnLeft);
            return p == null ? double.NaN : Side(p, turnLeft);
        }

        private static double Side(List<vec3> p, bool turnLeft)
        {
            double e = p[p.Count - 1].easting;
            return turnLeft ? -e : e;
        }

        private static List<vec3> OmegaPath(double alpha, double radiusM, double sigma, double step, bool turnLeft)
        {
            bool outerLeft = alpha > 0 ? !turnLeft : turnLeft;      // the first and last pieces
            double outer = Math.Abs(alpha), middle = Math.PI + 2 * alpha;
            var path = new List<vec3> { new vec3(0, 0, 0) };
            foreach (var (angle, left) in new[] { (outer, outerLeft), (middle, turnLeft), (outer, outerLeft) })
            {
                if (angle < 1e-9) continue;
                var piece = CcTurn(angle, radiusM, sigma, step, left);
                if (piece == null) return null;
                var placed = Place(piece, path[path.Count - 1]);
                for (int i = 1; i < placed.Count; i++) path.Add(placed[i]);
            }
            return path;
        }

        /// <summary>
        /// The angle (0..pi) a wide-turn piece turns through so it ends running along the turn line: of the line's two
        /// directions, the one reached by turning toward the turn side by less than half a turn.
        /// </summary>
        public static double PieceAngle(double trackHeading, double turnLineHeading, bool turnLeft)
        {
            double best = 0;
            foreach (double dir in new[] { turnLineHeading, turnLineHeading + Math.PI })
            {
                double delta = Wrap(turnLeft ? trackHeading - dir : dir - trackHeading);
                if (delta > 0 && delta < Math.PI) best = delta;
            }
            return best;
        }

        /// <summary>
        /// Steps 3-4 of CYouTurn's placement: a shape lying inside the turn area is pushed forward along head in steps
        /// of 0.1 m until a point crosses the turn line (isOut); deleteSecondHalf keeps only the points before the
        /// first crossing one. invertHeading turns every heading round (an exit piece built backwards).
        /// </summary>
        public static List<vec3> PushToTouch(vec3[] arr, double head, Func<vec3, bool> isOut, bool deleteSecondHalf, bool invertHeading, out int touchIndex)
        {
            double sinHead = Math.Sin(head), cosHead = Math.Cos(head);
            int cnt = arr.Length;
            touchIndex = -1;
            bool touched = false;
            while (!touched)
            {
                for (int i = 0; i < cnt; i++)
                {
                    arr[i].easting += sinHead * 0.1;
                    arr[i].northing += cosHead * 0.1;
                }
                for (int a = 0; a < cnt; a++)
                {
                    if (isOut(arr[a]))
                    {
                        touchIndex = a;
                        touched = true;
                        break;
                    }
                }
            }

            var list = new List<vec3>(cnt);
            for (int i = 0; i < cnt; i++)
            {
                if (i == touchIndex && deleteSecondHalf) break;
                if (invertHeading) arr[i].heading += Math.PI;
                if (arr[i].heading >= 2 * Math.PI) arr[i].heading -= 2 * Math.PI;
                else if (arr[i].heading < 0) arr[i].heading += 2 * Math.PI;
                list.Add(arr[i]);
            }
            return list;
        }

        /// <summary>
        /// A smooth wide piece (WidePiece, placed) pushed onto the turn line. Cutting at the first crossing point would
        /// cut inside the curve, because the end runs along the line and points just before it cross in the same
        /// 0.1 m step: so the whole curve is kept up to its own end (straight, along the line, at most a step over it)
        /// and only the two straight points WidePiece added are dropped.
        /// </summary>
        public static List<vec3> PushWidePiece(List<vec3> piece, double head, Func<vec3, bool> isOut, bool invertHeading)
        {
            var list = PushToTouch(piece.ToArray(), head, isOut, false, invertHeading, out _);
            if (list.Count > 3) list.RemoveRange(list.Count - 2, 2);
            return list;
        }

        /// <summary>The shape moved so its start sits on start and its start heading is start.heading.</summary>
        public static List<vec3> Place(List<vec3> shape, vec3 start)
        {
            if (shape == null) return null;
            double c = Math.Cos(start.heading), s = Math.Sin(start.heading);
            var placed = new List<vec3>(shape.Count);
            foreach (vec3 p in shape)
                placed.Add(new vec3(start.easting + p.easting * c + p.northing * s,
                    start.northing - p.easting * s + p.northing * c,
                    Wrap(p.heading + start.heading)));
            return placed;
        }

        /// <summary>Signed curvature (1/m, + turning right) of the segment from point i to point i + 1.</summary>
        public static double CurvatureAt(List<vec3> pts, int i)
        {
            double d = Math.Sqrt((pts[i + 1].easting - pts[i].easting) * (pts[i + 1].easting - pts[i].easting)
                + (pts[i + 1].northing - pts[i].northing) * (pts[i + 1].northing - pts[i].northing));
            if (d < 1e-12) return 0;
            double dh = pts[i + 1].heading - pts[i].heading;
            while (dh > Math.PI) dh -= 2 * Math.PI;
            while (dh <= -Math.PI) dh += 2 * Math.PI;
            return dh / d;
        }

        private static double Wrap(double h)
        {
            h %= 2 * Math.PI;
            if (h < 0) h += 2 * Math.PI;
            return h;
        }
    }

    /// <summary>
    /// Holds the sharpness for one U-turn build. The turn is built over several frames (phases), and the wide/omega
    /// choice and the shapes depend on sigma, which follows the live speed: computed again only when a build starts
    /// (phase 0), so a speed change halfway cannot switch the turn type between the entry and the exit.
    /// </summary>
    public sealed class CTurnSigmaLatch
    {
        private double value = double.NaN;
        private bool held;

        public double Get(int phase, Func<double> compute)
        {
            if (phase == 0 || !held)
            {
                value = compute();
                held = true;
            }
            return value;
        }
    }
}
