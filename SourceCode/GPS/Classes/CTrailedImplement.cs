using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>
    /// A trailed implement kept on the line without a GPS on it: the tractor is steered so that the implement, not the
    /// tractor, runs on the line.
    ///
    /// Curves: a trailed implement cuts inside. On an arc the tractor's rear axle turns about a point on its line, so
    /// the hitch (h behind the axle) runs on sqrt(R^2 + h^2); a trailer whose axle is L behind its hitch runs on
    /// sqrt(R_hitch^2 - L^2), and a point d along its middle from its axle on sqrt(R_axle^2 + d^2). With a cart between
    /// (tow between tank) the same once more. So the working point runs on
    ///     R_work^2 = R^2 + h^2 - L_tank^2 - L_tool^2 + d^2,
    /// and for it to run on the line's radius the tractor has to drive
    ///     R = sqrt(R_line^2 + K),   K = L_tank^2 + L_tool^2 - h^2 - d^2,
    /// that much wider. Worked out from the line's curvature where the implement is - nothing to learn, at once.
    ///
    /// Slopes: the implement slides downhill by an amount only a measurement tells (implement, soil, depth): the driver
    /// measures it once on a known slope (cm per degree of roll, per implement); the tractor runs that much uphill.
    /// </summary>
    public static class CTrailedImplement
    {
        public const double MaxShiftM = 2.0;        // never more beside the line than this (a sharp corner of the line)
        public const double ShiftRateMs = 0.5;      // how fast the shift may change (m/s): no jerk at the start of a curve

        /// <summary>K of the formula above (m^2): what the trailing adds to the tractor's radius squared.</summary>
        public static double RadiusTerm(double hitchM, double tankM, double toolM, double workFromAxleM)
        {
            return tankM * tankM + toolM * toolM - hitchM * hitchM - workFromAxleM * workFromAxleM;
        }

        /// <summary>
        /// How far the tractor runs beside the line for the implement to be on it, for the line's curvature
        /// (1/m, + turning right) - positive: the tractor to the left of the line (outward in a right turn).
        /// </summary>
        public static double CurveShiftM(double curvature, double radiusTerm)
        {
            double k = Math.Abs(curvature);
            if (k < 1e-4) return 0;   // straighter than a 10 km radius: nothing
            double rLine = 1 / k;
            double r2 = rLine * rLine + radiusTerm;
            if (r2 <= 0) r2 = 0;
            double outward = Math.Sqrt(r2) - rLine;
            outward = Math.Max(-MaxShiftM, Math.Min(MaxShiftM, outward));
            // right turn (curvature +): outward is to the left, the guidance shift's + side
            return curvature > 0 ? outward : -outward;
        }

        /// <summary>
        /// Uphill for the slide measured: roll + is the right side down (the implement slides right), so the tractor
        /// runs to the left - the guidance shift's + side.
        /// </summary>
        public static double SlopeShiftM(double rollDeg, double cmPerDeg)
        {
            if (double.IsNaN(rollDeg) || Math.Abs(rollDeg) > 25 || cmPerDeg <= 0) return 0;
            return Math.Max(-MaxShiftM, Math.Min(MaxShiftM, rollDeg * cmPerDeg / 100));
        }

        /// <summary>
        /// The line's mean curvature (1/m, + turning right) over a stretch of it: from behindM behind the point at index
        /// to aheadM ahead of it, the points in the driving order. NaN when there is too little of it.
        /// </summary>
        public static double MeanCurvature(IList<vec2> points, int at, double behindM, double aheadM)
        {
            if (points == null || points.Count < 3 || at < 0 || at >= points.Count) return double.NaN;
            int from = at, to = at;
            double gone = 0;
            while (from > 0 && gone < behindM)
            {
                gone += Dist(points[from - 1], points[from]);
                from--;
            }
            gone = 0;
            while (to < points.Count - 1 && gone < aheadM)
            {
                gone += Dist(points[to], points[to + 1]);
                to++;
            }
            if (to - from < 2) return 0;
            // the heading turned over the stretch, by its length: the mean curvature
            double turned = 0, length = 0;
            double prev = Heading(points[from], points[from + 1]);
            length += Dist(points[from], points[from + 1]);
            for (int i = from + 1; i < to; i++)
            {
                double h = Heading(points[i], points[i + 1]);
                double dh = h - prev;
                while (dh > Math.PI) dh -= 2 * Math.PI;
                while (dh < -Math.PI) dh += 2 * Math.PI;
                turned += dh;
                length += Dist(points[i], points[i + 1]);
                prev = h;
            }
            // (the heading changes from the first stretch's middle to the last one's: half of each is not in it)
            double span = length - 0.5 * (Dist(points[from], points[from + 1]) + Dist(points[to - 1], points[to]));
            return span > 0.5 ? turned / span : 0;
        }

        private static double Dist(vec2 a, vec2 b) => Math.Sqrt((b.easting - a.easting) * (b.easting - a.easting) + (b.northing - a.northing) * (b.northing - a.northing));

        // 0 north, clockwise (as the program's headings): a right turn makes it grow
        private static double Heading(vec2 a, vec2 b) => Math.Atan2(b.easting - a.easting, b.northing - a.northing);
    }
}
