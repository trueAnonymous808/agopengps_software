using AgLibrary.Logging;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The steering method (pure pursuit, Stanley or model predictive) and the helpers on the angle sent: the curve
    // preview for pure pursuit, calmer steering and play compensation. MPC steers AB lines and curves going forwards;
    // U-turns, contours and reversing keep pure pursuit.
    public partial class FormGPS
    {
        /// <summary>Model predictive steering chosen (kept with the implement, as Stanley is).</summary>
        public bool isMpcUsed;

        public bool MpcActive => isMpcUsed && !isStanleyUsed;

        /// <summary>Pure pursuit steers: its look-ahead, acquire and integral are in use.</summary>
        public bool PurePursuitSteers => !isStanleyUsed && !isMpcUsed && !isLqrUsed && !isHybridUsed;

        public string SteerModeName => isStanleyUsed ? "Stanley" : isMpcUsed ? "MPC" : isLqrUsed ? "LQR" : isHybridUsed ? "Hybrid" : "Pure pursuit";

        /// <summary>Adaptive pure pursuit: the look-ahead set on every fix, and the curve preview.</summary>
        public bool AdaptivePpOn => Properties.Settings.Default.setSteer_AdaptivePP;
        public bool SteerSmoothOn => Properties.Settings.Default.setSteer_Smooth;
        public bool PlayCompOn => Properties.Settings.Default.setSteer_PlayComp;

        public void SetAdaptivePp(bool on)
        {
            Properties.Settings.Default.setSteer_AdaptivePP = on;
            Properties.Settings.Default.Save();
            adaptiveLook.Reset();
            ShowSteerModeInSettings();
            Log.EventWriter("Steering: adaptive pure pursuit " + (on ? "on" : "off"));
        }

        // an open steer settings window shows the method's tabs and switches
        private static void ShowSteerModeInSettings()
        {
            Application.OpenForms.OfType<FormSteer>().FirstOrDefault()?.RefreshSteerMode();
        }
        public void SetSteerSmooth(bool on) { Properties.Settings.Default.setSteer_Smooth = on; Properties.Settings.Default.Save(); Log.EventWriter("Steering: calm steering " + (on ? "on" : "off")); }
        public void SetPlayComp(bool on) { Properties.Settings.Default.setSteer_PlayComp = on; Properties.Settings.Default.Save(); Log.EventWriter("Steering: play compensation " + (on ? "on" : "off")); }

        /// <summary>Pure pursuit, Stanley, MPC and round again.</summary>
        public void NextSteerMode() => SetSteerMode((SteerMode + 1) % 5);

        /// <summary>The steering method: 0 pure pursuit, 1 Stanley, 2 MPC, 3 LQR, 4 hybrid.</summary>
        public int SteerMode => isStanleyUsed ? 1 : isMpcUsed ? 2 : isLqrUsed ? 3 : isHybridUsed ? 4 : 0;

        public void SetSteerMode(int mode)
        {
            isStanleyUsed = mode == 1;
            isMpcUsed = mode == 2;
            isLqrUsed = mode == 3;
            isHybridUsed = mode == 4;
            Properties.ToolSettings.Default.setVehicle_isLqrUsed = isLqrUsed;
            Properties.ToolSettings.Default.setVehicle_isHybridUsed = isHybridUsed;
            hybridBlend.Reset();
            Properties.ToolSettings.Default.setVehicle_isStanleyUsed = isStanleyUsed;
            Properties.ToolSettings.Default.setVehicle_isMpcUsed = isMpcUsed;
            if (!isEasyDriveMode) Properties.ToolSettings.Default.Save();
            SaveHybridBiasForSwitch();   // the offset learnt (or moved by hand) since its last save is kept, not reloaded over
            mpcBiasLearned = false;
            mpcBiasDeg = CHybridBias.Loaded(timerSim.Enabled, Properties.VehicleSettings.Default.setAS_HybridBiasDeg);   // the kept own offset stays (none in the simulator)
            btnFlag.Text = SteerModeLetter;
            ShowSteerModeInSettings();
            Log.EventWriter("Steer mode: " + SteerModeName);
        }

        /// <summary>The letter on the main screen's mode button.</summary>
        public string SteerModeLetter => isStanleyUsed ? "S" : isMpcUsed ? "M" : isLqrUsed ? "L" : isHybridUsed ? "H" : "P";

        /// <summary>The steer mode's picture (0 pure pursuit, 1 Stanley, 2 MPC, 3 LQR, 4 hybrid).</summary>
        public static Image SteerModeImage(int mode)
        {
            if (mode == 1) return Properties.Resources.ModeStanley;
            Image pp = Properties.Resources.ModePurePursuit;
            if (mode == 2) return SteerTabIcons.MpcMode(pp.Width, pp.Height, "MPC");
            if (mode == 3) return SteerTabIcons.MpcMode(pp.Width, pp.Height, "LQR");
            if (mode == 4) return SteerTabIcons.MpcMode(pp.Width, pp.Height, "HYB");
            return pp;
        }

        // ---- the path ahead, filled by the AB line and curve guidance when something uses it ----

        public readonly List<vec2> pathAhead = new List<vec2>();

        /// <summary>Whether the guidance should fill the path ahead (MPC, or pure pursuit's curve preview).</summary>
        public bool PathAheadWanted => ModelSteers || (PurePursuitSteers && AdaptivePpOn);

        /// <summary>How far ahead the path is wanted (m).</summary>
        public double PathAheadLengthM => Math.Max(25, Math.Abs(avgSpeed) / 3.6 * (mpc.HorizonS + 1) + 10);

        /// <summary>
        /// The wheelbase the steering models (MPC, LQR, the state estimator) take: the vehicle's - or in the simulator its
        /// own, as it turns: tan(0.947 x angle) / 2 m, about 2.11 m for the angles that matter. With the vehicle's there
        /// the models would learn offsets and slips the simulator does not have.
        /// </summary>
        public double ModelWheelbaseM => timerSim.Enabled ? SimWheelbaseM : vehicle.VehicleConfig.Wheelbase;

        public const double SimWheelbaseM = 2.11;

        /// <summary>
        /// The share of the angle asked that the wheels really take: the simulator turns them to 90 % of it (see
        /// timerSim_Tick); a real steering takes all of it. The models count the angles asked with it (the wheelbase
        /// above is for the wheels' real angle).
        /// </summary>
        public double ModelWheelShare => timerSim.Enabled ? 0.9 : 1.0;

        // the steering's dead time and turning speed, as measured (and safe guesses until they are)
        // (the vehicle's kept figures: the last three minutes alone often tell nothing)
        public double SteerDeadTimeS => GearKnown && !double.IsNaN(gearMemory.DelayS) ? Math.Max(0, Math.Min(1, CSteerDynamics.PlannedDelayS(gearMemory.DelayS, gearMemory.AnswerPerS)))
            : steerDynamics.Ready ? Math.Max(0, Math.Min(1, timerSim.Enabled ? steerDynamics.DelayS : CSteerDynamics.PlannedDelayS(steerDynamics.DelayS, steerDynamics.AnswerPerS))) : 0.2;
        public double SteerTurnRateDegS => GearKnown && !double.IsNaN(gearMemory.SlowerDegS) ? Math.Max(5, Math.Min(60, gearMemory.SlowerDegS))
            : !double.IsNaN(steerDynamics.MaxRateDegS) ? Math.Max(5, Math.Min(60, steerDynamics.MaxRateDegS)) : 25;

        /// <summary>Whether this vehicle's turning speed was ever measured (else the 25 above is only a guess).</summary>
        private bool TurnRateMeasured => (GearKnown && !double.IsNaN(gearMemory.SlowerDegS)) || !double.IsNaN(steerDynamics.MaxRateDegS);

        /// <summary>
        /// The turning speed MPC plans with (deg/s). Not measured yet: a slow one - planned too slow the tractor only comes on
        /// gently, planned too fast it shoots over the line. The simulator's wheels are quick.
        /// </summary>
        private double PlanRateDegS(double sideDegS) => !TurnRateMeasured && LongEntryOn && !timerSim.Enabled ? UnknownRateDegS
            : double.IsNaN(sideDegS) ? SteerTurnRateDegS : Math.Max(5, Math.Min(60, sideDegS));
        public const double UnknownRateDegS = 10;

        /// <summary>Pure pursuit on a curve: the correction from the curve preview (degrees; 0 when off).</summary>
        public double CurvePreviewDeg(double goalDistanceM)
        {
            if (!PurePursuitSteers || !AdaptivePpOn || isReverse || avgSpeed < 1 || pathAhead.Count < 2) return 0;
            curveMemory.Step(secondsSinceStart, avgSpeed / 3.6, pathAhead);
            return CPathAhead.CurvePreviewDeg(pathAhead, curveMemory, goalDistanceM, avgSpeed / 3.6, SteerDeadTimeS, WheelLagS, ModelWheelbaseM, SteerTurnRateDegS);
        }

        // ---- adaptive pure pursuit ----

        private readonly CAdaptiveLookAhead adaptiveLook = new CAdaptiveLookAhead();

        /// <summary>The look-ahead adaptive pure pursuit uses now (m; NaN while it is not on).</summary>
        public double AdaptiveLookAheadM => AdaptivePpOn && PurePursuitSteers ? adaptiveLook.LastLookAheadM : double.NaN;

        /// <summary>
        /// The AB line's and curve's look-ahead: as the settings give it, or adapted to the curve ahead, the dead time
        /// and weaving (the path ahead is the one from the fix before: a tenth of a second does not matter).
        /// </summary>
        public double AdaptLookAhead(double baseM) => AdaptLookAhead(baseM, double.NaN);

        /// <summary>
        /// The same where the curvature is known another way (a U-turn's radius; a contour: 0). uTurn: the U-turns of
        /// MPC, LQR and the hybrid (pure pursuit drives them) take the adaptive look-ahead too - in the simulated U-turns
        /// it ran closer than the plain one in 15 of 18 cases, often by half.
        /// </summary>
        public double AdaptLookAhead(double baseM, double curvatureKnown, bool uTurn = false)
        {
            bool adapt = PurePursuitSteers ? AdaptivePpOn : uTurn && ModelSteers;
            if (!adapt || isReverse || avgSpeed < 1)
            {
                adaptiveLook.Reset();
                return baseM;
            }
            TuneLookAhead(adaptiveLook);
            double v = avgSpeed / 3.6;
            double curvature = !double.IsNaN(curvatureKnown) ? curvatureKnown
                : CAdaptiveLookAhead.TightestCurvature(pathAhead, baseM + v * SteerDeadTimeS);
            bool onLine = isBtnAutoSteerOn && !yt.isYouTurnTriggered && !ct.isContourBtnOn;
            double m = adaptiveLook.Adapt(secondsSinceStart, baseM, v, SteerDeadTimeS, curvature, vehicle.modeActualXTE, onLine);
            vehicle.goalDistance = m;   // the look-ahead drawn on the screen
            return m;
        }

        /// <summary>The driver's choice from the steer settings' adaptive tab.</summary>
        private static void TuneLookAhead(CAdaptiveLookAhead look)
        {
            var ts = Properties.ToolSettings.Default;
            look.CurveGain = Math.Max(0, Math.Min(10, ts.setApp_Curve)) * 0.4;
            look.FloorGain = Math.Max(10, Math.Min(40, ts.setApp_Floor)) * 0.1;
            look.MaxWeaveFactor = 1 + Math.Max(0, Math.Min(60, ts.setApp_Weave)) * 0.01;
        }

        // ---- model predictive steering ----

        private readonly CSteerMpc mpc = new CSteerMpc();
        private readonly CSteerAsked steerAskedHistory = new CSteerAsked();
        private double mpcBiasDeg, mpcLastDeg, mpcLastS = -1e9;
        private double mpcSolvedS = -1e9;   // MPC's own last solve (in the hybrid it does not solve every fix)

        /// <summary>The offset MPC has learnt: the angle the tractor drives straight with (slope, sensor zero).</summary>
        public double MpcBiasDeg => mpcBiasDeg;

        /// <summary>The offset MPC, LQR and the hybrid use now: the state estimator's once ready, else their own learnt one.</summary>
        public double ModelOffsetDeg => MpcUsesKalman ? estimator.SteerOffsetDeg : mpcBiasDeg;

        private double mpcSolveMs, mpcFastLearnUntil = -1e9;

        /// <summary>Coming onto the line MPC plans as far ahead as this steering needs to bring the wheels back (off: always the setting).</summary>
        public bool LongEntryOn => Properties.Settings.Default.setMpc_LongEntry;

        public void SetLongEntry(bool on)
        {
            Properties.Settings.Default.setMpc_LongEntry = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("Coming onto the line: longer planning " + (on ? "on" : "off"));
        }

        /// <summary>How long one MPC step takes on this computer (ms), and whether the quicker search is used.</summary>
        public double MpcSolveMs => mpcSolveMs;
        public bool MpcQuick => mpc.Quick;

        /// <summary>
        /// Steering values changing (fully automatic, or by hand): the side-hill compensation's part of the offset moves
        /// with it at once; a new sensor zero, scale or roll zero is learnt again quickly for ten seconds.
        /// </summary>
        private void MpcValuesChanging(SteerBaseline before, SteerBaseline after, bool saveAtOnce = true)
        {
            if (Math.Abs(after.SideHill - before.SideHill) > 1e-9 && ahrs.imuRoll != 88888)
                mpcBiasDeg = CHybridBias.Clamp(mpcBiasDeg + ahrs.imuRoll * -(after.SideHill - before.SideHill));
            // what the geometry was measured with: a zero, scale or linearity that was wrong reads one side's angles too big and
            // the other's too small, and measured further with the new one it would be taken for an Ackermann error
            bool scale = after.Cpd != before.Cpd || after.Ackermann != before.Ackermann;
            if (scale || after.WasOffset != before.WasOffset) steerGeometryCal.Reset();
            // a new scale: the reading straight ahead is scaled too (as before the zero's own step, which counts in the new one)
            if (scale)
                mpcBiasDeg = CHybridBias.AfterScaleChange(mpcBiasDeg, before.Cpd, after.Cpd, before.Ackermann, after.Ackermann, WasOffsetScale);
            // a new sensor zero moves the reading at the same wheel position: the own offset moves back by as much, so the
            // wheels' real straight ahead stays (and is kept at once: the zero is saved with the profile now too)
            if (scale || after.WasOffset != before.WasOffset)
            {
                mpcBiasDeg = CHybridBias.AfterZeroChange(mpcBiasDeg, before.WasOffset, after.WasOffset, after.Cpd, after.Ackermann, WasOffsetScale);
                if (!timerSim.Enabled)
                {
                    mpcBiasLearned = true;   // a hand change is kept by the once-a-minute save and on close
                    if (saveAtOnce)
                    {
                        try { SaveHybridBias(); }
                        catch (Exception ex) { Log.EventWriter("Hybrid steer offset not saved: " + ex.Message); }
                    }
                }
            }
            bool sensor = after.WasOffset != before.WasOffset || after.Cpd != before.Cpd
                || (after.HasExtras && Math.Abs(after.RollZero - before.RollZero) > 1e-9)
                || (after.HasExtras2 && (Math.Abs(after.LinMiddle - before.LinMiddle) > 1e-9 || Math.Abs(after.LinBig - before.LinBig) > 1e-9));
            if (sensor || scale) sideHillTune.Reset();   // angles read two ways would look like a slope's pull
            if (sensor) MpcLearnQuickly();
        }

        /// <summary>
        /// The sensor zero was moved by hand in the steer settings (not through WriteSteerValues, which shifts the offset
        /// itself): the hybrid offset moves back by the same angle. Not in the simulator (it is not that tractor).
        /// </summary>
        public void HandWasZeroChanged(int oldCounts, int newCounts, int cpd, int ackermann)
        {
            if (timerSim.Enabled || oldCounts == newCounts) return;
            SteerBaseline before = CurrentSteerValues();
            SteerBaseline after = CurrentSteerValues();
            before.WasOffset = oldCounts;
            after.WasOffset = newCounts;
            before.Cpd = after.Cpd = cpd;
            before.Ackermann = after.Ackermann = ackermann;
            smartWAS.Reset();   // seen with the old zero: it would ask for the same step again
            MpcValuesChanging(before, after, false);
        }

        /// <summary>The same for the sensor's scale (counts per degree, Ackermann) moved by hand.</summary>
        public void HandWasScaleChanged(int oldCpd, int newCpd, int oldAckermann, int newAckermann)
        {
            if (timerSim.Enabled || (oldCpd == newCpd && oldAckermann == newAckermann)) return;
            SteerBaseline before = CurrentSteerValues();
            SteerBaseline after = CurrentSteerValues();
            before.Cpd = oldCpd;
            before.Ackermann = oldAckermann;
            after.Cpd = newCpd;
            after.Ackermann = newAckermann;
            MpcValuesChanging(before, after, false);
        }

        /// <summary>
        /// The zero button: the wheels stand straight now. Where the sensor was turned or fitted anew, everything learnt
        /// from its old place goes: the offset, the turning share, its zero from day to day, and the zero to go back to.
        /// </summary>
        public void WasZeroButton(int oldCounts, int newCounts, int cpd, int ackermann)
        {
            if (timerSim.Enabled) return;
            mpcBiasDeg = CHybridBias.AfterZeroButton(mpcBiasDeg, oldCounts, newCounts, cpd, ackermann, WasOffsetScale, out bool sensorMoved);
            mpcBiasLearned = true;   // kept by the once-a-minute save and on close
            MpcLearnQuickly();
            steerGeometryCal.Reset();   // measured with the old zero
            smartWAS.Reset();
            TellShortSensorSide(newCounts, cpd, ackermann);
            if (!sensorMoved) return;

            turnShare.Forget();
            ResetAllTuners();
            var vs = Properties.VehicleSettings.Default;
            vs.setAS_ZeroHistory = "";
            vs.setAS_WasLinMiddle = vs.setAS_WasLinBig = 1;   // measured on the old place of its arm
            wasWarnedOffset = null;
            SteerBaseline start = SteerAutoBaseline;
            if (start != null)
            {
                start.WasOffset = newCounts;   // "starting values" must not bring the old place's zero back
                if (start.HasExtras2) start.LinMiddle = start.LinBig = 1;
                SaveSteerBaseline(start);
            }
            Log.EventWriter("Steer angle sensor zero " + oldCounts + " -> " + newCounts + ": the sensor stands elsewhere, what was learnt from its old place is dropped");
        }

        /// <summary>The offset of the vehicle profile loaded now is read again (a fresh profile starts at zero).</summary>
        public void ReloadHybridBias()
        {
            mpcBiasLearned = false;
            mpcBiasDeg = CHybridBias.Loaded(timerSim.Enabled, Properties.VehicleSettings.Default.setAS_HybridBiasDeg);
            gearProfile = null;   // the steering gear's figures too
            // and all else learnt on the vehicle: with the same name nobody would notice that the profile is a new one, and
            // the old vehicle's middle of the line and turning share would be saved into it
            lineCentreProfile = turnShareProfile = healthProfile = null;
            steerAutoProfile = "";   // the tuners start again as for any other vehicle
        }

        /// <summary>
        /// A vehicle profile switch is coming: the offset learnt since its last save goes into the profile it belongs to
        /// (still the loaded one now). MaySave keeps it from landing in any other profile.
        /// </summary>
        public void SaveHybridBiasForSwitch()
        {
            try { SaveHybridBias(); }
            catch (Exception ex) { Log.EventWriter("Hybrid steer offset not saved: " + ex.Message); }
        }

        /// <summary>The offset learnt again quickly for ten seconds (something it rests on changed).</summary>
        public void MpcLearnQuickly() => mpcFastLearnUntil = secondsSinceStart + 10;

        /// <summary>
        /// The angle MPC steers with on the path ahead (degrees, without the side-hill compensation the guidance adds);
        /// NaN when it does not steer now (then pure pursuit's angle stays).
        /// </summary>
        public double MpcSteerDeg()
        {
            if (!(MpcActive || HybridActive) || isReverse || pathAhead.Count < 2 || avgSpeed < 1)
            {
                mpcLastS = -1e9;
                mpcTurnGate.Reset();
                return double.NaN;
            }
            try
            {
                double t = secondsSinceStart;
                double v = avgSpeed / 3.6;
                double wheelbase = ModelWheelbaseM;
                // the part of the angle that is the side-hill compensation: added again by the guidance
                double sideHill = ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0;
                // the real wheel angle: the sensor's reading with its linearity
                var vs = Properties.VehicleSettings.Default;
                double reading = mc.actualSteerAngleDegrees;
                double wheels = reading * CWasLinearity.Factor(reading, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig) - sideHill;

                LearnMpcBias(t, v, wheelbase, wheels);
                double bias = MpcUsesKalman ? estimator.SteerOffsetDeg + sideHill : mpcBiasDeg;

                // the angles sent in the last dead time reach the wheels before anything asked now
                double dead = SteerDeadTimeS;
                int pendingSteps = (int)Math.Round(dead / mpc.StepS);
                var pending = new double[pendingSteps];
                for (int k = 0; k < pendingSteps; k++)
                    pending[k] = WheelsToModel(AskedAt(t - dead + k * mpc.StepS, mpcLastDeg + sideHill) * ModelWheelShare - sideHill, bias);

                // the driver's choice: steering style (sharp ... calm) and how far ahead it plans
                var ts = Properties.ToolSettings.Default;
                mpc.WeightMove = 3e-5 * Math.Pow(2, (Math.Max(1, Math.Min(10, ts.setMpc_Calm)) - 5) * 0.6);
                mpc.HorizonS = Math.Max(2, Math.Min(5, ts.setMpc_HorizonS));
                mpc.WeightHeading = CSteerMpc.PlainWeightHeading;
                if (LongEntryOn && pathAhead.Count >= 2)
                {
                    double pe = pathAhead[1].easting - pathAhead[0].easting, pn = pathAhead[1].northing - pathAhead[0].northing;
                    double len = Math.Sqrt(pe * pe + pn * pn);
                    if (len > 0.01)
                    {
                        double off = ((pivotAxlePos.easting - pathAhead[0].easting) * pn - (pivotAxlePos.northing - pathAhead[0].northing) * pe) / len;
                        double headingOff = CPathAhead.Wrap(fixHeading - CPathAhead.StartHeading(pathAhead));
                        mpc.HorizonS = CSteerMpc.EntryHorizonS(mpc.HorizonS, dead, PlanRateDegS(double.NaN), off, headingOff);
                        mpc.WeightHeading = CSteerMpc.EntryWeightHeading(off, headingOff);
                    }
                }

                bool fresh = t - mpcLastS > 1;
                // (the hybrid's LQR keeps mpcLastS fresh every fix: MPC's own last solve tells whether its last answer is stale)
                if (fresh || t - mpcSolvedS > 1) mpc.ForgetWarmStart();
                var st = new CSteerMpc.State
                {
                    East = pivotAxlePos.easting,
                    North = pivotAxlePos.northing,
                    HeadingRad = fixHeading,
                    SpeedMs = v,
                    WheelbaseM = wheelbase,
                    WheelDeg = WheelsToModel(wheels, bias),   // (what they are worth in turning)
                    MaxDeg = vehicle.maxSteerAngle,
                    // (what the steering's limit is worth in turning: planned with more, a tight bend is begun too late)
                    MaxRightDeg = WheelsToModel(vehicle.maxSteerAngle, bias),
                    MaxLeftDeg = -WheelsToModel(-vehicle.maxSteerAngle, bias),
                    RateDegS = RateToModel(PlanRateDegS(double.NaN)),
                    RateRightDegS = RateToModel(PlanRateDegS(GearKnown ? gearMemory.RightDegS : steerDynamics.MaxRateRightDegS)),
                    RateLeftDegS = RateToModel(PlanRateDegS(GearKnown ? gearMemory.LeftDegS : steerDynamics.MaxRateLeftDegS)),
                    AnswerPerS = LongEntryOn && GearKnown ? CSteerMpc.PlanAnswer(gearMemory.AnswerPerS) : 0,
                    // the state estimator's offset (its steer offset plus the side-hill part the guidance adds) and
                    // slip once it is ready; its own simpler learning until then
                    BiasDeg = bias,
                    SlipMs = MpcUsesKalman ? estimator.SlipMs : 0,
                    LastDeg = WheelsToModel(fresh ? wheels : mpcLastDeg * ModelWheelShare, bias),
                    Pending = pending
                };
                var watch = System.Diagnostics.Stopwatch.StartNew();
                // (the angle for the wheels; asked so much more that they take it)
                double u = ModelToWheels(mpc.Solve(st, pathAhead), bias) / ModelWheelShare;
                // a slow tablet: the coarser search above 20 ms, back to the fine one below 6 ms
                mpcSolveMs += (watch.Elapsed.TotalMilliseconds - mpcSolveMs) * 0.1;
                if (!mpc.Quick && mpcSolveMs > 20) { mpc.Quick = true; Log.EventWriter("MPC: " + mpcSolveMs.ToString("0") + " ms a step, the quicker search from now"); }
                else if (mpc.Quick && mpcSolveMs < 6) mpc.Quick = false;
                mpcLastDeg = u;
                mpcLastS = t;
                mpcSolvedS = t;
                return u;
            }
            catch (Exception ex)
            {
                // never leave the tractor without an angle: pure pursuit's stays
                Log.EventWriter("MPC steering error, pure pursuit used: " + ex.Message);
                return double.NaN;
            }
        }

        // the angle that was asked for at time t (the one before it; the fallback when nothing is kept)
        private double AskedAt(double t, double fallback) => steerAskedHistory.At(t, fallback);

        // every fix: the angle asked for, for the dead time MPC looks back over (not steering: where the wheels are)
        private void NoteSteerAsked(double deg, bool steering)
        {
            var vs = Properties.VehicleSettings.Default;
            double reading = mc.actualSteerAngleDegrees;
            double wheels = reading * CWasLinearity.Factor(reading, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig) / ModelWheelShare;
            steerAskedHistory.Note(secondsSinceStart, deg, steering, wheels);
            if (!steering && !double.IsNaN(wheels)) mpcLastDeg = wheels - (ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0);
        }

        // driving straight on: the angle the wheels needed for the heading change that really came is the offset
        // (a slope, a sensor zero a little off); learnt slowly, only while the steering is quiet
        // (its own clock: the solve may fail after this, and the hybrid calls it from LQR and MPC on the same fix)
        private double mpcBiasLastS = -1e9;
        private double mpcBiasSavedS = -1e9;
        private bool mpcBiasLearned;

        /// <summary>
        /// Keeps the learnt own offset with the vehicle profile: at most once a minute (from the auto-tune tick, never
        /// inside the steering solve), and on close. The time is taken before the save, so a failing save is not tried
        /// on every fix; a failure is logged, never thrown.
        /// </summary>
        private void SaveHybridBiasMaybe(double t)
        {
            CHybridBias.SaveEvery(ref mpcBiasSavedS, t, 60, SaveHybridBias, Log.EventWriter);
        }

        private void SaveHybridBias()
        {
            var vs = Properties.VehicleSettings.Default;
            // never overwrite the kept value with an unlearnt 0, nor another vehicle's offset into this profile
            if (!CHybridBias.MaySave(timerSim.Enabled, mpcBiasLearned, steerAutoProfile, RegistrySettings.vehicleProfileName,
                vs.setAS_HybridBiasDeg, mpcBiasDeg)) return;
            vs.setAS_HybridBiasDeg = Math.Round(mpcBiasDeg, 3);
            if (!isEasyDriveMode) vs.Save();
        }

        // the wheel angle over the last second: the wide learning branch wants the wheels steady
        private readonly CWheelSteady mpcWheelSteady = new CWheelSteady();

        private readonly CBiasPace mpcBiasPace = new CBiasPace();
        private readonly CTurnGate mpcTurnGate = new CTurnGate();

        private void LearnMpcBias(double t, double v, double wheelbase, double wheels)
        {
            double dt = t - mpcBiasLastS;
            if (double.IsNaN(rawFixHeading) || double.IsNaN(wheels)) { mpcTurnGate.Reset(); return; }
            bool straight = mpcTurnGate.Straight(t, rawFixHeading, out double turn);
            bool steady = mpcWheelSteady.IsSteady(t, wheels);
            mpcWheelSteady.Add(t, wheels);
            // straight ahead as the own offset corrects it, or - on level ground with the wheels steady - within the
            // range it may grow into: a zero far off still gets learnt, a side-hill crab or a transient does not
            bool wide = false;
            if (straight && v > 1
                && CHybridBias.CanLearn(wheels, mpcBiasDeg, ahrs.imuRoll, steady, out wide)
                && steerModuleConnectedCounter <= 30)
            {
                if (FixDataGood)   // learn only from good data
                {
                    double needed = Math.Atan(turn * wheelbase / v) * 180 / Math.PI;
                    double offset = needed - wheels;
                    double tau = mpcBiasPace.Tau(offset - mpcBiasDeg, dt, t < mpcFastLearnUntil, wide);   // never quick on the wide branch
                    mpcBiasDeg = CHybridBias.Clamp(CHybridBias.Learn(mpcBiasDeg, offset, dt, tau));
                    mpcBiasLearned = true;   // kept by SaveHybridBiasMaybe from the auto-tune tick
                }
            }
            mpcBiasLastS = t;
        }

        // ---- on the angle sent ----

        private readonly CSteerSmoother steerSmoother = new CSteerSmoother();
        private readonly CPlayComp playComp = new CPlayComp();
        private double steerSentLastDeg = double.NaN;

        // calm steering: small wobbles smoothed, never faster than the wheels turn
        private double SteerSmooth(double deg, bool steering)
        {
            if (!steering)
            {
                steerSmoother.Reset();
                return deg;
            }
            // never faster than the wheels turn (measured; 25 degrees a second until it is), whatever steers;
            // switched off it is the old steering: the angle goes as it is
            return steerSmoother.Apply(secondsSinceStart, deg, SteerSmoothOn ? SteerTurnRateDegS : double.NaN, SteerSmoothOn);
        }

        // ---- the handover between the steerings ----

        private readonly CSteerHandover steerHandover = new CSteerHandover();

        /// <summary>Set by the guidance when MPC, LQR or the hybrid gave this fix's angle (pure pursuit's otherwise).</summary>
        public bool steerByModelThisFix;

        /// <summary>
        /// The angle asked, handed over without a jump when another steering takes over (pure pursuit after a U-turn
        /// to the model, and back); the model then goes on from the angle really asked.
        /// </summary>
        private double SteerHandover(double deg, bool byModel, bool steering)
        {
            if (!steering)
            {
                steerHandover.Reset();
                return deg;
            }
            double asked = steerHandover.Apply(secondsSinceStart, deg, byModel ? SteerSource.Model : SteerSource.PurePursuit);
            if (!double.IsNaN(asked))
                mpcLastDeg = asked - (ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0);
            return asked;
        }

        // play compensation: half the measured play ahead in the direction the angle moves
        private double SteerPlay(double deg, bool steering)
        {
            if (!PlayCompOn || !steering) { playComp.Reset(); return deg; }
            return playComp.Apply(deg, steerDynamics.BacklashDeg);
        }

        /// <summary>The angle really sent on the last fix (play compensation in it), for measuring the steering gear.</summary>
        public double SteerSentLastDeg() => double.IsNaN(steerSentLastDeg) ? SteerAimDeg() : steerSentLastDeg;
    }
}
