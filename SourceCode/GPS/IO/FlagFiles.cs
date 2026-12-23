using AgLibrary.Logging;
using AgOpenGPS.Core.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AgOpenGPS.IO
{
    public static class FlagsFiles
    {
        public static List<CFlag> DeduplicateFlags(IEnumerable<CFlag> flags)
        {
            var distinctFlags = new List<CFlag>();
            foreach (var f in flags)
            {
                bool duplicate = distinctFlags.Any(d =>
                    Math.Abs(d.latitude - f.latitude) < 1e-8 &&
                    Math.Abs(d.longitude - f.longitude) < 1e-8);

                if (!duplicate)
                {
                    distinctFlags.Add(f);
                }
            }
            return distinctFlags;
        }

        public static List<CFlag> Load(string fieldDirectory)
        {
            var result = new List<CFlag>();
            var path = Path.Combine(fieldDirectory, "Flags.txt");
            if (!File.Exists(path)) return result;

            using (var reader = new StreamReader(path))
            {
                reader.ReadLine(); // header
                var line = reader.ReadLine();
                int count;
                if (!int.TryParse(line, out count)) return result;

                for (int i = 0; i < count; i++)
                {
                    // (the note is the rest of the line: it may have commas of its own)
                    var words = (reader.ReadLine() ?? string.Empty).Split(new[] { ',' }, 8);
                    if (words.Length < 6) continue;

                    bool full = words.Length >= 8;
                    double heading = 0;
                    // one flag that cannot be read is left out, not all of them
                    if (!Number(words[0], out double lat) || !Number(words[1], out double lon)
                        || !Number(words[2], out double easting) || !Number(words[3], out double northing)
                        || (full && !Number(words[4], out heading))
                        || !int.TryParse(words[full ? 5 : 4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int color)
                        || !int.TryParse(words[full ? 6 : 5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) continue;
                    string notes = (full ? words[7] : "").Trim();

                    // Use the same duplicate check as in Save
                    bool duplicate = result.Any(d =>
                        Math.Abs(d.latitude - lat) < 1e-8 &&
                        Math.Abs(d.longitude - lon) < 1e-8);

                    if (!duplicate)
                    {
                        result.Add(new CFlag(lat, lon, easting, northing, heading, color, id, notes));
                    }
                }
            }

            return result;
        }

        private static bool Number(string word, out double value)
        {
            return double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        // a note of several lines on one: a flag is one line of the file
        private static string OneLine(string notes)
        {
            return string.Join(" ", (notes ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public static void Save(string fieldDirectory, IReadOnlyList<CFlag> flags)
        {

            var filename = Path.Combine(fieldDirectory, "Flags.txt");

            // Prevent saving duplicates based on latitude and longitude
            var distinctFlags = new List<CFlag>();
            if (flags != null)
            {
                foreach (var f in flags ?? new List<CFlag>())
                {
                    bool duplicate = distinctFlags.Any(d =>
                        Math.Abs(d.latitude - f.latitude) < 1e-8 &&
                        Math.Abs(d.longitude - f.longitude) < 1e-8);

                    if (!duplicate)
                    {
                        distinctFlags.Add(f);
                    }
                }
            }
            using (var writer = AtomicStreamWriter.Create(filename))
            {
                writer.WriteLine("$Flags");
                writer.WriteLine(distinctFlags.Count.ToString(CultureInfo.InvariantCulture));

                for (int i = 0; i < distinctFlags.Count; i++)
                {
                    var f = distinctFlags[i];
                    writer.WriteLine(
                        f.latitude.ToString(CultureInfo.InvariantCulture) + "," +
                        f.longitude.ToString(CultureInfo.InvariantCulture) + "," +
                        f.easting.ToString(CultureInfo.InvariantCulture) + "," +
                        f.northing.ToString(CultureInfo.InvariantCulture) + "," +
                        f.heading.ToString(CultureInfo.InvariantCulture) + "," +
                        f.color.ToString(CultureInfo.InvariantCulture) + "," +
                        f.ID.ToString(CultureInfo.InvariantCulture) + "," +
                        OneLine(f.notes));
                }
            }
        }
    }
}
