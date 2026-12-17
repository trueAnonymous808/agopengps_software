using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace AgOpenGPS
{
    /// <summary>
    /// The bounding box of each coverage patch (its points from index 1 on; index 0 is the colour), kept up to date as
    /// the patch grows: patches only get points added at the end, and a cleared one starts over. The drawing uses it to
    /// leave out at once the patches wholly outside the view, instead of testing their points one by one every frame.
    /// A box only ever rejects patches whose every point the old test would also have rejected: the picture is the same.
    /// </summary>
    public static class CPatchBounds
    {
        private sealed class Box
        {
            public int Count = 1;
            public double MinE = double.MaxValue, MaxE = double.MinValue, MinN = double.MaxValue, MaxN = double.MinValue;
        }

        // keyed by the patch list itself; a patch dropped from the field takes its box with it
        private static readonly ConditionalWeakTable<List<vec3>, Box> boxes = new ConditionalWeakTable<List<vec3>, Box>();

        private static Box Of(List<vec3> patch)
        {
            Box b = boxes.GetValue(patch, _ => new Box());
            int n = patch.Count;
            if (n < b.Count)
            {
                // the list was cleared and filled again: start over
                b.Count = 1;
                b.MinE = b.MinN = double.MaxValue;
                b.MaxE = b.MaxN = double.MinValue;
            }
            for (int i = b.Count; i < n; i++)
            {
                double e = patch[i].easting, nn = patch[i].northing;
                if (e < b.MinE) b.MinE = e;
                if (e > b.MaxE) b.MaxE = e;
                if (nn < b.MinN) b.MinN = nn;
                if (nn > b.MaxN) b.MaxN = nn;
            }
            if (n > b.Count) b.Count = n;
            return b;
        }

        /// <summary>
        /// True when no point of the patch can be inside the view: for one of the frustum's planes (a·e + b·n + d, z = 0)
        /// even the box's corner furthest inside gives &lt;= 0. False: test the points as before.
        /// </summary>
        public static bool OutsideFrustum(List<vec3> patch, double[] frustum)
        {
            if (patch.Count < 2) return false;
            Box b = Of(patch);
            return Outside(b, frustum[0], frustum[1], frustum[3])       // right
                || Outside(b, frustum[4], frustum[5], frustum[7])       // left
                || Outside(b, frustum[16], frustum[17], frustum[19])    // bottom
                || Outside(b, frustum[20], frustum[21], frustum[23])    // top
                || Outside(b, frustum[8], frustum[9], frustum[11])      // far
                || Outside(b, frustum[12], frustum[13], frustum[15]);   // near
        }

        private static bool Outside(Box b, double a, double c, double d)
            => a * (a > 0 ? b.MaxE : b.MinE) + c * (c > 0 ? b.MaxN : b.MinN) + d <= 0;

        /// <summary>True when the patch's box lies wholly outside the rectangle (no point can be inside it).</summary>
        public static bool OutsideBox(List<vec3> patch, double minE, double maxE, double minN, double maxN)
        {
            if (patch.Count < 2) return false;
            Box b = Of(patch);
            return b.MaxE < minE || b.MinE > maxE || b.MaxN < minN || b.MinN > maxN;
        }
    }
}
