namespace AgOpenGPS
{
    // Steering geometry calibration: while its window is open, every GPS fix goes to the calibrator.
    public partial class FormGPS
    {
        public readonly CSteerGeometryCal steerGeometryCal = new CSteerGeometryCal();
        public bool isSteerGeometryCalOn;

        private bool geometryCalFailed;

        private void FeedSteerGeometryCal()
        {
            if (geometryCalFailed || timerSim.Enabled) return;   // nothing learnt in the simulator
            try
            {
                FeedSteerGeometryCalNow();
            }
            catch (System.Exception ex)
            {
                // the calibration runs in the position path: an error must never stop the position
                geometryCalFailed = true;
                AgLibrary.Logging.Log.EventWriter("Steering geometry calibration switched off after an error: " + ex);
            }
        }

        private void FeedSteerGeometryCalNow()
        {
            // while its window is open, or all the time for fully automatic tuning
            if (!isSteerGeometryCalOn && !SteerAutoOn) return;
            // good data only (FixDataGood: an RTK fix with fresh corrections, settled after a quality change, the smoother's
            // offset worked off) for a heading change per metre that means something - not a bridged position (dead
            // reckoning from the steer angle itself); the simulator is exact. The raw pivot: the estimator's is made partly
            // from the steer angle.
            bool goodFix = (FixDataGood && !rtkBridge.Active) || timerSim.Enabled;
            // from the straight ahead as the steering has learnt it: a zero a little off reads one side's angles too big and the
            // other's too small, which would pass for an Ackermann error
            // (the learnt offset is without the side-hill compensation's part, as everywhere it is used)
            double sideHill = ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0;
            double straightAhead = OwnOffsetLearns && mpcBiasLearned ? mpcBiasDeg - sideHill : 0;
            steerGeometryCal.AddFix(secondsSinceStart, fixPivotE, fixPivotN, rawFixHeading,
                mc.actualSteerAngleDegrees + straightAhead, avgSpeed, isReverse, goodFix, vehicle.VehicleConfig.Wheelbase);
        }
    }
}
