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

        // (the simulator's tractor turns as its wheels stand)
        private bool TurnShareUsed => !timerSim.Enabled && turnShareProfile == RegistrySettings.vehicleProfileName;

        // the model based steerings learn the straight ahead by themselves (mpcBiasDeg); pure pursuit and Stanley do not
        private bool OwnOffsetLearns => MpcActive || LqrActive || HybridActive;

        /// <summary>
        /// What the tyres lose is made up for already, side by side, angle by angle, speed by speed: the sensor's scale and
        /// linearity must not be moved for it as well (on worked ground they were measured at half to three quarters).
        /// </summary>
        public bool LostTurningMadeUpFor => TurnShareUsed && OwnOffsetLearns;

        // an angle of the wheels (straight ahead at -bias) as the turning it makes, on the same scale; and back
        private double WheelsToModel(double wheelsDeg, double biasDeg)
            => TurnShareUsed ? turnShare.Turning(wheelsDeg + biasDeg, avgSpeed) - biasDeg - bendExtraDeg : wheelsDeg;

        // in a bend: what the tractor turns less there than reckoned with, on top of the bend's own angle (CBendTrim)
        private readonly CBendTrim bendTrim = new CBendTrim();
        private double bendExtraDeg, bendTrimS = -1e9;

        // once per fix, before the model based steering works out its angle. wheels: as they stand, the side-hill part out
        private void StepBend(double t, double v, double wheelbase, double wheels)
        {
            if (t == bendTrimS) return;   // (the hybrid asks LQR and MPC on the same fix)
            double dt = t - bendTrimS;
            bendTrimS = t;
            curveMemory.Step(t, v, pathAhead);
            if (!TurnShareUsed) { bendExtraDeg = 0; return; }
            bool usable = !isReverse && avgSpeed > 3 && steerModuleConnectedCounter <= 30 && ahrs.imuHeading != 99999 && FixDataGood;
            bendTrim.Learn(t, turnShare.Turning(wheels + mpcBiasDeg, avgSpeed), ahrs.imuHeading, v, wheelbase, usable);
            double want = glm.toDegrees(Math.Atan(wheelbase * curveMemory.At(pathAhead, v * (SteerDeadTimeS + WheelLagS))));
            double now = bendTrim.ExtraDeg(want);
            bendExtraDeg = dt > 1 ? now : bendExtraDeg + (now - bendExtraDeg) * Math.Min(1, dt / 0.3);
        }

        // the wheels' speed (deg/s) as the speed the turning changes with
        private double RateToModel(double rateDegS) => TurnShareUsed ? rateDegS * turnShare.RateShare(avgSpeed) : rateDegS;

        private double ModelToWheels(double modelDeg, double biasDeg)
        {
            if (!TurnShareUsed) return modelDeg;
            double wheels = turnShare.WheelsFor(modelDeg + biasDeg + bendExtraDeg, avgSpeed) - biasDeg;
            return Math.Max(-vehicle.maxSteerAngle, Math.Min(vehicle.maxSteerAngle, wheels));
        }

        // pure pursuit's angle under a model based steering (it drives the U-turn, the contour, reversing) with what the
        // tyres lose made up for as the models do: on the field to the right only, 50 cm beside the turn. Not in
        // reverse: it is learnt forwards.
        private double PurePursuitMadeUpFor(double deg, bool byModel)
        {
            if (byModel || !LostTurningMadeUpFor || isReverse) return deg;
            // (the angle against a slope is in it on a line and a contour only)
            bool turnOrPath = yt.isYouTurnTriggered || recPath.isDrivingRecordedPath || recPath.isFollowingDubinsToPath || routeSteerActive;
            double sideHill = turnOrPath || ahrs.imuRoll == 88888 ? 0 : ahrs.imuRoll * -gyd.sideHillCompFactor;
            return turnShare.ForPurePursuit(deg, sideHill, yt.isYouTurnTriggered ? vehicle.uturnCompensation : 1, avgSpeed);
        }

        /// <summary>How much later than usual the receiver's messages come, measured while driving.</summary>
        public readonly CPoseAge poseAge = new CPoseAge();

        // the wheels as they stand, with the sensor's linearity, the side-hill part and the learnt middle taken into account
        private double WheelsStraightAt0()
        {
            var vs = Properties.VehicleSettings.Default;
            double reading = mc.actualSteerAngleDegrees;
            double sideHill = ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0;
            return reading * CWasLinearity.Factor(reading, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig) - sideHill + mpcBiasDeg;
        }

        // ... as the turning they make
        private double TurningWheelsDeg() => WheelsToModel(WheelsStraightAt0() - mpcBiasDeg, mpcBiasDeg) + mpcBiasDeg;

        // every fix (not in the simulator)
        private void FeedTurnShare()
        {
            var vs = Properties.VehicleSettings.Default;
            if (turnShareProfile != RegistrySettings.vehicleProfileName)
            {
                turnShareProfile = RegistrySettings.vehicleProfileName;
                turnShare.Load(vs.setAS_TurnShare);
                poseAge.Forget();
                turnShareCpd = 0;
                turnShareMiddle = 0;
                bendTrim.Reset();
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
            double wheels = WheelsStraightAt0();
            bool dual = headingFromSource == "Dual";
            poseAge.Learn(secondsSinceStart, TurningWheelsDeg(), dual ? glm.toDegrees(fixHeading) : ahrs.imuHeading, avgSpeed / 3.6, ModelWheelbaseM,
                !isReverse && avgSpeed > 3 && steerModuleConnectedCounter <= 30 && (dual || ahrs.imuHeading != 99999) && FixDataGood && pn.fixQuality == CGpsGuard.RtkFix);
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
