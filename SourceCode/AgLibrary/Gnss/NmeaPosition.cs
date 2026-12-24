using System;
using System.Globalization;

namespace AgLibrary.Gnss
{
    /// <summary>The latitude and longitude texts of NMEA sentences: degrees and minutes in one number (4807.038).</summary>
    public static class NmeaPosition
    {
        /// <summary>
        /// Whether the text can be taken apart into degrees and minutes. A byte lost on a serial line leaves texts such
        /// as ".038" or "4x07.038": a position made of those is wrong by degrees, or ends in an exception.
        /// </summary>
        public static bool IsAngle(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int dot = text.IndexOf('.');
            if (dot < 0) dot = text.Length;
            if (dot < 2) return false;
            return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value)
                && value <= 18000
                && value % 100 < 60;
        }
    }
}
