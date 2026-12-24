using AgLibrary.Logging;
using System;

namespace AgOpenGPS
{
    // The Kalman state estimator runs beside the position and heading and changes neither: it finds the steer angle
    // sensor's offset, the IMU's offset and noise and (dual antenna) the slide, for the status page and the reports.
    public partial class FormGPS
    {
        public readonly CStateEstimator estimator = new CStateEstimator();
        public readonly CImuSummary imuSummary = new CImuSummary();   // PGN 0xB2 from the modified module firmwares
        private double estimatorLoggedS = -1e9, estimatorWheelbase = double.NaN;
        private (int, byte, byte, double, double)? estimatorSensor;   // the steer angle sensor's zero, scale and linearity the offset was learnt with

        // every fix, before the guidance
        private void FeedStateEstimator()
        {
            try { StepEstimator(); }
            catch (Exception ex)
            {
                estimator.Reset();
                Log.EventWriter("State estimator error, it starts again: " + ex.Message);
            }
        }

        /// <summary>A direction reset: the estimator takes the new heading (and the IMU's) and keeps what it learnt.</summary>
        public void RealignEstimatorHeading(double headingRad)
        {
            // the same IMU rule as StepEstimator: a dual antenna used as the IMU is no IMU of its own
            double imu = ahrs.imuHeading != 99999 && !ahrs.isDualAsIMU ? glm.toRadians(ahrs.imuHeading) : double.NaN;
            estimator.RealignHeading(headingRad, imu);
        }

        /// <summary>A field opened: position and heading start again in the new frame, what was learnt about the vehicle stays.</summary>
        public void ReseedStateEstimator() => estimator.ReseedPosition();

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
