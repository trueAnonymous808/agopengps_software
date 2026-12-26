using AgLibrary.Logging;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // More for the steering's accuracy: what the steering gear itself does (dead time, speed, play), dead-time
    // compensation of the angle sent, checking every automatic change against the distance off the line (and undoing
    // a worse one), a simulated try-out of look-ahead changes, the track gap measured on the ground for the antenna's
    // side offset, and steering values kept for each implement.
    public partial class FormGPS
    {
        public readonly CSteerDynamics steerDynamics = new CSteerDynamics();
        private readonly CLeadComp leadComp = new CLeadComp();
        public readonly CChangeVerifier changeTrial = new CChangeVerifier();
        private SteerBaseline trialBefore;
        private string lastAllowedName;
        private readonly Dictionary<string, double> undoneUntil = new Dictionary<string, double>();
        private double dynamicsAnalyzedS = -1e9;

        /// <summary>The last verdicts on automatic changes, for the window.</summary>
        public string LastTrialResult { get; private set; }

        // every fix: the steering gear and the distance off the line
        private void FeedSteerMore(bool steering, double sentDeg, double offLineM, bool onLine, bool held)
        {
            bool module = steerModuleConnectedCounter <= 30;
            LoadGearOnChange();
            FeedTurnShare();
            steerDynamics.AddSample(secondsSinceStart, SteerSentLastDeg(), mc.actualSteerAngleDegrees, steering && module && avgSpeed > 1);
            if (secondsSinceStart - dynamicsAnalyzedS > 10)
            {
                dynamicsAnalyzedS = secondsSinceStart;
                if (steerDynamics.TakeNew())
                {
                    steerDynamics.Analyze();
                    KeepGear();
                }
            }
            changeTrial.Feed(secondsSinceStart, offLineM, avgSpeed, Math.Abs(mc.actualSteerAngleDegrees) >= 5, held);
            // (a line just moved by the driver: the way over to it is neither an error of the pass nor something to learn)
            bool judged = onLine && !lineSettle.Moved;
            FeedPasses(offLineM, judged);
            LearnFromFix(offLineM, judged);
            NoteForward();
        }

        // ---- the steering gear's figures kept with the vehicle ----

        public readonly CGearMemory gearMemory = new CGearMemory();
        private readonly CMotorMemory motorMemory = new CMotorMemory();
        private string gearProfile;

        /// <summary>The simulator has its own steering, not this vehicle's.</summary>
        private bool GearKnown => !timerSim.Enabled && gearProfile == RegistrySettings.vehicleProfileName;

        // another vehicle profile: its own figures
        private void LoadGearOnChange()
        {
            if (gearProfile == RegistrySettings.vehicleProfileName) return;
            gearProfile = RegistrySettings.vehicleProfileName;
            var vs = Properties.VehicleSettings.Default;
            gearMemory.Load(vs.setAS_GearDelayS, vs.setAS_GearRightDegS, vs.setAS_GearLeftDegS, vs.setAS_GearAnswerPerS);
            motorMemory.Load(vs.setAS_MotorDelayS, vs.setAS_MotorAnswerPerS);
        }

        private void KeepGear()
        {
            if (!GearKnown || steerAutoProfile != RegistrySettings.vehicleProfileName) return;
            gearMemory.Take(steerDynamics);
            motorMemory.Take(steerDynamics);
            var vs = Properties.VehicleSettings.Default;
            if (!CGearMemory.Moved(vs.setAS_GearDelayS, gearMemory.DelayS) && !CGearMemory.Moved(vs.setAS_GearRightDegS, gearMemory.RightDegS)
                && !CGearMemory.Moved(vs.setAS_GearLeftDegS, gearMemory.LeftDegS) && !CGearMemory.Moved(vs.setAS_GearAnswerPerS, gearMemory.AnswerPerS)
                && !motorMemory.Moved(vs.setAS_MotorDelayS, vs.setAS_MotorAnswerPerS)) return;
            double Kept(double v) => double.IsNaN(v) ? 0 : Math.Round(v, 2);
            vs.setAS_GearDelayS = Kept(gearMemory.DelayS);
            vs.setAS_GearRightDegS = Kept(gearMemory.RightDegS);
            vs.setAS_GearLeftDegS = Kept(gearMemory.LeftDegS);
            vs.setAS_GearAnswerPerS = Kept(Math.Max(0, gearMemory.AnswerPerS));
            vs.setAS_MotorDelayS = Kept(motorMemory.DelayS);
            vs.setAS_MotorAnswerPerS = Kept(motorMemory.AnswerPerS);
            if (isEasyDriveMode) return;
            try { vs.Save(); }
            catch (Exception ex) { Log.EventWriter("Steering gear figures not saved: " + ex.Message); }
        }

        // ---- dead-time compensation ----

        /// <summary>The steering's dead time to make up for (s); 0: off.</summary>
        public double SteerLeadS => Math.Max(0, Math.Min(0.6, Properties.VehicleSettings.Default.setAS_LeadS));

        /// <summary>The angle for the module, a little ahead while it changes (only steering forwards, autosteer on).</summary>
        private double SteerLead(double askedDeg, bool steeringNow)
        {
            return leadComp.Apply(secondsSinceStart, askedDeg, SteerLeadS, steeringNow);
        }

        public void SetSteerLead(double seconds)
        {
            Properties.VehicleSettings.Default.setAS_LeadS = Math.Round(Math.Max(0, Math.Min(0.6, seconds)), 2);
            if (!isEasyDriveMode) Properties.VehicleSettings.Default.Save();
            Log.EventWriter("Steering: dead-time compensation " + Properties.VehicleSettings.Default.setAS_LeadS.ToString("0.00") + " s");
        }

        // ---- checking automatic changes ----

        /// <summary>
        /// While a change is on trial nothing else changes. Its verdict: worse - the values before it come back and
        /// that tuner waits half an hour; better or the same - kept.
        /// </summary>
        private bool CheckChangeOnTrial()
        {
            // a sensor zero judged worse on the line: its undo waits for the pass change (CTunerGate), as the change did
            if (heldZeroUndo.Held)
            {
                if (!UndoMayApplyNow(heldZeroUndo.Name))
                {
                    SteerAutoStatus = TrA("Waiting for a pass change");
                    return true;
                }
                if (ApplyHeldZeroUndo(true)) return true;
            }
            if (!changeTrial.Active) return false;
            ChangeVerdict v = changeTrial.Evaluate(secondsSinceStart, out double beforeCm, out double afterCm);
            if (v == ChangeVerdict.Pending)
            {
                SteerAutoStatus = TrA("Checking the last change") + " (" + changeTrial.Name + ")...";
                return true;
            }
            // it was losing the line before (weaving decimetres wide): a longer look-ahead is the cure, and the figures of a
            // tractor swinging that wide change by chance from one pass to the next - not undone for them. The look-ahead
            // tuner's own figure counts too: the check's figures leave out the passes where the line was lost (they are
            // not holding it), so they can look calm when it was not. Kept only while not much worse: more than twice as
            // far off (and over LostLineCm) is undone as any other change
            // More take-overs since the change are not chance: undone whatever the figures say.
            bool takeOversRose = changeTrial.TakeOversRose;
            if (v == ChangeVerdict.Worse && !takeOversRose && trialSteadies && (beforeCm > CLostLineRaises.LostLineCm || trialLosingLine)
                && CLostLineRaises.KeepDespiteWorse(beforeCm, afterCm)) v = ChangeVerdict.Same;
            string name = changeTrial.Name;
            if (v == ChangeVerdict.Worse && trialBefore != null && !UndoMayApplyNow(name))
            {
                // the verdict is kept; the undo comes at the next pass change
                heldZeroUndo.Hold(name, SensorChange(name) ?? HeldValue.WasZero, trialBefore, CurrentSteerValues(), RegistrySettings.vehicleProfileName,
                    beforeCm, afterCm, takeOversRose);
                SteerAutoStatus = TrA("Waiting for a pass change");
                Log.EventWriter("Steering auto-tune (automatic): " + name + " steered worse, undone at the next pass change");
                return true;
            }
            return FinishTrial(v, name, beforeCm, afterCm, takeOversRose);
        }

        // a held undo of a sensor zero (CTunerGate.UndoMayApply)
        private readonly CHeldZeroUndo heldZeroUndo = new CHeldZeroUndo();

        // what of a sensor a change moved; null: nothing of a sensor
        private HeldValue? SensorChange(string name)
        {
            if (name == TrA("Smart WAS")) return HeldValue.WasZero;
            if (name == TrA("Roll zero")) return HeldValue.RollZero;
            if (name == TrA("Counts per degree") || name == TrA("Ackermann")) return HeldValue.WasScale;
            if (name == TrA("Sensor linearity")) return HeldValue.WasLinearity;
            if (name == TrA("Roll compensation")) return HeldValue.RollCompensation;
            return null;
        }

        private bool UndoMayApplyNow(string name)
            => CTunerGate.UndoMayApply(SensorChange(name) != null, isBtnAutoSteerOn, yt.isYouTurnTriggered, secondsSinceStart - uTurnEndedS);

        /// <summary>
        /// On close a held sensor-zero undo is carried out (autosteer is off there, so the gate is open): the zero kept
        /// with the profile is the one from before the change that steered worse. No popup while closing.
        /// </summary>
        private void ApplyHeldUndoOnClose()
        {
            EndMethodTurns(true);
            SettleHeldZeroUndo(true);
        }

        /// <summary>
        /// A held sensor-zero undo is not dropped with its trial (fully automatic off, new starting values, another
        /// implement, the A/B comparison, a profile switch, closing): it is carried out now when the pass-change gate is
        /// open or force is set (nothing is steered then), else it waits for the next pass change.
        /// </summary>
        private void SettleHeldZeroUndo(bool force)
        {
            if (!heldZeroUndo.Held) return;
            // the Steer Wizard writes its own zero bar back, and the simulator is not that tractor: wait (unless forced)
            if (!force && (SteerWizardOpen || timerSim.Enabled)) return;
            if (!force && !UndoMayApplyNow(heldZeroUndo.Name)) return;
            ApplyHeldZeroUndo(false);
        }

        // the held undo carried out: only the zero goes back, and only into the vehicle profile it was judged on
        private bool ApplyHeldZeroUndo(bool popup)
        {
            string name = heldZeroUndo.Name;
            double beforeCm = heldZeroUndo.BeforeCm, afterCm = heldZeroUndo.AfterCm;
            bool takeOvers = heldZeroUndo.TakeOvers;
            SteerBaseline undo = heldZeroUndo.Take(RegistrySettings.vehicleProfileName, CurrentSteerValues());
            if (undo == null)
            {
                Log.EventWriter("Steering auto-tune (automatic): the held undo of " + name + " no longer applies (other vehicle or zero moved since)");
                return false;
            }
            var vs = Properties.VehicleSettings.Default;
            if (timerSim.Enabled && (undo.Cpd != vs.setAS_countsPerDegree || undo.Ackermann != vs.setAS_ackerman))
                vs.setAS_HybridBiasDeg = Math.Round(CHybridBias.AfterScaleChange(vs.setAS_HybridBiasDeg, vs.setAS_countsPerDegree, undo.Cpd, vs.setAS_ackerman, undo.Ackermann, WasOffsetScale), 3);
            if (timerSim.Enabled && undo.WasOffset != vs.setAS_wasOffset)
            {
                // forced in the simulator: the write moves only the simulated offset, the real tractor's kept one moves
                // with its zero here (saved with the zero by WriteSteerValues)
                vs.setAS_HybridBiasDeg = Math.Round(CHybridBias.AfterZeroChange(vs.setAS_HybridBiasDeg, vs.setAS_wasOffset, undo.WasOffset, undo.Cpd, undo.Ackermann, WasOffsetScale), 3);
            }
            trialBefore = undo;
            return FinishTrial(ChangeVerdict.Worse, name, beforeCm, afterCm, takeOvers, popup);
        }

        // the verdict carried out: worse - the values before come back; else kept
        private bool FinishTrial(ChangeVerdict v, string name, double beforeCm, double afterCm, bool takeOversRose, bool popup = true)
        {
            string figures = double.IsNaN(beforeCm) ? "" : " (" + beforeCm.ToString("0.0") + " → " + afterCm.ToString("0.0") + " cm)";
            string text;
            if (v == ChangeVerdict.Worse && trialBefore != null)
            {
                WriteSteerValues(trialBefore);
                // another tuner's change undone: the look-ahead keeps the passes where the line was being lost
                bool lookAheadUndone = name == TrA("Look-ahead");
                ResetAllTuners(keepLostLine: !lookAheadUndone, keepLearnGate: true);
                changeTrial.Forget();
                undoneUntil[name] = secondsSinceStart + 1800;
                // the counts and the Ackermann change together, under one name: neither comes again on its own
                if (SensorChange(name) == HeldValue.WasScale)
                    undoneUntil[TrA("Counts per degree")] = undoneUntil[TrA("Ackermann")] = secondsSinceStart + 1800;
                // two tuners set the minimum PWM: what the one had to take back the other does not try either
                string motor = "Kp / " + TrA("Minimum PWM");
                if (name == TrA("Minimum PWM") || name == motor)
                    undoneUntil[TrA("Minimum PWM")] = undoneUntil[motor] = secondsSinceStart + 1800;
                text = (takeOversRose ? TrA("Undone, the driver took over more often") : TrA("Undone, it steered worse")) + ": " + name + figures;
                lostLineRaises.Undone(lookAheadUndone);   // another tuner's undo does not end the row
                // an undone change is shown as each applied one is (not blocking)
                if (popup) TimedMessageBox(4000, TrA("Steering auto-tune"), text);
            }
            else if (v == ChangeVerdict.Unclear) text = TrA("Kept, too little comparable driving to check") + ": " + name;
            else text = TrA("Checked, kept") + ": " + name + figures;
            trialBefore = null;
            LastTrialResult = text;
            steerAutoLastApplyS = secondsSinceStart;   // a fresh minute before the next one
            SteerAutoLog.Insert(0, DateTime.Now.ToString("HH:mm") + "  " + text);
            if (SteerAutoLog.Count > 30) SteerAutoLog.RemoveAt(SteerAutoLog.Count - 1);
            Log.EventWriter("Steering auto-tune (automatic): " + text);
            SteerAutoStatus = text;
            return true;
        }


        private bool RecentlyUndone(string name) => undoneUntil.TryGetValue(name, out double until) && until > secondsSinceStart;

        // ---- a simulated try-out of look-ahead changes ----

        /// <summary>
        /// Whether a look-ahead change is worth trying on the tractor: once the steering gear is measured, it is
        /// tried in the simulation first. Not measured yet: no opinion (the real check after it still comes).
        /// </summary>
        private bool SimulationAccepts(string name, SteerBaseline now, double hold, double mult, double acquire)
        {
            if (!steerDynamics.Ready) return true;
            var current = new CSteerSim.Look { Hold = now.Hold, Mult = now.SpeedFactor, Acquire = now.AcquireFactor };
            var candidate = new CSteerSim.Look { Hold = hold, Mult = mult, Acquire = acquire };
            double speed = avgSpeed > 3 ? avgSpeed : 8;
            // (the simulated wheels do not ease onto the angle: that time is in the delay, or a weak motor's weaving is missed)
            double delay = CSteerDynamics.PlannedDelayS(steerDynamics.DelayS, steerDynamics.AnswerPerS) - SteerLeadS * 0.8;
            bool ok = CSteerSim.NotWorse(current, candidate, vehicle.VehicleConfig.Wheelbase, speed, delay,
                steerDynamics.MaxRateDegS, steerDynamics.BacklashDeg, vehicle.maxSteerAngle, out double nowCm, out double candCm);
            if (!ok)
                steerAutoHeld[name] = name + ": " + TrA("worse in the simulation") + " (" + nowCm.ToString("0.0") + " → " + candCm.ToString("0.0") + " cm)";
            return ok;
        }

        // ---- the track gap: the antenna's side offset from a mark on the ground ----

        /// <summary>The track gap wizard: one at a time, beside the main window (the driver drives meanwhile).</summary>
        public void OpenTrackGapWizard()
        {
            foreach (Form f in Application.OpenForms)
                if (f is FormTrackGapWizard open)
                {
                    open.Activate();
                    return;
                }
            new FormTrackGapWizard(this).Show(this);
        }

        /// <summary>
        /// The gap measured between a mark left on the first pass and the same point of the tractor on the pass back
        /// along the same line: half of it is how far the tractor runs beside where the program thinks. The side is the
        /// mark's side, seen from the seat on the pass back. Returns the new antenna offset (m).
        /// </summary>
        public double ApplyTrackGap(double gapCm, bool markOnLeft)
        {
            double change = TrackGap.Correction(gapCm, markOnLeft);
            var vs = Properties.VehicleSettings.Default;
            double old = vs.setVehicle_antennaOffset;
            vs.setVehicle_antennaOffset = Math.Round(old + change, 3);
            vehicle.VehicleConfig.AntennaOffset = vs.setVehicle_antennaOffset;
            if (!isEasyDriveMode) vs.Save();
            string text = TrA("Antenna offset") + " " + (old * 100).ToString("0.0") + " → " + (vs.setVehicle_antennaOffset * 100).ToString("0.0") + " cm"
                + " (" + TrA("track gap") + " " + gapCm.ToString("0.0") + " cm)";
            SteerAutoLog.Insert(0, DateTime.Now.ToString("HH:mm") + "  " + text);
            Log.EventWriter("Steering: " + text);
            return vs.setVehicle_antennaOffset;
        }

        // ---- steering values for each implement ----

        private string steerToolProfile;

        public bool PerToolTuning => Properties.Settings.Default.setSteerAuto_PerTool;

        public int ToolTuneCount => ToolTunes.Count(ToolTunes.Read(Properties.VehicleSettings.Default.setSteerAuto_ToolTunes));

        public void SetPerToolTuning(bool on)
        {
            Properties.Settings.Default.setSteerAuto_PerTool = on;
            Properties.Settings.Default.Save();
            steerToolProfile = null;   // the implement now in use starts the list
            ownMarkDroppedFor = null;
        }

        // the vehicle profile whose "<own>" mark was already dropped while per-implement values are off
        private string ownMarkDroppedFor;

        /// <summary>
        /// Per-implement values off: the loaded vehicle's values are tuned for whatever is attached, so its mark of the
        /// implement they belong to no longer holds. It goes (once per profile), and the next load adopts the values as
        /// they are instead of restoring an older snapshot over them.
        /// </summary>
        private void DropOwnToolMark()
        {
            string profile = RegistrySettings.vehicleProfileName ?? "";
            if (ownMarkDroppedFor == profile) return;
            ownMarkDroppedFor = profile;
            var vs = Properties.VehicleSettings.Default;
            Dictionary<string, string> map = ToolTunes.Read(vs.setSteerAuto_ToolTunes);
            if (ToolTunes.OwnTool(map) == null) return;
            ToolTunes.SetOwnTool(map, null);
            vs.setSteerAuto_ToolTunes = ToolTunes.Write(map);
            if (!isEasyDriveMode) vs.Save();
        }

        /// <summary>The implement profile was renamed: it is the same implement, its steering values stay with it.</summary>
        public void ToolProfileRenamed(string from, string to)
        {
            var vs = Properties.VehicleSettings.Default;
            Dictionary<string, string> map = ToolTunes.Read(vs.setSteerAuto_ToolTunes);
            ToolTunes.Rename(map, from, to);
            if (steerToolProfile == from) steerToolProfile = to;
            string text = ToolTunes.Write(map);
            if (text == vs.setSteerAuto_ToolTunes) return;
            vs.setSteerAuto_ToolTunes = text;
            if (!isEasyDriveMode) vs.Save();
        }

        /// <summary>
        /// Another implement loaded: the steering values used with the one before are kept for it, and the ones kept for
        /// the new one (if any) come back. The tuners start again: they learnt the other implement.
        /// </summary>
        private void NoteToolProfile()
        {
            if (!PerToolTuning)
            {
                DropOwnToolMark();
                return;
            }
            string tool = RegistrySettings.toolProfileName ?? "";
            if (steerToolProfile == null)
            {
                steerToolProfile = tool;
                return;
            }
            if (tool == steerToolProfile) return;

            SettleHeldZeroUndo(true);   // a held zero undo first: the zero is the vehicle's, whatever the implement
            var vs = Properties.VehicleSettings.Default;
            Dictionary<string, string> map = ToolTunes.Read(vs.setSteerAuto_ToolTunes);
            if (steerToolProfile.Length > 0) map[steerToolProfile] = CurrentSteerValues().Save();
            string before = steerToolProfile;
            steerToolProfile = tool;
            string text;
            if (map.TryGetValue(tool, out string kept) && SteerBaseline.Load(kept) is SteerBaseline values)
            {
                // the sensors belong to the vehicle: a zero or calibration made since, with whatever implement, stays
                values.TakeTractorsOwn(CurrentSteerValues());
                WriteSteerValues(values);
                if (SteerAutoBaseline != null) SaveSteerBaseline(values);   // the limits go with the implement's values
                text = TrA("Implement") + ": " + tool + " - " + TrA("its steering values are back");
            }
            else text = TrA("Implement") + ": " + tool + " - " + TrA("no steering values kept for it yet");
            ToolTunes.SetOwnTool(map, tool);   // the profile's own values are this implement's now
            vs.setSteerAuto_ToolTunes = ToolTunes.Write(map);
            if (!isEasyDriveMode) vs.Save();
            ResetAllTuners();
            changeTrial.Forget();
            trialBefore = null;
            steerAutoLastApplyS = secondsSinceStart;
            SteerAutoLog.Insert(0, DateTime.Now.ToString("HH:mm") + "  " + text);
            if (SteerAutoLog.Count > 30) SteerAutoLog.RemoveAt(SteerAutoLog.Count - 1);
            Log.EventWriter("Steering: implement '" + before + "' -> '" + tool + "': " + text);
        }

        /// <summary>
        /// Easy Drive starts (nothing is saved in it, and the profiles come back from the disk after it): what is still
        /// under way is settled into the profiles first. A held undo carried out in Easy Drive would be lost with it.
        /// </summary>
        public void BeforeEasyDrive()
        {
            try
            {
                if (AbActive) StopAb(false);
                EndMethodTurns(true);
                SettleHeldZeroUndo(true);
                changeTrial.Forget();   // a verdict reached in Easy Drive could not be kept
                trialBefore = null;
                SaveHybridBiasForSwitch();
            }
            catch (Exception ex)
            {
                Log.EventWriter("Steering values not settled before Easy Drive: " + ex.Message);
            }
        }

        // the profiles are back from the disk: what the steering keeps live comes back with them, and the learnt offset
        // that belongs to the profile's sensor zero, not to the one tuned meanwhile
        private void SteerValuesAfterEasyDrive()
        {
            var vs = Properties.VehicleSettings.Default;
            var ts = Properties.ToolSettings.Default;
            isStanleyUsed = ts.setVehicle_isStanleyUsed;
            isMpcUsed = ts.setVehicle_isMpcUsed;
            isLqrUsed = ts.setVehicle_isLqrUsed;
            isHybridUsed = ts.setVehicle_isHybridUsed;
            hybridBlend.Reset();
            btnFlag.Text = SteerModeLetter;
            ahrs.rollZero = vs.setIMU_rollZero;
            ahrs.fusionWeight = vs.setIMU_fusionWeight2;
            gyd.sideHillCompFactor = vs.setAS_sideHillComp;
            heldZeroUndo.Drop();
            EndMethodTurns(false);
            ReloadHybridBias();
            lastSentKp = -2;   // the Kp for the speed goes out again
        }

        /// <summary>
        /// Called before another vehicle or implement profile is loaded, while the old one is still in the settings: a
        /// held sensor-zero undo goes into the profile it was judged on, and the steering values used with the implement
        /// are kept for it under this vehicle. After the switch they would be saved under the wrong vehicle or implement.
        /// </summary>
        public void BeforeProfileSwitch()
        {
            try
            {
                if (AbActive) StopAb(false);   // the method from before the comparison goes back into the profile being left
                EndMethodTurns(true);   // the old value belongs to the profile being left
                SettleHeldZeroUndo(true);
                if (!PerToolTuning)
                {
                    DropOwnToolMark();   // also when no GPS ran the tick since the load
                    return;
                }
                if (steerToolProfile == null) return;
                if (steerToolProfile.Length > 0)
                {
                    var vs = Properties.VehicleSettings.Default;
                    Dictionary<string, string> map = ToolTunes.Read(vs.setSteerAuto_ToolTunes);
                    map[steerToolProfile] = CurrentSteerValues().Save();
                    ToolTunes.SetOwnTool(map, steerToolProfile);   // the profile's own values, saved with it, are this implement's
                    vs.setSteerAuto_ToolTunes = ToolTunes.Write(map);
                    if (!isEasyDriveMode) vs.Save();
                }
                // kept: after the switch the new implement's values are loaded, nothing is saved under the old one again
                steerToolProfile = "";
            }
            catch (Exception ex)
            {
                Log.EventWriter("Steering values not kept before the profile switch: " + ex.Message);
            }
        }
    }
}
