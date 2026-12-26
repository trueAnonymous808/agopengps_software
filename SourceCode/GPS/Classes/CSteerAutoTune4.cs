using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS
{
    /// <summary>
    /// How the steering itself answers, measured while autosteer works: the dead time from the angle asked to the
    /// wheels following it, how fast the wheels can turn, and the play (backlash) when the direction changes. Large
    /// play or a slow answer is a matter for the workshop, not for tuning: the window says so.
    /// </summary>
    public sealed class CSteerDynamics
    {
        public const double StepS = 0.1;             // samples at 10 Hz
        public const int Capacity = 1800;            // three minutes
        public const int MinMoving = 300;            // samples with the asked angle moving, before anything is told
        public const double BehindDeg = 4, MovingDegS = 1;   // the turning speed: the wheels so far behind, and moving

        private readonly List<double[]> s = new List<double[]>();   // t, asked, actual
        private double lastT = -1e9;

        public const int NewSamples = 50;
        private int fresh;

        /// <summary>
        /// Whether enough was driven since the last time this said yes. Standing or driving by hand nothing new comes in, and
        /// the same last minutes would be taken over and over until they are all that is remembered.
        /// </summary>
        public bool TakeNew()
        {
            if (fresh < NewSamples) return false;
            fresh = 0;
            return true;
        }

        public double DelayS { get; private set; } = double.NaN;
        public double MaxRateDegS { get; private set; } = double.NaN;
        /// <summary>The same turning right and left apart: a steering cylinder is often quicker one way.</summary>
        public double MaxRateRightDegS { get; private set; } = double.NaN;
        public double MaxRateLeftDegS { get; private set; } = double.NaN;
        /// <summary>The same, NaN on a side without enough of its own samples (no stand-in from both sides together).</summary>
        public double RightMeasuredDegS { get; private set; } = double.NaN;
        public double LeftMeasuredDegS { get; private set; } = double.NaN;
        /// <summary>How fast the wheels were seen to go, for whatever reason (NaN: hardly moved): the steering can do at least this.</summary>
        public double RightSeenDegS { get; private set; } = double.NaN;
        public double LeftSeenDegS { get; private set; } = double.NaN;
        public double BacklashDeg { get; private set; } = double.NaN;
        /// <summary>
        /// How firmly the wheels go for a small angle still to go (deg/s per degree): the motor is driven by the error, so
        /// near the angle asked it slows down. NaN: not enough seen.
        /// </summary>
        public double AnswerPerS { get; private set; } = double.NaN;
        /// <summary>
        /// The motor itself: its own dead time, in steps of the samples, and how firmly it goes for the angle still to go (1/s),
        /// fitted together. DelayS above has a part of the easing in it; these two are the two apart, for a plan that reckons
        /// with both. NaN: not enough seen.
        /// </summary>
        public int MotorDeadSteps { get; private set; }
        public double MotorAnswerPerS { get; private set; } = double.NaN;
        public const double AnswerFromDeg = 2, AnswerToDeg = 5;   // above the play and the dead zone, below the motor's limit
        public int Moving { get; private set; }

        /// <summary>
        /// The delay to plan the steering with (s): the dead time as measured, and a part of the time the wheels take to ease
        /// onto the angle. The measured one follows the movement and leaves most of that out: on the recordings of Dec 2026
        /// 0.30-0.37 s, where a motor fitted to them wants 0.3-0.5. Planned 0.15 s too short the tractor weaves twice as wide
        /// at 12 km/h (simulated), planned 0.1 s too long it hardly matters.
        /// </summary>
        public static double PlannedDelayS(double delayS, double answerPerS) =>
            answerPerS > 0 ? delayS + Math.Min(0.2, 0.25 / answerPerS) : delayS;
        public bool Ready => Moving >= MinMoving && !double.IsNaN(DelayS);

        public void Reset()
        {
            s.Clear();
            lastT = -1e9;
            fresh = 0;
            DelayS = MaxRateDegS = BacklashDeg = MaxRateRightDegS = MaxRateLeftDegS = RightMeasuredDegS = LeftMeasuredDegS = RightSeenDegS = LeftSeenDegS = AnswerPerS = MotorAnswerPerS = double.NaN;
            Moving = 0;
        }

        public void AddSample(double t, double askedDeg, double actualDeg, bool steering)
        {
            if (!steering || double.IsNaN(askedDeg) || double.IsNaN(actualDeg)) return;
            if (t - lastT < StepS * 0.9) return;
            lastT = t;
            s.Add(new[] { t, askedDeg, actualDeg });
            fresh++;
            if (s.Count > Capacity) s.RemoveAt(0);
        }

        // two samples k steps apart with no gap between them
        private bool Joined(int i, int k) => i - k >= 0 && Math.Abs(s[i][0] - s[i - k][0] - k * StepS) < 0.5 * StepS + 0.02 * k;

        /// <summary>Works the figures out from what was collected (a few milliseconds; once in a while is enough).</summary>
        public void Analyze()
        {
            int n = s.Count;
            Moving = 0;
            for (int i = 2; i < n; i++)
                if (Joined(i, 2) && Math.Abs(s[i][1] - s[i - 2][1]) / (2 * StepS) > 0.5) Moving++;
            MotorAnswerPerS = double.NaN;
            if (Moving < MinMoving) return;
            FitMotor(n);

            // the dead time: the shift at which the wheels' movement matches the asked angle's movement best (the
            // movements, not the angles: play keeps the wheels a little behind, but while they move they move alike)
            int best = 0;
            double bestErr = double.MaxValue;
            var errs = new double[13];
            for (int k = 0; k <= 12; k++)
            {
                double sum = 0;
                int cnt = 0;
                for (int i = k + 1; i < n; i++)
                {
                    if (!Joined(i, k + 1)) continue;
                    double wheels = s[i][2] - s[i - 1][2];
                    if (Math.Abs(wheels) / StepS < 0.5) continue;   // standing still in the play
                    sum += Math.Abs(wheels - (s[i - k][1] - s[i - k - 1][1]));
                    cnt++;
                }
                errs[k] = cnt > 50 ? sum / cnt : double.MaxValue;
                if (errs[k] < bestErr) { bestErr = errs[k]; best = k; }
            }
            if (bestErr == double.MaxValue)
            {
                // the wheels hardly moved for the angles asked (the motor does not start, or is off): that is no dead time of
                // 0 seconds, which the steering would then be planned with and the vehicle would keep
                DelayS = double.NaN;
                return;
            }
            double frac = 0;
            if (best > 0 && best < 12 && errs[best - 1] < double.MaxValue && errs[best + 1] < double.MaxValue)
            {
                double a = errs[best - 1], b = errs[best], c = errs[best + 1];
                double den = a - 2 * b + c;
                if (den > 1e-9) frac = Math.Max(-0.5, Math.Min(0.5, 0.5 * (a - c) / den));
            }
            DelayS = (best + frac) * StepS;

            // the fastest the wheels turn: only known while they are well behind the angle asked (the motor at its limit);
            // otherwise it is only how fast they were asked to move, which tells nothing. The upper quarter: the start and
            // the end of each swing are slower
            var rates = new List<double>();
            var right = new List<double>();
            var left = new List<double>();
            for (int i = best + 1; i < n; i++)
            {
                if (!Joined(i, best + 1)) continue;
                double move = (s[i][2] - s[i - 1][2]) / StepS;
                double wheels = Math.Abs(move);
                // the whole angle still to go, not the asked angle's own movement: after a step it stands still while the
                // wheels go at their fastest. Wheels that stand still (the steering's stop, the sensor's end) tell no speed
                double gap = s[i - best][1] - s[i - 1][2];
                if (Math.Abs(gap) > BehindDeg && Math.Sign(move) == Math.Sign(gap) && wheels > MovingDegS)
                {
                    rates.Add(wheels);
                    (move > 0 ? right : left).Add(wheels);
                }
            }
            rates.Sort();
            right.Sort();
            left.Sort();
            MaxRateDegS = rates.Count >= 20 ? rates[rates.Count * 3 / 4] : double.NaN;
            RightMeasuredDegS = right.Count >= 10 ? right[right.Count * 3 / 4] : double.NaN;
            LeftMeasuredDegS = left.Count >= 10 ? left[left.Count * 3 / 4] : double.NaN;
            MaxRateRightDegS = double.IsNaN(RightMeasuredDegS) ? MaxRateDegS : RightMeasuredDegS;
            MaxRateLeftDegS = double.IsNaN(LeftMeasuredDegS) ? MaxRateDegS : LeftMeasuredDegS;

            var answers = new List<double>();
            for (int i = best + 1; i < n; i++)
            {
                if (!Joined(i, best + 1)) continue;
                double gap = s[i - best][1] - s[i - 1][2];
                if (Math.Abs(gap) < AnswerFromDeg || Math.Abs(gap) > AnswerToDeg) continue;
                answers.Add((s[i][2] - s[i - 1][2]) / StepS / gap);
            }
            answers.Sort();
            AnswerPerS = answers.Count >= 30 ? answers[answers.Count / 2] : double.NaN;

            // the tenth fastest third of a second (a jump of the signal alone does not make ten)
            var seenRight = new List<double>();
            var seenLeft = new List<double>();
            for (int i = 3; i < n; i++)
            {
                if (!Joined(i, 3)) continue;
                double speed = (s[i][2] - s[i - 3][2]) / (3 * StepS);
                if (Math.Abs(speed) > MovingDegS) (speed > 0 ? seenRight : seenLeft).Add(Math.Abs(speed));
            }
            seenRight.Sort();
            seenLeft.Sort();
            RightSeenDegS = seenRight.Count >= 10 ? seenRight[seenRight.Count - 10] : double.NaN;
            LeftSeenDegS = seenLeft.Count >= 10 ? seenLeft[seenLeft.Count - 10] : double.NaN;

            // the play: moving, the wheels stay behind the asked angle by half of it in whichever direction they go - and by
            // the angle the motor needs to go that fast (a slow motor had 1-2 degrees of play that way). So for each direction
            // a line of the angle still to go over the wheels' speed, both with one slope: the play is what is left at speed 0.
            // The shift is the one the lines fit best with (the dead time above holds a part of the motor's own lag)
            BacklashDeg = double.NaN;
            double least = double.MaxValue;
            for (int k = 0; k <= best; k++)
            {
                double fit = PlayAt(k, n, out double play);
                if (fit < least) { least = fit; BacklashDeg = play; }
            }
        }

        private const double MotorMostUnexplained = 0.7, MotorWorthAStep = 0.97;

        // the wheels' next step against the angle still to go, asked k steps ago: the k that explains the movement best
        private void FitMotor(int n)
        {
            // (swinging evenly, as rocking on rough ground makes them, the wheels answer an angle half a swing old as well as the
            // right one: no more dead time than a steering has, and none added that explains next to nothing more)
            double least = MotorMostUnexplained / MotorWorthAStep;
            for (int k = 0; k <= 5; k++)
            {
                double xy = 0, xx = 0, yy = 0;
                int count = 0;
                for (int i = k; i + 1 < n; i++)
                {
                    if (!Joined(i + 1, k + 1)) continue;
                    double gap = s[i - k][1] - s[i][2], move = s[i + 1][2] - s[i][2];
                    if (Math.Abs(gap) < 0.6 || Math.Abs(gap) > AnswerToDeg) continue;   // the dead band; the motor's own limit
                    xy += gap * move; xx += gap * gap; yy += move * move;
                    count++;
                }
                if (count < 200 || yy < 1e-6) continue;
                double share = xy / xx, miss = 1 - xy * xy / (xx * yy);
                if (miss >= least * MotorWorthAStep || share <= 0.02) continue;
                least = miss;
                MotorDeadSteps = k;
                MotorAnswerPerS = -Math.Log(1 - Math.Min(0.95, share)) / StepS;
            }
        }

        // the play as seen with the asked angle k steps earlier, and how badly the lines fit (their mean square miss)
        private double PlayAt(int k, int n, out double playDeg)
        {
            playDeg = double.NaN;
            double[] cnt = new double[2], sx = new double[2], sy = new double[2];
            double xx = 0, xy = 0, yy = 0;
            for (int i = k + 1; i < n - 1; i++)
            {
                if (!Joined(i + 1, k + 2)) continue;
                double speed = (s[i + 1][2] - s[i - 1][2]) / (2 * StepS), toGo = s[i - k][1] - s[i][2];
                if (Math.Abs(speed) < 0.5 || Math.Abs(speed) > 6) continue;
                int side = speed > 0 ? 0 : 1;
                cnt[side]++; sx[side] += speed; sy[side] += toGo;
                xx += speed * speed; xy += speed * toGo; yy += toGo * toGo;
            }
            if (cnt[0] < 30 || cnt[1] < 30) return double.MaxValue;
            for (int q = 0; q < 2; q++) { xx -= sx[q] * sx[q] / cnt[q]; xy -= sx[q] * sy[q] / cnt[q]; yy -= sy[q] * sy[q] / cnt[q]; }
            double slope = xx > 1e-6 ? Math.Max(0, xy / xx) : 0;
            playDeg = Math.Max(0, sy[0] / cnt[0] - sy[1] / cnt[1] - slope * (sx[0] / cnt[0] - sx[1] / cnt[1]));
            return (yy - 2 * slope * xy + slope * slope * xx) / (cnt[0] + cnt[1]);
        }

        /// <summary>The steering is worth a look in the workshop: much play, or a slow answer.</summary>
        public bool MuchPlay => !double.IsNaN(BacklashDeg) && BacklashDeg > 1.0;
        public bool SlowAnswer => !double.IsNaN(DelayS) && DelayS > 0.4;
        public bool SlowMotor => !double.IsNaN(MaxRateDegS) && MaxRateDegS < 10;
    }

    /// <summary>
    /// What is known of this vehicle's steering gear, for the steering itself. CSteerDynamics tells only what the last three
    /// minutes show: on a long straight that is nothing, and the steering planned with a guess again (a fast steering, half
    /// the dead time). Here the last measured figures stand until new ones come, and are kept with the vehicle.
    /// </summary>
    public sealed class CGearMemory
    {
        public const int Keep = 60;                  // measurements a figure is the middle of (ten minutes: one odd stretch counts for little)
        public const int KeptWeight = 20;            // what the figure kept from before counts for
        public const double SaveChange = 0.1;        // saved when a figure moved by so much of itself

        private readonly List<double> delays = new List<double>(), rights = new List<double>(), lefts = new List<double>(), answers = new List<double>();

        /// <summary>The figures (s, deg/s, deg/s); NaN: never measured.</summary>
        public double DelayS { get; private set; } = double.NaN;
        public double RightDegS { get; private set; } = double.NaN;
        public double LeftDegS { get; private set; } = double.NaN;

        /// <summary>How firmly the wheels go for a small angle still to go (deg/s per degree); NaN: never measured.</summary>
        public double AnswerPerS { get; private set; } = double.NaN;

        /// <summary>The slower side, or the one side known (NaN: neither).</summary>
        public double SlowerDegS => double.IsNaN(RightDegS) ? LeftDegS : double.IsNaN(LeftDegS) ? RightDegS : Math.Min(RightDegS, LeftDegS);

        /// <summary>From the vehicle's settings (0 or less: not measured yet).</summary>
        public void Load(double delayS, double rightDegS, double leftDegS, double answerPerS = 0)
        {
            double Kept(List<double> all, double v, double max)
            {
                all.Clear();
                if (!(v > 0 && v <= max)) return double.NaN;
                for (int i = 0; i < KeptWeight; i++) all.Add(v);
                return v;
            }
            DelayS = Kept(delays, delayS, 1.5);
            RightDegS = Kept(rights, rightDegS, 100);
            LeftDegS = Kept(lefts, leftDegS, 100);
            AnswerPerS = Kept(answers, answerPerS, 50);
        }

        public void Take(CSteerDynamics gear)
        {
            if (gear == null || !gear.Ready) return;
            DelayS = Middle(delays, gear.DelayS, double.NaN);
            // the angle asked is held to about the kept speed, so the wheels no longer fall behind it and nothing is
            // measured: a figure once too slow would stay for good. Seen faster, it is faster
            RightDegS = Middle(rights, gear.RightMeasuredDegS, gear.RightSeenDegS);
            LeftDegS = Middle(lefts, gear.LeftMeasuredDegS, gear.LeftSeenDegS);
            AnswerPerS = Middle(answers, gear.AnswerPerS, double.NaN);
        }

        private static double Middle(List<double> all, double now, double seen)
        {
            if (!double.IsNaN(now))
            {
                all.Add(now);
                if (all.Count > Keep) all.RemoveAt(0);
            }
            else if (!double.IsNaN(seen))
            {
                for (int i = 0; i < all.Count; i++) all[i] = Math.Max(all[i], seen);
            }
            if (all.Count == 0) return double.NaN;
            var sorted = new List<double>(all);
            sorted.Sort();
            return sorted[sorted.Count / 2];
        }

        /// <summary>Whether a figure moved enough from the kept one to be saved.</summary>
        public static bool Moved(double kept, double now) => !double.IsNaN(now) && Math.Abs(now - kept) > SaveChange * Math.Max(0.1, Math.Abs(kept));
    }

    /// <summary>
    /// The steering motor of this vehicle for the model based steering: its own dead time and how firmly it goes for the angle
    /// (CSteerDynamics.MotorAnswerPerS). MPC and LQR planned with one longer dead time and the wheels at full speed after it,
    /// and swung the tractor by themselves on a motor that eases softly onto its angle.
    /// </summary>
    public sealed class CMotorMemory
    {
        public const double SoftPerS = 4;                      // a firmer one is there before it matters
        public const double NearLineM = 0.8, NearLineRad = 0.17;
        private const int KeptWeight = 10;                     // what the figures kept from before count for
        private const double NewShare = 0.05;                         // one measurement alone counts for little: from one to the next it comes out a third off
        private int seen;

        /// <summary>The figures (s, 1/s); 0: not measured yet.</summary>
        public double DelayS { get; private set; }
        public double AnswerPerS { get; private set; }
        public bool Known => AnswerPerS > 0;

        /// <summary>From the vehicle's settings (an answer of 0: not measured yet).</summary>
        public void Load(double delayS, double answerPerS)
        {
            bool known = answerPerS > 0 && delayS >= 0;        // (false for NaN too)
            DelayS = known ? Math.Min(0.8, delayS) : 0;
            AnswerPerS = known ? Math.Max(0.8, Math.Min(15, answerPerS)) : 0;
            seen = known ? KeptWeight : 0;
        }

        public void Take(CSteerDynamics gear)
        {
            if (gear == null || !(gear.MotorAnswerPerS > 0)) return;
            double part = Math.Max(NewShare, 1.0 / ++seen), answer = Math.Max(0.8, Math.Min(15, gear.MotorAnswerPerS));
            DelayS += (gear.MotorDeadSteps * CSteerDynamics.StepS - DelayS) * part;
            AnswerPerS += (answer - AnswerPerS) * part;
        }

        /// <summary>Whether a figure moved enough from the kept one to be saved.</summary>
        public bool Moved(double keptDelayS, double keptAnswerPerS) =>
            Known && (Math.Abs(DelayS - keptDelayS) > 0.05 || Math.Abs(AnswerPerS - keptAnswerPerS) > 0.1 * AnswerPerS);

        /// <summary>LQR reckons with the motor: its steps of dead time and its answer (in halves, so the gains kept stay few).</summary>
        public bool Eases => Known;
        public int LqrSteps => (int)Math.Round(DelayS / 0.1) + 1;
        public double LqrAnswerPerS => Math.Max(0.5, Math.Round(AnswerPerS * 2) / 2);

        /// <summary>
        /// MPC plans with the motor: holding the line. From farther off it looks ahead by the longer dead time: planned
        /// shorter, a slow steering turned in too steeply and ran metres over the line.
        /// </summary>
        public bool PlansMpc(double offLineM, double courseOffRad) =>
            Known && AnswerPerS < SoftPerS && Math.Abs(offLineM) < NearLineM && Math.Abs(courseOffRad) < NearLineRad;
    }

    /// <summary>
    /// Dead-time compensation: the angle sent to the module runs a little ahead of the one asked for - by how fast it
    /// changes times the steering's dead time - so the wheels are where the line wants them, not where it wanted them
    /// a moment ago. The guidance itself (and the distance off the line every tuner reads) is not touched.
    /// </summary>
    public sealed class CLeadComp
    {
        public const double MaxAddDeg = 5;
        private double prevDeg = double.NaN, prevT, rate;

        public double Apply(double t, double deg, double leadS, bool active)
        {
            if (!active || leadS <= 0 || double.IsNaN(deg) || double.IsNaN(prevDeg))
            {
                prevDeg = deg;
                prevT = t;
                rate = 0;
                return deg;
            }
            double dt = t - prevT;
            if (dt <= 1e-6) return deg + Math.Max(-MaxAddDeg, Math.Min(MaxAddDeg, rate * leadS));
            if (dt > 0.5)
            {
                prevDeg = deg;
                prevT = t;
                rate = 0;
                return deg;
            }
            double r = (deg - prevDeg) / dt;
            rate += (r - rate) * Math.Min(1, dt / 0.25);   // smoothed over a quarter second
            prevDeg = deg;
            prevT = t;
            return deg + Math.Max(-MaxAddDeg, Math.Min(MaxAddDeg, rate * leadS));
        }
    }

    public enum ChangeVerdict { None, Pending, Better, Same, Worse, Unclear }

    /// <summary>
    /// Whether an automatic change made the steering better: the distance off the line before and after, compared
    /// only where the conditions match (the same speed band, straight or on a curve). Clearly worse: it is undone.
    /// The ground alone changes that distance from one stretch to the next: on the Dec 2026 recordings, with nothing
    /// changed, three minutes against ten looked "worse" about every fifth time. So a change that looks worse is driven on
    /// until ten minutes, and undone only when it stands out from the ordinary spread of the minutes.
    /// </summary>
    public sealed class CChangeVerifier
    {
        public const double WindowS = 600;       // the ten minutes before the change
        public const double MinCommonS = 180;    // three minutes after it, in conditions also seen before
        public const double SureCommonS = 600;   // a change that looks worse is judged on this much
        public const double SureSpreads = 2;     // ... and must stand out by this many standard errors
        public const double FarWorse = 2.5;      // so many times the distance: undone at once
        public const double BlockS = 60;
        public const double TimeoutS = 1800;     // not enough comparable driving in half an hour: kept as it is
        public const double StepS = 0.1;

        private readonly List<double[]> samples = new List<double[]>();   // t, bucket, xte^2
        private double lastT = -1e9, trialStart = double.NaN;

        public string Name { get; private set; }
        public bool Active => !double.IsNaN(trialStart);
        public bool TakeOversRose { get; private set; }
        public double TrialSeconds(double t) => Active ? t - trialStart : 0;

        public static int Bucket(double speedKmh, bool curve) => (speedKmh < 6 ? 0 : speedKmh < 10 ? 1 : 2) + (curve ? 3 : 0);

        public void Feed(double t, double xteM, double speedKmh, bool curve, bool onLine)
        {
            if (!onLine || passTakenOver || double.IsNaN(xteM) || Math.Abs(xteM) > 2) return;
            if (t - lastT < StepS * 0.9) return;
            lastT = t;
            samples.Add(new[] { t, Bucket(speedKmh, curve), xteM * xteM });
            passFed = true;
            double keepFrom = Active ? trialStart - WindowS : t - WindowS;
            int drop = 0;
            while (drop < samples.Count && samples[drop][0] < keepFrom) drop++;
            if (drop > 0) samples.RemoveRange(0, drop);
        }

        // the pass now (from its start): one the driver took over (or steered by hand) says nothing about a change -
        // its samples are left out, before and after the change, and what is left of it is not fed
        private double passStart = double.NegativeInfinity;
        private bool passTakenOver;

        // the passes (start, taken over 0/1): a change after which the driver takes over clearly more often is undone,
        // though those passes are left out of the figures
        public const double TakeOverHistoryS = 1800;   // the passes before the change counted from this far back
        public const double AfterSlackS = 5;           // a change is made just after a pass began: that pass is after it
        private readonly List<double[]> passes = new List<double[]>();

        private bool passFed;   // a sample of this pass went into the figures

        /// <summary>
        /// A new pass begins (a U-turn ended, autosteer engaged on a new line). Every real line is one pass, counted once:
        /// taken over when the driver took over anywhere on it, else clean. A second start within AfterSlackS of the last
        /// one, with nothing driven or taken over in between (the U-turn ended and autosteer came back on together), is
        /// the same pass.
        /// </summary>
        public void PassStart(double t)
        {
            double keepFrom = (Active ? trialStart : t) - TakeOverHistoryS;
            passes.RemoveAll(p => p[0] < keepFrom);
            bool same = passes.Count > 0 && passes[passes.Count - 1][0] == passStart && passes[passes.Count - 1][1] == 0
                && !passFed && t - passStart >= 0 && t - passStart < AfterSlackS;
            if (same) passes[passes.Count - 1][0] = t;
            else passes.Add(new[] { t, 0.0 });
            passStart = t;
            passTakenOver = false;
            passFed = false;
        }

        /// <summary>
        /// Autosteer engaged again after the driver let it go outside a U-turn. Back on the same line (turned less than 90
        /// degrees): that line was taken over. Turned round (a headland turn by hand) or not known: a new line.
        /// </summary>
        /// <param name="t">time (s)</param>
        /// <param name="turnedRad">how far the heading turned since autosteer let go (radians); NaN: not known</param>
        public void Reengaged(double t, double turnedRad)
        {
            if (!double.IsNaN(turnedRad) && turnedRad < Math.PI / 2) TakenOver(t);
            else PassStart(t);
        }

        /// <summary>The passes kept for the take-over count, and how many of them were taken over.</summary>
        public int CountPasses(out int takenOver)
        {
            takenOver = 0;
            foreach (double[] p in passes) if (p[1] > 0) takenOver++;
            return passes.Count;
        }

        /// <summary>
        /// The driver took over in this pass: all of it is left out (also the second before autosteer let go, when the
        /// module still drove against the driver). A trial short of comparable driving after this waits for more passes.
        /// </summary>
        public void TakenOver(double t)
        {
            passTakenOver = true;
            if (passes.Count > 0 && passes[passes.Count - 1][0] == passStart) passes[passes.Count - 1][1] = 1;
            else passes.Add(new[] { passStart, 1.0 });
            double from = passStart;
            samples.RemoveAll(x => x[0] >= from);
        }

        public void Begin(double t, string name)
        {
            trialStart = t;
            Name = name;
            TakeOversRose = false;
            looks = 0;
            lookKey = -1;
            looksSpent = false;
        }

        /// <summary>Everything measured so far belongs to old settings (a revert, the tuners started again).</summary>
        public void Forget()
        {
            samples.Clear();
            trialStart = double.NaN;
        }

        public ChangeVerdict Evaluate(double t, out double beforeCm, out double afterCm)
        {
            beforeCm = afterCm = double.NaN;
            if (!Active) return ChangeVerdict.None;
            // the passes the driver took over are not in the figures: the figures alone would keep a change that makes
            // the driver take over. Clearly more often (by chance under RoseChance): undone at once.
            // Each new count of passes (or take-overs) is another look at the same trial: the limit is shared between the
            // looks (each gets RoseChance / MaxLooks), and after MaxLooks looks the take-overs are not looked at again, so
            // the chance of an undo by luck stays under RoseChance however long the trial.
            double takeOverChance = TakeOverChance(out int afterN, out int afterTo);
            if (afterN >= 3 && afterTo >= 2 && lookKey != afterN * 1000 + afterTo)
            {
                lookKey = afterN * 1000 + afterTo;
                if (looks < MaxLooks) looks++;
                else looksSpent = true;
            }
            if (looks > 0 && !looksSpent && takeOverChance < RoseChance / MaxLooks) return TakeOversWorse();
            var nb = new int[6];
            var na = new int[6];
            var sb = new double[6];
            var sa = new double[6];
            foreach (double[] x in samples)
            {
                int b = (int)x[1];
                if (x[0] < trialStart) { nb[b]++; sb[b] += x[2]; }
                else { na[b]++; sa[b] += x[2]; }
            }
            double w = 0, mb = 0, ma = 0;
            for (int b = 0; b < 6; b++)
            {
                if (nb[b] < 100 || na[b] < 100) continue;   // ten seconds each, at least
                w += na[b];
                mb += na[b] * sb[b] / nb[b];
                ma += na[b] * sa[b] / na[b];
            }
            if (w * StepS < MinCommonS)
            {
                if (t - trialStart < TimeoutS) return ChangeVerdict.Pending;
                Finish();
                return ChangeVerdict.Unclear;
            }
            double rb = Math.Sqrt(mb / w), ra = Math.Sqrt(ma / w);
            beforeCm = rb * 100;
            afterCm = ra * 100;
            if (ra > rb * 1.15 && ra - rb > 0.005)
            {
                bool far = ra > rb * FarWorse;
                if (!far && w * StepS < SureCommonS && t - trialStart < TimeoutS) return ChangeVerdict.Pending;
                bool worse = far || Spreads(nb, na, sb) > SureSpreads;
                Finish();
                return worse ? ChangeVerdict.Worse : ChangeVerdict.Same;
            }
            Finish();
            if (ra < rb * 0.95) return ChangeVerdict.Better;
            return ChangeVerdict.Same;
        }

        // how far the minutes after the change stand above those before it, in standard errors (each minute's distance
        // against the one usual in its conditions before the change)
        private double Spreads(int[] nb, int[] na, double[] sb)
        {
            var before = new List<double>();
            var after = new List<double>();
            int per = (int)Math.Round(BlockS / StepS);
            foreach (bool isAfter in new[] { false, true })
            {
                double sum = 0, usual = 0;
                int n = 0;
                foreach (double[] x in samples)
                {
                    int b = (int)x[1];
                    if (x[0] >= trialStart != isAfter || nb[b] < 100 || na[b] < 100) continue;
                    sum += x[2];
                    usual += sb[b] / nb[b];
                    if (++n < per) continue;
                    (isAfter ? after : before).Add(0.5 * Math.Log(Math.Max(1e-9, sum) / Math.Max(1e-9, usual)));
                    sum = usual = 0;
                    n = 0;
                }
            }
            if (before.Count < 3 || after.Count < 3) return 0;
            double mb = Mean(before), ma = Mean(after);
            double error = Math.Sqrt(Variance(before, mb) / before.Count + Variance(after, ma) / after.Count);
            return (ma - mb) / Math.Max(1e-6, error);
        }

        private static double Mean(List<double> v)
        {
            double s = 0;
            foreach (double x in v) s += x;
            return s / v.Count;
        }

        private static double Variance(List<double> v, double mean)
        {
            double s = 0;
            foreach (double x in v) s += (x - mean) * (x - mean);
            return s / (v.Count - 1);
        }

        // the take-overs since the change against those before it: how likely that many by chance
        public const double RoseChance = 0.01;     // less likely than this by chance: the take-overs rose, undone at once

        private int looks, lookKey = -1;   // the looks at this trial so far (a look: a new count of passes or take-overs)
        private bool looksSpent;            // a look past MaxLooks came: the take-over rule is over for this trial
        public const int MaxLooks = 5;   // the limit is shared over at most this many looks (it must not fall away on a long trial)

        /// <summary>The looks at the take-overs of this trial so far (at most MaxLooks).</summary>
        public int Looks => looks;

        private ChangeVerdict TakeOversWorse()
        {
            TakeOversRose = true;
            Finish();
            return ChangeVerdict.Worse;
        }

        /// <summary>
        /// How likely as many take-overs since the change (or more) would be at the share before it: 1 when they did not
        /// rise (fewer than 3 passes since the change, fewer than 2 taken over, or a share under twice the one before).
        /// The share before is counted with one pass of each kind added, so a short or clean history is not taken as never.
        /// </summary>
        private double TakeOverChance(out int afterN, out int afterTo)
        {
            int beforeN = 0, beforeTo = 0;
            afterN = afterTo = 0;
            foreach (double[] p in passes)
            {
                if (p[0] >= trialStart - AfterSlackS) { afterN++; if (p[1] > 0) afterTo++; }
                else if (p[0] >= trialStart - TakeOverHistoryS) { beforeN++; if (p[1] > 0) beforeTo++; }
            }
            if (afterN < 3 || afterTo < 2) return 1;
            double beforeShare = (beforeTo + 1.0) / (beforeN + 2.0);
            if ((double)afterTo / afterN < 2 * (beforeN > 0 ? (double)beforeTo / beforeN : 0)) return 1;
            // the binomial tail: afterTo or more of afterN at beforeShare
            double chance = 0;
            for (int k = afterTo; k <= afterN; k++)
                chance += Choose(afterN, k) * Math.Pow(beforeShare, k) * Math.Pow(1 - beforeShare, afterN - k);
            return chance;
        }

        private static double Choose(int n, int k)
        {
            double c = 1;
            for (int i = 1; i <= k; i++) c = c * (n - k + i) / i;
            return c;
        }

        // the driving after the change is the history of the settings now in use
        private void Finish()
        {
            double from = trialStart;
            samples.RemoveAll(x => x[0] < from);
            trialStart = double.NaN;
        }
    }

    /// <summary>
    /// A small simulation of the tractor on a straight line: the steering geometry, the steering's dead time, speed
    /// and play as measured, pure pursuit with AgOpenGPS's look-ahead, and the ground's small pushes. A look-ahead
    /// change is tried here first and goes to the real tractor only if it is not worse.
    /// </summary>
    public static class CSteerSim
    {
        public sealed class Look
        {
            public double Hold, Mult, Acquire;
        }

        public static double LookAhead(Look l, double xteAbs, double speedKmh)
        {
            double basic = speedKmh * 0.05 * l.Mult;
            double hold = l.Hold, acquire = l.Hold * l.Acquire;
            double d;
            if (xteAbs <= 0.1) d = basic * hold + hold;
            else if (xteAbs < 0.4)
            {
                double h = (1 - (xteAbs - 0.1) / 0.3) * (hold - acquire) + acquire;
                d = basic * h + h;
            }
            else d = basic * acquire + acquire;
            return Math.Max(2, d);
        }

        /// <summary>The root mean square distance off the line (m) over a run with the given settings.</summary>
        public static double RmsXte(Look l, double wheelbase, double speedKmh, double delayS, double rateDegS, double playDeg,
            double maxSteerDeg, int seed, double seconds = 90)
        {
            const double dt = 0.05;
            var rnd = new Random(seed);
            double v = Math.Max(0.5, speedKmh / 3.6), L = Math.Max(1, wheelbase);
            double y = 0.4, psi = 0, steer = 0;
            int delaySteps = Math.Max(0, (int)Math.Round(delayS / dt));
            var queue = new Queue<double>();
            for (int i = 0; i < delaySteps; i++) queue.Enqueue(0);
            double rate = double.IsNaN(rateDegS) || rateDegS <= 0 ? 30 : rateDegS;
            double play = double.IsNaN(playDeg) ? 0 : Math.Max(0, playDeg);
            double sum = 0;
            int cnt = 0;
            for (double t = 0; t < seconds; t += dt)
            {
                double ld = LookAhead(l, Math.Abs(y), speedKmh);
                double alpha = Math.Atan2(-y, ld) - psi;
                double dist = Math.Sqrt(ld * ld + y * y);
                double asked = Math.Atan(2 * L * Math.Sin(alpha) / dist) * 180 / Math.PI;
                asked = Math.Max(-maxSteerDeg, Math.Min(maxSteerDeg, asked));
                queue.Enqueue(asked);
                double target = queue.Dequeue();

                // the wheels follow the angle asked, at most so fast, and only once the play is taken up
                double gap = target - steer;
                if (Math.Abs(gap) > play / 2)
                {
                    double want = target - Math.Sign(gap) * play / 2;
                    double step = Math.Max(-rate * dt, Math.Min(rate * dt, want - steer));
                    steer += step;
                }

                psi += v / L * Math.Tan(steer * Math.PI / 180) * dt;
                psi += (rnd.NextDouble() - 0.5) * 0.004;   // the ground pushes the heading a little
                y += v * Math.Sin(psi) * dt;
                if (t > 10)
                {
                    sum += y * y;
                    cnt++;
                }
            }
            return Math.Sqrt(sum / Math.Max(1, cnt));
        }

        /// <summary>Whether the new look-ahead does not steer worse than the one now, over a few runs and speeds.</summary>
        public static bool NotWorse(Look now, Look candidate, double wheelbase, double speedKmh, double delayS, double rateDegS,
            double playDeg, double maxSteerDeg, out double nowCm, out double candidateCm)
        {
            double a = 0, b = 0;
            foreach (double sp in new[] { speedKmh, speedKmh * 0.7 })
                for (int seed = 1; seed <= 3; seed++)
                {
                    a += RmsXte(now, wheelbase, sp, delayS, rateDegS, playDeg, maxSteerDeg, seed);
                    b += RmsXte(candidate, wheelbase, sp, delayS, rateDegS, playDeg, maxSteerDeg, seed);
                }
            nowCm = a / 6 * 100;
            candidateCm = b / 6 * 100;
            return b <= a * 1.05;
        }
    }

    /// <summary>The track gap measured on the ground, turned into a change of the antenna's side offset.</summary>
    public static class TrackGap
    {
        /// <summary>
        /// The change of the antenna offset (m) for a measured gap: the tractor runs beside the line by half the gap,
        /// to the right when the mark is on the left on the pass back. A larger offset moves the position the program
        /// uses to the right (Position: fix + cos(-heading) * offset east when heading north).
        /// </summary>
        public static double Correction(double gapCm, bool markOnLeft)
        {
            double half = Math.Abs(gapCm) / 200.0;
            return markOnLeft ? half : -half;
        }
    }

    /// <summary>The steering values kept for each implement, in the vehicle profile: name and values, one after another.</summary>
    public static class ToolTunes
    {
        private const char Entry = '¦', Pair = '¤';

        public static Dictionary<string, string> Read(string text)
        {
            var map = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(text)) return map;
            foreach (string e in text.Split(Entry))
            {
                int i = e.IndexOf(Pair);
                if (i > 0) map[e.Substring(0, i)] = e.Substring(i + 1);
            }
            return map;
        }

        // the entry naming the implement the profile's own steering values belong to ('<' and '>' are never in a file
        // name, so no implement has this name)
        private const string OwnKey = "<own>";

        /// <summary>
        /// The implement the vehicle profile's own steering values were saved with; null when not known (a profile saved
        /// by older code, or per-implement values not used yet): then they are taken as they are, not restored over.
        /// </summary>
        public static string OwnTool(Dictionary<string, string> map) =>
            map.TryGetValue(OwnKey, out string tool) && tool.Length > 0 ? tool : null;

        /// <summary>Marks the implement the profile's own values belong to now ("" or null: none).</summary>
        public static void SetOwnTool(Dictionary<string, string> map, string tool)
        {
            if (string.IsNullOrEmpty(tool) || tool.IndexOf(Entry) >= 0) map.Remove(OwnKey);
            else map[OwnKey] = tool;
        }

        /// <summary>An implement profile got another name: what was kept for it goes along.</summary>
        public static void Rename(Dictionary<string, string> map, string from, string to)
        {
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || from == to) return;
            bool own = OwnTool(map) == from;
            if (map.TryGetValue(from, out string kept))
            {
                map.Remove(from);
                map[to] = kept;
            }
            if (own) SetOwnTool(map, to);
        }

        /// <summary>How many implements have values kept (the mark is not one).</summary>
        public static int Count(Dictionary<string, string> map) => map.Count - (map.ContainsKey(OwnKey) ? 1 : 0);

        public static string Write(Dictionary<string, string> map) =>
            string.Join(Entry.ToString(), map.Where(kv => kv.Key.Length > 0 && kv.Key.IndexOf(Entry) < 0 && kv.Key.IndexOf(Pair) < 0)
                .Select(kv => kv.Key + Pair + kv.Value));
    }
}
