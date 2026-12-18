using AgOpenGPS.Properties;

namespace AgOpenGPS
{
    // One-time simplification of existing installs: the advanced smart features are
    // switched off once per settings file, the smooth fix step is switched on.
    // Only sets fields; the caller saves and logs.
    public static class CSimplifySettings
    {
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
