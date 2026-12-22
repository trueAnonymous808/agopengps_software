using AgLibrary.Logging;

namespace AgOpenGPS
{
    // A line, curve or boundary made without a steady RTK fix lies decimetres to metres off, and every pass made from it
    // too: the driver is told at once. Part of the GPS quality guard; who works without RTK hears nothing.
    public partial class FormGPS
    {
        private readonly CWeakRecording weakRecording = new CWeakRecording();
        private double baseReportT = double.NegativeInfinity;   // AgIO gets corrections: RTK is expected, also before its first fix

        private bool WeakFixNow => Properties.Settings.Default.setGpsGuard_Enabled && !timerSim.Enabled && !FixDataGood
            && (rtkSeenThisSession || secondsSinceStart - baseReportT < 30);

        /// <summary>A point of a new line was just set by its button.</summary>
        public void CheckPointFix()
        {
            if (!WeakFixNow) return;
            Log.EventWriter("Line point set without a steady RTK fix (" + FixQuality.Trim(' ', ':') + ")");
            TimedMessageBox(6000, AgLibrary.Localization.UiTranslator.TrText("No steady RTK fix"),
                AgLibrary.Localization.UiTranslator.TrText("The point set now can be far off, and every pass made from it too. Wait for the RTK fix, then set it again."));
        }

        // every fix
        private void NoteRecordingFix()
        {
            bool recording = curve.isRecordingCurve || (bnd.isBndBeingMade && bnd.isOkToAddPoints);
            if (!weakRecording.Step(secondsSinceStart, recording, WeakFixNow)) return;
            Log.EventWriter("Recording a curve or boundary without a steady RTK fix (" + FixQuality.Trim(' ', ':') + ")");
            TimedMessageBox(6000, AgLibrary.Localization.UiTranslator.TrText("No steady RTK fix"),
                AgLibrary.Localization.UiTranslator.TrText("The part recorded now can be far off. Pause the recording and stop until the RTK fix is back."));
        }
    }
}
