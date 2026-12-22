using AgLibrary.Logging;
using System;
using System.Globalization;
using System.IO;

namespace AgOpenGPS
{
    // Another RTK base than the last time on this field: the driver is told to check the line (CBaseWatch). AgIO sends the
    // place of the base it gets corrections from; with corrections by another way (the receiver's own radio) nothing comes.
    public partial class FormGPS
    {
        private readonly CBaseWatch baseWatch = new CBaseWatch();

        public bool BaseWatchOn => Properties.Settings.Default.setGPS_BaseWatch;

        public void SetBaseWatch(bool on)
        {
            Properties.Settings.Default.setGPS_BaseWatch = on;
            Properties.Settings.Default.Save();
            Log.EventWriter("Telling about another RTK base " + (on ? "on" : "off"));
        }

        private void NoteRtkBase(double lat, double lon)
        {
            baseReportT = secondsSinceStart;
            if (!BaseWatchOn || timerSim.Enabled) return;
            try
            {
                string field = isJobStarted && !isEasyDriveMode && !isFieldCloseSaving ? currentFieldDirectory : null;
                string path = string.IsNullOrEmpty(field) ? null : Path.Combine(RegistrySettings.fieldsDirectory, field, "RtkBase.txt");
                CBaseWatch.Result r = baseWatch.Report(lat, lon, pn.fixQuality == 4, field, () => File.Exists(path) ? File.ReadAllText(path).Trim() : null);
                if (r == CBaseWatch.Result.Nothing) return;
                using (StreamWriter w = IO.AtomicStreamWriter.Create(path)) w.WriteLine(baseWatch.Line);
                if (r != CBaseWatch.Result.Changed) return;
                Log.EventWriter("Another RTK base than the last time on this field, " + baseWatch.MovedM.ToString("0.00", CultureInfo.InvariantCulture) + " m from it");
                TimedMessageBox(12000, AgLibrary.Localization.UiTranslator.TrText("Another RTK base"),
                    AgLibrary.Localization.UiTranslator.TrText("This field was last worked with another base. Check the line against the worked rows and move it over if needed."));
            }
            catch (Exception ex)
            {
                Log.EventWriter("RTK base check error: " + ex.Message);
            }
        }
    }
}
