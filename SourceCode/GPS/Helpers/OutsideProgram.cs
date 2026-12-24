using System;
using System.Diagnostics;
using AgLibrary.Logging;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Forms;

namespace AgOpenGPS.Helpers
{
    public static class OutsideProgram
    {
        /// <summary>Opens a file or a web page with the program Windows has for it; without one it says so.</summary>
        public static void Open(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception ex)
            {
                Log.EventWriter("Cannot open " + target + ": " + ex.Message);
                FormDialog.Show(gStr.gsError, target + Environment.NewLine + ex.Message, DialogSeverity.Error);
            }
        }
    }
}
