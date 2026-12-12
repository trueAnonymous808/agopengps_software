using System;

namespace AgOpenGPS
{
    /// <summary>
    /// A steer setting on a bar of whole steps (scale 10: tenths, 100: hundredths). Rounded both ways, so a value
    /// read onto the bar and written back is exactly the same: a cast cut 0.29 to 28 hundredths, and a bare
    /// multiply wrote 2.3000000000000003 - the fully automatic tuning took both for a change by hand.
    /// </summary>
    public static class SteerBar
    {
        public static int ToBar(double value, double scale) => (int)Math.Round(value * scale);

        public static double FromBar(int bar, double scale) => Math.Round(bar / scale, (int)Math.Round(Math.Log10(scale)));
    }
}
