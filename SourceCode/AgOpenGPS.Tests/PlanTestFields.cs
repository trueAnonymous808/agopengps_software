using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// Test fields for the field planner: the shapes a farm has (square, turned, skewed ends, triangles, L and notch,
    /// narrow strips, curved sides, a pond inside, a densely stored boundary, a tiny plot). Local metres.
    /// </summary>
    public sealed class PlanTestField
    {
        public string Name;
        public List<vec2> Fence;
        public List<List<vec2>> Obstacles = new List<List<vec2>>();
        public override string ToString() => Name;
    }

    public static class PlanTestFields
    {
        public static List<vec2> Poly(params double[] xy)
        {
            var r = new List<vec2>();
            for (int i = 0; i + 1 < xy.Length; i += 2) r.Add(new vec2(xy[i], xy[i + 1]));
            return r;
        }

        public static List<vec2> Rotate(List<vec2> ring, double deg)
        {
            double a = deg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            return ring.Select(p => new vec2(p.easting * c - p.northing * s, p.easting * s + p.northing * c)).ToList();
        }

        public static List<vec2> Circle(double e, double n, double r, int points)
        {
            var c = new List<vec2>();
            for (int i = 0; i < points; i++)
            {
                double a = 2 * Math.PI * i / points;
                c.Add(new vec2(e + r * Math.Cos(a), n + r * Math.Sin(a)));
            }
            return c;
        }

        // a boundary point every spacing metres with a little noise, as the program records one while driving
        public static List<vec2> Recorded(List<vec2> ring, double spacing, double noise, int seed)
        {
            var rnd = new Random(seed);
            return CPlanGeometry.Densify(ring, spacing).Select(p => new vec2(p.easting + (rnd.NextDouble() - 0.5) * 2 * noise, p.northing + (rnd.NextDouble() - 0.5) * 2 * noise)).ToList();
        }

        public static List<PlanTestField> All()
        {
            var list = new List<PlanTestField>
            {
                new PlanTestField { Name = "Rectangle", Fence = Poly(0, 0, 400, 0, 400, 250, 0, 250) },
                new PlanTestField { Name = "Turned37", Fence = Rotate(Poly(0, 0, 400, 0, 400, 250, 0, 250), 37) },
                new PlanTestField { Name = "Clockwise", Fence = Poly(0, 0, 0, 250, 400, 250, 400, 0) },
                new PlanTestField { Name = "SkewedEnd", Fence = Poly(0, 0, 250, 0, 250, 400, 0, 300) },
                new PlanTestField { Name = "Parallelogram", Fence = Poly(0, 0, 250, 100, 250, 500, 0, 400) },
                new PlanTestField { Name = "Triangle", Fence = Poly(0, 0, 400, 0, 150, 300) },
                new PlanTestField { Name = "LShape", Fence = Poly(0, 0, 400, 0, 400, 150, 150, 150, 150, 400, 0, 400) },
                new PlanTestField { Name = "Notch", Fence = Poly(0, 0, 400, 0, 400, 250, 250, 250, 250, 200, 150, 200, 150, 250, 0, 250) },
                new PlanTestField { Name = "NarrowStrip", Fence = Poly(0, 0, 36, 0, 36, 800, 0, 800) },
                new PlanTestField { Name = "Pentagon", Fence = Poly(0, 0, 320, -40, 420, 210, 180, 380, -60, 230) },
                new PlanTestField { Name = "Diamond", Fence = Rotate(Poly(0, 0, 300, 0, 300, 300, 0, 300), 45) },
                new PlanTestField
                {
                    Name = "Pond",
                    Fence = Poly(0, 0, 400, 0, 400, 300, 0, 300),
                    Obstacles = { Circle(200, 150, 25, 24) }
                },
                new PlanTestField { Name = "CurvedSide", Fence = CurvedSide() },
                new PlanTestField { Name = "Recorded", Fence = Recorded(Rotate(Poly(0, 0, 350, 0, 380, 270, -20, 240), 142), 1.5, 0.15, 7) },
                new PlanTestField { Name = "Tiny", Fence = Poly(0, 0, 40, 0, 40, 30, 0, 30) },
            };
            return list;
        }

        // a 300 m wide field whose north side is an arc bulging 60 m
        private static List<vec2> CurvedSide()
        {
            var r = new List<vec2> { new vec2(0, 0), new vec2(300, 0) };
            for (int i = 0; i <= 30; i++)
            {
                double x = 300 - i * 10;
                double y = 250 + 60 * Math.Sin(Math.PI * x / 300);
                r.Add(new vec2(x, y));
            }
            return r;
        }

        /// <summary>The implements to plan with: width, turn radius.</summary>
        public static readonly (string name, double swath, double radius)[] Implements =
        {
            ("Drill3m", 3, 6),
            ("Disc6m", 6, 6.5),
            ("Seeder9m", 9, 7),
            ("Sprayer24m", 24, 8),
        };
    }
}
