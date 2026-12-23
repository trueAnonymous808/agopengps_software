using AgLibrary.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS
{
    // The tractor check: the steering's parts watched while working, a message when one looks wrong. It changes nothing.
    public partial class FormGPS
    {
        public readonly CTractorHealth tractorHealth = new CTractorHealth();
        private readonly CHealthMessages healthMessages = new CHealthMessages();
        private (int, int, int) healthSensor;
        private string healthProfile;
        private double healthCheckedS = -1e9, healthZeroSum, healthZeroS, healthZeroLastS = -1e9;
        private bool healthModule;
        private double healthPlayDeg = double.NaN;   // the play as last measured

        public bool TractorCheckOn => Properties.Settings.Default.setTractorCheck_On;

        public void SetTractorCheck(bool on)
        {
            Properties.Settings.Default.setTractorCheck_On = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("Tractor check messages " + (on ? "on" : "off"));
        }

        /// <summary>The learnt offset of the straight ahead; NaN while nothing has learnt it.</summary>
        private double HealthOffsetDeg => ModelSteers && (mpcBiasLearned || Math.Abs(mpcBiasDeg) > 1e-9) ? mpcBiasDeg : double.NaN;

        private double HealthCountsPerDegree
        {
            get
            {
                var vs = Properties.VehicleSettings.Default;
                return CWasZeroMath.CountsPerDegree(vs.setAS_countsPerDegree, WasOffsetScale);
            }
        }

        public List<HealthItem> TractorHealthItems() => tractorHealth.Items(HealthOffsetDeg,
            CZeroHistory.WanderDeg(Properties.VehicleSettings.Default.setAS_ZeroHistory, HealthCountsPerDegree), healthPlayDeg, gearMemory,
            SensorSignalEndDeg(false), SensorSignalEndDeg(true));

        private double SensorSignalEndDeg(bool right)
        {
            var vs = Properties.VehicleSettings.Default;
            return CWasZeroMath.EndDeg(right, vs.setAS_wasOffset, vs.setAS_countsPerDegree, vs.setAS_ackerman, WasOffsetScale);
        }

        // after the zero button: set right, but with little of the sensor left on one side the steering is blind there
        private void TellShortSensorSide(int offsetCounts, int cpd, int ackermann)
        {
            double left = CWasZeroMath.EndDeg(false, offsetCounts, cpd, ackermann, WasOffsetScale);
            double right = CWasZeroMath.EndDeg(true, offsetCounts, cpd, ackermann, WasOffsetScale);
            if (!(Math.Min(left, right) < CTractorHealth.RangeLessThanDeg)) return;
            var it = new HealthItem { Check = HealthCheck.SensorRange, State = SetupItem.Attention, A = left, B = right };
            Log.EventWriter("Sensor zeroed with little of its range left: " + HealthDetail(it));
            TimedMessageBox(8000, HealthName(it.Check) + ": " + HealthDetail(it),
                TrS("Turn the sensor on its shaft: straight ahead should be the middle of its range"));
        }

        // every fix (not in the simulator: it has no parts to wear)
        private void FeedTractorHealth(bool steering)
        {
            if (timerSim.Enabled) return;
            double t = secondsSinceStart;
            var vs = Properties.VehicleSettings.Default;
            if (healthProfile != RegistrySettings.vehicleProfileName)
            {
                healthProfile = RegistrySettings.vehicleProfileName;
                tractorHealth.Reset();
                healthZeroSum = healthZeroS = 0;
                healthPlayDeg = double.NaN;
            }
            if (!double.IsNaN(steerDynamics.BacklashDeg)) healthPlayDeg = steerDynamics.BacklashDeg;
            var sensor = (vs.setAS_wasOffset, vs.setAS_countsPerDegree, vs.setAS_ackerman);
            if (!sensor.Equals(healthSensor))
            {
                healthSensor = sensor;
                tractorHealth.SensorValuesChanged(t);
                healthZeroSum = healthZeroS = 0;
            }
            bool module = steerModuleConnectedCounter <= 30;
            if (module && !healthModule) tractorHealth.Pause(t);
            healthModule = module;
            if (!module) return;

            tractorHealth.Feed(t, mc.actualSteerAngleDegrees, SteerSentLastDeg(), steering, avgSpeed / 3.6, isReverse,
                FixImuDeg, HealthOffsetDeg, vehicle.VehicleConfig.Wheelbase);
            KeepZeroOfTheDay(t, steering, vs);

            if (t - healthCheckedS < 10) return;
            healthCheckedS = t;
            if (!TractorCheckOn) return;
            HealthItem tell = healthMessages.Next(t, DateTime.Now, TractorHealthItems());
            if (tell == null) return;
            Log.EventWriter("Tractor check: " + tell.Check + ", " + HealthDetail(tell) + " - " + tell.Advice);
            TimedMessageBox(8000, TrS("Tractor check"), TrS(tell.Advice));
        }

        // where the sensor stands straight ahead, averaged over ten minutes of steering, kept for the day
        private void KeepZeroOfTheDay(double t, bool steering, Properties.VehicleSettings vs)
        {
            double dt = t - healthZeroLastS;
            healthZeroLastS = t;
            double off = HealthOffsetDeg;
            // (the profile the offset was learnt on, as its own save has it)
            if (!steering || double.IsNaN(off) || !mpcBiasLearned || dt <= 0 || dt > 1 || steerAutoProfile != RegistrySettings.vehicleProfileName) return;
            healthZeroSum += off * dt;
            healthZeroS += dt;
            if (healthZeroS < 600) return;
            double reading = CWasZeroMath.Unack(CWasZeroMath.Unmap(-healthZeroSum / healthZeroS, WasOffsetScale), vs.setAS_ackerman);
            healthZeroSum = healthZeroS = 0;
            if (HealthCountsPerDegree <= 0) return;
            vs.setAS_ZeroHistory = CZeroHistory.With(vs.setAS_ZeroHistory, DateTime.Now, (int)Math.Round(reading * HealthCountsPerDegree) - vs.setAS_wasOffset);
            if (isEasyDriveMode) return;
            try { vs.Save(); }
            catch (Exception ex) { Log.EventWriter("Sensor zero of the day not saved: " + ex.Message); }
        }

        /// <summary>The figure behind a finding, in the window's language.</summary>
        public static string HealthDetail(HealthItem it)
        {
            string Deg(double v, string f = "0") => double.IsNaN(v) ? "-" : v.ToString(f) + "°";
            if (it.State == SetupItem.Learning) return TrS("learning");
            switch (it.Check)
            {
                case HealthCheck.SensorRange:
                    return double.IsNaN(it.A) && double.IsNaN(it.B) ? TrS("not reached") : TrS("Left") + " " + Deg(it.A) + ", " + TrS("Right") + " " + Deg(it.B);
                case HealthCheck.SensorZero: return Deg(it.A, "+0.0;-0.0;0.0");
                case HealthCheck.ZeroWander:
                case HealthCheck.Play: return Deg(it.A, "0.0");
                case HealthCheck.MotorSpeed:
                    return TrS("Left") + " " + Deg(it.A) + "/s, " + TrS("Right") + " " + Deg(it.B) + "/s, " + TrS("Dead time") + " " + (double.IsNaN(it.DelayS) ? "-" : it.DelayS.ToString("0.00")) + " s";
                default: return it.A.ToString("0") + " x";
            }
        }

        public static string HealthName(HealthCheck c)
        {
            switch (c)
            {
                case HealthCheck.SensorRange: return TrS("Range of the sensor");
                case HealthCheck.SensorZero: return TrS("Steer angle sensor zero");
                case HealthCheck.ZeroWander: return TrS("Zero from day to day");
                case HealthCheck.SensorSignal: return TrS("Jumps in the sensor's signal");
                case HealthCheck.SensorAgrees: return TrS("Sensor against the IMU");
                case HealthCheck.MotorFollows: return TrS("Motor did not follow");
                case HealthCheck.MotorSpeed: return TrS("Turning speed");
                default: return TrS("Play");
            }
        }
    }
}
