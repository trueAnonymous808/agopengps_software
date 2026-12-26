namespace AgOpenGPS
{
    /// <summary>
    /// AutoSteer has taken the tractor out of the field and steers on: nobody took over at the end of the pass. Said LeastM
    /// outside; with the automatic U-turn on again every AgainS until the driver takes over or it is back in the field.
    /// (AutoSteer stays on: let go, the tractor would go on all the same, only unsteered.)
    /// </summary>
    public sealed class CLeftField
    {
        public const double LeastM = 30, AgainS = 10;

        private double outM = double.NaN, lastS, saidS = double.NaN;   // driven since the boundary; NaN: not come from inside

        /// <summary>One fix; elseBusy: in a U-turn or reversing.</summary>
        public bool ShouldSay(double t, bool steering, bool inside, bool elseBusy, double speedKmh, bool uTurnsOn)
        {
            double dt = t - lastS;
            lastS = t;
            if (!steering || inside)
            {
                outM = steering ? 0 : double.NaN;
                saidS = double.NaN;
                return false;
            }
            if (elseBusy || speedKmh < 1) return false;
            if (dt > 0 && dt < 2) outM += speedKmh / 3.6 * dt;
            if (!(outM > LeastM) || (!double.IsNaN(saidS) && (!uTurnsOn || t - saidS < AgainS))) return false;
            saidS = t;
            return true;
        }
    }
}
