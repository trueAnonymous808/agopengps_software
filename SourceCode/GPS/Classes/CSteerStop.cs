using System;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>What must always be able to end the steering.</summary>
    public static class CSteerStop
    {
        /// <summary>
        /// The steer button pressed by the program (a guard, the steer switch, a hotkey). Button.PerformClick does
        /// nothing while the button cannot be seen (the reference nudge window hides the right panel): switching off
        /// must work then too. Switching on goes through the button, so only where the driver could press it.
        /// </summary>
        public static void Press(Button button, bool steering, Action toggle)
        {
            if (steering) toggle();
            else button.PerformClick();
        }
    }

    /// <summary>
    /// Steering switched on with no line to follow (a curve with too few points, or a pass so far inside a bend that
    /// nothing is left of it): the module would be sent the last angle for ever. A curve being built takes a moment,
    /// so only after HoldS.
    /// </summary>
    public class CNoLineWatch
    {
        public const double HoldS = 1.0;

        private double sinceS = double.NaN;

        /// <summary>Called on every fix; true once steering has had no line for HoldS.</summary>
        public bool ShouldStop(bool steering, bool hasLine, double nowS)
        {
            if (!steering || hasLine) { sinceS = double.NaN; return false; }
            if (double.IsNaN(sinceS)) sinceS = nowS;
            return nowS - sinceS >= HoldS;
        }
    }
}
