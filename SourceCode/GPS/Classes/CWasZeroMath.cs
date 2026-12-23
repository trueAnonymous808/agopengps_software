using System;

namespace AgOpenGPS
{
    /// <summary>
    /// A WAS zero (wasOffset, counts) as the steer module applies it, in every firmware: the reading is
    /// (raw + wasOffset) / (counts per degree x scale), then times Ackermann/100 on the left (negative) side. scale is
    /// 10 on the CANBUS firmware for Fendt (its curve uses the whole 16 bits; the module says so in PGN 250 byte 6),
    /// 1 everywhere else. So a zero step moves the reading by steps/cpd only on the right side and with scale 1.
    /// On the Fendt the firmware then maps the angle (outputWASFendt: x1.1 near 0, x1.22 further out); that map is
    /// followed here too (scale 10 only: every other board's map is 1:1).
    /// </summary>
    public static class CWasZeroMath
    {
        private static double AckFactor(int ackPercent) => ackPercent > 0 ? ackPercent / 100.0 : 1;

        /// <summary>The reading before the firmware's Ackermann.</summary>
        public static double Unack(double readingDeg, int ackPercent) => readingDeg < 0 ? readingDeg / AckFactor(ackPercent) : readingDeg;

        private static double Ack(double deg, int ackPercent) => deg < 0 ? deg * AckFactor(ackPercent) : deg;

        // the CANBUS firmware's inputWAS -> outputWASFendt (multiMap: linear between the points, held at the ends)
        private static readonly double[] MapIn = { -50, -45, -40, -35, -30, -25, -20, -15, -10, -5, 0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50 };
        private static readonly double[] MapFendt = { -60, -54, -48, -42.3, -36.1, -30.1, -23.4, -17.1, -11, -5.5, 0, 5.5, 11, 17.1, 23.4, 30.1, 36.1, 42.3, 48, 54, 60 };

        private static double Interpolate(double x, double[] from, double[] to)
        {
            if (x <= from[0]) return to[0];
            int last = from.Length - 1;
            if (x >= from[last]) return to[last];
            int i = 1;
            while (x > from[i]) i++;
            return to[i - 1] + (x - from[i - 1]) * (to[i] - to[i - 1]) / (from[i] - from[i - 1]);
        }

        private static bool IsFendt(int scale) => scale == 10;

        /// <summary>The firmware's WAS map after Ackermann (Fendt only).</summary>
        public static double Map(double deg, int scale) => IsFendt(scale) ? Interpolate(deg, MapIn, MapFendt) : deg;

        /// <summary>The reading before the firmware's WAS map.</summary>
        public static double Unmap(double readingDeg, int scale) => IsFendt(scale) ? Interpolate(readingDeg, MapFendt, MapIn) : readingDeg;

        /// <summary>WAS offset counts per degree of reading (before Ackermann).</summary>
        public static int CountsPerDegree(int cpd, int scale) => cpd * Math.Max(1, scale);

        /// <summary>The reading after the zero moved from oldCounts to newCounts, the wheels where they were.</summary>
        public static double ReadingAfter(double readingDeg, int oldCounts, int newCounts, int cpd, int ackPercent, int scale)
        {
            if (cpd <= 0 || double.IsNaN(readingDeg)) return readingDeg;
            double x = Unack(Unmap(readingDeg, scale), ackPercent) + (newCounts - oldCounts) / (double)CountsPerDegree(cpd, scale);
            return Map(Ack(x, ackPercent), scale);
        }

        /// <summary>The reading after the counts per degree and the Ackermann changed, the wheels where they were.</summary>
        public static double ReadingAfterScale(double readingDeg, int oldCpd, int newCpd, int oldAckPercent, int newAckPercent, int scale)
        {
            if (oldCpd <= 0 || newCpd <= 0 || double.IsNaN(readingDeg)) return readingDeg;
            return Map(Ack(Unack(Unmap(readingDeg, scale), oldAckPercent) * oldCpd / newCpd, newAckPercent), scale);
        }

        /// <summary>The zero step (counts) that moves the reading from fromDeg to toDeg.</summary>
        public static int CountsToMove(double fromDeg, double toDeg, int cpd, int ackPercent, int scale)
        {
            if (double.IsNaN(fromDeg) || double.IsNaN(toDeg)) return 0;
            double to = Unack(Unmap(toDeg, scale), ackPercent), from = Unack(Unmap(fromDeg, scale), ackPercent);
            return (int)Math.Round((to - from) * CountsPerDegree(cpd, scale));
        }

        /// <summary>The module's reading of the sensor in the middle of its 0 to 5 V (the firmwares' own figure).</summary>
        public const int MiddleCounts = 6805;

        /// <summary>
        /// The furthest an analog sensor can read on this side (degrees, absolute): its signal ends at 0 and at 5 V, and a
        /// zero set far off the middle leaves little of it on one side. The sensor may end sooner, never later. NaN: another
        /// kind of sensor (a CAN tractor's), or no scale.
        /// </summary>
        public static double EndDeg(bool right, int offsetCounts, int cpd, int ackPercent, int scale)
        {
            if (cpd <= 0 || scale > 1) return double.NaN;
            double deg = Math.Max(0, MiddleCounts + (right ? offsetCounts : -offsetCounts)) / (double)cpd;
            return right ? deg : deg * AckFactor(ackPercent);
        }

        /// <summary>PGN 250 byte 6: how many times finer the module's offset counts are (0 or 1 on every other board).</summary>
        public static int ScaleFromPgn250(byte value) => value < 2 ? 1 : Math.Min(100, (int)value);
    }
}
