using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>
    /// The line's curvature close in front of the tractor. The path starts beside the tractor, and its curvature is measured
    /// over a few metres of it: nearer than MiddleM it cannot be. A slow tractor's wheels answer within half a metre, so it
    /// turned in two metres early into every bend (20 cm beside a bend of 15 m radius, whatever the speed). What was measured
    /// MiddleM ahead is therefore kept, and used when the tractor gets there.
    /// </summary>
    public sealed class CCurveMemory
    {
        public const double MiddleM = 2.5;
        public const double PauseS = 1, JumpM = 0.5, TurnedRad = 0.35;
        private readonly List<double[]> kept = new List<double[]>();   // metres driven then, curvature MiddleM ahead
        private double run, lastT = double.NaN, lastHeading;
        private vec2 lastStart;

        /// <summary>One fix, before asking: another line, another way along it or a pause starts it anew.</summary>
        public void Step(double t, double speedMs, IList<vec2> path)
        {
            double heading = CPathAhead.StartHeading(path);
            double dt = t - lastT, gone = speedMs * dt;
            double de = path[0].easting - lastStart.easting, dn = path[0].northing - lastStart.northing;
            if (!(dt >= 0 && dt <= PauseS) || Math.Sqrt(de * de + dn * dn) > gone + JumpM || Math.Abs(CPathAhead.Wrap(heading - lastHeading)) > TurnedRad)
            {
                kept.Clear();
                gone = 0;
            }
            run += gone;
            lastT = t;
            lastStart = path[0];
            lastHeading = heading;
            kept.Add(new[] { run, Measured(path, MiddleM) });
            while (kept.Count > 2 && run - kept[1][0] > MiddleM) kept.RemoveAt(0);
        }

        /// <summary>The curvature aheadM along the path (1/m, + turning right).</summary>
        public double At(IList<vec2> path, double aheadM)
        {
            if (aheadM >= MiddleM || kept.Count == 0) return Measured(path, aheadM);
            double when = run - (MiddleM - Math.Max(0, aheadM));
            int i = kept.Count - 1;
            while (i > 0 && kept[i][0] > when) i--;
            if (i == kept.Count - 1 || kept[i][0] >= when) return kept[i][1];
            double f = (when - kept[i][0]) / Math.Max(1e-9, kept[i + 1][0] - kept[i][0]);
            return kept[i][1] + (kept[i + 1][1] - kept[i][1]) * f;
        }

        /// <summary>
        /// How much later than the measured dead time (s) the wheels have come round to a changing angle: the dead time is
        /// measured with about half of the way they lag behind in it. answerPerS: how firmly they close in on the angle
        /// asked (deg/s per degree to go; not known: a common one).
        /// </summary>
        public static double LagS(double answerPerS) =>
            double.IsNaN(answerPerS) || answerPerS <= 0 ? 0.15 : Math.Min(0.35, 0.45 / answerPerS);

        private static double Measured(IList<vec2> path, double aheadM)
        {
            double at = Math.Max(1, aheadM - 1.5);
            return CPathAhead.MeanCurvature(path, at, at + 3);
        }
    }

    /// <summary>
    /// LQR steering: a linear state feedback on the distance off the line, the heading off the line and the angles
    /// already sent but not yet answered (the steering's dead time in the state), with gains from the discrete Riccati
    /// equation for the tractor's wheelbase, speed and dead time - worked out once for each and kept. The path's
    /// curvature where the wheels will answer is fed forward. Signs: off to the right +, heading turned right +, angle + right.
    /// </summary>
    public sealed class CSteerLqr
    {
        public double StepS = 0.1;
        public double WeightError = 1.0;      // per m² off the line
        public double WeightHeading = 0.5;    // per rad² of heading off the line
        public double WeightSteer = 10;       // per rad² of angle asked (more: calmer; below ~5 the turning speed limit makes it swing)

        /// <summary>
        /// The wheels' turning speed (rad/s) to come onto the line with; 0: not reckoned with (the hybrid: MPC does that there).
        /// The feedback alone knows no limit to it: from a metre off, a steering that needs seconds from side to side was still
        /// turned in when it reached the line, and swung metres over it to either side without end.
        /// </summary>
        public double EntryRateRadS;

        /// <summary>
        /// The weight on the angle for the driver's steering style (1 sharp ... 10 calm). firm: for holding the line in the
        /// hybrid. Replayed on the Dec 2026 recordings (the ground's pushes as they were) it holds the line 10-20 %
        /// closer, the wheels moving about 1.5 times as much. Only there: from metres off, alone, the firm weight makes a steering
        /// with a limited turning speed swing wider and wider - the hybrid gives that to MPC. The later the wheels answer,
        /// the calmer it stays.
        /// </summary>
        public static double StyleWeight(int calm, bool firm, double deadTimeS)
        {
            double c = Math.Max(1, Math.Min(10, calm)) - 5;
            double plain = Math.Max(6, 10 * Math.Pow(2, c * 0.4));
            if (!firm) return plain;
            // (lighter than 2.5 mostly moves the wheels more: 10 % closer for 40 % more movement)
            // (a second late, anything under about 6 swings at speed, the sharp styles as they were too)
            double least = Math.Max(2.5, 8 * deadTimeS * deadTimeS * deadTimeS);
            return Math.Max(least, Math.Min(plain, 3 * Math.Pow(2, c * 0.5)));
        }

        /// <summary>
        /// How firmly the wheels go for the angle still to go (1/s); 0: they stand there as soon as the dead time is gone. Known,
        /// the angle they really stand at is part of the state: without it a motor that eases onto its angle for half a second
        /// was steered as if it were there already.
        /// </summary>
        public double AnswerPerS;

        private readonly Dictionary<string, double[]> gains = new Dictionary<string, double[]>();

        /// <summary>How many steps of dead time the state carries (at least one: the step itself).</summary>
        public int DelaySteps(double deadTimeS) => Math.Max(1, Math.Min(15, (int)Math.Round(deadTimeS / StepS)));

        /// <summary>
        /// The gains [e, psi, d1 .. dn] for this wheelbase, speed and dead time (d1 the angle sent last, dn the one
        /// the wheels answer now). Speed in 0.25 m/s steps so the table stays small.
        /// </summary>
        public double[] Gains(double wheelbaseM, double speedMs, int delaySteps)
        {
            double v = Math.Max(0.5, Math.Round(Math.Abs(speedMs) * 4) / 4);
            string key = wheelbaseM.ToString("0.00") + "|" + v.ToString("0.00") + "|" + delaySteps + "|" +
                WeightError.ToString("R") + "|" + WeightHeading.ToString("R") + "|" + WeightSteer.ToString("R") + "|" + StepS.ToString("R") + "|" + AnswerPerS.ToString("R");
            if (gains.TryGetValue(key, out double[] k)) return k;
            k = Solve(wheelbaseM, v, delaySteps);
            if (gains.Count > 400) gains.Clear();
            gains[key] = k;
            return k;
        }

        /// <summary>
        /// The angle to ask for (rad): feedback on the deviations plus the curvature fed forward.
        /// sentRad: the angles sent in the last steps, newest first (their effective angles, offset included).
        /// </summary>
        public double Steer(double offLineM, double headingOffRad, IList<double> sentRad, double speedMs, double wheelbaseM,
            double feedForwardRad, double maxRad) => Steer(offLineM, headingOffRad, sentRad, speedMs, wheelbaseM, i => feedForwardRad, maxRad);

        /// <summary>
        /// The same with the path's angle where each one acts: feedForwardAt(i) is the steer angle the path wants where
        /// the angle sent i steps ago will act (i = 0: the one asked now, after the whole dead time). With AnswerPerS:
        /// wheelRad is where the wheels stand now, wheelWantedRad where the path wants them now.
        /// </summary>
        public double Steer(double offLineM, double headingOffRad, IList<double> sentRad, double speedMs, double wheelbaseM,
            Func<int, double> feedForwardAt, double maxRad, double wheelRad = 0, double wheelWantedRad = 0)
        {
            int n = sentRad.Count;
            double[] k = Gains(wheelbaseM, speedMs, n);
            double u = -k[0] * offLineM - k[1] * headingOffRad;
            for (int i = 0; i < n; i++) u -= k[2 + i] * (sentRad[i] - feedForwardAt(i + 1));
            if (AnswerPerS > 0) u -= k[2 + n] * (wheelRad - wheelWantedRad);
            if (EntryRateRadS > 0) u = WithinTheWayBack(u, offLineM, headingOffRad, k, Math.Max(0.5, Math.Abs(speedMs)), wheelbaseM, n * StepS);
            u += feedForwardAt(0);
            // within the sideways grip at this speed (fast, that is tenths of a degree)
            double grip = CSteerMpc.LateralLimitDeg(speedMs, wheelbaseM) * Math.PI / 180;
            double limit = Math.Min(maxRad, grip + Math.Abs(feedForwardAt(0)));
            return Math.Max(-limit, Math.Min(limit, u));
        }

        // Only as steep towards the line, and the wheels only turned in as far, as they can be turned back in time.
        private double WithinTheWayBack(double u, double off, double heading, double[] k, double v, double wheelbase, double deadS)
        {
            // straightening up starts k1/k0 per rad of heading before the line: the time there is for it, the dead time gone
            double timeS = Math.Max(0.3, k[1] / k[0] / v - deadS);
            double steepest = Math.Max(MinEntryRad, Math.Min(MaxEntryRad, EntryShareOfWay * timeS * timeS * v * EntryRateRadS / wheelbase));
            double way = Math.Max(-steepest, Math.Min(steepest, -k[0] / k[1] * off));
            double toGo = heading - way;
            u += k[0] * off + k[1] * way;          // the distance off counts as this heading, no more
            // the angle the wheels come back from in the turning that is left
            double reach = Math.Sqrt(2 * WayBackShare * EntryRateRadS * wheelbase / v * Math.Abs(toGo)) + 0.02;
            return Math.Max(-reach, Math.Min(reach, u));
        }

        private const double EntryShareOfWay = 0.7, WayBackShare = 0.3;
        private const double MinEntryRad = 0.1, MaxEntryRad = 0.7;

        // the discrete Riccati equation by iteration (one input: no matrix inverse)
        private double[] Solve(double L, double v, int n)
        {
            bool eases = AnswerPerS > 0;
            int m = 2 + n + (eases ? 1 : 0);
            double dt = StepS;
            var A = new double[m, m];
            A[0, 0] = 1;
            A[0, 1] = v * dt;                 // e' = e + v psi dt
            A[1, 1] = 1;
            int wheels = eases ? 2 + n : 1 + n;    // what turns it: where the wheels stand, or the oldest angle sent (dn)
            A[1, wheels] = v / L * dt;         // psi' = psi + v/L delta dt
            A[0, wheels] = v * v / L * dt * dt / 2;   // and within the step the turn already moves it sideways (fast: metres a step)
            if (eases)
            {
                double part = 1 - Math.Exp(-AnswerPerS * dt);
                A[wheels, wheels] = 1 - part;
                A[wheels, 1 + n] = part;
                A[1, wheels] = v / L * dt * (1 - part / 2);   // (they move within the step)
                A[1, 1 + n] = v / L * dt * part / 2;
            }
            for (int i = 1; i < n; i++) A[2 + i, 1 + i] = 1;   // the angles move on: d(i+1)' = d(i)
            var B = new double[m];
            B[2] = 1;                          // d1' = u
            var Q = new double[m];
            Q[0] = WeightError;
            Q[1] = WeightHeading;

            var P = new double[m, m];
            for (int i = 0; i < m; i++) P[i, i] = Q[i];
            var K = new double[m];
            var AP = new double[m, m];
            var PB = new double[m];
            // (worked in place: no new arrays each round)
            var Knew = new double[m];
            var ABK = new double[m, m];
            var Pn = new double[m, m];
            for (int iter = 0; iter < 3000; iter++)
            {
                // PB = P B, s = R + B'PB, K = (B'PA) / s
                for (int i = 0; i < m; i++)
                {
                    double sum = 0;
                    for (int j = 0; j < m; j++) sum += P[i, j] * B[j];
                    PB[i] = sum;
                }
                // fast, an angle turns the tractor by speed² as much: the weight grows with it above work speed (4 m/s),
                // else it would chase tenths of a degree from side to side
                double s = WeightSteer * Math.Max(1, Math.Pow(v / 4, 4));
                for (int i = 0; i < m; i++) s += B[i] * PB[i];
                for (int j = 0; j < m; j++)
                {
                    double sum = 0;
                    for (int i = 0; i < m; i++) sum += PB[i] * A[i, j];   // (B'P A)_j
                    Knew[j] = sum / s;
                }
                // P = A'P A - A'P B K + Q  =  A'P (A - B K) + Q
                for (int i = 0; i < m; i++)
                    for (int j = 0; j < m; j++)
                        ABK[i, j] = A[i, j] - B[i] * Knew[j];
                for (int i = 0; i < m; i++)
                    for (int j = 0; j < m; j++)
                    {
                        double sum = 0;
                        for (int r = 0; r < m; r++) sum += P[i, r] * ABK[r, j];
                        AP[i, j] = sum;   // P (A - BK)
                    }
                double change = 0;
                for (int i = 0; i < m; i++)
                    for (int j = 0; j < m; j++)
                    {
                        double sum = 0;
                        for (int r = 0; r < m; r++) sum += A[r, i] * AP[r, j];
                        Pn[i, j] = sum + (i == j ? Q[i] : 0);
                        change = Math.Max(change, Math.Abs(Pn[i, j] - P[i, j]));
                    }
                var swapP = P;
                P = Pn;
                Pn = swapP;
                var swapK = K;
                K = Knew;
                Knew = swapK;
                if (change < 1e-10 * (1 + Math.Abs(P[0, 0]))) break;
            }
            return K;
        }
    }
}
