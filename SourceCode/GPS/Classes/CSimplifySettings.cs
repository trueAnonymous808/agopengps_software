using AgOpenGPS.Properties;

namespace AgOpenGPS
{
    // One-time simplification of existing installs: the advanced smart features are
    // switched off once per settings file, the smooth fix step is switched on.
    // Only sets fields; the caller saves and logs.
    public static class CSimplifySettings
    {
        /// <summary>
        /// The one-time simplification at start, by how the environment file loaded. Loaded, or read to the end with only
        /// some field values bad (the rest is the user's): it runs, and returns true when it changed something to save.
        /// The file could not be read: nothing is switched off and nothing saved over it, but the flag is set in memory,
        /// so a later save (which writes these settings over the file anyway) does not leave it false and switch the
        /// user's later choices off on the next start.
        /// </summary>
        public static bool ApplyOnStart(Settings s, AgLibrary.Settings.LoadResult result, bool readToEnd)
        {
            bool read = result == AgLibrary.Settings.LoadResult.Ok || (result == AgLibrary.Settings.LoadResult.Failed && readToEnd);
            if (read) return ApplyOnce(s);
            s.setSmart_SimplifiedV1 = true;
            return false;
        }

        public static bool ApplyOnce(Settings s)
        {
            if (s.setSmart_SimplifiedV1) return false;

            s.setKalman_Position = false;
            s.setKalman_Mpc = false;
            s.setSteer_Smooth = false;
            s.setSteer_PlayComp = false;
            s.setPitGuard_Enabled = false;
            s.setSteerAuto_PerTool = false;
            s.setFieldLearn_On = false;
            s.setImplementKeep_On = false;
            s.setRtkBridge_Enabled = false;
            s.setRtkBridge_Exams = false;
            s.setTdcp_Mode = 0;
            s.setFixSmooth_On = true;
            s.setSmart_SimplifiedV1 = true;
            return true;
        }
    }
}
