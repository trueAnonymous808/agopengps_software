using System;

namespace AgOpenGPS
{
    /// <summary>Pure pursuit's goal point on an open path (a contour strip, a recorded path).</summary>
    public static class CPathGoal
    {
        /// <summary>
        /// The point distance metres along the path from the place on it nearest the tractor (between points a and b).
        /// Past the path's end it goes straight on: a goal that stopped there came under the wheels, and a few
        /// centimetres beside it were steered at with full lock.
        /// </summary>
        public static vec2 Find(Func<int, vec2> path, int count, int a, int b, vec2 from, bool forwards, double distance)
        {
            int step = forwards ? 1 : -1;
            int end = forwards ? count - 1 : 0;

            // the direction of the last half metre or so of the path (two points can lie on each other)
            vec2 last = path(end);
            double de = 0, dn = 0;
            for (int i = end - step; i >= 0 && i < count; i -= step)
            {
                double length = glm.Distance(path(i), last);
                if (length < 0.5) continue;
                de = (last.easting - path(i).easting) / length;
                dn = (last.northing - path(i).northing) / length;
                break;
            }

            // already past the end: straight on from here
            bool onLastPiece = forwards ? b >= end : a <= end;
            if (onLastPiece && (from.easting - last.easting) * de + (from.northing - last.northing) * dn > 0)
                return new vec2(from.easting + de * distance, from.northing + dn * distance);

            vec2 at = from;
            double soFar = 0;
            for (int i = forwards ? b : a; i < count && i >= 0; i += step)
            {
                vec2 next = path(i);
                double length = glm.Distance(at, next);
                if (soFar + length > distance)
                {
                    double j = (distance - soFar) / length;
                    return new vec2(at.easting + j * (next.easting - at.easting), at.northing + j * (next.northing - at.northing));
                }
                soFar += length;
                at = next;
            }
            return new vec2(at.easting + de * (distance - soFar), at.northing + dn * (distance - soFar));
        }
    }
}
