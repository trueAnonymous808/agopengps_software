using AgLibrary.Localization;
using AgLibrary.Logging;

namespace AgOpenGPS
{
    // The IMU started again on its own, or silent (CImuWatch): the heading goes on from where it was, by the GPS alone
    // while the IMU sends nothing new.
    public partial class FormGPS
    {
        private readonly CImuWatch imuWatch = new CImuWatch();
        private bool imuLostTold;

        // every fix, before the RTK bridge and the heading: both go by the IMU
        private void WatchImu()
        {
            // (a dual antenna has its own heading, also where it stands in for the IMU)
            if (timerSim.Enabled || headingFromSource == "Dual" || ahrs.isDualAsIMU)
            {
                imuWatch.Reset();
                imuLostTold = false;
                return;
            }

            double age = imuSummary.Seen ? secondsSinceStart - imuSummary.ReceivedT : double.NaN;
            CImuWatch.State state = imuWatch.Step(secondsSinceStart, FixImuDeg, ModuleUptimeNowMs(), age,
                pn.fix.easting, pn.fix.northing, avgSpeed, vehicle.VehicleConfig.Wheelbase);

            if (state == CImuWatch.State.Lost)
            {
                // as if the module said "no IMU": the last heading and roll are not the tractor's any more
                ahrs.imuHeading = 99999;
                ahrs.imuRoll = 88888;
                if (imuLostTold) return;
                imuLostTold = true;
                Log.EventWriter("The IMU sends nothing new: heading from the GPS alone");
                TimedMessageBox(6000, UiTranslator.TrText("The IMU has gone silent"),
                    UiTranslator.TrText("The heading comes from the GPS alone now. Check the IMU and its cable."));
                return;
            }

            if (state != CImuWatch.State.Restarted) return;
            rtkBridge.SensorRestarted(ahrs.imuHeading);
            exam = tdcpExam = null;   // (they learnt the old zero)
            // (before the first heading the first move lines the IMU up)
            if (!isFirstHeadingSet) return;
            imuLostTold = false;
            imuGPS_Offset = fixHeading - glm.toRadians(ahrs.imuHeading);
            if (imuGPS_Offset < 0) imuGPS_Offset += glm.twoPI;
            else if (imuGPS_Offset >= glm.twoPI) imuGPS_Offset -= glm.twoPI;
            imuCorrected = fixHeading;
            for (int i = 0; i < totalFixSteps; i++) stepFixPts[i].imuDeg = double.NaN;   // counted from the old zero
            RealignEstimatorHeading(fixHeading);
            Log.EventWriter("The IMU counts from a new zero: lined up with the heading known, " + glm.toDegrees(fixHeading).ToString("0") + " deg");
        }
    }
}
