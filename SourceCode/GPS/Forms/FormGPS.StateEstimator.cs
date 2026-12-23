using AgLibrary.Logging;
using System;

namespace AgOpenGPS
{
    // The Kalman state estimator in shadow mode: it runs beside the usual position and heading and changes neither -
    // it learns the steer angle sensor's offset, the IMU's offset and (dual antenna) the sideways slip, shown in the
    // smart features. MPC may take its offset and slip in place of its own simpler learning (a switch).
    public partial class FormGPS
    {
        public readonly CStateEstimator estimator = new CStateEstimator();
        public readonly CImuSummary imuSummary = new CImuSummary();   // PGN 0xB2 from the modified module firmwares
        private double estimatorLoggedS = -1e9, estimatorWheelbase = double.NaN;
        private (int, byte, byte, double, double)? estimatorSensor;   // the steer angle sensor's zero, scale and linearity the offset was learnt with

        /// <summary>MPC takes the estimator's steer offset and slip once it is ready.</summary>
        public bool KalmanForMpc => Properties.Settings.Default.setKalman_Mpc;

        public void SetKalmanForMpc(bool on)
        {
            Properties.Settings.Default.setKalman_Mpc = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("State estimator for MPC " + (on ? "on" : "off"));
        }

        /// <summary>Whether MPC uses the estimator now (switched on and learnt enough).</summary>
        public bool MpcUsesKalman => KalmanForMpc && estimator.Ready;

        /// <summary>The guidance steers from the estimator's position and heading (the switch; used once ready).</summary>
        public bool KalmanPositionOn => Properties.Settings.Default.setKalman_Position;

        public void SetKalmanPosition(bool on)
        {
            Properties.Settings.Default.setKalman_Position = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("Steering from the state estimator's position " + (on ? "on" : "off"));
        }

        /// <summary>
        /// The heading before the estimator may replace it. What measures the steering against the heading (the geometry
        /// calibration, the IMU fusion tuner, the models' offset learning) takes this one: the estimator's heading is
        /// made partly from the steer angle itself, and measuring the steer angle with it would go round in a circle.
        /// </summary>
        private double rawFixHeading;

        // the pivot before the estimator may replace it (for the same reason)
        private double fixPivotE, fixPivotN;

        /// <summary>The guidance takes the estimator's position on this fix.</summary>
        public bool KalmanPositionInUse { get; private set; }

        private double kalmanFarLoggedS = -1e9;
        private readonly CKalmanBlend kalmanBlend = new CKalmanBlend();

        // every fix, before the guidance: the estimator steps on the raw position; switched on and ready, the pivot, steer
        // axle and heading become a blend of the raw and the estimator's (the weight moves slowly, drops to 0 when they
        // disagree and comes back after a calm spell - never a jump)
        private void ApplyStateEstimator()
        {
            KalmanPositionInUse = false;
            rawFixHeading = fixHeading;
            fixPivotE = pivotAxlePos.easting;
            fixPivotN = pivotAxlePos.northing;
            try
            {
                StepEstimator();
                bool ready = KalmanPositionOn && estimator.Ready;
                // started but not Ready (the steer offset forgotten, a long stop): the weight ramps down, no snap
                bool valid = KalmanPositionOn && estimator.Started;
                double e = estimator[CStateEstimator.E], n = estimator[CStateEstimator.N], h = estimator[CStateEstimator.H];
                if (valid && (double.IsNaN(e + n + h) || double.IsInfinity(e + n + h)))
                {
                    kalmanBlend.Reset();
                    return;
                }
                double de = valid ? e - pivotAxlePos.easting : 0, dn = valid ? n - pivotAxlePos.northing : 0;
                double dhRad = valid ? CStateEstimator.Wrap(h - fixHeading) : 0;
                double dist = Math.Sqrt(de * de + dn * dn);
                double w = kalmanBlend.Update(secondsSinceStart, dist, glm.toDegrees(dhRad), ready, valid);
                if (ready && w <= 0 && (dist > CKalmanBlend.DropM || Math.Abs(dhRad) > glm.toRadians(CKalmanBlend.DropDeg)) &&
                    secondsSinceStart - kalmanFarLoggedS > 60)
                {
                    kalmanFarLoggedS = secondsSinceStart;
                    Log.EventWriter("State estimator too far from the raw position (" + (dist * 100).ToString("0") +
                        " cm, " + glm.toDegrees(Math.Abs(dhRad)).ToString("0.0") + " deg), weight " + w.ToString("0.00") + ": the raw position is used");
                }
                if (w <= 0) return;

                double pe = pivotAxlePos.easting + w * de, pn_ = pivotAxlePos.northing + w * dn;
                double hb = fixHeading + w * dhRad;
                hb = CStateEstimator.Wrap(hb);
                if (hb < 0) hb += glm.twoPI;
                fixHeading = hb;
                pivotAxlePos.easting = pe;
                pivotAxlePos.northing = pn_;
                pivotAxlePos.heading = hb;
                double L = vehicle.VehicleConfig.Wheelbase;
                steerAxlePos.easting = pe + Math.Sin(hb) * L;
                steerAxlePos.northing = pn_ + Math.Cos(hb) * L;
                steerAxlePos.heading = hb;
                KalmanPositionInUse = true;
            }
            catch (Exception ex)
            {
                // the raw position stays; the estimator starts again
                estimator.Reset();
                kalmanBlend.Reset();
                Log.EventWriter("State estimator error, the raw position is used: " + ex.Message);
            }
        }

        /// <summary>A direction reset: the estimator takes the new heading (and the IMU's) and keeps what it learnt.</summary>
        public void RealignEstimatorHeading(double headingRad)
        {
            // the same IMU rule as StepEstimator: a dual antenna used as the IMU is no IMU of its own
            double imu = ahrs.imuHeading != 99999 && !ahrs.isDualAsIMU ? glm.toRadians(ahrs.imuHeading) : double.NaN;
            estimator.RealignHeading(headingRad, imu);
            kalmanBlend.Reset();
        }

        /// <summary>
        /// The blend starts again from the raw position (the estimator is kept: it keeps what it learnt). For a direction
        /// reset by hand, where the heading in use is still the old one and the new one comes with the next moves.
        /// </summary>
        public void ResetKalmanBlend() => kalmanBlend.Reset();

        /// <summary>A field opened: position and heading start again in the new frame, what was learnt about the vehicle stays; the blend starts from the raw position.</summary>
        public void ReseedStateEstimator()
        {
            estimator.ReseedPosition();
            kalmanBlend.Reset();
        }

        // the GNSS position's trust by its fix quality (m); NaN: no position to take
        private double FixSigmaM()
        {
            if (timerSim.Enabled) return 0.01;
            if (rtkBridge.Active) return 0.1;   // carried on by dead reckoning: not a measurement as good as RTK
            switch (pn.fixQuality)
            {
                case 4: return pn.age <= CGpsGuard.OldCorrectionS ? 0.02 : 0.1;
                case 5: return 0.25;
                case 2: return 0.6;
                case 1: return 1.5;
                default: return double.NaN;
            }
        }

        // every fix (from the auto-tune's feed: an error there never stops the position)
        private void StepEstimator()
        {
            // nothing learnt in the simulator: the estimator's offsets would be the simulated tractor's
            if (!isFirstHeadingSet || timerSim.Enabled) return;
            double wheelbase = ModelWheelbaseM;
            if (wheelbase != estimatorWheelbase)
            {
                // another vehicle: what was learnt belongs to the other one
                estimatorWheelbase = wheelbase;
                estimator.Reset();
            }

            var vs = Properties.VehicleSettings.Default;
            // the sensor set otherwise (fully automatic, by hand, the wizard): the offset learnt is the old sensor's
            // (the values compared as they are: no text built every fix)
            var sensor = (vs.setAS_wasOffset, vs.setAS_countsPerDegree, vs.setAS_ackerman, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig);
            if (estimatorSensor.HasValue && !estimatorSensor.Value.Equals(sensor)) estimator.ForgetSteerOffset();
            estimatorSensor = sensor;
            bool module = timerSim.Enabled || steerModuleConnectedCounter <= 30;
            double reading = mc.actualSteerAngleDegrees;
            double steerDeg = reading * CWasLinearity.Factor(reading, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig);
            // what the wheels are worth in turning, as far as it is learnt (else the turns spoil the offset). Only where the
            // straight ahead is learnt apart from the estimator: with that unknown the share itself is wrong
            if (TurnShareUsed && OwnOffsetLearns)
            {
                double hill = ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0;
                steerDeg = turnShare.ForEstimator(steerDeg, steerDeg - hill + mpcBiasDeg, avgSpeed);
            }
            bool dual = headingFromSource == "Dual";
            bool imu = ahrs.imuHeading != 99999 && !ahrs.isDualAsIMU;

            estimator.Step(new CStateEstimator.Inputs
            {
                T = secondsSinceStart,
                East = pivotAxlePos.easting,
                North = pivotAxlePos.northing,
                PositionSigmaM = FixSigmaM(),
                SpeedMs = avgSpeed / 3.6 * (isReverse ? -1 : 1),
                // (the single antenna's heading is its course; reversing it is turned round - not taken then)
                CourseRad = !dual && !isReverse && FixDataGood ? gpsHeading : double.NaN,
                ImuHeadingRad = imu ? glm.toRadians(ahrs.imuHeading) : double.NaN,
                DualHeadingRad = dual ? glm.toRadians(pn.headingTrueDual) : double.NaN,
                SteerRad = module ? glm.toRadians(steerDeg) : double.NaN,
                WheelbaseM = wheelbase,
                // the module's IMU summary: how fast it turned over the last interval (newer firmwares only)
                HasYawRate = imu && imuSummary.Fresh(secondsSinceStart),
                YawRateRadS = glm.toRadians(imuSummary.YawRateDegS)
            });

            // a line in the log now and then: what it found, for a look after a day in the field
            if (estimator.Started && secondsSinceStart - estimatorLoggedS > 600)
            {
                estimatorLoggedS = secondsSinceStart;
                Log.EventWriter("State estimator: steer offset " + estimator.SteerOffsetDeg.ToString("0.00") + " deg (+-" +
                    (estimator.Sigma(CStateEstimator.SteerOff) * 180 / Math.PI).ToString("0.00") + "), IMU offset " +
                    estimator.ImuOffsetDeg.ToString("0.0") + " deg, slip " + (estimator.SlipMs * 100).ToString("0.0") + " cm/s, off the GNSS " +
                    estimator.PositionInnovationCm.ToString("0.0") + " cm" + (estimator.Ready ? "" : " (learning)"));
            }
        }
    }
}
