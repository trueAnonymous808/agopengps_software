using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using AgOpenGPS.Core.Models;

namespace AgOpenGPS.IO
{
    public static class KmlFiles
    {
        /// <summary>The outlines in a KML file, in order: each coordinate list of three points or more. A file on one
        /// line, with several lists on a line or with a name space prefix is read as well.</summary>
        public static List<List<Wgs84>> ReadRings(string path) => ParseRings(File.ReadAllText(path));

        public static List<List<Wgs84>> ParseRings(string kml)
        {
            var rings = new List<List<Wgs84>>();
            foreach (Match match in Regex.Matches(kml, @"<(?:\w+:)?coordinates\s*>([^<]*)<", RegexOptions.IgnoreCase))
            {
                var ring = new List<Wgs84>();
                foreach (string item in Regex.Split(match.Groups[1].Value, @"\s+"))
                {
                    // "lon,lat[,alt]": anything that is not a coordinate is left out
                    string[] fix = item.Split(',');
                    if (fix.Length < 2
                        || !double.TryParse(fix[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double lon)
                        || !double.TryParse(fix[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)
                        || !(lon >= -180 && lon <= 180 && lat >= -90 && lat <= 90)) continue;
                    ring.Add(new Wgs84(lat, lon));
                }

                // the last point of a KML outline is the first one again
                int last = ring.Count - 1;
                if (last > 0 && ring[0].Latitude == ring[last].Latitude && ring[0].Longitude == ring[last].Longitude)
                {
                    ring.RemoveAt(last);
                }

                if (ring.Count > 2) rings.Add(ring);
            }
            return rings;
        }
    }
}
