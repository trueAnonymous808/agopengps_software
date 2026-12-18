using System;
using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The Advanced page: every helper that is switched off on purpose (each one changes the steering on its own), in one
    // scrolling column, and the A/B comparison below them. Each switch only shows and toggles the setting it always had.
    public partial class FormSmartFeatures
    {
        private const int BridgeExtra = 46;   // the bridge card is taller: its exams
        private const int TdcpExtra = BridgeExtra + 34;   // the TDCP card: its receiver hint and longer messages

        private Label kalmanFigures, kalmanState;
        private CheckBox kalmanSwitch, kalmanPosSwitch;
        private Label smoothState, playState;
        private CheckBox smoothSwitch, playSwitch;
        private Label rollFigures, rollSuggestion, pitFigures, pitSuggestion;
        private Button rollApply, pitApply;
        private CheckBox pitSwitch;
        private double rollNewShift, rollNewGain, pitNewRate;
        private Label toolState, fieldLearnState, implementState, slopeSlide;
        private CheckBox toolSwitch, fieldLearnSwitch, implementSwitch;
        private Label bridgeStatus, bridgeStats, bridgeMax, examLine, tdcpStatus, tdcpExams;
        private CheckBox bridgeSwitch, examSwitch;
        private Button tdcpMode;
        private Panel advancedPage;

        private void BuildAdvancedPage(Panel page, int colW)
        {
            advancedPage = page;
            page.AutoScroll = true;
            const int BtnW = SwitchW, G = 6, Top = 40;   // Top: the text below the card's icon and title (they reach to 34)
            int textW = colW - BtnW - 28;

            Label note = Lbl(0, 0, colW, 40, 9.5f, true);
            note.Text = Tr("Switched off on purpose: each one changes the steering on its own. Switch one on only to try it.");
            note.ForeColor = Color.DarkOrange;
            page.Controls.Add(note);
            int y = 44;

            // the Kalman state estimator: what it has found, and where it is used
            Panel kalman = Card(page, 0, y, colW, 160, SmartIcons.Gps(), Tr("State estimator (Kalman)"));
            kalmanFigures = Lbl(10, 32, colW - SwitchW - 28, 70, 8.5f, false);
            kalmanState = Lbl(10, 110, colW - SwitchW - 28, 44, 8.5f, true);
            Label kalmanText = Lbl(colW - SwitchW - 10, 30, SwitchW, 16, 8f, false);
            kalmanText.Text = Tr("Model steering");
            kalmanText.TextAlign = ContentAlignment.MiddleCenter;
            kalmanSwitch = HelperSwitch(colW - SwitchW - 10, 47, mf.KalmanForMpc, on => { mf.SetKalmanForMpc(on); ShowState(); });
            Label kalmanPosText = Lbl(colW - SwitchW - 10, 95, SwitchW, 16, 8f, false);
            kalmanPosText.Text = Tr("Steering uses it");
            kalmanPosText.TextAlign = ContentAlignment.MiddleCenter;
            kalmanPosSwitch = HelperSwitch(colW - SwitchW - 10, 112, mf.KalmanPositionOn, on => { mf.SetKalmanPosition(on); ShowState(); });
            kalman.Controls.AddRange(new Control[] { kalmanFigures, kalmanState, kalmanText, kalmanSwitch, kalmanPosText, kalmanPosSwitch });
            y += 160 + G;

            // the helpers on the angle sent: calm steering and play compensation
            const int HelperH = 84;
            Panel calm = Card(page, 0, y, colW, HelperH, SmartIcons.Motor(), Tr("Calm steering"));
            smoothState = Lbl(10, Top, textW, HelperH - Top - 4, 8.5f, false);
            smoothSwitch = HelperSwitch(colW - BtnW - 10, 34, mf.SteerSmoothOn, on => { mf.SetSteerSmooth(on); ShowState(); });
            calm.Controls.AddRange(new Control[] { smoothState, smoothSwitch });
            y += HelperH + G;

            Panel play = Card(page, 0, y, colW, HelperH, SmartIcons.Motor(), Tr("Play compensation"));
            playState = Lbl(10, Top, textW, HelperH - Top - 4, 8.5f, false);
            playSwitch = HelperSwitch(colW - BtnW - 10, 34, mf.PlayCompOn, on => { mf.SetPlayComp(on); ShowState(); });
            play.Controls.AddRange(new Control[] { playState, playSwitch });
            y += HelperH + G;

            // rough ground: pit mode, and the roll compensation's timing and height
            const int RoughH = 94;
            Panel pitCard = Card(page, 0, y, colW, RoughH, SmartIcons.SideHill(), Tr("Pit mode"));
            // the switch and Apply side by side (both big enough to touch)
            int pitTextW = colW - 2 * BtnW - 36;
            pitFigures = Lbl(10, 32, pitTextW, 42, 8.5f, false);
            pitSuggestion = Lbl(10, 72, pitTextW, 20, 9.5f, true);
            pitSwitch = HelperSwitch(colW - BtnW - 10, 38, mf.PitGuardOn, on => { mf.SetPitGuard(on); ShowState(); });
            pitApply = Tile(Tr("Apply"), colW - 2 * BtnW - 18, 38, BtnW, SwitchH, 10.5f);
            pitApply.Click += (s, e) => { mf.ApplyPitRate(pitNewRate); ShowState(); };
            pitCard.Controls.AddRange(new Control[] { pitFigures, pitSuggestion, pitSwitch, pitApply });
            y += RoughH + G;

            Panel rollCard = Card(page, 0, y, colW, RoughH, SmartIcons.RollZero(), Tr("Roll compensation on rough ground"));
            rollFigures = Lbl(10, 32, textW, 42, 8.5f, false);
            rollSuggestion = Lbl(10, 72, textW, 20, 9.5f, true);
            rollApply = Tile(Tr("Apply"), colW - BtnW - 10, 36, BtnW, 50, 11f);
            rollApply.Click += (s, e) => { mf.ApplyRollTune(rollNewShift, rollNewGain); ShowState(); };
            rollCard.Controls.AddRange(new Control[] { rollFigures, rollSuggestion, rollApply });
            y += RoughH + G;

            // steering values per implement
            Panel tools = Card(page, 0, y, colW, HelperH, SmartIcons.FastGain(), Tr("Steering values per implement"));
            toolState = Lbl(10, Top, textW, HelperH - Top - 4, 9f, false);
            toolSwitch = HelperSwitch(colW - BtnW - 10, 34, mf.PerToolTuning, on => { mf.SetPerToolTuning(on); ShowState(); });
            tools.Controls.AddRange(new Control[] { toolState, toolSwitch });
            y += HelperH + G;

            // learning on the field
            const int LearnH = 112;
            Panel learn = Card(page, 0, y, colW, LearnH, SmartIcons.Integral(), Tr("Learning on the field"));
            int btnTextW = colW - 2 * BtnW - 36;
            fieldLearnState = Lbl(10, Top, btnTextW, LearnH - Top - 4, 8.5f, false);
            fieldLearnSwitch = HelperSwitch(colW - BtnW - 10, Top, mf.FieldLearningOn, on => { mf.SetFieldLearning(on); ShowState(); });
            Button forget = Tile(Tr("Forget"), colW - 2 * BtnW - 18, Top, BtnW, SwitchH, 10f);
            forget.Click += (s, e) =>
            {
                if (AgOpenGPS.Forms.FormDialog.ShowQuestion(Tr("Learning on the field"), Tr("Forget what was learnt on this field?"),
                    AgOpenGPS.Forms.DialogSeverity.Warning) != DialogResult.OK) return;
                mf.ForgetFieldLearning();
                ShowState();
            };
            learn.Controls.AddRange(new Control[] { fieldLearnState, fieldLearnSwitch, forget });
            y += LearnH + G;

            // the trailed implement kept on the line
            const int ImplH = 204;
            Panel impl = Card(page, 0, y, colW, ImplH, SmartIcons.SideHill(), Tr("Trailed implement on the line"));
            implementState = Lbl(10, Top, colW - BtnW - 28, ImplH - Top - 52, 8.5f, false);
            implementSwitch = HelperSwitch(colW - BtnW - 10, Top, mf.ImplementKeeperOn, on => { mf.SetImplementKeeper(on); ShowState(); });
            // the slide on slopes, measured once per implement: - / + by half a centimetre per degree
            slopeSlide = Lbl(10, ImplH - 44, colW - 130, 36, 8.5f, true);
            Button less = Tile("-", colW - 114, ImplH - 50, 48, SwitchH, 14f), more = Tile("+", colW - 58, ImplH - 50, 48, SwitchH, 14f);
            less.Click += (s, e) => { mf.SetSlopeSlide(mf.SlopeSlideCmPerDeg - 0.5); ShowState(); };
            more.Click += (s, e) => { mf.SetSlopeSlide(mf.SlopeSlideCmPerDeg + 0.5); ShowState(); };
            impl.Controls.AddRange(new Control[] { implementState, implementSwitch, slopeSlide, less, more });
            y += ImplH + G;

            // the RTK bridge, with its longest bridge and the exams
            Panel bridge = Card(page, 0, y, colW, TunerH + BridgeExtra, SmartIcons.Bridge(), Tr("RTK bridge"));
            bridgeStatus = Lbl(10, 36, colW - 304, 40, 10f, true);
            bridgeStats = Lbl(10, 80, colW - 20, 28, 9f, false);
            bridgeSwitch = HelperSwitch(colW - SwitchW - 10, 34, Properties.Settings.Default.setRtkBridge_Enabled, on =>
            {
                Properties.Settings.Default.setRtkBridge_Enabled = on;
                Properties.Settings.Default.Save();
                ShowState();
            });
            Button bridgeLess = Tile("-", colW - 290, 34, 44, SwitchH, 14f);
            bridgeMax = Lbl(colW - 246, 34, 64, SwitchH, 9.5f, true);
            bridgeMax.TextAlign = ContentAlignment.MiddleCenter;
            Button bridgeMore = Tile("+", colW - 182, 34, 44, SwitchH, 14f);
            bridgeLess.Click += (s, e) => StepBridgeMax(-30);
            bridgeMore.Click += (s, e) => StepBridgeMax(30);
            // the exams: virtual outages in the background, what they and the real outages have shown
            examLine = Lbl(10, 108, colW - SwitchW - 28, 46, 9f, false);
            examSwitch = HelperSwitch(colW - SwitchW - 10, 108, Properties.Settings.Default.setRtkBridge_Exams, on =>
            {
                Properties.Settings.Default.setRtkBridge_Exams = on;
                Properties.Settings.Default.Save();
                ShowState();
            });
            examSwitch.Font = new Font("Segoe UI Semibold", 9.5f);   // "Exams: Off" must fit the switch
            bridge.Controls.AddRange(new Control[] { bridgeStatus, bridgeStats, bridgeSwitch, bridgeLess, bridgeMax, bridgeMore, examLine, examSwitch });
            y += TunerH + BridgeExtra + G;

            // TDCP: off, learn only, automatic
            Panel tdcpCard = Card(page, 0, y, colW, TunerH + TdcpExtra, SmartIcons.Tdcp(), Tr("TDCP (carrier phase)"));
            // any receiver with raw carrier phase: RTCM 3 (most makes) or u-blox UBX
            var tdcpHint = Lbl(10, 32, colW - 20, 32, 8.5f, false);
            tdcpHint.Text = Tr("Receiver, GPS port, 5-10 Hz: RTCM 3 MSM + ephemerides (1019/1020/1042/1046), or u-blox RXM-RAWX + RXM-SFRBX");
            tdcpHint.ForeColor = Color.Gray;
            tdcpStatus = Lbl(10, 68, colW - SwitchW - 28, 54, 9f, true);
            tdcpExams = Lbl(10, 126, colW - 20, 40, 9f, false);
            tdcpMode = Tile("", colW - SwitchW - 10, 70, SwitchW, 48, 10f);
            tdcpMode.Click += (s, e) =>
            {
                Properties.Settings.Default.setTdcp_Mode = (mf.TdcpMode + 1) % 3;
                Properties.Settings.Default.Save();
                ShowState();
            };
            tdcpCard.Controls.AddRange(new Control[] { tdcpHint, tdcpStatus, tdcpExams, tdcpMode });
            y += TunerH + TdcpExtra + G;

            // the whole former Comparison page, as a block at the bottom
            Label compareTitle = Lbl(0, y, colW, 24, 11f, true);
            compareTitle.Text = Tr("Comparison");
            page.Controls.Add(compareTitle);
            y += 26;
            Panel compare = new Panel { Location = new Point(0, y), Size = new Size(colW, CompareH) };
            page.Controls.Add(compare);
            BuildComparePage(compare, colW);

            // buttons and switches above the labels on their cards (as the other pages do)
            foreach (Control card in page.Controls)
                foreach (Control c in card.Controls)
                {
                    if (c is ButtonBase) c.BringToFront();
                    else if (c is Panel)
                        foreach (Control inner in c.Controls) if (inner is ButtonBase) inner.BringToFront();
                }
        }

        private void ShowAdvanced()
        {
            if (kalmanSwitch == null) return;
            CSteerDynamics d = mf.steerDynamics;

            CStateEstimator k = mf.estimator;
            kalmanSwitch.Text = mf.KalmanForMpc ? Tr("On") : Tr("Off");
            kalmanPosSwitch.Text = mf.KalmanPositionOn ? Tr("On") : Tr("Off");
            if (!k.Started)
            {
                kalmanFigures.Text = Tr("Not started (needs a fix and a heading)");
                kalmanState.Text = "";
            }
            else
            {
                kalmanFigures.Text = Tr("Steer angle offset") + ": " + k.SteerOffsetDeg.ToString("+0.00;-0.00;0.00") + "° (± " +
                    (k.Sigma(CStateEstimator.SteerOff) * 180 / Math.PI).ToString("0.00") + ")   " + Tr("IMU offset") + ": " + k.ImuOffsetDeg.ToString("0.0") + "°\n" +
                    Tr("Slip") + ": " + (mf.headingFromSource == "Dual" ? (k.SlipMs * 100).ToString("0.0") + " cm/s" : Tr("only with a dual antenna")) + "\n" +
                    Tr("Off the GNSS") + ": " + k.PositionInnovationCm.ToString("0.0") + " cm";
                kalmanState.Text = !k.Ready ? Tr("Learning...")
                    : (mf.KalmanPositionInUse ? Tr("Ready, steering uses the filtered position") : mf.MpcUsesKalman && mf.ModelSteers ? Tr("Ready, model steering (MPC, LQR, hybrid) uses it") : Tr("Ready"))
                      + (mf.KalmanPositionOn && !mf.KalmanPositionInUse ? "\n" + Tr("Too far from the raw position: the raw one is used") : "");
                kalmanState.ForeColor = k.Ready ? Color.ForestGreen : Color.DarkOrange;
            }


            // calm steering, play compensation, pit mode, roll compensation, values per implement
            // roll compensation
            CRollTune rt = mf.rollTune;
            SteerBaseline cur = mf.CurrentSteerValues();
            string inUse = Tr("In use") + ": " + cur.RollShift.ToString("0.00") + " s, " + Tr("height") + " × " + cur.RollGain.ToString("0.00");
            if (!rt.Ready)
            {
                rollFigures.Text = Tr("Learns from rocking on straight lines") + ": " + Math.Min(rt.Rocking, CRollTune.MinRocking) + " / " + CRollTune.MinRocking +
                    "\n" + inUse;
            }
            else
            {
                rollFigures.Text = Tr("Roll delay") + ": " + rt.ShiftS.ToString("0.00") + " s   " + Tr("Real height") + ": " + rt.HeightM.ToString("0.00") + " m" +
                    "   (" + (rt.Fit * 100).ToString("0") + " %)\n" + inUse;
            }
            TuneVerdict rv = mf.RollTuneRecommend(cur, out rollNewShift, out rollNewGain);
            rollSuggestion.Text = rv == TuneVerdict.Recommend ? "→ " + rollNewShift.ToString("0.00") + " s, × " + rollNewGain.ToString("0.00")
                : rv == TuneVerdict.Good ? Tr("Nothing to change") : "";
            rollSuggestion.ForeColor = rv == TuneVerdict.Recommend ? Color.DarkOrange : Color.ForestGreen;
            rollApply.Enabled = rv == TuneVerdict.Recommend;

            // pit mode
            CPitGuard pg = mf.pitGuard;
            pitSwitch.Text = mf.PitGuardOn ? Tr("On") : Tr("Off");
            pitFigures.Text = Tr("Rocks the compensation did not take out") + ": " + pg.Events + "\n" +
                Tr("Trying") + " " + mf.PitRateDegS.ToString("0.0") + " / " + pg.OtherRate(mf.PitRateDegS).ToString("0.0") + " °/s: " +
                pg.EventsNow + " / " + pg.EventsOther + " (" + CPitGuard.MinEvents + ")";
            pitSuggestion.Text = "";
            pitApply.Enabled = false;
            if (pg.EventsNow >= CPitGuard.MinEvents && pg.EventsOther >= CPitGuard.MinEvents)
            {
                // (asked only when both have enough: the answer moves the try-out on)
                TuneVerdict pv = pg.Recommend(mf.PitRateDegS, out pitNewRate, out double nowCm, out double otherCm);
                if (pv == TuneVerdict.Recommend)
                {
                    pitSuggestion.Text = "→ " + pitNewRate.ToString("0.0") + " °/s (" + nowCm.ToString("0.0") + " → " + otherCm.ToString("0.0") + " cm)";
                    pitSuggestion.ForeColor = Color.DarkOrange;
                    pitApply.Enabled = true;
                }
            }

            toolSwitch.Text = mf.PerToolTuning ? Tr("On") : Tr("Off");
            toolState.Text = mf.PerToolTuning ? Tr("Kept for implements") + ": " + mf.ToolTuneCount : Tr("One set of values for every implement");

            // the helpers
            smoothSwitch.Text = mf.SteerSmoothOn ? Tr("On") : Tr("Off");
            smoothState.Text = Tr("Small wobbles smoothed") +
                (double.IsNaN(d.MaxRateDegS) ? "" : ", max " + (d.MaxRateDegS * 1.2).ToString("0") + " °/s");
            playSwitch.Text = mf.PlayCompOn ? Tr("On") : Tr("Off");
            playState.Text = double.IsNaN(d.BacklashDeg) ? Tr("The play is not measured yet")
                : d.BacklashDeg < CPlayComp.MinPlayDeg ? Tr("Too little play") + " (" + d.BacklashDeg.ToString("0.0") + "°)"
                : Tr("Ahead by") + " " + (Math.Min(CPlayComp.MaxPlayDeg, d.BacklashDeg) / 2).ToString("0.00") + "°";

            // learning on the field
            fieldLearnSwitch.Text = mf.FieldLearningOn ? Tr("On") : Tr("Off");
            fieldLearnState.Text = Tr("Where it ran off the line before, it steers against in advance next time (each direction apart).") + "\n" +
                (mf.isJobStarted ? Tr("Places learnt on this field") + ": " + mf.fieldLearning.Count : Tr("Open a field to learn on it")) +
                (mf.FieldLearningOn && Math.Abs(mf.GuidanceShiftM) > 0.001 ? "   " + Tr("now") + ": " + (mf.GuidanceShiftM * 100).ToString("+0.0;-0.0") + " cm" : "");

            // the trailed implement kept on the line
            implementSwitch.Text = mf.ImplementKeeperOn ? Tr("On") : Tr("Off");
            implementState.Text = Tr("The implement on the line, not the tractor: in curves the tractor runs wider by what the implement cuts inside, worked out from the hitch lengths; on slopes uphill by the slide measured below.") + "\n" +
                (!mf.tool.isToolTrailing ? Tr("The implement set up is not trailed: nothing to do")
                : Tr("Tractor beside the line") + ": " + (Math.Abs(mf.ImplementShiftM) * 100).ToString("0") + " cm (" + Tr("curve") + " " +
                  (Math.Abs(mf.ImplementCurveShiftM) * 100).ToString("0") + ", " + Tr("slope") + " " + (Math.Abs(mf.ImplementSlopeShiftM) * 100).ToString("0") + ")");
            double slopeRoll = mf.ahrs.imuRoll != 88888 ? mf.ahrs.imuRoll : double.NaN;
            slopeSlide.Text = Tr("Slide on slopes") + ": " + mf.SlopeSlideCmPerDeg.ToString("0.0") + " cm/°   (" + Tr("roll now") + " " +
                (double.IsNaN(slopeRoll) ? "-" : slopeRoll.ToString("0.0") + "°") + ")";

            // RTK bridge
            bool bridgeOn = Properties.Settings.Default.setRtkBridge_Enabled;
            bridgeSwitch.Text = bridgeOn ? Tr("On") : Tr("Off");
            bridgeMax.Text = Properties.Settings.Default.setRtkBridge_MaxS.ToString("0") + " s";
            CRtkBridge rb = mf.rtkBridge;
            rb.Learnt(out _, out double imuDrift, out bool learnt);
            if (!bridgeOn) { bridgeStatus.Text = Tr("Off"); bridgeStatus.ForeColor = Color.Gray; }
            else if (rb.Active)
            {
                bridgeStatus.Text = Tr("Bridging") + " " + ((int)rb.Seconds / 60) + ":" + ((int)rb.Seconds % 60).ToString("00") + "  ±" + rb.ErrorCm.ToString("0") + " cm\n" +
                    (rb.UsesImu ? "IMU" : Tr("steer angle"));
                bridgeStatus.ForeColor = Color.DarkOrange;
            }
            else
            {
                bridgeStatus.Text = Tr("Ready") + "\n" + (learnt ? "IMU " + Tr("drift") + ": " + (imuDrift * 60).ToString("0.00") + "°/min" : Tr("IMU learning (RTK, driving)"));
                bridgeStatus.ForeColor = Color.ForestGreen;
            }
            bridgeStats.Text = Tr("Bridges") + ": " + rb.Bridges +
                (double.IsNaN(rb.LastErrorAtEndCm) ? "" : "   " + Tr("Last") + ": " + rb.LastBridgeS.ToString("0") + " s, " + Tr("off by") + " " + rb.LastErrorAtEndCm.ToString("0.0") + " cm") +
                "\n" + Tr("Longest bridge") + ":";

            // the bridge's exams
            examSwitch.Text = Tr("Exams") + ": " + (Properties.Settings.Default.setRtkBridge_Exams ? Tr("On") : Tr("Off"));
            string method = mf.BridgeMethod;
            if (method.Length == 0) examLine.Text = Tr("Exams") + ": " + Tr("no heading source (IMU, dual antenna or steer module)");
            else
            {
                CBridgeExams ex = mf.bridgeExams;
                int count = ex.Count(method);
                string name = method == "DR-Dual" ? Tr("dual antenna") : method == "DR-IMU" ? "IMU" : Tr("steer angle");
                string line = Tr("Exams") + " (" + name + "): " + count;
                if (count < CBridgeExams.MinExams)
                    line += " / " + CBridgeExams.MinExams + " - " + Tr("the built-in estimate is used until then");
                else
                {
                    double p60 = ex.P95(method, 1), p120 = ex.P95(method, 2);
                    line += "   60 s: " + (double.IsNaN(p60) ? "-" : p60.ToString("0.0") + " cm") + "   120 s: " + (double.IsNaN(p120) ? "-" : p120.ToString("0.0") + " cm") + " (95%)" +
                        "\n" + Tr("Trusted for") + ": " + ex.TrustedSeconds(method, Properties.Settings.Default.setRtkBridge_MaxCm) + " s";
                }
                if (mf.ExamRunning) line += "\n" + Tr("An exam is running in the background");
                examLine.Text = line;
            }

            // TDCP
            int mode = mf.TdcpMode;
            tdcpMode.Text = mode == 0 ? Tr("Off") : mode == 1 ? Tr("Learn only") : Tr("Automatic");
            // strong colours with their own text colour: readable in the day and the night theme alike
            tdcpMode.BackColor = mode == 2 ? Color.FromArgb(67, 140, 45) : mode == 1 ? Color.FromArgb(240, 170, 40) : Color.FromArgb(110, 116, 125);
            tdcpMode.ForeColor = mode == 1 ? Color.FromArgb(25, 25, 25) : Color.White;
            tdcpMode.FlatAppearance.BorderColor = tdcpMode.BackColor;
            var engine = mf.tdcp;
            if (mode == 0) { tdcpStatus.Text = Tr("Off"); tdcpStatus.ForeColor = Color.Gray; }
            else if (engine.SinceFrameS > 5)
            {
                tdcpStatus.Text = Tr("No raw data from the receiver") + "\n" + Tr("Set the receiver as above; nothing else changes meanwhile");
                tdcpStatus.ForeColor = Color.DarkOrange;
            }
            else if (engine.SinceEpochS > 5)
            {
                // frames come, but none with carrier phase (only ephemerides, or other messages)
                tdcpStatus.Text = engine.Format + ": " + Tr("Raw data comes, but no carrier phase") + "\n" + Tr("Turn on MSM (RTCM) or RXM-RAWX (u-blox)");
                tdcpStatus.ForeColor = Color.DarkOrange;
            }
            else if (engine.EphemerisCount == 0)
            {
                tdcpStatus.Text = engine.Format + ": " + Tr("Carrier phase comes, but no ephemerides yet") + "\n" +
                    Tr("Turn on the ephemeris messages or RXM-SFRBX, or use an NTRIP caster that sends them");
                tdcpStatus.ForeColor = Color.DarkOrange;
            }
            else
            {
                var last = engine.Last;
                string lastText = last == null ? Tr("waiting for observations")
                    : last.Ok ? last.Sats + " " + Tr("satellites") + ", ±" + (last.RmsM * 1000).ToString("0.0") + " mm"
                    : last.Reason;
                int viaNtrip = engine.EphemerisFromCorrections;
                tdcpStatus.Text = engine.Format + "   " + Tr("Ephemerides") + ": " + engine.EphemerisCount +
                    (viaNtrip > 0 ? " (" + viaNtrip + " " + Tr("from NTRIP") + ")" : "") +
                    "\n" + Tr("Epochs") + ": " + engine.GoodEpochs + " / " + engine.Epochs + "   " + Tr("Last") + ": " + lastText;
                tdcpStatus.ForeColor = engine.Alive && last != null && last.Ok ? Color.ForestGreen : Color.DarkOrange;
            }
            bool examsOn = Properties.Settings.Default.setRtkBridge_Exams;
            if (mode > 0 && (!bridgeOn || !examsOn))
            {
                // TDCP learns only through the bridge's exams and works only in the bridge: say which one is off
                string missing = !bridgeOn ? Tr("RTK bridge") + ": " + Tr("Off") : "";
                if (!examsOn) missing += (missing.Length > 0 ? "   " : "") + Tr("Exams") + ": " + Tr("Off");
                tdcpStatus.Text = missing + "\n" + tdcpStatus.Text.Split('\n')[0];   // and what the receiver sends
                tdcpStatus.ForeColor = Color.DarkOrange;
            }
            int tdcpCount = mf.bridgeExams.Count(FormGPS.TdcpMethod);
            string tdcpLine = Tr("Exams") + ": " + tdcpCount;
            if (tdcpCount < CBridgeExams.MinExams) tdcpLine += " / " + CBridgeExams.MinExams;
            else
            {
                double t60 = mf.bridgeExams.P95(FormGPS.TdcpMethod, 1), t120 = mf.bridgeExams.P95(FormGPS.TdcpMethod, 2);
                tdcpLine += "   60 s: " + (double.IsNaN(t60) ? "-" : t60.ToString("0.0") + " cm") + "   120 s: " + (double.IsNaN(t120) ? "-" : t120.ToString("0.0") + " cm") + " (95%)";
            }
            bool trusted = mf.TdcpTrusted(mf.BridgeMethod);
            tdcpLine += "\n" + (mode == 2
                ? (mf.BridgeUsesTdcp ? Tr("In use now") : trusted ? Tr("Takes over at the next RTK loss") : Tr("Not proven better than dead reckoning yet"))
                : mode == 1 ? Tr("Learns only, never steers") : "");
            tdcpExams.Text = tdcpLine;

            ShowCompare();
        }
    }
}
