using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AgOpenGPS.Core.Models;

namespace AgOpenGPS.IO
{
    public static class ContourFiles
    {
        public static List<List<vec3>> Load(string fieldDirectory)
        {
            if (string.IsNullOrWhiteSpace(fieldDirectory))
                throw new ArgumentNullException(nameof(fieldDirectory));

            var result = new List<List<vec3>>();
            var path = Path.Combine(fieldDirectory, "Contour.txt");
            if (!File.Exists(path)) return result;

            using (var reader = new StreamReader(path))
            {
                // tolerant like Sections.txt: a power cut in the middle of the minute save leaves a broken tail (or an
                // empty file), and throwing here lost every contour pass of the field on each later open
                string next = null;
                while (next != null || !reader.EndOfStream)
                {
                    var countLine = next ?? reader.ReadLine();
                    next = null;
                    if (countLine == null) break;

                    countLine = countLine.Trim();
                    if (countLine.Length == 0) continue; // skip blank lines
                    if (countLine.StartsWith("$", StringComparison.Ordinal)) continue; // the header

                    if (!int.TryParse(countLine, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)) continue;
                    if (count <= 0) continue;

                    var patch = FileIoUtils.ReadVec3Block(reader, count, out next);
                    if (patch.Count > 0) result.Add(patch);
                }
            }

            return result;
        }

        public static void Append(string fieldDirectory, IEnumerable<IReadOnlyList<vec3>> contourPatches)
        {
            var filename = Path.Combine(fieldDirectory, "Contour.txt");
            if (contourPatches == null) return;

            using (var writer = FileIoUtils.OpenAppend(filename))
            {
                foreach (var triList in contourPatches)
                {
                    if (triList == null) continue;
                    writer.WriteLine(triList.Count.ToString(CultureInfo.InvariantCulture));
                    for (int i = 0; i < triList.Count; i++)
                    {
                        var p = triList[i];
                        writer.WriteLine($"{FileIoUtils.FormatDouble(p.easting, 3)},{FileIoUtils.FormatDouble(p.northing, 3)},{FileIoUtils.FormatDouble(p.heading, 5)}");
                    }
                }
            }
        }

        public static void CreateFile(string fieldDirectory)
        {
            using (var writer = new StreamWriter(Path.Combine(fieldDirectory, "Contour.txt"), false))
            {
                writer.WriteLine("$Contour");
            }
        }
    }
}
