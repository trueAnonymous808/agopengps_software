using AgLibrary.Logging;
using AgOpenGPS.Core.Models;

namespace AgOpenGPS
{
    // The antenna ahead of the rear axle swings out in a turn: what comes off the GPS course to get the tractor's heading.
    public partial class FormGPS
    {
        /// <summary>The antenna's swing from the IMU, the learnt sensor zero counted in (off: the raw wheel angle, as before).</summary>
        public bool HeadingLeadFromImuOn => Properties.Settings.Default.setHeading_LeadFromImu;

        public void SetHeadingLeadFromImu(bool on)
        {
            Properties.Settings.Default.setHeading_LeadFromImu = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("Heading in turns from the IMU " + (on ? "on" : "off"));
        }

        /// <summary>The IMU's heading now, to keep with the fix (NaN: none).</summary>
        private double FixImuDeg => ahrs.imuHeading != 99999 ? ahrs.imuHeading : double.NaN;

        /// <summary>
        /// What comes off the GPS course (rad). From the IMU's turn over the same stretch; without it the wheel angle, for a
        /// model based method with its learnt offset (always the simple one: the estimator's is learnt from this heading).
        /// The simulator moves the rear axle itself, without an antenna ahead of it: as it always was.
        /// </summary>
        private double HeadingLeadRad(double comp, bool reverse)
        {
            double pivot = vehicle.VehicleConfig.AntennaPivot;
            double reading = mc.actualSteerAngleDegrees;
            if (!HeadingLeadFromImuOn || timerSim.Enabled) return CHeadingLead.CorrectionRad(pivot, reading, comp);

            vecFix2Fix then = stepFixPts[currentStepFix];
            if (then.isSet == 1 && vehicle.VehicleConfig.Type != VehicleType.Articulated)
            {
                double fromImu = CHeadingLead.FromImuRad(pivot, vehicle.VehicleConfig.Wheelbase,
                    System.Math.Sqrt(fixToFixHeadingDistance), then.imuDeg, FixImuDeg, reverse);
                if (!double.IsNaN(fromImu)) return fromImu;
            }

            var vs = Properties.VehicleSettings.Default;
            double sideHill = ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0;
            double turning = CHeadingLead.TurningDeg(reading, CWasLinearity.Factor(reading, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig),
                sideHill, mpcBiasDeg, ModelSteers && steerModuleConnectedCounter <= 30);
            return CHeadingLead.CorrectionRad(pivot, turning, comp);
        }
    }
}
