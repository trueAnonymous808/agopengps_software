using AgLibrary.Logging;
using System;
using System.Collections.Generic;
using System.IO;

namespace AgOpenGPS
{
    // The drive recorder, learning on the field and the trailed implement kept on the line. Learning and the
    // implement move the position the guidance sees sideways (every steering method then drives the tractor so much
    // the other way, and none fights it with its own integral); the recorder takes the raw data before that.
    public partial class FormGPS
    {
        // ---- the drive recorder ----

        public readonly CDriveRecorder recorder = new CDriveRecorder();

        public bool RecorderOn => Properties.Settings.Default.setRecorder_On;

        public void SetRecorder(bool on)
        {
            Properties.Settings.Default.setRecorder_On = on;
            Properties.Settings.Default.Save();
            if (!on) recorder.Stop();
            Log.EventWriter("Drive recorder " + (on ? "on" : "off"));
        }

        private double recorderRetryS = -1e9;

        /// <summary>The last write error (empty: none since recording started again).</summary>
        public string RecorderError { get; private set; } = "";

        public static string RecordingsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AgOpenGPS", "Recordings");

        /// <summary>
        /// The simulator's runs, apart from the tractor's (nothing learns from them, the support file leaves them out):
        /// to look at a simulated job afterwards - the route followed, the turns, when the sections switched.
        /// </summary>
        public static string SimRecordingsFolder => Path.Combine(RecordingsFolder, "Simulator");

        // every fix, before the guidance: the raw sensors and the angles asked (while moving); the simulator's runs
        // always while a field is open (into their own folder), the tractor's when the recorder is switched on
        private void RecordFix()
        {
            bool sim = timerSim.Enabled;
            // a simulated job's file ends with the job (the next job, its own file)
            if (sim && !isJobStarted && recorder.Recording && recorder.Folder == SimRecordingsFolder) recorder.Stop();
            if (!(sim ? isJobStarted : RecorderOn) || avgSpeed < 0.5 || secondsSinceStart < recorderRetryS)
                return;
            try
            {
                string folder = sim ? SimRecordingsFolder : RecordingsFolder;
                if (recorder.Recording && recorder.Folder != folder) recorder.Stop();   // the simulator switched on or off
                if (!recorder.Recording)
                {
                    recorder.Start(folder, sim ? "sim_" : "");
                    RecorderError = "";
                }
                bool dual = headingFromSource == "Dual";
                DriveRecord rec = new DriveRecord
                {
                    T = secondsSinceStart,
                    East = pivotAxlePos.easting,
                    North = pivotAxlePos.northing,
                    FixQuality = timerSim.Enabled ? 4 : pn.fixQuality,
                    AgeS = pn.age,
                    SpeedKmh = avgSpeed,
                    Reverse = isReverse,
                    GpsHeadingDeg = glm.toDegrees(gpsHeading),
                    ImuHeadingDeg = ahrs.imuHeading != 99999 ? ahrs.imuHeading : double.NaN,
                    ImuRollDeg = ahrs.imuRoll != 88888 ? ahrs.imuRoll : double.NaN,
                    DualHeadingDeg = dual ? pn.headingTrueDual : double.NaN,
                    WheelDeg = mc.actualSteerAngleDegrees,
                    AimDeg = SteerAimDeg(),
                    SentDeg = SteerSentLastDeg(),
                    // (the guidance measured the moved position of the last fix: without that shift, the real distance)
                    OffLineCm = guidanceLineDistanceOff != 32000 && guidanceLineDistanceOff != 32020 ? guidanceLineDistanceOff * 0.1 - guidanceShiftM * 100 : double.NaN,
                    Steering = isBtnAutoSteerOn,
                    Method = PassMethodName,
                    WheelbaseM = ModelWheelbaseM,
                    ImuYawRateDegS = imuSummary.Fresh(secondsSinceStart) ? imuSummary.YawRateDegS : double.NaN,
                    SmoothCm = FixSmoothOffsetM * 100,
                    SmoothEastCm = FixSmoothOffsetEastM * 100,
                    SmoothNorthCm = FixSmoothOffsetNorthM * 100,
                    Good = FixDataGood ? 1 : 0,
                    Held = HeadingHeld ? 1 : 0
                };
                RecordTool(rec);
                recorder.Write(rec);
            }
            catch (Exception ex)
            {
                // a full disc or a locked file: this file ends, steering goes on; a new file is tried a minute later
                // (the switch stays as the user set it)
                recorder.Stop();
                recorderRetryS = secondsSinceStart + 60;
                RecorderError = ex.Message;
                Log.EventWriter("Drive recorder stopped: " + ex.Message);
            }
        }

        // ---- learning on the field, the implement kept on the line ----

        public readonly CFieldLearning fieldLearning = new CFieldLearning();
        private string learningField = "";
        private double learningSavedS = -1e9, guidanceShiftM, learntShiftM, rawPivotE, rawPivotN, rawHeading, shiftE, shiftN;

        // the trailed implement on the line: the shift now (eased in), its curve and slope parts, for the window
        private double implementShiftM, implementShiftT = double.NaN;
        public double ImplementCurveShiftM { get; private set; }
        public double ImplementSlopeShiftM { get; private set; }

        /// <summary>The trailed implement's slide downhill as measured (cm per degree of roll), per implement.</summary>
        public double SlopeSlideCmPerDeg => Math.Max(0, Math.Min(30, Properties.ToolSettings.Default.setTool_SlopeSlideCmPerDeg));

        public void SetSlopeSlide(double cmPerDeg)
        {
            Properties.ToolSettings.Default.setTool_SlopeSlideCmPerDeg = Math.Round(Math.Max(0, Math.Min(30, cmPerDeg)), 1);
            if (!isEasyDriveMode) Properties.ToolSettings.Default.Save();
            Log.EventWriter("Trailed implement's slide on slopes: " + SlopeSlideCmPerDeg.ToString("0.0") + " cm per degree");
        }

        /// <summary>How far the tractor runs beside the line now for the implement to be on it (m, + left).</summary>
        public double ImplementShiftM => implementShiftM;

        /// <summary>
        /// The distance off the line to show (mm, as guidanceLineDistanceOff): the guidance measured a position moved
        /// sideways (learning on the field, the implement) - without that shift it is the tractor's real distance;
        /// while the implement is kept on the line, the implement's: the tractor's plus where the implement runs
        /// beside it (what the tractor should be beside the line for the implement to be on it, now).
        /// </summary>
        public double DisplayDistanceOffMm()
        {
            if (guidanceLineDistanceOff == 32000 || guidanceLineDistanceOff == 32020) return guidanceLineDistanceOff;
            double implementBeside = ImplementCurveShiftM + ImplementSlopeShiftM;   // 0 unless kept on the line now
            return guidanceLineDistanceOff - (guidanceShiftM - implementBeside) * 1000;
        }

        public bool FieldLearningOn => Properties.Settings.Default.setFieldLearn_On;
        public bool ImplementKeeperOn => Properties.Settings.Default.setImplementKeep_On;

        public void SetFieldLearning(bool on)
        {
            Properties.Settings.Default.setFieldLearn_On = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("Learning on the field " + (on ? "on" : "off"));
        }

        public void SetImplementKeeper(bool on)
        {
            Properties.Settings.Default.setImplementKeep_On = on;
            Properties.Settings.Default.Save();
            // switched off: the shift eases out as it eased in (UpdateImplementShift), the line never jumps sideways
            Log.EventWriter("Trailed implement kept on the line " + (on ? "on" : "off"));
        }

        /// <summary>How far the position the guidance sees is moved now (m, + right): what was learnt plus the implement's.</summary>
        public double GuidanceShiftM => guidanceShiftM;

        public void ForgetFieldLearning()
        {
            fieldLearning.Clear();
            SaveFieldLearning();
            Log.EventWriter("Learning on the field forgotten for this field");
        }

        private string FieldLearningFile => isJobStarted && !string.IsNullOrEmpty(currentFieldDirectory) && !isEasyDriveMode
            ? Path.Combine(RegistrySettings.fieldsDirectory, currentFieldDirectory, "SteerLearning.csv") : null;

        private void SaveFieldLearning()
        {
            // the field the learning belongs to (it may have been closed since the last fix)
            string f = learningField.Length > 0 ? learningField : FieldLearningFile;
            if (f == null || !fieldLearning.Dirty) return;
            try { fieldLearning.Save(f); }
            catch (Exception ex) { Log.EventWriter("Learning on the field not saved: " + ex.Message); }
        }

        // the field's learning comes and goes with the field
        private void FollowLearningField()
        {
            string field = FieldLearningFile ?? "";
            if (field == learningField) return;
            if (learningField.Length > 0 && fieldLearning.Dirty)
            {
                try { fieldLearning.Save(learningField); } catch (Exception) { }
            }
            learningField = field;
            implementShiftM = 0;
            try { fieldLearning.Load(field); }
            catch (Exception ex) { fieldLearning.Clear(); Log.EventWriter("Learning on the field not read: " + ex.Message); }
        }

        // holding a line now (forwards, autosteer, no U-turn or contour)
        private bool HoldingLine => isBtnAutoSteerOn && trk.idx > -1 && !ct.isContourBtnOn && !yt.isYouTurnTriggered && !isReverse && avgSpeed > 1;

        private bool LineSameWay => trk.idx > -1 && trk.gArr[trk.idx].mode == TrackMode.AB ? ABLine.isHeadingSameWay : curve.isHeadingSameWay;

        // every fix, before the guidance: the guidance sees the tractor moved sideways by what was learnt and the implement's shift
        private void ApplyGuidanceShift()
        {
            rawPivotE = pivotAxlePos.easting;
            rawPivotN = pivotAxlePos.northing;
            rawHeading = fixHeading;
            guidanceShiftM = 0;
            learntShiftM = 0;
            centreShiftM = 0;
            try
            {
                FollowLearningField();
                if (secondsSinceStart - learningSavedS > 120) { learningSavedS = secondsSinceStart; SaveFieldLearning(); }
                UpdateImplementShift();
                // (a shift still easing out after the implement switch went off is applied too)
                bool implementShifting = tool.isToolTrailing && (ImplementKeeperOn || implementShiftM != 0);
                double centre = LineCentreShift(HoldingLine);
                if (!HoldingLine) fieldLearning.EaseAnew();
                if (!HoldingLine || (!FieldLearningOn && !fieldLearning.Easing && !implementShifting && centre == 0)) return;

                double learnt = 0;
                if (FieldLearningOn)
                {
                    // the place a little ahead: the shift is in place when the tractor gets there
                    double ahead = Math.Max(1, avgSpeed / 3.6 * (SteerDeadTimeS + 0.5));
                    learnt = fieldLearning.ShiftAt(rawPivotE + Math.Sin(rawHeading) * ahead, rawPivotN + Math.Cos(rawHeading) * ahead, rawHeading);
                }
                learnt = fieldLearning.Eased(secondsSinceStart, learnt);   // (switched off: eased out)
                double shift = CFieldLearning.Together(learnt, implementShifting ? implementShiftM : 0, 2.5, out learntShiftM) + centre;
                if (Math.Abs(shift) < 1e-4) return;

                // moved right: the guidance steers it back left, so the tractor really runs that much left
                double rightE = Math.Cos(fixHeading), rightN = -Math.Sin(fixHeading);
                shiftE = rightE * shift;
                shiftN = rightN * shift;
                pivotAxlePos.easting += shiftE;
                pivotAxlePos.northing += shiftN;
                steerAxlePos.easting += shiftE;
                steerAxlePos.northing += shiftN;
                guidanceShiftM = shift;
                centreShiftM = centre;
            }
            catch (Exception ex)
            {
                Log.EventWriter("Guidance shift error: " + ex.Message);
            }
        }

        // after the guidance: the position back where it really is (the drawing, the boundary, the U-turn use it).
        // guidanceShiftM stays: the next fix's recording and LearnFromFix need what the guidance saw.
        private void RestoreGuidanceShift()
        {
            if (guidanceShiftM == 0) return;
            pivotAxlePos.easting -= shiftE;
            pivotAxlePos.northing -= shiftN;
            steerAxlePos.easting -= shiftE;
            steerAxlePos.northing -= shiftN;
        }

        // every fix, after the guidance: what learning on the field takes from it
        private void LearnFromFix(double offLineM, bool rtkOnLine)
        {
            if (!HoldingLine) return;
            LearnLineCentre(offLineM, rtkOnLine);
            if (FieldLearningOn && rtkOnLine) fieldLearning.Learn(rawPivotE, rawPivotN, rawHeading, OffWhereItShouldBe(offLineM));
        }

        // the guidance measured the moved position: how far the tractor is off where it should run is without the learnt shift
        // (the learnt centre's part is out of offLineM already; the implement's stays: the tractor should be there)
        private double OffWhereItShouldBe(double offLineM) => offLineM - learntShiftM;

        // ---- the trailed implement on the line (no GPS on it) ----

        // every fix: how far the tractor runs beside the line for the implement to be on it - in curves wider by what
        // the implement cuts inside (worked out from the hitch lengths), on slopes uphill by the slide measured. Eased in
        // (no jerk at the start of a curve), back to nothing off the line.
        private void UpdateImplementShift()
        {
            double t = secondsSinceStart;
            double dt = double.IsNaN(implementShiftT) ? 0.1 : Math.Max(0, Math.Min(0.5, t - implementShiftT));
            implementShiftT = t;
            double target = 0;
            ImplementCurveShiftM = ImplementSlopeShiftM = 0;
            if (ImplementKeeperOn && tool.isToolTrailing && HoldingLine)
            {
                double h = Math.Abs(tool.GetHitchLengthFromVehiclePivot());
                double tank = tool.isToolTBT ? Math.Abs(tool.tankTrailingHitchLength) : 0;
                double toolL = Math.Abs(tool.trailingHitchLength), d = Math.Abs(tool.trailingToolToPivotLength);
                double k2 = CTrailedImplement.RadiusTerm(h, tank, toolL, d);
                // the line's curvature where the implement is: from it (the trailing behind) to a little ahead
                double curvature = LineCurvatureNear(h + tank + toolL + d, 2 + avgSpeed / 3.6 * 0.5);
                ImplementCurveShiftM = double.IsNaN(curvature) ? 0 : CTrailedImplement.CurveShiftM(curvature, k2);
                ImplementSlopeShiftM = ahrs.imuRoll != 88888 ? CTrailedImplement.SlopeShiftM(ahrs.imuRoll, SlopeSlideCmPerDeg) : 0;
                target = ImplementCurveShiftM + ImplementSlopeShiftM;
            }
            double step = CTrailedImplement.ShiftRateMs * dt;
            implementShiftM += Math.Max(-step, Math.Min(step, target - implementShiftM));
        }

        // the mean curvature of the line being driven (1/m, + turning right), from behindM behind the tractor to aheadM
        // ahead of it; 0 on an AB line, NaN when not known
        private double LineCurvatureNear(double behindM, double aheadM)
        {
            if (trk.idx < 0 || trk.gArr[trk.idx].mode == TrackMode.AB) return 0;
            var list = curve.curList;
            if (list == null || list.Count < 3) return double.NaN;
            int at = Math.Max(0, Math.Min(list.Count - 1, curve.currentLocationIndex));
            // the points around the tractor, in the driving order
            int from = Math.Max(0, at - 400), to = Math.Min(list.Count - 1, at + 400);
            var pts = new List<vec2>(to - from + 1);
            for (int i = from; i <= to; i++) pts.Add(new vec2(list[i].easting, list[i].northing));
            int idx = at - from;
            if (!curve.isHeadingSameWay)
            {
                pts.Reverse();
                idx = pts.Count - 1 - idx;
            }
            return CTrailedImplement.MeanCurvature(pts, idx, behindM, aheadM);
        }

        // the implement's part of a drive record: which sections are on and where the implement is
        private void RecordTool(DriveRecord rec)
        {
            var on = new System.Text.StringBuilder(tool.numOfSections);
            for (int j = 0; j < tool.numOfSections; j++) on.Append(section[j].isSectionOn ? '1' : '0');
            rec.Sections = on.ToString();
            rec.ToolEast = toolPos.easting;
            rec.ToolNorth = toolPos.northing;
        }
    }
}
