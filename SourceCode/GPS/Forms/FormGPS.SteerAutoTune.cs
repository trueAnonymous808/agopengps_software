namespace AgOpenGPS
{
    // Steering auto-tune (motor, look-ahead, side-hill): the tuners learn in the background from every GPS fix while
    // autosteer works, so the window only shows what they have found so far. Each keeps a bounded window of data.
    public partial class FormGPS
    {
        public readonly CMotorTune motorTune = new CMotorTune();
        private readonly CMotorLearnGate motorLearnGate = new CMotorLearnGate();
        private bool motorMayLearnNow;
        public readonly CLookAheadTune lookAheadTune = new CLookAheadTune();
        private readonly CLineSettle lineSettle = new CLineSettle();
        private int lineMovesSeen;
        public readonly CSideHillTune sideHillTune = new CSideHillTune();
        public readonly CDeadZoneTune deadZoneTune = new CDeadZoneTune();
        public readonly CLookAheadSpeedTune lookAheadSpeedTune = new CLookAheadSpeedTune();
        public readonly CRollZeroTune rollZeroTune = new CRollZeroTune();
        private string rollZeroField;
        public readonly CAcquireTune acquireTune = new CAcquireTune();
        public readonly CIntegralTune integralTune = new CIntegralTune();
        public readonly CUTurnTune uTurnTune = new CUTurnTune();

        /// <summary>
        /// After the WAS zero, the roll zero, the side-hill compensation or the steering geometry changed: how the
        /// line was held so far belongs to the old values (a pull to one side the change has just removed), so the
        /// integral and look-ahead tuners start measuring again.
        /// </summary>
        public void ResetLineTuners()
        {
            fusionTune.Reset();
            integralTune.Reset();
            lookAheadTune.Reset();
            lookAheadSpeedTune.Reset();
        }

        private bool autoTuneFailed;

        // Smart WAS learns the sensor's zero only while the tractor really drives straight
        private readonly CStraightPath smartWasPath = new CStraightPath();
        private bool SmartWasMayLearn => !autoTuneFailed && smartWasPath.Straight && FixDataGood;

        // the angle last sent to the module (degrees); NaN until the first one
        private double steerAimDeg = double.NaN;

        /// <summary>The angle the module aims at now: the last one sent, or the guidance's before any was sent.</summary>
        public double SteerAimDeg() => double.IsNaN(steerAimDeg) ? SteerSentDeg(guidanceLineSteerAngle * 0.01) : steerAimDeg;

        // when the last U-turn ended (s since start): changes are made at a pass change only (CTunerGate)
        private double uTurnEndedS = double.NaN;
        private bool uTurnWasOn;

        // every fix, so no short U-turn is missed: the true -> false edge of the U-turn flag
        private void NoteUTurnEdge()
        {
            bool on = yt.isYouTurnTriggered;
            if (uTurnWasOn && !on)
            {
                uTurnEndedS = secondsSinceStart;
                changeTrial.PassStart(secondsSinceStart);   // a new pass for the change check
                letGoHeading = double.NaN;
            }
            uTurnWasOn = on;
            NoteTakeOver(on);
        }

        // autosteer let go outside a U-turn: the heading then (radians), NaN while steering or after a new pass began
        private double letGoHeading = double.NaN;
        private bool autoSteerWasOn;

        // A pass the driver took over says nothing about a change on trial (CChangeVerifier.TakenOver). Autosteer let
        // go and taken back on the same line (heading within 90 degrees): taken over. Taken back after turning round
        // (a headland turn by hand): a new pass.
        private void NoteTakeOver(bool inUTurn)
        {
            bool steerOn = isBtnAutoSteerOn;
            if (autoSteerWasOn && !steerOn && !inUTurn) letGoHeading = fixHeading;
            else if (!autoSteerWasOn && steerOn)
            {
                double turned = double.IsNaN(letGoHeading) ? double.NaN
                    : System.Math.Abs(System.Math.IEEERemainder(fixHeading - letGoHeading, 2 * System.Math.PI));
                // every real line counted once: a take-over marks this line, a hand turn starts the next one
                changeTrial.Reengaged(secondsSinceStart, turned);
                letGoHeading = double.NaN;
            }
            autoSteerWasOn = steerOn;
        }

        // the tuners run in the position path: an error in them must never stop the position
        private void FeedSteerAutoTune()
        {
            try
            {
                NoteUTurnEdge();
                NoteRecordingFix();
            }
            catch (System.Exception ex)
            {
                AgLibrary.Logging.Log.EventWriter("U-turn edge error: " + ex.Message);
            }
            if (autoTuneFailed)
            {
                SteerSafetyNow();   // the tuners are off after an error, the RTK-loss guard is not
                try
                {
                    NoteVehicleProfile();   // a vehicle switch still reloads the kept hybrid offset
                    SaveHybridBiasMaybe(secondsSinceStart);
                }
                catch (System.Exception ex)
                {
                    AgLibrary.Logging.Log.EventWriter("Vehicle profile check error: " + ex.Message);
                }
                return;
            }
            // the simulator teaches nothing: its tractor is not the real one (no tuner, no gear, no passes, no
            // learning on the field); only where the front is goes on being remembered, and the auto-tune says it waits
            if (timerSim.Enabled)
            {
                try
                {
                    NoteForward();
                    SteerAutoTick();
                }
                catch (System.Exception ex)
                {
                    AgLibrary.Logging.Log.EventWriter("Forward memory error: " + ex.Message);
                }
                return;
            }
            try
            {
                FeedSteerAutoTuneNow();
            }
            catch (System.Exception ex)
            {
                autoTuneFailed = true;
                AgLibrary.Logging.Log.EventWriter("Steering auto-tune switched off after an error: " + ex);
                SteerSafetyNow();
            }
        }

        private void FeedSteerAutoTuneNow()
        {
            // a steer module that answers (or the simulator): without one the wheel angle is frozen, not the steering's
            bool moduleAnswers = timerSim.Enabled || steerModuleConnectedCounter <= 30;
            bool steering = (isBtnAutoSteerOn || routeSteerActive) && !vehicle.isInFreeDriveMode && !isReverse && moduleAnswers;
            smartWasPath.Add(pivotAxlePos.easting, pivotAxlePos.northing, fixHeading,
                steering && !yt.isYouTurnTriggered && !ct.isContourBtnOn && avgSpeed > 2);
            // the module aims at the angle sent to it (the sensor's linearity, the dead-time lead and pit mode taken
            // in): that is what its reading follows. The one sent on the last fix: the tuners run before this fix's
            // angle is made, and the wheels answer what was sent already.
            double sentDeg = SteerAimDeg();
            // with a separate fast Kp, the plain Kp is tuned only on the slow side
            // (only where the slow Kp alone is sent: between the two speeds it is a blend of both)
            bool slowSide = Properties.VehicleSettings.Default.setAS_KpFast <= 0 || avgSpeed <= CSpeedGain.SlowKmh;
            // holding an AB line or curve: not on a contour, not in a U-turn, at working speed
            bool hasOffset = guidanceLineDistanceOff != 32000 && guidanceLineDistanceOff != 32020;
            bool rtkFix = timerSim.Enabled || (pn.fixQuality == CGpsGuard.RtkFix && pn.age <= CGpsGuard.OldCorrectionS);
            // learn only from good data, and from the raw (smoothed) position steering, not the Kalman blend
            rtkFix = CFixDataGate.TunersMayLearn(rtkFix, FixDataGood, KalmanPositionInUse);
            bool onLine = steering && isBtnAutoSteerOn && trk.idx > -1 && !ct.isContourBtnOn && !yt.isYouTurnTriggered
                && avgSpeed > 3 && hasOffset && rtkFix;
            // (without the learnt centre's shift: the tuners judge where the tractor really runs)
            double offLineM = hasOffset ? guidanceLineDistanceOff * 0.001 - centreShiftM : 0;
            // holding the line, not coming onto it (that is the acquire tuner's): what the line tuners and the change check judge
            if (trk.LineMoves != lineMovesSeen) { lineMovesSeen = trk.LineMoves; lineSettle.LineMoved(); }
            bool held = lineSettle.Update(pivotAxlePos.easting, pivotAxlePos.northing, offLineM, onLine);

            // the steering motor and the dead zone: only while the line is held, never while it is being lost (the wheels
            // slamming from stop to stop look like a motor fault). Held is on the line, so never in the U-turn either.
            // The wheels may stand off a held angle by as much as the dead zone, by design.
            motorTune.DeadZoneDeg = vehicle.deadZoneHeading * 0.01;
            bool motorMayLearn = motorLearnGate.MayLearn(secondsSinceStart, held, offLineM);
            motorMayLearnNow = motorMayLearn;   // the fast Kp's tuner (FeedSteerExtras) goes by it too
            if (motorLearnGate.LossBegan)
            {
                // the growing weave before it was what the tuners had been collecting
                motorTune.Reset();
                deadZoneTune.Reset();
                motorTuneFast.Reset();
            }
            motorTune.AddSample(secondsSinceStart, sentDeg, mc.actualSteerAngleDegrees, avgSpeed, motorMayLearn && slowSide);
            deadZoneTune.AddSample(secondsSinceStart, sentDeg, mc.actualSteerAngleDegrees, vehicle.isInDeadZone, avgSpeed, motorMayLearn);
            // the look-ahead only matters to pure pursuit
            lookAheadTune.AddSample(pivotAxlePos.easting, pivotAxlePos.northing, offLineM, held && PurePursuitSteers);
            lookAheadSpeedTune.AddSample(pivotAxlePos.easting, pivotAxlePos.northing, offLineM, held && PurePursuitSteers, avgSpeed);
            sideHillTune.AddSample(pivotAxlePos.easting, pivotAxlePos.northing, ahrs.imuRoll, mc.actualSteerAngleDegrees, offLineM, onLine);

            // straight on the line: the roll zero (passes both ways) and the integral (staying to one side)
            bool straightOnLine = onLine && System.Math.Abs(mc.actualSteerAngleDegrees) < 5;
            string rollField = FieldLearningFile ?? "";
            if (rollField.Length > 0 && rollField != rollZeroField)
            {
                if (rollZeroField != null) rollZeroTune.Reset();   // another field: its own ground
                rollZeroField = rollField;
            }
            rollZeroTune.ZeroIs(ahrs.rollZero);
            rollZeroTune.AddSample(pivotAxlePos.easting, pivotAxlePos.northing, fixHeading, ahrs.imuRoll, straightOnLine && System.Math.Abs(offLineM) < 0.1);
            integralTune.AddSample(pivotAxlePos.easting, pivotAxlePos.northing, offLineM, straightOnLine && held && PurePursuitSteers);
            acquireTune.AddSample(pivotAxlePos.easting, pivotAxlePos.northing, offLineM, onLine && PurePursuitSteers);
            // a turn with bad data in it or in the watch after it is not counted (the good-data rule)
            uTurnTune.AddSample(pivotAxlePos.easting, pivotAxlePos.northing, offLineM, yt.isYouTurnTriggered, onLine, FixDataGood);

            // GPS guard, IMU fusion, fast Kp
            FeedSteerExtras(steering, straightOnLine);

            FeedTractorHealth(steering);

            // the steering gear, and the distance off the line for checking automatic changes
            FeedSteerMore(steering, sentDeg, offLineM, onLine, held);

            // fully automatic: apply what is ready (it checks itself only every few seconds)
            SteerAutoTick();
        }
    }
}
