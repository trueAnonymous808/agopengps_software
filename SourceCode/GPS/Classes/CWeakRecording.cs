namespace AgOpenGPS
{
    /// <summary>
    /// A curve or boundary being recorded while the RTK fix is away: told once for each time it goes, not for a blink.
    /// Pure logic.
    /// </summary>
    public sealed class CWeakRecording
    {
        public const double WeakS = 2;    // away so long before it is told
        public const double GoodS = 5;    // back so long before it is told again

        private double weakSinceT = double.NaN, goodSinceT = double.NaN;
        private bool told;

        /// <summary>One fix; true: tell the driver now.</summary>
        public bool Step(double t, bool recording, bool weak)
        {
            if (!recording)
            {
                told = false;
                weakSinceT = goodSinceT = double.NaN;
                return false;
            }
            if (weak)
            {
                goodSinceT = double.NaN;
                if (double.IsNaN(weakSinceT)) weakSinceT = t;
                if (told || t - weakSinceT < WeakS) return false;
                told = true;
                return true;
            }
            weakSinceT = double.NaN;
            if (double.IsNaN(goodSinceT)) goodSinceT = t;
            if (t - goodSinceT >= GoodS) told = false;
            return false;
        }
    }
}
