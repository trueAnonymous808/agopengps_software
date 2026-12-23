using AgLibrary.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS
{
    // Measured in the field: every pass's distance off the line, told at its end, and an A/B comparison that changes
    // the steering method from pass to pass (pure pursuit, adaptive pure pursuit, MPC) and tells which did best here.
    // Also: fully automatic tuning of the adaptive pure pursuit's and MPC's own settings, a step at a time, each kept
    // only if the distance off the line did not get worse.
    public partial class FormGPS
    {
        // ---- passes ----

        private readonly CPassTracker passTracker = new CPassTracker();

        /// <summary>The passes of this session, newest first.</summary>
        public readonly List<PassResult> PassLog = new List<PassResult>();

        /// <summary>The steering method as passes are told apart: adaptive pure pursuit is a method of its own.</summary>
        public string PassMethodName => isStanleyUsed ? "Stanley" : isMpcUsed ? "MPC" : isLqrUsed ? "LQR" : isHybridUsed ? "Hybrid" : AdaptivePpOn ? "Adaptive PP" : "Pure pursuit";

        // every fix (with the auto-tune's data): the pass goes on, or has ended
        private void FeedPasses(double offLineM, bool counts)
        {
            bool holding = isBtnAutoSteerOn && trk.idx > -1 && trk.idx < trk.gArr.Count && !ct.isContourBtnOn && !yt.isYouTurnTriggered && !isReverse && avgSpeed > 1;
            string line = "";
            if (holding)
            {
                bool same = trk.gArr[trk.idx].mode == TrackMode.AB ? ABLine.isHeadingSameWay : curve.isHeadingSameWay;
                line = trk.idx + (same ? "+" : "-");
            }
            string method = PassMethodName + (KalmanPositionInUse ? KalmanSuffix : "");
            if (holding && counts) NoteMethodUse();
            // (where the tractor really is: the guidance's position may be moved sideways by learning or the implement;
            // the distance is from where it should run - beside the line for the implement is no fault of the steering)
            PassResult done = passTracker.Feed(secondsSinceStart, holding, line, method, rawPivotE, rawPivotN, OffWhereItShouldBe(offLineM), counts);
            if (done == null) return;

            // no message while driving: the passes are shown in the smart features' comparison page only
            PassLog.Insert(0, done);
            if (PassLog.Count > 100) PassLog.RemoveAt(PassLog.Count - 1);
            Log.EventWriter("Pass: " + done.Method + " " + done.RmsCm.ToString("0.0") + " cm RMS, " + done.MaxCm.ToString("0") + " cm max, " + done.LengthM.ToString("0") + " m");
            MethodTurnsPass(done);
            if (AbActive) AbNextMethod();
        }

        private static string TrP(string english) => AgLibrary.Localization.UiTranslator.TrText(english);

        // ---- A/B comparison ----

        private static readonly string[] AbMethods = { "Pure pursuit", "Adaptive PP", "MPC", "LQR", "Hybrid" };
        private int abIndex;
        private int abStartMode;
        private bool abStartAdaptive;
        private DateTime abStarted;

        /// <summary>The A/B comparison runs: the method changes after every pass (this session only).</summary>
        public bool AbActive { get; private set; }

        /// <summary>The passes driven since the comparison began.</summary>
        public IEnumerable<PassResult> AbPasses => PassLog.Where(p => p.When >= abStarted);

        public void StartAb()
        {
            // the passes are not counted in the simulator: a comparison would never move on
            if (AbActive || timerSim.Enabled) return;
            abStartMode = SteerMode;
            abStartAdaptive = AdaptivePpOn;
            abStarted = DateTime.Now;
            abIndex = 0;
            SettleHeldZeroUndo(false);   // a zero judged worse goes back (now or at the pass change), not dropped
            // a change on trial would be judged on driving with other methods: forgotten
            changeTrial.Forget();
            trialBefore = null;
            EndMethodTurns(true);
            AbActive = true;
            SetAbMethod(AbMethods[0]);
            Log.EventWriter("A/B comparison started");
        }

        /// <summary>Ends the comparison: with the best method, or back to the one in use before.</summary>
        public void StopAb(bool takeBest)
        {
            if (!AbActive) return;
            AbActive = false;
            string best = takeBest ? AbBest() : null;
            if (best != null) SetAbMethod(best);
            else
            {
                SetSteerMode(abStartMode);
                if (AdaptivePpOn != abStartAdaptive) SetAdaptivePp(abStartAdaptive);
            }
            // the tuners' data comes from all methods: they start again, quietly (no change by hand)
            ResetAllTuners();
            steerAutoSeen = SteerAutoSeenValues();
            steerAutoSeenContext = SteerAutoContext();
            Log.EventWriter("A/B comparison ended" + (best != null ? ", " + best + " kept" : ""));
        }

        /// <summary>A pass driven from the state estimator's position: its method's name ends so.</summary>
        public const string KalmanSuffix = " + Kalman";

        /// <summary>The method without the Kalman ending.</summary>
        public static string BaseMethod(string method) => method.EndsWith(KalmanSuffix) ? method.Substring(0, method.Length - KalmanSuffix.Length) : method;

        /// <summary>The method that ran closest to the line, once each has at least two passes; null before.</summary>
        public string AbBest()
        {
            var sum = CPassTracker.Summary(AbPasses.Select(p => new PassResult { Method = BaseMethod(p.Method), RmsCm = p.RmsCm, MaxCm = p.MaxCm, LengthM = p.LengthM, When = p.When }));
            if (AbMethods.Any(m => !sum.ContainsKey(m) || sum[m].Passes < 2)) return null;
            return AbMethods.OrderBy(m => sum[m].RmsCm).First();
        }

        // a pass ended: the next method (in the turn, before the next pass)
        private string AbNextMethod()
        {
            abIndex = (abIndex + 1) % AbMethods.Length;
            SetAbMethod(AbMethods[abIndex]);
            return AbMethods[abIndex];
        }

        private void SetAbMethod(string method)
        {
            if (method == "MPC") SetSteerMode(2);
            else if (method == "LQR") SetSteerMode(3);
            else if (method == "Hybrid") SetSteerMode(4);
            else
            {
                SetSteerMode(0);
                bool adaptive = method == "Adaptive PP";
                if (AdaptivePpOn != adaptive) SetAdaptivePp(adaptive);
            }
        }

        // ---- fully automatic: the adaptive pure pursuit's and MPC's own settings ----

        private sealed class MethodSetting
        {
            public string Name, Field;
            public Func<double> Get;
            public Action<double> Set;
            public double Min, Max, Step;
            public Func<double, double, bool> HasSay;   // (now, new) whether the step changes anything while the line is held as lately
        }

        // which of the settings had a say on the passes lately: only those are worth comparing
        private readonly CMethodUse methodUse = new CMethodUse(7);
        private const int UseMpc = 0, UseCurveUp = 1, UseFloorUp = 3, UseWeaveUp = 5;   // (down: the next one)
        private string methodUseOf = "";

        // every fix holding the line
        private void NoteMethodUse()
        {
            if (methodUseOf != PassMethodName)
            {
                methodUseOf = PassMethodName;
                methodUse.Reset();
            }
            double Say(bool on) => on ? 1 : 0;
            CAdaptiveLookAhead a = adaptiveLook;
            methodUse.Add(HybridActive ? HybridMpcShare : Say(MpcActive),
                Say(a.CurveUp), Say(a.CurveDown), Say(a.FloorUp), Say(a.FloorDown), Say(a.WeaveUp), Say(a.WeaveDown));
        }

        private bool AdaptiveSay(int up, double now, double next) => methodUse.Matters(next > now ? up : up + 1);

        // (the hybrid's LQR holds the line: its weight has a lightest value the sharp styles all come to)
        private bool StyleSay(double now, double next) => (!LqrActive && methodUse.Matters(UseMpc))
            || (!MpcActive && CMethodUse.StyleMovesLqr((int)Math.Round(now), (int)Math.Round(next), FirmHoldOn && HybridActive, Math.Round(SteerDeadTimeS, 1)));

        private int methodTuneNext;
        private readonly Dictionary<string, int> methodTuneDir = new Dictionary<string, int>();

        // one of them compared with its neighbour, the two taking turns pass by pass (CTurnsTrial); null: none
        private readonly CTurnsTrial turnsTrial = new CTurnsTrial();
        private MethodSetting turnsSetting;
        private string turnsName;
        private double turnsOld, turnsNew, turnsNow;
        public const double TurnsRestS = 10800;   // no better: that way rests three hours

        private MethodSetting[] MethodSettings()
        {
            var ts = Properties.ToolSettings.Default;
            if (LqrActive)
                return new[]
                {
                    new MethodSetting { Name = "LQR steering style", Field = nameof(ts.setMpc_Calm), Get = () => ts.setMpc_Calm, Set = v => ts.setMpc_Calm = (int)Math.Round(v), Min = 1, Max = 10, Step = 1, HasSay = StyleSay },
                };
            if (MpcActive || HybridActive)
                return new[]
                {
                    new MethodSetting { Name = "MPC steering style", Field = nameof(ts.setMpc_Calm), Get = () => ts.setMpc_Calm, Set = v => ts.setMpc_Calm = (int)Math.Round(v), Min = 1, Max = 10, Step = 1, HasSay = StyleSay },
                    new MethodSetting { Name = "MPC looks ahead", Field = nameof(ts.setMpc_HorizonS), Get = () => ts.setMpc_HorizonS, Set = v => ts.setMpc_HorizonS = v, Min = 2, Max = 5, Step = 0.5, HasSay = (now, next) => methodUse.Matters(UseMpc) },
                };
            if (PurePursuitSteers && AdaptivePpOn)
                return new[]
                {
                    new MethodSetting { Name = "Adaptive: shorter in curves", Field = nameof(ts.setApp_Curve), Get = () => ts.setApp_Curve, Set = v => ts.setApp_Curve = (int)Math.Round(v), Min = 0, Max = 10, Step = 1, HasSay = (now, next) => AdaptiveSay(UseCurveUp, now, next) },
                    new MethodSetting { Name = "Adaptive: room for the dead time", Field = nameof(ts.setApp_Floor), Get = () => ts.setApp_Floor, Set = v => ts.setApp_Floor = (int)Math.Round(v), Min = 10, Max = 40, Step = 3, HasSay = (now, next) => AdaptiveSay(UseFloorUp, now, next) },
                    new MethodSetting { Name = "Adaptive: longer when weaving", Field = nameof(ts.setApp_Weave), Get = () => ts.setApp_Weave, Set = v => ts.setApp_Weave = (int)Math.Round(v), Min = 0, Max = 60, Step = 10, HasSay = (now, next) => AdaptiveSay(UseWeaveUp, now, next) },
                };
            return new MethodSetting[0];
        }

        /// <summary>
        /// The lowest step of fully automatic tuning, when nothing else wants a change: one of the steering method's own
        /// settings is compared with a step on, the way it went last (the other way when that was no better). The other
        /// tuners go on meanwhile: what they change, both settings drive with.
        /// </summary>
        private string TryTuneMethodSettings()
        {
            if (turnsSetting != null || AbActive) return null;
            MethodSetting[] all = MethodSettings();
            for (int tries = 0; tries < all.Length; tries++)
            {
                MethodSetting s = all[methodTuneNext++ % all.Length];
                if (!methodTuneDir.TryGetValue(s.Name, out int dir)) dir = 1;
                for (int turn = 0; turn < 2; turn++, dir = -dir)
                {
                    string name = s.Name + (dir > 0 ? " +" : " -");
                    if (RecentlyUndone(name)) continue;
                    double old = s.Get();
                    double now = Math.Max(s.Min, Math.Min(s.Max, old + dir * s.Step));
                    if (Math.Abs(now - old) < 1e-9 || !s.HasSay(old, now)) continue;
                    methodTuneDir[s.Name] = dir;
                    turnsTrial.Begin();
                    turnsSetting = s;
                    turnsName = name;
                    turnsOld = turnsNow = old;
                    turnsNew = now;
                    NoteTurns(TrP("Trying in turns, pass by pass") + ": " + TrP(s.Name) + " " + old.ToString("0.#") + " / " + now.ToString("0.#"));
                    return null;   // nothing changed yet: the pass now is the old setting's
                }
            }
            return null;
        }

        // a pass has ended: counted for the setting that drove it, and the next one's setting put in
        private void MethodTurnsPass(PassResult done)
        {
            if (turnsSetting == null) return;
            // changed by hand meanwhile: the driver's value stays
            if (Math.Abs(turnsSetting.Get() - turnsNow) > 1e-9) { DropTurns(); return; }
            double cm = done.LengthM < CTurnsTrial.MinPassM ? double.NaN : CTurnsTrial.HeldRmsCm(done.Track);
            if (double.IsNaN(cm)) return;   // the same setting's turn again
            TurnsVerdict v = turnsTrial.Add(cm);
            if (v == TurnsVerdict.Pending)
            {
                SetTurnsValue(turnsTrial.NewsTurn ? turnsNew : turnsOld);
                return;
            }
            MethodSetting s = turnsSetting;
            string figures = ": " + TrP(s.Name) + " " + turnsOld.ToString("0.#") + " / " + turnsNew.ToString("0.#") +
                " (" + turnsTrial.OldCm.ToString("0.0") + " / " + turnsTrial.NewCm.ToString("0.0") + " cm)";
            SetTurnsValue(v == TurnsVerdict.Better ? turnsNew : turnsOld);
            DropTurns();
            SaveMethodSettings();
            if (v != TurnsVerdict.Better)
            {
                undoneUntil[turnsName] = secondsSinceStart + TurnsRestS;
                methodTuneDir[s.Name] = -methodTuneDir[s.Name];   // the other way next time
            }
            NoteTurns(TrP(v == TurnsVerdict.Better ? "Better, kept" : "No better, left as it was") + figures);
        }

        // (not saved while they take turns, whatever else saves the profile: a tablet losing its power would keep the value
        // being tried for good. Only the outcome is saved)
        private void SetTurnsValue(double value)
        {
            turnsSetting.Set(value);
            Properties.ToolSettings.Default.HoldBack(turnsSetting.Field, turnsOld);
            turnsNow = value;
            steerAutoSeen = SteerAutoSeenValues();   // its own change, not one by hand
        }

        /// <summary>The comparison given up; restore: the old value comes back (not over a value set by hand, nor into another profile).</summary>
        private void EndMethodTurns(bool restore)
        {
            if (turnsSetting == null) return;
            bool back = restore && Math.Abs(turnsSetting.Get() - turnsNow) < 1e-9 && turnsNow != turnsOld;
            if (back) turnsSetting.Set(turnsOld);
            DropTurns();
            if (back) SaveMethodSettings();
        }

        private void DropTurns()
        {
            turnsSetting = null;
            Properties.ToolSettings.Default.HoldBack(null, 0);
        }

        private void NoteTurns(string text)
        {
            SteerAutoLog.Insert(0, DateTime.Now.ToString("HH:mm") + "  " + text);
            if (SteerAutoLog.Count > 30) SteerAutoLog.RemoveAt(SteerAutoLog.Count - 1);
            Log.EventWriter("Steering auto-tune (automatic): " + text);
        }

        private void SaveMethodSettings()
        {
            if (!isEasyDriveMode) Properties.ToolSettings.Default.Save();
            steerAutoSeen = SteerAutoSeenValues();   // its own change, not one by hand
        }
    }
}
