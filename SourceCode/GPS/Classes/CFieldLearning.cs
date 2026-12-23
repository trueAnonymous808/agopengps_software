using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AgOpenGPS
{
    /// <summary>
    /// Learning on the field (iterative learning control): where the tractor ran off the line before - a slope, a rut,
    /// a wet patch - is remembered in 3 m cells for each driving direction, and next time the steering is moved to the
    /// other side in advance by as much. Each pass learns a part of what is left, so a repeating error fades away over
    /// a few passes, while a one-off one hardly moves it.
    /// </summary>
    public sealed class CFieldLearning
    {
        public const double CellM = 3;
        public const int Directions = 8;
        public double Gain = 0.03;         // a fix's share (about a third of the error a pass at work speed)
        public double MaxShiftM = 0.3;

        private readonly Dictionary<long, double[]> cells = new Dictionary<long, double[]>();   // shift (m), fixes learnt

        public int Count => cells.Count;
        public bool Dirty { get; private set; }

        public void Clear()
        {
            cells.Clear();
            Dirty = true;
        }

        private static long Key(double east, double north, double headingRad)
        {
            long x = (long)Math.Floor(east / CellM) & 0xFFFFFF, y = (long)Math.Floor(north / CellM) & 0xFFFFFF;
            double h = headingRad % (2 * Math.PI);
            if (h < 0) h += 2 * Math.PI;
            long d = (long)Math.Round(h / (2 * Math.PI / Directions)) % Directions;
            return (x << 28) | (y << 4) | d;
        }

        /// <summary>The shift (m, + right) learnt for this place and direction; 0 where nothing was learnt.</summary>
        public double ShiftAt(double east, double north, double headingRad)
        {
            return cells.TryGetValue(Key(east, north, headingRad), out double[] c) ? c[0] : 0;
        }

        public const double EaseMs = 0.1;      // how fast the learnt shift may change (m/s)
        private double eased, easedT = double.NaN;

        /// <summary>
        /// The learnt shift as the guidance gets it on this fix (m): the places are learnt each on its own, and from one to the
        /// next it may differ by centimetres - moved over evenly, never a jerk at the edge of a place.
        /// </summary>
        public double Eased(double t, double shiftM)
        {
            double dt = double.IsNaN(easedT) ? 0 : Math.Max(0, Math.Min(0.5, t - easedT));
            easedT = t;
            double step = EaseMs * dt;
            eased += Math.Max(-step, Math.Min(step, shiftM - eased));
            return eased;
        }

        /// <summary>No line held: the next one begins without a shift.</summary>
        public void EaseAnew()
        {
            eased = 0;
            easedT = double.NaN;
        }

        /// <summary>The shift the guidance gets now, still easing out after it was switched off.</summary>
        public bool Easing => eased != 0;

        /// <summary>
        /// The shift the guidance gets (m, + right): the learnt one and what the trailed implement wants, within the limit.
        /// learntPartM is what the learnt one makes up of it: the guidance's distance less this is the error left to learn.
        /// The implement's part is wanted, not an error - learnt as one, it would be taken back pass by pass.
        /// </summary>
        public static double Together(double learntM, double implementM, double limitM, out double learntPartM)
        {
            double implement = Math.Max(-limitM, Math.Min(limitM, implementM));
            double both = Math.Max(-limitM, Math.Min(limitM, implement + learntM));
            learntPartM = both - implement;
            return both;
        }

        /// <summary>
        /// One fix on the line: how far the tractor really ran off where it should (m, + right) with the shift it had. The place's
        /// shift moves towards the error, so next time the steering keeps it on the line.
        /// </summary>
        public void Learn(double east, double north, double headingRad, double offLineM)
        {
            if (double.IsNaN(offLineM) || Math.Abs(offLineM) > 1) return;
            long k = Key(east, north, headingRad);
            if (!cells.TryGetValue(k, out double[] c)) cells[k] = c = new double[2];
            c[0] = Math.Max(-MaxShiftM, Math.Min(MaxShiftM, c[0] + Gain * offLineM));
            c[1]++;
            Dirty = true;
        }

        public void Save(string path)
        {
            var c = CultureInfo.InvariantCulture;
            using (var w = IO.AtomicStreamWriter.Create(path))   // a power cut leaves the one before
            {
                w.WriteLine("key;shift;fixes");
                foreach (var kv in cells) w.WriteLine(kv.Key.ToString(c) + ";" + kv.Value[0].ToString("0.0000", c) + ";" + kv.Value[1].ToString("0", c));
            }
            Dirty = false;
        }

        public void Load(string path)
        {
            cells.Clear();
            Dirty = false;
            if (!File.Exists(path)) return;
            var c = CultureInfo.InvariantCulture;
            bool first = true;
            foreach (string line in File.ReadLines(path))
            {
                if (first) { first = false; continue; }
                string[] p = line.Split(';');
                if (p.Length < 3) continue;
                if (long.TryParse(p[0], NumberStyles.Integer, c, out long k) && double.TryParse(p[1], NumberStyles.Float, c, out double s)
                    && double.TryParse(p[2], NumberStyles.Float, c, out double n))
                    cells[k] = new[] { s, n };
            }
        }
    }
}
