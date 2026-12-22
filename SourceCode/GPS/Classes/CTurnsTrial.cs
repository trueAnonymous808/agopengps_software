using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    public enum TurnsVerdict { Pending, Better, NoBetter }

    /// <summary>
    /// Two settings compared by taking turns, pass by pass (old, new, new, old: each drives both ways). Ground, slope and
    /// implement change along a field more than a setting does: on the Dec 2026 recordings, with nothing changed at all, the
    /// minutes after a moment were "better" or "worse" than those before it more than half of the time. Neighbouring passes
    /// share the ground. The new setting stays only when it is clearly better; as good is not enough.
    /// </summary>
    public sealed class CTurnsTrial
    {
        public const int FirstLook = 16, LastLook = 32, AlarmLook = 8;   // passes, both settings together
        public const double MinPassM = 80;
        private const double NearM = 0.15;
        private const int NearPoints = 10;    // (a point a metre)

        // the natural logarithm of each pass's distance off the line: a rough pass is so many times worse, not so many cm
        private readonly List<double> oldOnes = new List<double>(), newOnes = new List<double>();

        public int Passes => oldOnes.Count + newOnes.Count;

        /// <summary>Whether the pass now is the new setting's.</summary>
        public bool NewsTurn => Passes % 4 == 1 || Passes % 4 == 2;

        public void Begin()
        {
            oldOnes.Clear();
            newOnes.Clear();
        }

        /// <summary>The distance off the line (cm RMS) of a pass once it had come onto the line; NaN: too short to tell.</summary>
        public static double HeldRmsCm(IList<double[]> track)
        {
            int near = 0, from = -1;
            for (int i = 0; i < track.Count && from < 0; i++)
            {
                near = Math.Abs(track[i][2]) < NearM ? near + 1 : 0;
                if (near >= NearPoints) from = i;
            }
            if (from < 0 || track.Count - from < MinPassM / 2) return double.NaN;
            double sq = 0;
            for (int i = from; i < track.Count; i++) sq += track[i][2] * track[i][2];
            return Math.Sqrt(sq / (track.Count - from)) * 100;
        }

        /// <summary>A pass has ended, driven with the setting whose turn it was.</summary>
        public TurnsVerdict Add(double rmsCm)
        {
            (NewsTurn ? newOnes : oldOnes).Add(Math.Log(Math.Max(0.3, rmsCm)));
            int n = Passes;
            if (n % 4 != 0 || n < AlarmLook) return TurnsVerdict.Pending;
            double change = Mean(newOnes) - Mean(oldOnes);
            double error = Math.Sqrt(Variance(newOnes) / newOnes.Count + Variance(oldOnes) / oldOnes.Count);
            // clearly worse: not driven any further
            if (change > 0.2 && change > 3 * error) return TurnsVerdict.NoBetter;
            if (n == FirstLook)
            {
                if (change < -0.05 && change < -2.5 * error) return TurnsVerdict.Better;
                if (change > 0) return TurnsVerdict.NoBetter;
            }
            if (n < LastLook) return TurnsVerdict.Pending;
            return change < -0.05 && change < -2 * error ? TurnsVerdict.Better : TurnsVerdict.NoBetter;
        }

        /// <summary>The typical pass of each so far (cm).</summary>
        public double OldCm => Math.Exp(Mean(oldOnes));
        public double NewCm => Math.Exp(Mean(newOnes));

        private static double Mean(List<double> v)
        {
            double s = 0;
            foreach (double x in v) s += x;
            return v.Count == 0 ? double.NaN : s / v.Count;
        }

        private static double Variance(List<double> v)
        {
            double m = Mean(v), s = 0;
            foreach (double x in v) s += (x - m) * (x - m);
            return s / Math.Max(1, v.Count - 1);
        }
    }
}
