using AgLibrary.Logging;
using System;

namespace AgOpenGPS
{
    // The tractor kept to the middle of the line: the steady distance beside it is learnt (CLineCentre) and the guidance
    // moved by it, whatever the steering method. The window, the passes and the tuners go on seeing the real distance.
    public partial class FormGPS
    {
        public readonly CLineCentre lineCentre = new CLineCentre();
        private string lineCentreProfile;
        private double lineCentreSavedS = -1e9;

        // how much of guidanceShiftM is the learnt centre on this fix
        private double centreShiftM;

        /// <summary>The same in mm, for what shows guidanceLineDistanceOff (0 when there is no line).</summary>
        private int CentreShiftMm => guidanceLineDistanceOff == 32000 || guidanceLineDistanceOff == 32020 ? 0 : (int)Math.Round(centreShiftM * 1000);

        public bool LineCentreOn => Properties.Settings.Default.setLineCentre_On;

        public void SetLineCentre(bool on)
        {
            Properties.Settings.Default.setLineCentre_On = on;
            Properties.Settings.Default.Save();
            // (switched off, the shift eases out)
            Log.EventWriter("Keeping to the middle of the line " + (on ? "on" : "off"));
        }

        // every fix, before the guidance: the shift of the learnt centre (none in the simulator: it is not this tractor)
        private double LineCentreShift(bool holding)
        {
            if (lineCentreProfile != RegistrySettings.vehicleProfileName)
            {
                lineCentreProfile = RegistrySettings.vehicleProfileName;
                lineCentre.Load(Properties.VehicleSettings.Default.setAS_LineCentreCm * 0.01);
            }
            double shift = lineCentre.Apply(secondsSinceStart, LineCentreOn && holding && !timerSim.Enabled);
            return holding && !timerSim.Enabled ? shift : 0;
        }

        // every fix, after the guidance; offLineM: the distance off the line without the learnt centre's own shift
        // (what the implement or the learning on the field wants beside the line is not to be learnt away)
        private void LearnLineCentre(double offLineM, bool rtkOnLine)
        {
            if (!LineCentreOn) return;
            double curvature = LineCurvatureNear(1, 2 + avgSpeed / 3.6);
            bool straight = !double.IsNaN(curvature) && Math.Abs(curvature) < 0.01;   // in a bend the tractor runs beside the line for other reasons
            lineCentre.Learn(secondsSinceStart, offLineM, rtkOnLine && straight);

            var vs = Properties.VehicleSettings.Default;
            double cm = Math.Round(lineCentre.LearntM * 100, 1);
            if (secondsSinceStart - lineCentreSavedS < 60 || Math.Abs(cm - vs.setAS_LineCentreCm) < 0.5) return;
            if (lineCentreProfile != RegistrySettings.vehicleProfileName) return;
            lineCentreSavedS = secondsSinceStart;
            vs.setAS_LineCentreCm = cm;
            if (isEasyDriveMode) return;
            try { vs.Save(); }
            catch (Exception ex) { Log.EventWriter("The middle of the line not saved: " + ex.Message); }
        }
    }
}
