using System;
using System.Globalization;

namespace AgOpenGPS
{
    /// <summary>
    /// The steering values as they were when fully automatic tuning was switched on: the limits the automatic changes
    /// stay within, and what "restore" goes back to. Stored as one line of text in the settings.
    /// </summary>
    public class SteerBaseline
    {
        public int Kp, MinPwm, Cpd, Ackermann, WasOffset, DeadZoneHeading, DeadZoneDelay;
        public double Hold, SpeedFactor, SideHill;
        public double RollZero = double.NaN, AcquireFactor = double.NaN, Integral = double.NaN, UTurnComp = double.NaN;
        public double FusionWeight = double.NaN, LinMiddle = double.NaN, LinBig = double.NaN, KpFast = double.NaN;
        public double RollShift = double.NaN, RollGain = double.NaN, PitRate = double.NaN;

        /// <summary>False for a baseline stored before the roll timing, the roll height factor and pit mode were tuned.</summary>
        public bool HasExtras3 => !double.IsNaN(RollShift) && !double.IsNaN(RollGain) && !double.IsNaN(PitRate);

        /// <summary>False for a baseline stored before fusion, linearity and the fast Kp were tuned.</summary>
        public bool HasExtras2 => !double.IsNaN(FusionWeight) && !double.IsNaN(LinMiddle) && !double.IsNaN(LinBig) && !double.IsNaN(KpFast);

        /// <summary>False for a baseline stored before roll zero, acquire, integral and U-turn were tuned.</summary>
        public bool HasExtras => !double.IsNaN(RollZero) && !double.IsNaN(AcquireFactor) && !double.IsNaN(Integral) && !double.IsNaN(UTurnComp);

        /// <summary>
        /// What belongs to the tractor whatever is hitched to it, taken from the values now: the steer angle sensor (zero,
        /// scale, sides, linearity) and the IMU (zero, timing, height, fusion). Values kept for an implement are older: a
        /// sensor calibrated or turned since would be read wrong with them.
        /// </summary>
        public void TakeTractorsOwn(SteerBaseline now)
        {
            WasOffset = now.WasOffset;
            Cpd = now.Cpd;
            Ackermann = now.Ackermann;
            LinMiddle = now.LinMiddle;
            LinBig = now.LinBig;
            RollZero = now.RollZero;
            RollShift = now.RollShift;
            RollGain = now.RollGain;
            FusionWeight = now.FusionWeight;
        }

        public string Save()
        {
            var c = CultureInfo.InvariantCulture;
            return string.Join(";", Kp.ToString(c), MinPwm.ToString(c), Cpd.ToString(c), Ackermann.ToString(c), WasOffset.ToString(c),
                DeadZoneHeading.ToString(c), DeadZoneDelay.ToString(c), Hold.ToString("R", c), SpeedFactor.ToString("R", c), SideHill.ToString("R", c),
                RollZero.ToString("R", c), AcquireFactor.ToString("R", c), Integral.ToString("R", c), UTurnComp.ToString("R", c),
                FusionWeight.ToString("R", c), LinMiddle.ToString("R", c), LinBig.ToString("R", c), KpFast.ToString("R", c),
                RollShift.ToString("R", c), RollGain.ToString("R", c), PitRate.ToString("R", c));
        }

        /// <summary>The baseline from its stored line; null when there is none or it cannot be read.</summary>
        public static SteerBaseline Load(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            string[] p = line.Split(';');
            if (p.Length != 10 && p.Length != 14 && p.Length != 18 && p.Length != 21) return null;
            var c = CultureInfo.InvariantCulture;
            try
            {
                return new SteerBaseline
                {
                    Kp = int.Parse(p[0], c),
                    MinPwm = int.Parse(p[1], c),
                    Cpd = int.Parse(p[2], c),
                    Ackermann = int.Parse(p[3], c),
                    WasOffset = int.Parse(p[4], c),
                    DeadZoneHeading = int.Parse(p[5], c),
                    DeadZoneDelay = int.Parse(p[6], c),
                    Hold = double.Parse(p[7], c),
                    SpeedFactor = double.Parse(p[8], c),
                    SideHill = double.Parse(p[9], c),
                    RollZero = p.Length > 10 ? double.Parse(p[10], c) : double.NaN,
                    AcquireFactor = p.Length > 10 ? double.Parse(p[11], c) : double.NaN,
                    Integral = p.Length > 10 ? double.Parse(p[12], c) : double.NaN,
                    UTurnComp = p.Length > 10 ? double.Parse(p[13], c) : double.NaN,
                    FusionWeight = p.Length > 14 ? double.Parse(p[14], c) : double.NaN,
                    LinMiddle = p.Length > 14 ? double.Parse(p[15], c) : double.NaN,
                    LinBig = p.Length > 14 ? double.Parse(p[16], c) : double.NaN,
                    KpFast = p.Length > 14 ? double.Parse(p[17], c) : double.NaN,
                    RollShift = p.Length > 18 ? double.Parse(p[18], c) : double.NaN,
                    RollGain = p.Length > 18 ? double.Parse(p[19], c) : double.NaN,
                    PitRate = p.Length > 18 ? double.Parse(p[20], c) : double.NaN
                };
            }
            catch (FormatException) { return null; }
            catch (OverflowException) { return null; }
        }
    }

    /// <summary>
    /// How far fully automatic tuning may take each value from the baseline: whatever the tuners say, the steering never
    /// drifts further than this without the driver.
    /// </summary>
    public static class CSteerAutoGuard
    {
        public const double CooldownS = 60;          // at most one automatic change a minute, over all tuners
        public const double MinWasStepDeg = 0.2;     // smaller zero corrections are noise, not worth a change
        /// <summary>
        /// The same where the steering learns its own straight ahead (MPC, LQR, the hybrid): that makes up for what is left,
        /// and in hours of simulated work the smaller step was taken back and forth every few minutes, following the noise.
        /// </summary>
        public const double MinWasStepOwnOffsetDeg = 0.5;
        public const double LowFactor = 0.33;        // factor-type values (Kp, hold, speed factor, acquire, fusion, pit rate) may go
        public const double HighFactor = 3.0;        // from a third to three times the starting value

        public static bool KpOk(SteerBaseline b, int kp) => kp >= Math.Max(1, b.Kp * LowFactor) && kp <= b.Kp * HighFactor + 1;
        public static bool MinPwmOk(SteerBaseline b, int pwm) => Math.Abs(pwm - b.MinPwm) <= 40;

        /// <summary>The largest minimum PWM whose 1.2 times (the firmware's low PWM) is within the high PWM.</summary>
        public static int MinPwmCap(int highPwm) => Math.Max(0, highPwm) * 10 / 12;

        /// <summary>A step of the sensor's scale (counts per degree, Ackermann) worth a change: under 3 % is the measurement's own noise.</summary>
        public static bool ScaleStepWorth(int now, int suggested, double least = 0.03) => suggested != now && Math.Abs(suggested - now) >= now * least;

        /// <summary>The same for the Ackermann where the turning share is learnt side by side: it takes up what is left, and on soft ground the sides differ by so much by chance.</summary>
        public const double MinAckermannStepShareLearnt = 0.06;

        public static bool CpdOk(SteerBaseline b, int cpd) => Math.Abs(cpd - b.Cpd) <= b.Cpd * 0.5 + 1;
        public static bool AckermannOk(SteerBaseline b, int ackermann) => Math.Abs(ackermann - b.Ackermann) <= 50;
        /// <summary>
        /// The "check the sensor mounting" warning: one correction over 2 degrees, or the zero moved over 2 degrees since
        /// the last warning (or since the start values, before any) - not again for every later small step.
        /// </summary>
        public const double WasMountWarnDeg = 2;

        public static bool WasMountWarning(double stepDeg, int nowCounts, int lastWarnCounts, int cpd)
            => Math.Abs(stepDeg) > WasMountWarnDeg || Math.Abs(nowCounts - lastWarnCounts) / (double)Math.Max(1, cpd) > WasMountWarnDeg;

        /// <summary>The WAS offset setting's range (the steer settings' scrollbar): a value beyond it would be clamped
        /// there, silently moving the zero.</summary>
        public const int MaxWasOffsetCounts = 5000;

        public static bool WasOffsetOk(SteerBaseline b, int offset, int cpd)
            => Math.Abs(offset - b.WasOffset) <= 10 * Math.Max(1, cpd) && Math.Abs(offset) <= MaxWasOffsetCounts;   // 10°, in range
        public static bool DeadZoneOk(SteerBaseline b, int headingCentiDeg) => headingCentiDeg <= Math.Max(100, 3 * b.DeadZoneHeading);
        public static bool DelayOk(SteerBaseline b, int delay) => Math.Abs(delay - b.DeadZoneDelay) <= 4;
        public static bool HoldOk(SteerBaseline b, double hold) => hold >= b.Hold * LowFactor - 1e-9 && hold <= b.Hold * HighFactor + 1e-9;
        public static bool SpeedFactorOk(SteerBaseline b, double factor) => factor >= b.SpeedFactor * LowFactor - 1e-9 && factor <= b.SpeedFactor * HighFactor + 1e-9;
        public static bool SideHillOk(SteerBaseline b, double comp) => Math.Abs(comp - b.SideHill) <= 0.5 + 1e-9;
        public static bool RollZeroOk(SteerBaseline b, double zero) => Math.Abs(zero - b.RollZero) <= 3 + 1e-9;
        public static bool AcquireOk(SteerBaseline b, double factor) => factor >= b.AcquireFactor * LowFactor - 1e-9 && factor <= b.AcquireFactor * HighFactor + 1e-9;
        public static bool IntegralOk(SteerBaseline b, double gain) => gain >= 0 && gain <= b.Integral + 0.5 + 1e-9;
        public static bool UTurnOk(SteerBaseline b, double comp) => Math.Abs(comp - b.UTurnComp) <= 0.5 + 1e-9;
        public static bool FusionOk(SteerBaseline b, double weight) => weight >= b.FusionWeight * LowFactor - 1e-9 && weight <= b.FusionWeight * HighFactor + 1e-9;
        public static bool RollShiftOk(SteerBaseline b, double shift) => Math.Abs(shift - b.RollShift) <= 0.3 + 1e-9;
        public static bool RollGainOk(SteerBaseline b, double gain) => gain >= b.RollGain * 0.7 - 1e-9 && gain <= b.RollGain * 1.3 + 1e-9;
        public static bool PitRateOk(SteerBaseline b, double rate) => rate >= b.PitRate * LowFactor - 1e-9 && rate <= b.PitRate * HighFactor + 1e-9;
        // each linearity factor (1 = linear) at most 0.1 from its starting value (the whole range is 0.85-1.18)
        public static bool LinearityOk(SteerBaseline b, double middle, double big) => Math.Abs(middle - b.LinMiddle) <= 0.1 + 1e-9 && Math.Abs(big - b.LinBig) <= 0.1 + 1e-9;
        public static bool KpFastOk(SteerBaseline b, int kpFast) => kpFast >= Math.Max(1, b.Kp * LowFactor) && kpFast <= b.Kp * HighFactor + 1;
    }
}
