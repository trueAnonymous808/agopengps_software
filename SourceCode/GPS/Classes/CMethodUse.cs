using System;

namespace AgOpenGPS
{
    /// <summary>
    /// How much a step of one of the steering method's own settings has to say while the line is held. Compared pass by pass,
    /// a setting without a say there is noise against noise: MPC's look ahead in the hybrid while the LQR holds a straight
    /// line, "shorter in curves" on an AB line, a sharper style below the LQR's lightest weight. Up to 32 passes went by for
    /// each of them while a setting that does matter waited, and now and then chance moved it.
    /// </summary>
    public sealed class CMethodUse
    {
        public const double Least = 0.2;      // a say on at least this share of the driving
        public const int MinFixes = 600;      // a minute of holding the line before anything is told
        private const int Memory = 6000;      // about the last ten minutes of holding the line

        private readonly double[] share;
        private int fixes;

        public CMethodUse(int kinds) { share = new double[kinds]; }

        public void Reset()
        {
            Array.Clear(share, 0, share.Length);
            fixes = 0;
        }

        /// <summary>One fix holding the line: how much of a say each kind had (0 to 1).</summary>
        public void Add(params double[] say)
        {
            if (fixes < Memory) fixes++;
            for (int i = 0; i < share.Length && i < say.Length; i++)
                share[i] += ((double.IsNaN(say[i]) ? 0 : Math.Max(0, Math.Min(1, say[i]))) - share[i]) / fixes;
        }

        /// <summary>Its mean say lately (0 to 1).</summary>
        public double Share(int kind) => share[kind];

        public bool Matters(int kind) => fixes >= MinFixes && share[kind] >= Least;

        /// <summary>Whether another style moves the weight the LQR steers with at all (it has a lightest one).</summary>
        public static bool StyleMovesLqr(int calmNow, int calmNew, bool firm, double deadTimeS)
        {
            double a = CSteerLqr.StyleWeight(calmNow, firm, deadTimeS), b = CSteerLqr.StyleWeight(calmNew, firm, deadTimeS);
            return Math.Abs(a - b) > 0.03 * Math.Max(a, b);
        }
    }
}
