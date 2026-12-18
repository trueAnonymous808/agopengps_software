using System;
using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The learning page: the drive recorder, the steering gear as measured (learning on the field and the
    // trailed implement kept on the line are on the Advanced page).
    public partial class FormSmartFeatures
    {
        private CheckBox recorderSwitch;
        private Label recorderState, gearModel;

        private void BuildLearningPage(Panel page, int colW)
        {
            page.AutoScroll = false;
            const int BtnW = SwitchW, G = 6;
            // a switch and its button side by side on the right (both big enough to touch)
            int textW = colW - 2 * BtnW - 36;
            const int Top = 40;   // the text below the card's icon and title (they reach to 34)
            const int RecH = 108, GearH = 80;

            Panel rec = Card(page, 0, 0, colW, RecH, SmartIcons.Gps(), Tr("Drive recorder"));
            recorderState = Lbl(10, Top, textW, RecH - Top - 4, 8.5f, false);
            recorderSwitch = HelperSwitch(colW - BtnW - 10, Top, mf.RecorderOn, on => { mf.SetRecorder(on); ShowState(); });
            Button open = Tile(Tr("Folder"), colW - 2 * BtnW - 18, Top, BtnW, SwitchH, 10f);
            open.Click += (s, e) =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(FormGPS.RecordingsFolder);
                    System.Diagnostics.Process.Start(FormGPS.RecordingsFolder);
                }
                catch (Exception) { }
            };
            rec.Controls.AddRange(new Control[] { recorderState, recorderSwitch, open });

            int y = RecH + G;
            Panel gear = Card(page, 0, y, colW, GearH, SmartIcons.Motor(), Tr("Steering gear"));
            gearModel = Lbl(10, Top, colW - 20, 34, 8.5f, false);
            gear.Controls.Add(gearModel);
        }

        private void ShowLearning()
        {
            if (recorderSwitch == null) return;

            recorderSwitch.Text = mf.RecorderOn ? Tr("On") : Tr("Off");
            recorderState.Text = !mf.RecorderOn ? Tr("Off: nothing is recorded")
                : mf.recorder.Recording ? Tr("Recording") + ": " + System.IO.Path.GetFileName(mf.recorder.FilePath) + ", " + mf.recorder.Lines + " " + Tr("fixes")
                : Tr("Records as soon as the tractor moves");
            // a write error: shown as the system tells it (a new file is tried a minute later)
            if (mf.RecorderOn && mf.RecorderError.Length > 0) recorderState.Text += "\n! " + mf.RecorderError;

            CSteerDynamics d = mf.steerDynamics;
            string R(double v) => double.IsNaN(v) ? "-" : v.ToString("0");
            gearModel.Text = !d.Ready ? Tr("Measured while autosteer steers") + ": " + Math.Min(d.Moving, CSteerDynamics.MinMoving) + " / " + CSteerDynamics.MinMoving
                : Tr("Dead time") + " " + d.DelayS.ToString("0.00") + " s, " + Tr("turning right") + " " + R(d.MaxRateRightDegS) + " °/s, " +
                  Tr("left") + " " + R(d.MaxRateLeftDegS) + " °/s, " + Tr("Play") + " " + (double.IsNaN(d.BacklashDeg) ? "-" : d.BacklashDeg.ToString("0.0")) + "°";
        }
    }
}
