using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>How far a point of the tractor is off a line made of points (a curve, a contour).</summary>
    public static class CLineOffset
    {
        // points looked at behind the front axle for the rear one
        private const int Behind = 12;

        /// <summary>The two points nearest p between two places in the list (both counted), in the list's order.</summary>
        public static bool Nearest(IReadOnlyList<vec3> line, vec3 p, int from, int to, out int a, out int b)
        {
            a = b = -1;
            double least = double.MaxValue, second = double.MaxValue;
            for (int i = Math.Max(0, from); i <= Math.Min(line.Count - 1, to); i++)
            {
                double de = p.easting - line[i].easting, dn = p.northing - line[i].northing, d = de * de + dn * dn;
                if (d < least) { second = least; b = a; least = d; a = i; }
                else if (d < second) { second = d; b = i; }
            }
            if (a > b) { int c = a; a = b; b = c; }
            return a >= 0;
        }

        /// <summary>The piece of the line beside the rear axle, given the one beside the front axle (its own included).</summary>
        public static bool RearPiece(IReadOnlyList<vec3> line, vec3 pivot, int frontA, int frontB, bool sameWay, out int a, out int b) =>
            Nearest(line, pivot, sameWay ? frontB - Behind : frontA, sameWay ? frontB : frontA + Behind, out a, out b);

        /// <summary>
        /// A point of the line moved sideways: to the driver's right for more than 0. A point's heading is the line's own;
        /// driven the other way, the driver's right is the line's left.
        /// </summary>
        public static vec3 MovedRight(vec3 p, bool sameWay, double byM)
        {
            double across = p.heading + glm.PIBy2, m = sameWay ? byM : -byM;
            return new vec3(p.easting + Math.Sin(across) * m, p.northing + Math.Cos(across) * m, p.heading);
        }

        /// <summary>The distance of p from the line through a and b (m), right of a to b positive; NaN on one spot.</summary>
        public static double Distance(vec3 a, vec3 b, vec3 p)
        {
            double de = b.easting - a.easting, dn = b.northing - a.northing, length = Math.Sqrt(de * de + dn * dn);
            return length < 1e-9 ? double.NaN : (dn * (p.easting - a.easting) - de * (p.northing - a.northing)) / length;
        }
    }
}
