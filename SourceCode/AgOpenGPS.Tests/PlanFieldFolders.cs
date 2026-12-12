using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// Writes the planner's test fields as AgOpenGPS field folders ("Teszt_..."), to drive them in the simulator.
    /// Explicit: run by hand with the environment variable PLAN_FIELDS_DIR (the folder to write into) and
    /// PLAN_FIELDS_TEMPLATE (an existing field folder: its Field.txt start point and empty files are copied).
    /// </summary>
    [TestFixture, Explicit]
    public class PlanFieldFolders
    {
        [Test]
        public void WriteFieldFolders()
        {
            string dir = Environment.GetEnvironmentVariable("PLAN_FIELDS_DIR");
            string template = Environment.GetEnvironmentVariable("PLAN_FIELDS_TEMPLATE");
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(template)) Assert.Ignore("PLAN_FIELDS_DIR / PLAN_FIELDS_TEMPLATE not set");
            string[] field = File.ReadAllLines(Path.Combine(template, "Field.txt"));
            var c = CultureInfo.InvariantCulture;
            foreach (PlanTestField f in PlanTestFields.All())
            {
                string to = Path.Combine(dir, "Teszt_" + f.Name);
                Directory.CreateDirectory(to);
                foreach (string name in new[] { "Contour.txt", "Flags.txt", "RecPath.txt", "Sections.txt", "TrackLines.txt", "Elevation.txt" })
                    if (File.Exists(Path.Combine(template, name))) File.Copy(Path.Combine(template, name), Path.Combine(to, name), true);
                var lines = (string[])field.Clone();
                lines[0] = DateTime.Now.ToString("yyyy-MMMM-dd hh:mm:ss tt", c);
                File.WriteAllLines(Path.Combine(to, "Field.txt"), lines);
                File.WriteAllText(Path.Combine(to, "Headland.txt"), "$Headland" + Environment.NewLine);

                var sb = new StringBuilder("$Boundary" + Environment.NewLine);
                var rings = new List<List<vec2>> { f.Fence };
                rings.AddRange(f.Obstacles);
                foreach (List<vec2> ring in rings)
                {
                    List<vec2> pts = CPlanGeometry.Densify(ring, 2.0);
                    sb.AppendLine("False");
                    sb.AppendLine(pts.Count.ToString(c));
                    for (int i = 0; i < pts.Count; i++)
                    {
                        vec2 a = pts[(i - 1 + pts.Count) % pts.Count], b = pts[(i + 1) % pts.Count];
                        double h = Math.Atan2(b.easting - a.easting, b.northing - a.northing);
                        if (h < 0) h += 2 * Math.PI;
                        sb.AppendLine(pts[i].easting.ToString("0.000", c) + "," + pts[i].northing.ToString("0.000", c) + "," + h.ToString("0.00000", c));
                    }
                }
                File.WriteAllText(Path.Combine(to, "Boundary.txt"), sb.ToString());
            }
        }
    }
}
