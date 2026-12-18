using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The comparison (now the lower part of the Advanced page): every pass's distance off the line, and the A/B comparison of the steering methods.
    public partial class FormSmartFeatures
    {
        private Button abButton, abBestButton;
        private Label abState, abMethods;
        private ListBox passList;

        // a method's name in the window's language (the Kalman ending kept)
        private string MethodText(string method)
        {
            string b = FormGPS.BaseMethod(method);
            return Tr(b) + (b.Length < method.Length ? FormGPS.KalmanSuffix : "");
        }
        private int passListShown = -1;
        private const int CompareH = 420;   // the height of the comparison block

        private void BuildComparePage(Panel page, int colW)
        {
            page.AutoScroll = false;

            // (the passes are only shown here: no message on the main screen while driving)
            Panel ab = Card(page, 0, 0, colW, 200, SmartIcons.Speed(), Tr("A/B comparison"));
            Label abText = Lbl(10, 34, colW - 20, 36, 8.5f, false);
            abText.Text = Tr("The steering method changes after every pass: pure pursuit, adaptive, MPC, LQR, hybrid. Fully automatic tuning waits meanwhile.");
            abButton = Tile("", 10, 74, 210, SwitchH, 10.5f);
            abButton.Click += (s, e) =>
            {
                if (mf.AbActive) mf.StopAb(false);
                else mf.StartAb();
                ShowState();
            };
            abBestButton = Tile(Tr("Keep the best"), 230, 74, 210, SwitchH, 10.5f);
            abBestButton.Click += (s, e) => { mf.StopAb(true); ShowState(); };
            abState = Lbl(10, 122, colW - 20, 20, 9f, true);
            abMethods = Lbl(10, 144, colW - 20, 52, 9f, false);
            ab.Controls.AddRange(new Control[] { abText, abButton, abBestButton, abState, abMethods });

            Panel last = Card(page, 0, 206, colW, CompareH - 206, SmartIcons.Integral(), Tr("Last passes"));
            passList = new ListBox
            {
                Location = new Point(10, 36),
                Size = new Size(colW - 20, CompareH - 206 - 46),
                Font = new Font("Segoe UI", 9f),
                BorderStyle = BorderStyle.None,
                IntegralHeight = false
            };
            last.Controls.Add(passList);
        }

        private void ShowCompare()
        {
            if (abButton == null) return;

            abButton.Text = mf.AbActive ? Tr("Stop (back as before)") : Tr("Start");
            string best = mf.AbActive ? mf.AbBest() : null;
            abBestButton.Enabled = best != null;
            var sum = CPassTracker.Summary(mf.AbActive ? mf.AbPasses : mf.PassLog);
            abState.Text = mf.AbActive
                ? Tr("Running") + ": " + Tr(mf.PassMethodName) + (best != null ? "   " + Tr("Best so far") + ": " + Tr(best) : "   " + Tr("two passes each first"))
                : Tr("All passes of this session") + ":";
            // nothing is learnt or counted in the simulator
            bool sim = mf.timerSim.Enabled;
            abButton.Enabled = mf.AbActive || !sim;
            if (sim && !mf.AbActive) abState.Text = Tr("Paused in the simulator");
            abMethods.Text = sum.Count == 0 ? Tr("No pass yet (at least 30 m with autosteer on a line)")
                : string.Join("\n", sum.OrderBy(kv => kv.Value.RmsCm).Select(kv =>
                    MethodText(kv.Key) + ": " + kv.Value.RmsCm.ToString("0.0") + " cm, " + kv.Value.Passes + " " + Tr("passes") + ", " + kv.Value.LengthM.ToString("0") + " m"));

            // the list only when a pass was added
            if (passListShown != mf.PassLog.Count)
            {
                passListShown = mf.PassLog.Count;
                passList.Items.Clear();
                foreach (PassResult p in mf.PassLog)
                    passList.Items.Add(p.When.ToString("HH:mm") + "  " + MethodText(p.Method) + ": " + p.RmsCm.ToString("0.0") + " cm, max " + p.MaxCm.ToString("0") +
                        " cm, " + p.LengthM.ToString("0") + " m");
            }
        }
    }
}
