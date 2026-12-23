using AgLibrary.Logging;
using System;

namespace AgOpenGPS
{
    // What the wheels' angle is worth in turning on this ground (CTurnShare): learnt whoever steers, used by the model
    // based steerings (MPC, LQR, the hybrid), which reckon with a tractor that turns as its wheels stand.
    public partial class FormGPS
    {
        public readonly CTurnShare turnShare = new CTurnShare();
        private string turnShareProfile;
        private double turnShareSavedS = -1e9;
        private int turnShareCpd, turnShareAckermann;   // the sensor's scale it was learnt with (0: not known yet)
        private double turnShareMiddle, turnShareBig;   // ... and its linearity

        public bool TurnShareOn => Properties.Settings.Default.setTurnShare_On;

        public void SetTurnShare(bool on)
        {
            Properties.Settings.Default.setTurnShare_On = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("Making up for lost turning " + (on ? "on" : "off"));
        }

        // (the simulator's tractor turns as its wheels stand)
        private bool TurnShareUsed => TurnShareOn && !timerSim.Enabled && turnShareProfile == RegistrySettings.vehicleProfileName;

        // the model based steerings learn the straight ahead by themselves (mpcBiasDeg); pure pursuit and Stanley do not
        private bool OwnOffsetLearns => MpcActive || LqrActive || HybridActive;

        /// <summary>
        /// What the tyres lose is made up for already, side by side, angle by angle, speed by speed: the sensor's scale and
        /// linearity must not be moved for it as well (on worked ground they were measured at half to three quarters).
        /// </summary>
        public bool LostTurningMadeUpFor => TurnShareUsed && OwnOffsetLearns;

        // an angle of the wheels (straight ahead at -bias) as the turning it makes, on the same scale; and back
        private double WheelsToModel(double wheelsDeg, double biasDeg)
            => TurnShareUsed ? turnShare.Turning(wheelsDeg + biasDeg, avgSpeed) - biasDeg : wheelsDeg;

        // the wheels' speed (deg/s) as the speed the turning changes with
        private double RateToModel(double rateDegS) => TurnShareUsed ? rateDegS * turnShare.RateShare(avgSpeed) : rateDegS;

        private double ModelToWheels(double modelDeg, double biasDeg)
        {
            if (!TurnShareUsed) return modelDeg;
            double wheels = turnShare.WheelsFor(modelDeg + biasDeg, avgSpeed) - biasDeg;
            return Math.Max(-vehicle.maxSteerAngle, Math.Min(vehicle.maxSteerAngle, wheels));
        }

        // every fix (not in the simulator)
        private void FeedTurnShare()
        {
            var vs = Properties.VehicleSettings.Default;
            if (turnShareProfile != RegistrySettings.vehicleProfileName)
            {
                turnShareProfile = RegistrySettings.vehicleProfileName;
                turnShare.Load(vs.setAS_TurnShare);
                turnShareCpd = 0;
                turnShareMiddle = 0;
            }
            // (as the module has them now: an open steer settings window sends them at once and keeps them only on closing)
            bool bars = SteerSettingsOpen();
            int cpd = bars ? p_252.pgn[p_252.countsPerDegree] : vs.setAS_countsPerDegree, ackermann = bars ? p_252.pgn[p_252.ackerman] : vs.setAS_ackerman;
            if (cpd != turnShareCpd || ackermann != turnShareAckermann)
            {
                if (turnShareCpd > 0 && cpd > 0 && turnShareAckermann > 0 && ackermann > 0)
                {
                    double finer = turnShareCpd / (double)cpd;
                    turnShare.ScaleChanged(finer * ackermann / turnShareAckermann, finer);
                }
                turnShareCpd = cpd;
                turnShareAckermann = ackermann;
            }
            double middle = vs.setAS_WasLinMiddle, big = vs.setAS_WasLinBig;
            if (middle != turnShareMiddle || big != turnShareBig)
            {
                if (turnShareMiddle > 0 && turnShareBig > 0) turnShare.LinearityChanged(turnShareMiddle, turnShareBig, middle, big);
                turnShareMiddle = middle;
                turnShareBig = big;
            }
            double reading = mc.actualSteerAngleDegrees;
            double sideHill = ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0;
            // (not the estimator's offset where that one is worked out with this share: they would go round in a circle)
            double bias = MpcUsesKalman && !OwnOffsetLearns ? estimator.SteerOffsetDeg + sideHill : mpcBiasDeg;
            double wheels = reading * CWasLinearity.Factor(reading, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig) - sideHill + bias;
            bool usable = !isReverse && avgSpeed > 3 && steerModuleConnectedCounter <= 30 && ahrs.imuHeading != 99999
                && FixDataGood && pn.fixQuality == CGpsGuard.RtkFix;
            turnShare.Learn(secondsSinceStart, wheels, ahrs.imuHeading, avgSpeed / 3.6, ModelWheelbaseM, usable);

            if (secondsSinceStart - turnShareSavedS < 120) return;
            turnShareSavedS = secondsSinceStart;
            string now = turnShare.Save();
            if (now == vs.setAS_TurnShare) return;
            vs.setAS_TurnShare = now;
            if (isEasyDriveMode) return;
            try { vs.Save(); }
            catch (Exception ex) { Log.EventWriter("The turning share not saved: " + ex.Message); }
        }
    }
}
