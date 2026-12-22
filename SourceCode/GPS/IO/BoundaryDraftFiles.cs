using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AgOpenGPS.IO
{
    /// <summary>
    /// A boundary still being driven, kept with the field until it is finished: after a power cut the recording goes on
    /// from its end instead of from the beginning.
    /// </summary>
    public static class BoundaryDraftFiles
    {
        public const string FileName = "BoundaryDraft.txt";

        /// <summary>No points: nothing is kept.</summary>
        public static void Save(string fieldDirectory, IReadOnlyList<vec3> points)
        {
            string path = Path.Combine(fieldDirectory, FileName);
            if (points == null || points.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            using (var writer = AtomicStreamWriter.Create(path))
            {
                foreach (vec3 p in points)
                    writer.WriteLine($"{FileIoUtils.FormatDouble(p.easting, 3)},{FileIoUtils.FormatDouble(p.northing, 3)},{FileIoUtils.FormatDouble(p.heading, 5)}");
            }
        }

        public static List<vec3> Load(string fieldDirectory)
        {
            var points = new List<vec3>();
            string path = Path.Combine(fieldDirectory, FileName);
            if (!File.Exists(path)) return points;
            foreach (string line in File.ReadLines(path))
            {
                string[] w = line.Split(',');
                if (w.Length == 3
                    && double.TryParse(w[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double e)
                    && double.TryParse(w[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
                    && double.TryParse(w[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double h)) points.Add(new vec3(e, n, h));
            }
            return points;
        }
    }
}
