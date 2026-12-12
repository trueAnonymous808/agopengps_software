using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>The implement as the sweep calculation needs it (lengths signed as in the tool settings: negative = behind).</summary>
    public struct ToolGeometry
    {
        public double HitchLength;            // from the tractor pivot (tool.hitchLength)
        public bool IsTrailing, IsTBT;
        public double TankHitchLength;        // tool.tankTrailingHitchLength
        public double TrailingHitchLength;    // tool.trailingHitchLength
        public double ToolToPivotLength;      // tool.trailingToolToPivotLength
        public double Width, Offset;          // tool.width, tool.offset
    }

    /// <summary>
    /// How far the implement reaches beyond the tractor in a U-turn. The implement is walked behind the tractor
    /// path with the same hitch kinematics as Position.designer.cs; the overhang is how much further its outer
    /// corners get than the tractor, measured along a given direction (square to the turn line). The turn line
    /// is moved in by this much so the whole machine keeps the set distance from the boundary.
    /// Headings: radians, 0 = north, clockwise; easting += sin, northing += cos.
    /// </summary>
    public static class CToolSweep
    {
        public const double ReferenceSpeedMs = 3.0;   // speed the reference turns are built for (the overhang hardly depends on it)
        public const double CircleSigma = 1000;       // sharpness that makes CTurnShape pieces plain circle arcs (the old shapes)
        private const double Sample = 0.05;           // walking step, m

        /// <summary>
        /// The largest distance, along the direction normalHeading, by which an implement corner gets beyond the
        /// tractor's furthest point, with a straight lead-in before the shape and a straight lead-out after it.
        /// Never negative; 0 for invalid input.
        /// </summary>
        public static double Overhang(List<vec3> shape, ToolGeometry g, double normalHeading)
        {
            if (shape == null || shape.Count < 2 || !(g.Width > 0) || !Finite(g) || double.IsNaN(normalHeading)) return 0;

            List<vec3> path = BuildPath(shape, Lead(g), Lead(g), out _);
            double nx = Math.Sin(normalHeading), ny = Math.Cos(normalHeading);
            double tractorMax = double.MinValue, toolMax = double.MinValue;

            Walk(path, g, (i, p, ax, ay, bx, by) =>
            {
                tractorMax = Math.Max(tractorMax, p.easting * nx + p.northing * ny);
                toolMax = Math.Max(toolMax, Math.Max(ax * nx + ay * ny, bx * nx + by * ny));
            });

            double over = toolMax - tractorMax;
            return double.IsNaN(over) || over < 0 ? 0 : over;
        }

        /// <summary>
        /// The implement's two outer corners, about every step metres, while the tractor drives shape and then
        /// straight on for the implement's own length behind it (the settling lead-in before the shape is walked
        /// but not returned). Empty for invalid input.
        /// </summary>
        public static List<vec2> CornerTrack(List<vec3> shape, ToolGeometry g, double step)
        {
            var corners = new List<vec2>();
            if (shape == null || shape.Count < 2 || !(g.Width > 0) || !Finite(g)) return corners;

            double length = Math.Abs(g.HitchLength) + Math.Abs(g.TankHitchLength) + Math.Abs(g.TrailingHitchLength);
            List<vec3> path = BuildPath(shape, Lead(g), length, out int shapeStart);
            int every = Math.Max(1, (int)Math.Round(step / Sample));
            Walk(path, g, (i, p, ax, ay, bx, by) =>
            {
                if (i < shapeStart || (i - shapeStart) % every != 0) return;
                corners.Add(new vec2(ax, ay));
                corners.Add(new vec2(bx, by));
            });
            return corners;
        }

        /// <summary>The smallest and largest sideways position (to the right of travelHeading) of the path points.</summary>
        public static void LateralSpan(IList<vec3> path, double travelHeading, out double min, out double max)
        {
            min = double.MaxValue; max = double.MinValue;
            if (path == null || double.IsNaN(travelHeading)) { min = max = double.NaN; return; }
            double rx = Math.Cos(travelHeading), ry = -Math.Sin(travelHeading);
            foreach (vec3 p in path)
            {
                double lat = p.easting * rx + p.northing * ry;
                if (lat < min) min = lat;
                if (lat > max) max = lat;
            }
            if (min > max) min = max = double.NaN;
        }

        /// <summary>
        /// How much further the turn must be held back so no implement corner is out. Each corner is first moved
        /// sideways into the strip the tractor turns in (latMin..latMax across the travel): beside it, past the side
        /// turn line on the outermost pass, the turn line has its cut corners and the side, which holding back
        /// cannot help. If the moved corner isOut, the distance back against the travel to the nearest turn-line
        /// segment at least 30 degrees across the track is how much more to hold back. Hits further back than
        /// maxBack are not this turn's. 0 for invalid input.
        /// </summary>
        public static double HoldBackShortfall(IList<vec2> corners, IList<List<vec3>> turnLines, double travelHeading,
            double latMin, double latMax, double maxBack, Func<vec2, bool> isOut)
        {
            if (corners == null || turnLines == null || double.IsNaN(travelHeading) || !(maxBack > 0)
                || double.IsNaN(latMin) || double.IsNaN(latMax) || latMin > latMax) return 0;
            const double Eps = 0.05;
            double ux = Math.Sin(travelHeading), uy = Math.Cos(travelHeading);
            double rxl = uy, ryl = -ux;                                 // to the right of the travel
            double shortfall = 0;

            foreach (vec2 c0 in corners)
            {
                double lat = c0.easting * rxl + c0.northing * ryl;
                double shift = Math.Min(latMax, Math.Max(latMin, lat)) - lat;
                var c = new vec2(c0.easting + rxl * shift, c0.northing + ryl * shift);
                if (!isOut(c)) continue;

                double best = double.MaxValue;
                foreach (var line in turnLines)
                {
                    if (line == null || line.Count < 2) continue;
                    for (int i = 0; i < line.Count; i++)
                    {
                        vec3 a = line[i], b = line[(i + 1) % line.Count];
                        double dx = b.easting - a.easting, dy = b.northing - a.northing;
                        double len = Math.Sqrt(dx * dx + dy * dy);
                        if (len < 1e-9) continue;
                        dx /= len; dy /= len;
                        double cross = ux * dy - uy * dx;             // sin of the angle between track and segment
                        if (Math.Abs(cross) < 0.5) continue;

                        // c - t*u = a + s*d  ->  t back along the track, s along the segment
                        double rx = c.easting - a.easting, ry = c.northing - a.northing;
                        double t = (rx * dy - ry * dx) / cross;
                        if (t < 0 || t > maxBack) continue;
                        double s = (ux * ry - uy * rx) / cross;
                        if (s < -Eps || s > len + Eps) continue;
                        if (t < best) best = t;
                    }
                }
                if (best < double.MaxValue && best > shortfall) shortfall = best;
            }
            return shortfall;
        }

        /// <summary>Room left before the start of the turn, after holding it back more, for the turn to still trigger, m.</summary>
        public const double MinAheadM = 5;

        /// <summary>
        /// Hold the built turn back further: not when it was built the old way, after 3 rounds, or when the start of
        /// the turn (aheadM along the travel from the tractor) would come within MinAheadM of the tractor.
        /// </summary>
        public static bool CanHoldBackMore(bool builtOldWay, int rounds, double aheadM, double moreM)
            => !builtOldWay && rounds < 3 && aheadM - moreM > MinAheadM;

        /// <summary>
        /// A further hold-back that could not be built: rebuild with the last one that did (once), rather than
        /// dropping the hold-back altogether.
        /// </summary>
        public static bool RestoreLastHoldBack(int rounds, bool restored) => rounds > 0 && !restored;

        /// <summary>
        /// How far to move the turn line in for this implement: the largest overhang over the turns the U-turn
        /// builder can make - wide pieces of 30, 90 and 150 degrees (measured square to the line they run along)
        /// and the omega for 1 to 4 swaths where that is an omega - both ways round. Never negative.
        /// </summary>
        public static double TurnInset(ToolGeometry g, double radiusM, double sigma, double swathM, bool smooth)
        {
            if (!(radiusM > 0) || !(g.Width > 0)) return 0;
            double s = (!smooth || double.IsNaN(sigma) || sigma <= 0) ? CircleSigma : sigma;
            double step = radiusM * 0.05;
            double inset = 0;

            for (int dir = 0; dir < 2; dir++)
            {
                bool left = dir == 1;
                foreach (double deg in new[] { 30.0, 90.0, 150.0 })
                {
                    double theta = deg * Math.PI / 180;
                    var piece = CTurnShape.WidePiece(theta, radiusM, s, step, left);
                    if (piece == null) continue;
                    double normal = left ? -theta + Math.PI / 2 : theta - Math.PI / 2;
                    inset = Math.Max(inset, Overhang(piece, g, normal));

                    // the exit piece is the same shape driven backwards: along the turn line, then away from it -
                    // where a rigid tool behind the tractor swings its rear corner out towards the boundary
                    var exit = new List<vec3>(piece.Count);
                    for (int i = piece.Count - 1; i >= 0; i--)
                        exit.Add(new vec3(piece[i].easting, piece[i].northing, piece[i].heading + Math.PI));
                    inset = Math.Max(inset, Overhang(exit, g, normal));
                }

                if (!(swathM > 0)) continue;
                for (int k = 1; k <= 4; k++)
                {
                    double d = k * swathM;
                    if (CTurnShape.UseWideTurn(d, radiusM, s, smooth)) break;
                    var omega = CTurnShape.Omega(d, radiusM, s, step, left);
                    if (omega != null) inset = Math.Max(inset, Overhang(omega, g, 0));
                }
            }
            return inset;
        }

        /// <summary>The inset to use: none when the switch is off or for K-turns (the sweep only covers driving forward).</summary>
        public static double InsetFor(bool isToolInside, int uTurnStyle, Func<double> compute)
        {
            if (!isToolInside || uTurnStyle != 0) return 0;
            return compute();
        }

        /// <summary>
        /// Worth rebuilding the turn lines: the inset moved more than 5 cm. Smaller changes come from the learned
        /// steering rate drifting and would only reset the created U-turn for nothing.
        /// </summary>
        public static bool InsetChanged(double newInset, double oldInset) => Math.Abs(newInset - oldInset) > 0.05;

        /// <summary>
        /// How far ahead of each turn point, along the direction of travel into the headland, the turn line must
        /// still be clear: the inset, made longer on an oblique headland so it is the inset square to the turn line
        /// (at most twice the inset, for lines nearly parallel to the track). Zero when there is no inset.
        /// Only the turn is held back this way; the turn line itself stays at the set distance, so the passes along
        /// the sides of the field (tractor half a width from the boundary) still get their turns.
        /// </summary>
        public static void Push(double inset, double travelHeading, double turnLineHeading, out double east, out double north)
        {
            east = north = 0;
            if (!(inset > 0) || double.IsNaN(travelHeading) || double.IsNaN(turnLineHeading)) return;
            double s = inset / Math.Max(0.5, Math.Abs(Math.Sin(turnLineHeading - travelHeading)));
            east = Math.Sin(travelHeading) * s;
            north = Math.Cos(travelHeading) * s;
        }

        public enum TurnFit { Fits, HoldBackMore, DoesNotFit }

        /// <summary>Tolerance of the built-turn check: what the implement may be short of the set distance, m.</summary>
        public const double FitTolerance = 0.10;

        /// <summary>
        /// The verdict on a built turn from how much further it would have to be held back (HoldBackShortfall):
        /// within the tolerance it fits; otherwise hold it back more while that is still possible, else it does not fit.
        /// </summary>
        public static TurnFit Judge(double shortfall, bool canHoldBackMore)
        {
            if (!(shortfall > FitTolerance)) return TurnFit.Fits;
            return canHoldBackMore ? TurnFit.HoldBackMore : TurnFit.DoesNotFit;
        }

        /// <summary>
        /// A held-back turn that has to be built the old way: going round an obstacle back onto the same line (the
        /// headland on that side lies the other way, so the push would point away from it), or an end of the run
        /// along the turn line not found from the pushed piece. Without a push nothing changes from the original.
        /// </summary>
        public static bool HoldBackFails(bool pushOn, bool isOutSameLine, bool startFound, bool goalFound)
            => pushOn && (isOutSameLine || !startFound || !goalFound);

        // ---- helpers ----

        // straight lead-in / lead-out long enough for the trailed parts to settle behind the tractor
        private static double Lead(ToolGeometry g)
            => Math.Max(10, 4 * (Math.Abs(g.HitchLength) + Math.Abs(g.TankHitchLength) + Math.Abs(g.TrailingHitchLength)));

        // walks the implement behind the tractor path (Position.designer.cs kinematics); visit gets the sample
        // index, the tractor point and the two outer corners (across the tool heading, shifted by the offset)
        private static void Walk(List<vec3> path, ToolGeometry g, Action<int, vec3, double, double, double, double> visit)
        {
            vec3 p0 = path[0];
            double hx = p0.easting + Math.Sin(p0.heading) * g.HitchLength, hy = p0.northing + Math.Cos(p0.heading) * g.HitchLength;
            double tankHead = p0.heading, pivotHead = p0.heading;
            double tx = hx + Math.Sin(tankHead) * g.TankHitchLength, ty = hy + Math.Cos(tankHead) * g.TankHitchLength;
            if (!g.IsTBT) { tx = hx; ty = hy; }
            double px = tx + Math.Sin(pivotHead) * g.TrailingHitchLength, py = ty + Math.Cos(pivotHead) * g.TrailingHitchLength;
            double half = g.Width * 0.5;

            for (int i = 0; i < path.Count; i++)
            {
                vec3 p = path[i];
                hx = p.easting + Math.Sin(p.heading) * g.HitchLength;
                hy = p.northing + Math.Cos(p.heading) * g.HitchLength;

                double toolX, toolY, toolHead;
                if (g.IsTrailing)
                {
                    if (g.IsTBT)
                    {
                        tankHead = Follow(hx - tx, hy - ty, tankHead);
                        tx = hx + Math.Sin(tankHead) * g.TankHitchLength;
                        ty = hy + Math.Cos(tankHead) * g.TankHitchLength;
                    }
                    else
                    {
                        tankHead = p.heading;
                        tx = hx; ty = hy;
                    }
                    pivotHead = Follow(tx - px, ty - py, tankHead);
                    px = tx + Math.Sin(pivotHead) * g.TrailingHitchLength;
                    py = ty + Math.Cos(pivotHead) * g.TrailingHitchLength;

                    toolHead = pivotHead;
                    toolX = tx + Math.Sin(pivotHead) * (g.TrailingHitchLength - g.ToolToPivotLength);
                    toolY = ty + Math.Cos(pivotHead) * (g.TrailingHitchLength - g.ToolToPivotLength);
                }
                else
                {
                    toolHead = p.heading;
                    toolX = hx; toolY = hy;
                }

                double rx = Math.Cos(toolHead), ry = -Math.Sin(toolHead);
                double left = g.Offset - half, right = g.Offset + half;
                visit(i, p, toolX + rx * left, toolY + ry * left, toolX + rx * right, toolY + ry * right);
            }
        }

        private static bool Finite(ToolGeometry g)
        {
            double sum = g.HitchLength + g.TankHitchLength + g.TrailingHitchLength + g.ToolToPivotLength + g.Width + g.Offset;
            return !double.IsNaN(sum) && !double.IsInfinity(sum);
        }

        // heading from the trailing point towards the point pulling it; keep the old one when they coincide
        private static double Follow(double dx, double dy, double fallback)
        {
            return dx * dx + dy * dy < 1e-12 ? fallback : Math.Atan2(dx, dy);
        }

        // the lead-in straight, the shape resampled to the walking step, the lead-out straight
        private static List<vec3> BuildPath(List<vec3> shape, double lead, double leadOut, out int shapeStart)
        {
            var path = new List<vec3>();
            vec3 a = shape[0];
            int nLead = (int)Math.Ceiling(lead / Sample);
            shapeStart = nLead;
            for (int i = nLead; i > 0; i--)
            {
                double s = i * Sample;
                path.Add(new vec3(a.easting - Math.Sin(a.heading) * s, a.northing - Math.Cos(a.heading) * s, a.heading));
            }
            path.Add(a);

            for (int i = 1; i < shape.Count; i++)
            {
                vec3 p = shape[i - 1], q = shape[i];
                double dist = Math.Sqrt((q.easting - p.easting) * (q.easting - p.easting) + (q.northing - p.northing) * (q.northing - p.northing));
                int n = Math.Max(1, (int)Math.Ceiling(dist / Sample));
                double dh = Math.Atan2(Math.Sin(q.heading - p.heading), Math.Cos(q.heading - p.heading));
                for (int k = 1; k <= n; k++)
                {
                    double f = (double)k / n;
                    path.Add(new vec3(p.easting + (q.easting - p.easting) * f, p.northing + (q.northing - p.northing) * f, p.heading + dh * f));
                }
            }

            vec3 b = shape[shape.Count - 1];
            int nOut = (int)Math.Ceiling(leadOut / Sample);
            for (int i = 1; i <= nOut; i++)
            {
                double s = i * Sample;
                path.Add(new vec3(b.easting + Math.Sin(b.heading) * s, b.northing + Math.Cos(b.heading) * s, b.heading));
            }
            return path;
        }
    }
}
