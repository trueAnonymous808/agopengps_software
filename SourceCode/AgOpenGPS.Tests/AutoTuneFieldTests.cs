using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// Fully automatic tuning on a simulated tractor working a field for hours: passes back and forth, U-turns, lines
    /// picked up by hand, speeds that change, side slopes, a noisy receiver, the driver taking over. The tractor's
    /// steering module works as the firmware does (Kp and minimum PWM onto a motor with dead time, a stiction threshold
    /// and a top speed), the steer angle sensor has noise and steps. The tuners are the program's own, fed fix by fix as
    /// FeedSteerAutoTuneNow feeds them; the changes are applied as SteerAutoTick and TryAutoApply apply them (one a
    /// minute at most, within the limits from the starting values, each on trial and undone when it steers worse).
    /// What counts: the tractor holds the line better (or as well) at the end than at the start, and the values settle.
    /// </summary>
    public class AutoTuneFieldTests
    {
        // ---- the tractor as it really is ----

        public sealed class Truth
        {
            public double WheelbaseM = 3;
            public double MotorDeadS = 0.15;        // the module, the motor driver and the gear before the wheels move
            public double MaxRateDegS = 30;         // the wheels' top speed at full PWM
            public int StictionPwm = 20;            // below this PWM the motor does not move the wheels
            public double MotorLagS = 0.08;         // how quickly the motor comes up to speed
            public double WasNoiseDeg = 0.05, WasStepDeg = 0;
            public double GpsNoiseM = 0.01;
            public double SlopeDeg = 0;             // side slope (the roll changes sign with the driving direction)
            public double SlipPerRollDeg = 0;       // wheel degrees the slope's pull needs to be held, per degree of roll
            public double UTurnBest = 1.0;          // the U-turn compensation that ends turns on the line
            public double RtkFloatShare = 0;        // share of the time without RTK fix (the receiver wanders then)
            public double TakeOverShare = 0;        // passes where the driver takes over for a while
        }

        // ---- the values being tuned ----

        public sealed class Values
        {
            public int Kp = 60, MinPwm = 25;
            public double DzDeg = 0.1;
            public int DzDelay = 5;
            public double Hold = 3, Mult = 1.5, Acquire = 0.9, Integral = 0, SideHill = 0, UTurn = 1;

            public Values Copy() => (Values)MemberwiseClone();

            public SteerBaseline Baseline() => new SteerBaseline
            {
                Kp = Kp,
                MinPwm = MinPwm,
                DeadZoneHeading = (int)Math.Round(DzDeg * 100),
                DeadZoneDelay = DzDelay,
                Hold = Hold,
                SpeedFactor = Mult,
                SideHill = SideHill,
                AcquireFactor = Acquire,
                Integral = Integral,
                UTurnComp = UTurn,
                RollZero = 0,
            };

            public override string ToString() =>
                $"Kp {Kp} PWM {MinPwm} DZ {DzDeg:0.0}/{DzDelay} hold {Hold:0.0} mult {Mult:0.0} acq {Acquire:0.00} int {Integral:0.00} hill {SideHill:0.00} uturn {UTurn:0.0}";
        }

        public sealed class Scenario
        {
            public string Name;
            public Truth Truth = new Truth();
            public Values Start = new Values();
            public double Hours = 3;
            public double[] SpeedsKmh = { 6, 8, 10, 12 };
            public double PassM = 250;
            public int Seed = 1;
            public bool NoTuning;   // the same work without automatic changes, to compare
        }

        public sealed class Result
        {
            public string Name;
            public double StartRmsCm, EndRmsCm, StartMaxCm, EndMaxCm;
            public int Changes, Undone, LateChanges, Reversals;
            public Values Final;
            public List<string> Log = new List<string>();
        }

        private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

        // ---- the simulation ----

        public static Result Run(Scenario sc)
        {
            Truth tr = sc.Truth;
            Values v = sc.Start.Copy();
            SteerBaseline baseline = v.Baseline();
            var rnd = new Random(sc.Seed);

            // the program's tuners
            var motor = new CMotorTune();
            var dead = new CDeadZoneTune();
            var motorGate = new CMotorLearnGate();
            var look = new CLookAheadTune();
            var lookSpeed = new CLookAheadSpeedTune();
            var hill = new CSideHillTune();
            var integral = new CIntegralTune();
            var acquire = new CAcquireTune();
            var uturn = new CUTurnTune();
            var dyn = new CSteerDynamics();
            var trial = new CChangeVerifier();
            var settle = new CLineSettle();
            var undoneUntil = new Dictionary<string, double>();
            Values trialBefore = null;
            bool steadies = false, losingLine = false;
            var raises = new CLostLineRaises();
            double uTurnEndedAt = double.NaN;
            double lastApply = 60 - CSteerAutoGuard.CooldownS, lastCheck = -1e9, lastDyn = -1e9;
            string lastName = "";   // per run: two runs never share it

            var result = new Result { Name = sc.Name };
            var history = new Dictionary<string, List<int>>();   // each value's change directions, for the reversals

            void ResetLine()
            {
                integral.Reset();
                look.Reset();
                lookSpeed.Reset();
            }
            void ResetAll(bool keepLostLine = false)
            {
                motor.Reset(); dead.Reset(); lookSpeed.Reset(); hill.Reset(); integral.Reset(); acquire.Reset(); uturn.Reset();
                if (keepLostLine) look.ResetKeepingLostLine(); else look.Reset();
                motorGate.Reset();
            }

            // plant state
            const double dt = 0.02;
            double t = 0, y = 0, psi = 0, wheel = 0, wheelRate = 0;
            double along = 0, alongTotal = 0;
            var pwmQueue = new Queue<double>();
            for (int i = 0; i < Math.Max(0, (int)Math.Round(tr.MotorDeadS / dt)); i++) pwmQueue.Enqueue(0);

            // controller state
            double sentDeg = 0, aimDeg = 0, inty = 0, pde = 0, pdeLast = 0, deriv = 0;
            int dzCounter = 0, counter2 = 0;
            bool inDz = false;
            double gpsWander = 0;
            double gpsSlow = 0;
            bool moduleOn = true;

            // the work: a pass, then a U-turn (or a stop and the line picked up by hand)
            int pass = 0;
            double speedKmh = sc.SpeedsKmh[0];
            double passLen = sc.PassM;
            int dir = 1;
            bool turning = false;
            double turnLeft = 0;
            bool takeOver = false;
            double takeOverFrom = 0, takeOverTo = 0;
            bool floatNow = false;
            double floatLeft = 0;

            // the true distance off the line, per 10 minutes
            double blockSq = 0, blockMax = 0;
            int blockN = 0;
            var blocks = new List<(double t, double rms, double max)>();

            void StartPass(bool afterTurn)
            {
                pass++;
                trial.PassStart(t);   // as the program: a new pass for the change check
                dir = -dir;
                speedKmh = sc.SpeedsKmh[rnd.Next(sc.SpeedsKmh.Length)];
                along = 0;
                inty = 0;
                psi = 0;
                if (afterTurn)
                {
                    // the turn ends beside the line as far as the compensation is off (wide: more needed)
                    y = 0.8 * (tr.UTurnBest - v.UTurn) + Gauss(rnd) * 0.05;
                    psi = Gauss(rnd) * 0.01;
                }
                else
                {
                    // the line picked up by hand after headland work: well off it
                    y = (rnd.NextDouble() < 0.5 ? -1 : 1) * (0.5 + rnd.NextDouble());
                    psi = Gauss(rnd) * 0.03;
                }
                takeOver = rnd.NextDouble() < tr.TakeOverShare;
                takeOverFrom = 40 + rnd.NextDouble() * (passLen - 120);
                takeOverTo = takeOverFrom + 20 + rnd.NextDouble() * 30;
            }
            StartPass(false);

            double nextFix = 0;
            double endS = sc.Hours * 3600;
            while (t < endS)
            {
                double vms = speedKmh / 3.6;
                double rollTrue = tr.SlopeDeg * dir;

                // ---- the program, every fix ----
                if (t >= nextFix - 1e-9)
                {
                    nextFix += 0.1;

                    // the receiver: fix or float (float wanders by decimetres)
                    if (floatLeft <= 0)
                    {
                        floatNow = rnd.NextDouble() < tr.RtkFloatShare * 0.02;
                        floatLeft = floatNow ? 30 + rnd.NextDouble() * 60 : 1;
                    }
                    floatLeft -= 0.1;
                    gpsWander = floatNow ? gpsWander * 0.995 + Gauss(rnd) * 0.01 : gpsWander * 0.9;
                    // RTK noise wanders slowly (seconds), with a little white noise on top
                    gpsSlow = gpsSlow * 0.98 + Gauss(rnd) * tr.GpsNoiseM * 0.2;
                    double yGps = y + gpsSlow + Gauss(rnd) * 0.002 + gpsWander;
                    double was = wheel + Gauss(rnd) * tr.WasNoiseDeg;
                    if (tr.WasStepDeg > 0) was = Math.Round(was / tr.WasStepDeg) * tr.WasStepDeg;
                    double rollRead = rollTrue + Gauss(rnd) * 0.1;

                    bool byHand = takeOver && along >= takeOverFrom && along < takeOverTo;
                    if (byHand) trial.TakenOver(t);   // as the program: a pass the driver took over is not judged
                    bool autosteer = !turning && !byHand;
                    bool steering = autosteer || turning;   // the U-turn is steered by autosteer too
                    bool rtkFix = !floatNow;
                    moduleOn = steering;

                    // the guidance: pure pursuit with the program's look-ahead, integral and side-hill compensation
                    double asked;
                    if (turning)
                    {
                        // the U-turn: hard over and back
                        double phase = 1 - turnLeft / 14;
                        asked = phase < 0.15 ? 30 * phase / 0.15 : phase < 0.85 ? 30 : 30 * (1 - phase) / 0.15;
                    }
                    else
                    {
                        // integral, as CABLine has it (heading turned by inty)
                        if (v.Integral != 0)
                        {
                            pde = yGps * 0.2 + pde * 0.8;
                            if (counter2++ > 4) { deriv = (pde - pdeLast) * 2; pdeLast = pde; counter2 = 0; }
                            if (autosteer && Math.Abs(deriv) < 0.1 && speedKmh > 2.5)
                            {
                                if ((inty < 0 && yGps < 0) || (inty > 0 && yGps > 0)) inty += pde * v.Integral * -0.04;
                                else if (Math.Abs(yGps) > 0.02)
                                {
                                    inty += pde * v.Integral * -0.02;
                                    inty = Math.Max(-0.2, Math.Min(0.2, inty));
                                }
                            }
                            else inty *= 0.95;
                        }
                        else inty = 0;
                        double ld = CSteerSim.LookAhead(new CSteerSim.Look { Hold = v.Hold, Mult = v.Mult, Acquire = v.Acquire }, Math.Abs(yGps), speedKmh);
                        // the goal point on the line ld ahead; the tractor at (yGps, 0) heading psi (+ inty)
                        double h = psi - inty;   // the integral turns the heading used so the tractor steers back towards the line
                        double gx = -yGps, gy = ld;   // goal relative to the tractor, line frame (x across, y along)
                        double lateral = gx * Math.Cos(h) - gy * Math.Sin(h);
                        asked = Math.Atan(2 * tr.WheelbaseM * lateral / (gx * gx + gy * gy)) * 180 / Math.PI;
                        asked += rollRead * -v.SideHill;
                        asked = Math.Max(-35, Math.Min(35, asked));
                    }

                    // the dead zone (not in the U-turn: the angle changes all the time there)
                    double zone = v.DzDeg * CVehicleDeadZone.SpeedFactor(speedKmh);
                    if (autosteer && Math.Abs(asked - was) < zone)
                    {
                        if (dzCounter++ > v.DzDelay * 10) inDz = true;   // (the program counts seconds, a fix here is a tenth)
                    }
                    else
                    {
                        dzCounter = 0;
                        inDz = false;
                    }
                    if (steering && !inDz) sentDeg = asked;
                    aimDeg = sentDeg;

                    // ---- the tuners, as FeedSteerAutoTuneNow feeds them ----
                    double kmh = speedKmh;
                    double north = alongTotal + along, east = y;
                    bool onLine = autosteer && kmh > 3 && rtkFix;
                    double off = yGps;
                    bool held = settle.Update(east, north, off, onLine);
                    // as the program: the motor and dead zone learn only while the line is held, never while it is being lost
                    bool motorMayLearn = motorGate.MayLearn(t, held, off);
                    if (motorGate.LossBegan) { motor.Reset(); dead.Reset(); }   // the growing weave before it too
                    motor.AddSample(t, aimDeg, was, kmh, motorMayLearn);
                    dead.AddSample(t, aimDeg, was, inDz, kmh, motorMayLearn);
                    look.AddSample(east, north, off, held);
                    lookSpeed.AddSample(east, north, off, held, kmh);
                    hill.AddSample(east, north, rollRead, was, off, onLine);
                    bool straightOnLine = onLine && held && Math.Abs(was) < 5;
                    integral.AddSample(east, north, off, straightOnLine);
                    acquire.AddSample(east, north, off, onLine);
                    uturn.AddSample(east, north, off, turning, onLine);
                    dyn.AddSample(t, sentDeg, was, steering && kmh > 1);
                    trial.Feed(t, off, kmh, Math.Abs(was) >= 5, held);
                    if (t - lastDyn > 10) { lastDyn = t; dyn.Analyze(); }

                    // ---- the automatic changes, as SteerAutoTick has them ----
                    if (t - lastCheck >= 5)
                    {
                        double prevCheck = lastCheck;
                        lastCheck = t;
                        Tick(prevCheck, autosteer);
                    }
                }

                // ---- the module (firmware) and the steering ----
                {
                    double err = sentDeg - wheel;   // the module reads its own sensor; noise is small against the PWM steps
                    int pwm = (int)(v.Kp * err);
                    double errAbs = Math.Abs(err);
                    int low = (int)(v.MinPwm * 1.2), high = 180;
                    int newMax = errAbs < 3 ? (int)(errAbs * (high - low) / 3.0 + low) : high;
                    if (pwm < 0) pwm -= v.MinPwm;
                    else if (pwm > 0) pwm += v.MinPwm;
                    pwm = Math.Max(-newMax, Math.Min(newMax, pwm));
                    pwmQueue.Enqueue(pwm);
                    double pwmNow = pwmQueue.Dequeue();
                    if (!moduleOn) pwmNow = 0;   // autosteer off: the module lets go
                    double target = Math.Abs(pwmNow) <= tr.StictionPwm ? 0
                        : Math.Sign(pwmNow) * tr.MaxRateDegS * (Math.Abs(pwmNow) - tr.StictionPwm) / (255 - tr.StictionPwm);
                    wheelRate += (target - wheelRate) * Math.Min(1, dt / tr.MotorLagS);
                    wheel = Math.Max(-38, Math.Min(38, wheel + wheelRate * dt));
                }

                // ---- the tractor ----
                {
                    double vms2 = turning ? Math.Min(vms, 2.0) : vms;
                    psi += vms2 / tr.WheelbaseM * Math.Tan((wheel + tr.SlipPerRollDeg * rollTrue) * Math.PI / 180) * dt;
                    if (!turning)
                    {
                        y += vms2 * Math.Sin(psi) * dt;
                        along += vms2 * Math.Cos(psi) * dt;
                    }
                    // the driver grabs the wheel a second before autosteer lets go (the module still drives against the driver),
                    // then steers a little off and back
                    bool grab = takeOver && along >= takeOverFrom - vms2 && along < takeOverTo;
                    if (grab)
                        wheel += (Math.Sin((along - takeOverFrom + vms2) * 0.3) * 4 - wheel) * 0.05;
                }

                // the true distance off the line, while autosteer holds it with a fix
                if (!turning && !(takeOver && along >= takeOverFrom && along < takeOverTo + 20) && along > 30)
                {
                    blockSq += y * y;
                    blockMax = Math.Max(blockMax, Math.Abs(y));
                    blockN++;
                }
                if (blockN > 0 && t >= (blocks.Count + 1) * 600)
                {
                    blocks.Add((t, Math.Sqrt(blockSq / blockN) * 100, blockMax * 100));
                    result.Log.Add($"{t / 60:0} min  -- last 10 min: {Math.Sqrt(blockSq / blockN) * 100:0.0} cm rms, {blockMax * 100:0} cm max  [{v}]");
                    blockSq = blockMax = 0;
                    blockN = 0;
                }

                // the pass and the U-turn
                if (turning)
                {
                    turnLeft -= dt;
                    if (turnLeft <= 0)
                    {
                        turning = false;
                        uTurnEndedAt = t;
                        alongTotal += passLen + 20;
                        StartPass(true);
                    }
                }
                else if (along >= passLen)
                {
                    if (rnd.NextDouble() < 0.2)
                    {
                        // headland work, then the line picked up by hand
                        alongTotal += passLen + 20;
                        StartPass(false);
                    }
                    else
                    {
                        turning = true;
                        turnLeft = 14;
                    }
                }
                t += dt;
            }

            result.Final = v;
            result.StartRmsCm = blocks.Count > 0 ? blocks[0].rms : double.NaN;
            result.StartMaxCm = blocks.Count > 0 ? blocks[0].max : double.NaN;
            var lastHour = blocks.Skip(Math.Max(0, blocks.Count - 6)).ToList();
            result.EndRmsCm = lastHour.Count > 0 ? Math.Sqrt(lastHour.Average(b => b.rms * b.rms)) : double.NaN;
            result.EndMaxCm = lastHour.Count > 0 ? lastHour.Max(b => b.max) : double.NaN;
            result.Reversals = history.Values.Sum(list => { int r = 0; for (int i = 1; i < list.Count; i++) if (list[i] != list[i - 1]) r++; return r; });
            return result;

            // ---- SteerAutoTick / TryAutoApply / CheckChangeOnTrial ----
            void Tick(double prevCheck, bool autosteerOn)
            {
                // as the program: nothing in a U-turn, and the check is not used up there
                if (turning) { lastCheck = prevCheck; return; }
                if (trial.Active)
                {
                    ChangeVerdict cv = trial.Evaluate(t, out double bcm, out double acm);
                    if (cv == ChangeVerdict.Pending) return;
                    if (cv == ChangeVerdict.Worse && !trial.TakeOversRose && steadies && (bcm > CLostLineRaises.LostLineCm || losingLine)
                        && CLostLineRaises.KeepDespiteWorse(bcm, acm)) cv = ChangeVerdict.Same;   // as the program
                    if (cv == ChangeVerdict.Worse && trialBefore != null)
                    {
                        v = trialBefore;
                        bool lookAheadUndone = (trial.Name ?? lastName) == "Look-ahead";
                        ResetAll(keepLostLine: !lookAheadUndone);   // as the program: the look-ahead keeps the lost-line passes
                        raises.Undone(lookAheadUndone);
                        trial.Forget();
                        undoneUntil[trial.Name ?? lastName] = t + 1800;
                        result.Undone++;
                        result.Log.Add($"{t / 60:0} min  undone {lastName} ({bcm:0.0} -> {acm:0.0} cm)");
                    }
                    trialBefore = null;
                    lastApply = t;
                    return;
                }
                if (sc.NoTuning) return;
                if (t - lastApply < CSteerAutoGuard.CooldownS) return;
                // as the program (CTunerGate): a change only at a pass change or with autosteer off; just after a U-turn
                // the check is not used up, so the window after the turn is not missed
                double sinceTurn = t - uTurnEndedAt;
                if (!CTunerGate.MayApply(autosteerOn, turning, sinceTurn))
                {
                    if (sinceTurn >= 0 && sinceTurn <= CTunerGate.AfterTurnS) lastCheck = prevCheck;
                    return;
                }
                Values before = v.Copy();
                steadies = losingLine = false;
                string done = TryApply();
                if (done == null) return;
                lastApply = t;
                // as the program: coming onto the line and the U-turn are judged by their own tuners
                if (lastName != "Acquire" && lastName != "U-turn")
                {
                    trialBefore = before;
                    trial.Begin(t, lastName);
                    look.MarkTrialStart();   // as the program: an undo knows which look-ahead data came from the trial
                }
                result.Changes++;
                if (t > endS - 3600) result.LateChanges++;
                result.Log.Add($"{t / 60:0} min  {done}");
            }

            bool Allowed(string name, bool wants, bool within)
            {
                if (wants && undoneUntil.TryGetValue(name, out double until) && until > t) return false;
                if (!wants || within)
                {
                    if (wants) lastName = name;
                    return wants;
                }
                return false;
            }

            void Note(string name, double from, double to)
            {
                if (!history.TryGetValue(name, out List<int> list)) history[name] = list = new List<int>();
                list.Add(Math.Sign(to - from));
            }

            string TryApply()
            {
                TuneVerdict mv = motor.Recommend(v.Kp, v.MinPwm, out int kp, out int pwm);
                if (Allowed("Kp/PWM", mv != TuneVerdict.Collecting && mv != TuneVerdict.Good && (kp != v.Kp || pwm != v.MinPwm),
                    CSteerAutoGuard.KpOk(baseline, kp) && CSteerAutoGuard.MinPwmOk(baseline, pwm)))
                {
                    string s = $"Kp {v.Kp}->{kp} PWM {v.MinPwm}->{pwm} ({mv})";
                    Note("Kp", v.Kp, kp);
                    Note("PWM", v.MinPwm, pwm);
                    v = v.Copy(); v.Kp = kp; v.MinPwm = pwm;
                    motor.Reset();
                    return s;
                }
                TuneVerdict dv = dead.Recommend(v.DzDeg, v.DzDelay, 0.1, 5, 1, 10, out double zone, out int delay);
                int zc = (int)Math.Round(zone * 100);
                if (Allowed("Dead zone", dv != TuneVerdict.Collecting && dv != TuneVerdict.Good && (zc != (int)Math.Round(v.DzDeg * 100) || delay != v.DzDelay),
                    CSteerAutoGuard.DeadZoneOk(baseline, zc) && CSteerAutoGuard.DelayOk(baseline, delay)))
                {
                    string s = $"DZ {v.DzDeg:0.0}/{v.DzDelay}->{zone:0.0}/{delay} ({dv})";
                    Note("DZ", v.DzDeg, zone);
                    v = v.Copy(); v.DzDeg = zc * 0.01; v.DzDelay = delay;
                    dead.Reset();
                    return s;
                }
                TuneVerdict lv = look.Recommend(v.Hold, 1, 7, out double hold);
                if (Allowed("Look-ahead", lv != TuneVerdict.Collecting && lv != TuneVerdict.Good && Math.Abs(hold - v.Hold) > 1e-9, CSteerAutoGuard.HoldOk(baseline, hold))
                    && (LostBypass() || SimAccepts(hold, v.Mult, v.Acquire)))   // as the program: losing the line outranks the model, a few times
                {
                    string s = $"hold {v.Hold:0.0}->{hold:0.0} ({lv})";
                    Note("Hold", v.Hold, hold);
                    v = v.Copy(); v.Hold = hold;
                    steadies = lv == TuneVerdict.Weaves;
                    losingLine = LostBypass();
                    raises.HoldChanged(look.LosingLine, losingLine, look.WeaveM);   // as the program
                    look.Reset(); lookSpeed.Reset();
                    return s;
                }
                TuneVerdict fv = lookSpeed.Recommend(v.Mult, 0.5, 6, out double mult);
                if (Allowed("Speed factor", fv != TuneVerdict.Collecting && fv != TuneVerdict.Good && Math.Abs(mult - v.Mult) > 1e-9, CSteerAutoGuard.SpeedFactorOk(baseline, mult))
                    && SimAccepts(v.Hold, mult, v.Acquire))
                {
                    string s = $"mult {v.Mult:0.0}->{mult:0.0} ({fv})";
                    Note("Mult", v.Mult, mult);
                    v = v.Copy(); v.Mult = mult;
                    steadies = fv == TuneVerdict.Weaves;
                    lookSpeed.Reset(); look.Reset();
                    return s;
                }
                TuneVerdict av = acquire.Recommend(v.Acquire, 0.2, 3, out double acq);
                if (Allowed("Acquire", av != TuneVerdict.Collecting && av != TuneVerdict.Good && Math.Abs(acq - v.Acquire) > 1e-9, CSteerAutoGuard.AcquireOk(baseline, acq))
                    && SimAccepts(v.Hold, v.Mult, acq))
                {
                    string s = $"acquire {v.Acquire:0.00}->{acq:0.00} ({av})";
                    Note("Acquire", v.Acquire, acq);
                    v = v.Copy(); v.Acquire = acq;
                    acquire.Reset();
                    return s;
                }
                TuneVerdict iv = integral.Recommend(v.Integral, 0, 1, out double ig);
                if (Allowed("Integral", iv != TuneVerdict.Collecting && iv != TuneVerdict.Good && Math.Abs(ig - v.Integral) > 1e-9, CSteerAutoGuard.IntegralOk(baseline, ig)))
                {
                    string s = $"integral {v.Integral:0.00}->{ig:0.00} ({iv})";
                    Note("Integral", v.Integral, ig);
                    v = v.Copy(); v.Integral = ig;
                    integral.Reset();
                    return s;
                }
                TuneVerdict uv = uturn.Recommend(v.UTurn, 0.2, 2, out double ut);
                if (Allowed("U-turn", uv != TuneVerdict.Collecting && uv != TuneVerdict.Good && Math.Abs(ut - v.UTurn) > 1e-9, CSteerAutoGuard.UTurnOk(baseline, ut)))
                {
                    string s = $"uturn {v.UTurn:0.0}->{ut:0.0} ({uv})";
                    Note("UTurn", v.UTurn, ut);
                    v = v.Copy(); v.UTurn = ut;
                    uturn.Reset();
                    return s;
                }
                TuneVerdict sv = hill.Recommend(v.SideHill, 0, 1, out double comp);
                if (Allowed("Side hill", sv == TuneVerdict.Recommend, CSteerAutoGuard.SideHillOk(baseline, comp)))
                {
                    string s = $"hill {v.SideHill:0.00}->{comp:0.00}";
                    Note("Hill", v.SideHill, comp);
                    v = v.Copy(); v.SideHill = comp;
                    hill.Reset();
                    ResetLine();
                    return s;
                }
                return null;
            }

            bool LostBypass() => look.LosingLine && raises.MayBypass(look.WeaveM);

            bool SimAccepts(double hold, double mult, double acq)
            {
                if (!dyn.Ready) return true;
                return CSteerSim.NotWorse(new CSteerSim.Look { Hold = v.Hold, Mult = v.Mult, Acquire = v.Acquire },
                    new CSteerSim.Look { Hold = hold, Mult = mult, Acquire = acq }, tr.WheelbaseM, speedKmh, CSteerDynamics.PlannedDelayS(dyn.DelayS, dyn.AnswerPerS), dyn.MaxRateDegS,
                    dyn.BacklashDeg, 35, out _, out _);
            }
        }

        // ---- the situations ----

        public static List<Scenario> Situations() => new List<Scenario>
        {
            new Scenario { Name = "Well tuned (must stay well tuned)" },
            new Scenario { Name = "Kp far too low", Start = new Values { Kp = 20 } },
            new Scenario { Name = "Kp far too high", Start = new Values { Kp = 200 }, Truth = new Truth { MotorDeadS = 0.25 } },
            new Scenario { Name = "Minimum PWM too low, sticky motor", Start = new Values { MinPwm = 5 }, Truth = new Truth { StictionPwm = 45 } },
            new Scenario { Name = "Look-ahead too short", Start = new Values { Hold = 1.6 }, Truth = new Truth { MotorDeadS = 0.3 } },
            new Scenario { Name = "Look-ahead too long", Start = new Values { Hold = 5.5 } },
            new Scenario { Name = "Slow steering motor (15 deg/s)", Truth = new Truth { MaxRateDegS = 15 } },
            new Scenario { Name = "Slow steering motor, not tuned", Truth = new Truth { MaxRateDegS = 15 }, NoTuning = true },
            new Scenario { Name = "Side slope 6 deg", Truth = new Truth { SlopeDeg = 6, SlipPerRollDeg = 0.25 } },
            new Scenario { Name = "Noisy receiver (3 cm), float now and then", Truth = new Truth { GpsNoiseM = 0.03, RtkFloatShare = 0.1 } },
            new Scenario { Name = "Noisy receiver, seed 3", Truth = new Truth { GpsNoiseM = 0.03, RtkFloatShare = 0.1 }, Hours = 2, Seed = 3 },
            new Scenario { Name = "Noisy receiver, seed 3, not tuned", Truth = new Truth { GpsNoiseM = 0.03, RtkFloatShare = 0.1 }, Hours = 2, Seed = 3, NoTuning = true },
            new Scenario { Name = "Coarse sensor (0.3 deg steps)", Truth = new Truth { WasStepDeg = 0.3, WasNoiseDeg = 0.02 } },
            new Scenario { Name = "Driver takes over often", Truth = new Truth { TakeOverShare = 0.4 } },
            new Scenario { Name = "U-turns end wide", Truth = new Truth { UTurnBest = 1.4 } },
            new Scenario { Name = "Fast work 14-16 km/h", SpeedsKmh = new double[] { 14, 16 } },
            new Scenario { Name = "Slow work 4-5 km/h", SpeedsKmh = new double[] { 4, 5 } },
            new Scenario { Name = "Short passes (80 m)", PassM = 80 },
            new Scenario { Name = "Everything off at once", Start = new Values { Kp = 30, MinPwm = 10, Hold = 2 }, Truth = new Truth { MotorDeadS = 0.25, StictionPwm = 35, GpsNoiseM = 0.02, SlopeDeg = 4, SlipPerRollDeg = 0.25, UTurnBest = 1.3, TakeOverShare = 0.2 } },
        };

        // The tuning must never make a tractor steer worse, and must bring the common faults back to centimetres.
        // (2 hours of field work each, three different days of noise.)
        [TestCase("Well tuned", 1.5)]
        [TestCase("Side slope", 3.0)]
        [TestCase("Slow steering motor (15", 3.0)]
        [TestCase("Minimum PWM too low", 2.5)]
        [TestCase("U-turns end wide", 1.5)]
        [TestCase("Noisy receiver", 5.0)]
        [TestCase("Everything off", 10.0, 3)]
        public void TheTuningHoldsTheLine(string situation, double endCmAtMost, double hours = 2)
        {
            Scenario template = Situations().First(s => s.Name.StartsWith(situation));
            for (int seed = 1; seed <= 3; seed++)
            {
                Scenario sc = new Scenario { Name = template.Name, Truth = template.Truth, Start = template.Start, Hours = hours, SpeedsKmh = template.SpeedsKmh, PassM = template.PassM, Seed = seed };
                Result r = Run(sc);
                // the same day without automatic changes: what the tuning is measured against
                sc.NoTuning = true;
                Result untouched = Run(sc);
                string log = string.Join("\n", r.Log);
                Assert.That(r.EndRmsCm, Is.LessThanOrEqualTo(endCmAtMost), "seed " + seed + "\n" + log);
                Assert.That(r.EndRmsCm, Is.LessThanOrEqualTo(Math.Max(untouched.EndRmsCm * 1.15, untouched.EndRmsCm + 0.5)),
                    "worse than left alone (" + untouched.EndRmsCm.ToString("0.0") + " cm), seed " + seed + "\n" + log);
            }
        }

        internal static Scenario RandomWork(int seed)
        {
            var r = new Random(seed);
            double In(double a, double b) => a + (b - a) * r.NextDouble();
            double kmh = In(5, 13);
            return new Scenario
            {
                Name = "random " + seed,
                Seed = seed,
                Hours = 2,
                SpeedsKmh = new[] { kmh, kmh + 1 },
                PassM = In(120, 400),
                Truth = new Truth { WheelbaseM = In(2.4, 3.2), MotorDeadS = In(0.1, 0.35), MaxRateDegS = In(12, 40), StictionPwm = (int)In(15, 35), MotorLagS = In(0.05, 0.3), GpsNoiseM = In(0.005, 0.02) },
                Start = new Values { Kp = (int)In(40, 90), MinPwm = (int)In(20, 35), Hold = In(2.2, 4), Mult = In(1.2, 2) }
            };
        }

        [Test, Explicit("compares, run by name")]
        public void CompareRandomWork_TunedAndNot()
        {
            var o = Enumerable.Range(1, 40).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(2, Environment.ProcessorCount - 3)).Select(i =>
            {
                Scenario sc = RandomWork(i);
                Result with = Run(sc);
                sc.NoTuning = true;
                return (i, with, without: Run(sc).EndRmsCm);
            }).ToList();
            foreach (var q in o) TestContext.Out.WriteLine($"{q.i,3} {q.without,6:0.0} -> {q.with.EndRmsCm,6:0.0}  {q.with.Changes}/{q.with.Undone}  {q.with.Final}");
            TestContext.Out.WriteLine($"SUM mean {o.Average(q => q.without):0.00} -> {o.Average(q => q.with.EndRmsCm):0.00}, worse by 1 cm {o.Count(q => q.with.EndRmsCm > q.without + 1)}, by 0.5 {o.Count(q => q.with.EndRmsCm > q.without + 0.5)}, better by 0.5 {o.Count(q => q.with.EndRmsCm < q.without - 0.5)}");
        }

        [Test, Explicit("hours of simulated field work through the automatic tuning, every situation; prints a table")]
        public void EverySituation()
        {
            var sb = new StringBuilder();
            sb.AppendLine("situation | start cm | end cm | start max | end max | changes | late | undone | reversals | final values");
            string only = Environment.GetEnvironmentVariable("AUTOTUNE_ONLY");   // one situation, while looking into it
            foreach (Scenario sc in Situations())
            {
                if (!string.IsNullOrEmpty(only) && !sc.Name.StartsWith(only)) continue;
                Result r = Run(sc);
                sb.AppendLine($"{r.Name} | {r.StartRmsCm:0.0} | {r.EndRmsCm:0.0} | {r.StartMaxCm:0} | {r.EndMaxCm:0} | {r.Changes} | {r.LateChanges} | {r.Undone} | {r.Reversals} | {r.Final}");
                foreach (string line in r.Log) sb.AppendLine("      " + line);
            }
            TestContext.Out.WriteLine(sb.ToString());
            System.IO.File.WriteAllText(System.IO.Path.Combine(TestContext.CurrentContext.WorkDirectory, "autotune-field.txt"), sb.ToString());
        }
    }
}
