using AgLibrary.Logging;
using AgOpenGPS.Controls;
using AgOpenGPS.Core.Models;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Forms;
using AgOpenGPS.Helpers;
using AgOpenGPS.Properties;
using System;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AgOpenGPS
{
    public partial class FormSteer : Form
    {
        private readonly FormGPS mf = null;

        private bool toSend = false, isSA = false;
        private int counter = 0, secondCntr = 0, cntr;
        private vec3 startFix;
        private double diameter, steerAngleRight, dist;
        private int windowSizeState = 0;

        //Form stuff
        private static void TranslateComboItems(ComboBox box)
        {
            for (int i = 0; i < box.Items.Count; i++)
                box.Items[i] = AgLibrary.Localization.UiTranslator.TrText(box.Items[i].ToString());
        }

        public FormSteer(Form callingForm)
        {
            mf = callingForm as FormGPS;
            InitializeComponent();
            // the tab icons redrawn sharp (the designer's image lists are small 8 bit pictures)
            tabControl1.ImageList = SteerTabIcons.TuningList();
            tabSteerSettings.ImageList = SteerTabIcons.SettingsList();
            AddSmartMenu();
            BuildMpcTab();
            BuildAdaptive();
            // the mode button goes round three now
            label34.Text = TrM("Steering method");
            label34.Font = new Font(label34.Font.FontFamily, 12f);
            nudMaxCounts.Controls[0].Enabled = false;

            nudSnapDistance.Controls[0].Enabled = false;
            nudLineWidth.Controls[0].Enabled = false;
            nudGuidanceLookAhead.Controls[0].Enabled = false;
            nudGuidanceSpeedLimit.Controls[0].Enabled = false;
            nudMaxSteerSpeed.Controls[0].Enabled = false;
            nudMinSteerSpeed.Controls[0].Enabled = false;

            nudSnapDistance.Maximum = Math.Round(nudSnapDistance.Maximum / 2.54M);
            nudSnapDistance.Minimum = Math.Round(nudSnapDistance.Minimum / 2.54M);

            nudSnapDistance.Minimum = Math.Round(nudSnapDistance.Minimum / 2.54M);
            nudSnapDistance.Maximum = Math.Round(nudSnapDistance.Maximum / 2.54M);

            //translate
            this.Text = gStr.gsAutoSteerConfiguration;
            labelFast.Text = gStr.gsFast;
            labelSteerResponse.Text = gStr.gsSteerResponse;
            labelSlow.Text = gStr.gsSlow;
            labelIntegralPP.Text = gStr.gsIntegral;
            labelIntegralInfo.Text = gStr.gsIntegralInfo;
            labelSteerAngle.Text = gStr.gsSteerAngle;
            labelDiameter.Text = gStr.gsDiameter;
            labelDistance.Text = gStr.gsAgressiveness;
            labelHeading.Text = gStr.gsOvershootReduction;
            labelIntergralStanley.Text = gStr.gsIntegral;
            labelProportionalGain.Text = gStr.gsProportionalGain;
            labelMaxLimit.Text = gStr.gsMaxLimit;
            labelMinToMove.Text = gStr.gsMinToMove;
            labelWasZero.Text = gStr.gsWasZero;
            labelCountsPerDegree.Text = gStr.gsCountsPerDegree;
            labelAckermann.Text = gStr.gsAckermann;
            labelMaxSteerAngle.Text = gStr.gsMaxSteerAngle;
            labelDeadzone.Text = gStr.gsDeadzone;
            labelHeadingDegree.Text = gStr.gsHeading;
            labelOnDelay.Text = gStr.gsOnDelay;
            labelSpeedFactor.Text = gStr.gsSpeedFactor;
            labelAcquireFactor.Text = gStr.gsAcquireFactor;
            labelAcquireDescription.Text = $"{gStr.gsAcquire} = {gStr.gsFactor} * {gStr.gsHold}";
            labelDist.Text = gStr.gsDistance;
            labelAcquire2.Text = gStr.gsAcquire;
            labelHold.Text = gStr.gsHold;

            //translate pop-out
            labelEncoder.Text = gStr.gsTurnSensor;
            labelTurnSensor.Text = gStr.gsTurnSensor;
            labelPressureTurnSensor.Text = gStr.gsPressureTurnSensor;
            labelCurrentTurnSensor.Text = gStr.gsCurrentTurnSensor;
            labelInvertWas.Text = gStr.gsInvertWas;
            labelInvertMotor.Text = gStr.gsInvertMotor;
            labelInvertRelays.Text = gStr.gsInvertRelays;
            labelMotorDriver.Text = gStr.gsMotorDriver;
            labelADConverter.Text = gStr.gsADConverter;
            labelIMUAxis.Text = gStr.gsIMUAxis;
            labelSteerEnable.Text = gStr.gsSteerEnable;
            labelSteerDescription.Text = $"{gStr.gsButton} - {gStr.gsButtonDescription}\n{gStr.gsSwitch} - {gStr.gsSwitchDescription}";
            labelUturnCompensation.Text = gStr.gsUturnCompensation;
            labelSideHill.Text = gStr.gsSideHillComp;
            labelSteerInReverse.Text = gStr.gsSteerInReverse;
            labelManualTurns.Text = gStr.gsManualTurns;
            labelMinSpeed.Text = gStr.gsMinSpeed;
            labelMaxSpeed.Text = gStr.gsMaxSpeed;
            labelLineWidth.Text = gStr.gsLineWidth;
            labelNudgeDistance.Text = gStr.gsNudgeDistance;
            labelNextGuidanceLine.Text = gStr.gsNextGuidanceLine;
            labelCmPix.Text = $"{gStr.gsCm} -> {gStr.gsPixel}";
            labelOnOff.Text = $"{gStr.gsOn}/{gStr.gsOff}";
            labelLightbar.Text = gStr.gsLightbar;
            labelSteerBar.Text = gStr.gsSteerBar;
            labelWizard.Text = gStr.gsWizard;
            labelReset.Text = gStr.gsReset;
            labelSendAndSave.Text = gStr.gsSendAndSave;

            this.Width = 388;
            this.Height = 490;
        }

        private void FormSteer_Load(object sender, EventArgs e)
        {
            mf.vehicle.goalPointLookAheadHold = Properties.ToolSettings.Default.setVehicle_goalPointLookAheadHold;
            cboxSteerInReverse.Checked = Properties.VehicleSettings.Default.setAS_isSteerInReverse;

            btnStanleyPure.Image = FormGPS.SteerModeImage(mf.SteerMode);

            if (mf.isStanleyUsed)
            {
                tabControl1.TabPages.Remove(tabPP);
                tabControl1.TabPages.Remove(tabPPAdv);
                this.tabControl1.ItemSize = new System.Drawing.Size(105, 48);

            }
            else
            {
                tabControl1.TabPages.Remove(tabStan);
                this.tabControl1.ItemSize = new System.Drawing.Size(89, 48);
            }
            ShowSteerMode();   // MPC or adaptive pure pursuit: their own tabs; the adaptive switch with pure pursuit

            Location = Properties.Settings.Default.setWindow_steerSettingsLocation;
            //WAS Zero, CPD
            hsbarWasOffset.ValueChanged -= hsbarSteerAngleSensorZero_ValueChanged;
            hsbarCountsPerDegree.ValueChanged -= hsbarCountsPerDegree_ValueChanged;

            hsbarWasOffset.Value = Clamp(hsbarWasOffset, Properties.VehicleSettings.Default.setAS_wasOffset);
            wasZeroKnown = hsbarWasOffset.Value;
            hsbarCountsPerDegree.Value = Clamp(hsbarCountsPerDegree, Properties.VehicleSettings.Default.setAS_countsPerDegree);

            cpdKnown = hsbarCountsPerDegree.Value;
            lblCountsPerDegree.Text = hsbarCountsPerDegree.Value.ToString();
            lblSteerAngleSensorZero.Text = (hsbarWasOffset.Value / (double)(hsbarCountsPerDegree.Value)).ToString("N2");

            hsbarWasOffset.ValueChanged += hsbarSteerAngleSensorZero_ValueChanged;
            hsbarCountsPerDegree.ValueChanged += hsbarCountsPerDegree_ValueChanged;

            hsbarAckerman.ValueChanged -= hsbarAckerman_ValueChanged;
            hsbarAckerman.Value = Clamp(hsbarAckerman, Properties.VehicleSettings.Default.setAS_ackerman);
            ackermannKnown = hsbarAckerman.Value;
            lblAckerman.Text = hsbarAckerman.Value.ToString();
            hsbarAckerman.ValueChanged += hsbarAckerman_ValueChanged;

            //min pwm, kP
            hsbarMinPWM.ValueChanged -= hsbarMinPWM_ValueChanged;
            hsbarProportionalGain.ValueChanged -= hsbarProportionalGain_ValueChanged;

            hsbarMinPWM.Value = Clamp(hsbarMinPWM, Properties.VehicleSettings.Default.setAS_minSteerPWM);
            lblMinPWM.Text = hsbarMinPWM.Value.ToString();

            hsbarProportionalGain.Value = Clamp(hsbarProportionalGain, Properties.VehicleSettings.Default.setAS_Kp);
            lblProportionalGain.Text = hsbarProportionalGain.Value.ToString();

            hsbarMinPWM.ValueChanged += hsbarMinPWM_ValueChanged;
            hsbarProportionalGain.ValueChanged += hsbarProportionalGain_ValueChanged;

            //low steer, high steer
            //hsbarLowSteerPWM.ValueChanged -= hsbarLowSteerPWM_ValueChanged;
            hsbarHighSteerPWM.ValueChanged -= hsbarHighSteerPWM_ValueChanged;

            //hsbarLowSteerPWM.Value = Properties.VehicleSettings.Default.setAS_lowSteerPWM;
            //lblLowSteerPWM.Text = hsbarLowSteerPWM.Value.ToString();

            hsbarHighSteerPWM.Value = Clamp(hsbarHighSteerPWM, Properties.VehicleSettings.Default.setAS_highSteerPWM);
            lblHighSteerPWM.Text = hsbarHighSteerPWM.Value.ToString();

            //hsbarLowSteerPWM.ValueChanged += hsbarLowSteerPWM_ValueChanged;
            hsbarHighSteerPWM.ValueChanged += hsbarHighSteerPWM_ValueChanged;

            hsbarMaxSteerAngle.Value = Clamp(hsbarMaxSteerAngle, (Int16)Properties.VehicleSettings.Default.setVehicle_maxSteerAngle);
            lblMaxSteerAngle.Text = hsbarMaxSteerAngle.Value.ToString();

            mf.vehicle.stanleyDistanceErrorGain = Properties.ToolSettings.Default.stanleyDistanceErrorGain;
            hsbarStanleyGain.Value = Clamp(hsbarStanleyGain, SteerBar.ToBar(mf.vehicle.stanleyDistanceErrorGain, 10));
            lblStanleyGain.Text = mf.vehicle.stanleyDistanceErrorGain.ToString();

            mf.vehicle.stanleyHeadingErrorGain = Properties.ToolSettings.Default.stanleyHeadingErrorGain;
            hsbarHeadingErrorGain.Value = Clamp(hsbarHeadingErrorGain, SteerBar.ToBar(mf.vehicle.stanleyHeadingErrorGain, 10));
            lblHeadingErrorGain.Text = mf.vehicle.stanleyHeadingErrorGain.ToString();

            mf.vehicle.stanleyIntegralGainAB = Properties.ToolSettings.Default.stanleyIntegralGainAB;
            hsbarIntegral.Value = Clamp(hsbarIntegral, SteerBar.ToBar(Properties.ToolSettings.Default.stanleyIntegralGainAB, 100));
            lblIntegralPercent.Text = hsbarIntegral.Value.ToString();

            mf.vehicle.purePursuitIntegralGain = Properties.ToolSettings.Default.purePursuitIntegralGainAB;
            hsbarIntegralPurePursuit.Value = Clamp(hsbarIntegralPurePursuit, SteerBar.ToBar(Properties.ToolSettings.Default.purePursuitIntegralGainAB, 100));
            lblPureIntegral.Text = hsbarIntegralPurePursuit.Value.ToString();

            mf.gyd.sideHillCompFactor = Properties.VehicleSettings.Default.setAS_sideHillComp;
            hsbarSideHillComp.Value = Clamp(hsbarSideHillComp, SteerBar.ToBar(Properties.VehicleSettings.Default.setAS_sideHillComp, 100));

            mf.vehicle.goalPointLookAheadHold = Properties.ToolSettings.Default.setVehicle_goalPointLookAheadHold;
            hsbarHoldLookAhead.Value = Clamp(hsbarHoldLookAhead, SteerBar.ToBar(mf.vehicle.goalPointLookAheadHold, 10));
            lblHoldLookAhead.Text = mf.vehicle.goalPointLookAheadHold.ToString();

            hsbarLookAheadMult.Value = Clamp(hsbarLookAheadMult, SteerBar.ToBar(Properties.ToolSettings.Default.setVehicle_goalPointLookAheadMult, 10));
            lblLookAheadMult.Text = mf.vehicle.goalPointLookAheadMult.ToString();

            hsbarAcquireFactor.Value = Clamp(hsbarAcquireFactor, SteerBar.ToBar(Properties.ToolSettings.Default.setVehicle_goalPointAcquireFactor, 100));
            lblAcquireFactor.Text = mf.vehicle.goalPointAcquireFactor.ToString();

            lblAcquirePP.Text = (mf.vehicle.goalPointLookAheadHold * mf.vehicle.goalPointAcquireFactor).ToString("N1");

            hsbarUTurnCompensation.Value = Clamp(hsbarUTurnCompensation, SteerBar.ToBar(Properties.ToolSettings.Default.setAS_uTurnCompensation, 10));
            lblUTurnCompensation.Text = (hsbarUTurnCompensation.Value - 10).ToString();

            //make sure free drive is off
            btnFreeDrive.Image = Properties.Resources.SteerDriveOff;
            mf.vehicle.isInFreeDriveMode = false;
            btnSteerAngleDown.Enabled = false;
            btnSteerAngleUp.Enabled = false;
            mf.vehicle.driveFreeSteerAngle = 0;

            //nudDeadZoneDistance.Value = (decimal)((double)(Properties.ToolSettings.Default.setAS_deadZoneDistance)/10);
            nudDeadZoneHeading.Value = (decimal)((double)(Properties.ToolSettings.Default.setAS_deadZoneHeading) / 100);
            nudDeadZoneDelay.Value = (decimal)(mf.vehicle.deadZoneDelay);

            toSend = false;

            int sett = Properties.VehicleSettings.Default.setArdSteer_setting0;

            if ((sett & 1) == 0) chkInvertWAS.Checked = false;
            else chkInvertWAS.Checked = true;

            if ((sett & 2) == 0) chkSteerInvertRelays.Checked = false;
            else chkSteerInvertRelays.Checked = true;

            if ((sett & 4) == 0) chkInvertSteer.Checked = false;
            else chkInvertSteer.Checked = true;

            TranslateComboItems(cboxConv);

            TranslateComboItems(cboxMotorDrive);

            TranslateComboItems(cboxSteerEnable);


            if ((sett & 8) == 0) cboxConv.Text = AgLibrary.Localization.UiTranslator.TrText("Differential");
            else cboxConv.Text = AgLibrary.Localization.UiTranslator.TrText("Single");

            if ((sett & 16) == 0) cboxMotorDrive.Text = AgLibrary.Localization.UiTranslator.TrText("IBT2");
            else cboxMotorDrive.Text = AgLibrary.Localization.UiTranslator.TrText("Cytron");

            if ((sett & 32) == 32) cboxSteerEnable.Text = AgLibrary.Localization.UiTranslator.TrText("Switch");
            else if ((sett & 64) == 64) cboxSteerEnable.Text = AgLibrary.Localization.UiTranslator.TrText("Button");
            else cboxSteerEnable.Text = AgLibrary.Localization.UiTranslator.TrText("None");

            if ((sett & 128) == 0) cboxEncoder.Checked = false;
            else cboxEncoder.Checked = true;

            nudMaxCounts.Value = (decimal)Properties.VehicleSettings.Default.setArdSteer_maxPulseCounts;
            hsbarSensor.Value = Clamp(hsbarSensor, (int)Properties.VehicleSettings.Default.setArdSteer_maxPulseCounts);
            lblhsbarSensor.Text = ((int)((double)hsbarSensor.Value * 0.3921568627)).ToString() + "%";

            sett = Properties.VehicleSettings.Default.setArdSteer_setting1;

            if ((sett & 1) == 0) cboxDanfoss.Checked = false;
            else cboxDanfoss.Checked = true;

            if ((sett & 8) == 0) cboxXY.Text = "X";
            else cboxXY.Text = "Y";

            if ((sett & 2) == 0) cboxPressureSensor.Checked = false;
            else cboxPressureSensor.Checked = true;

            if ((sett & 4) == 0) cboxCurrentSensor.Checked = false;
            else cboxCurrentSensor.Checked = true;

            if (cboxEncoder.Checked)
            {
                cboxPressureSensor.Checked = false;
                cboxCurrentSensor.Checked = false;
                labelTurnSensor.Visible = true;
                lblPercentFS.Visible = true;
                nudMaxCounts.Visible = true;
                pbarSensor.Visible = false;
                hsbarSensor.Visible = false;
                lblhsbarSensor.Visible = false;
                labelTurnSensor.Text = gStr.gsEncoderCounts;
            }
            else if (cboxPressureSensor.Checked)
            {
                cboxEncoder.Checked = false;
                cboxCurrentSensor.Checked = false;
                labelTurnSensor.Visible = true;
                lblPercentFS.Visible = true;
                nudMaxCounts.Visible = false;
                pbarSensor.Visible = true;
                hsbarSensor.Visible = true;
                lblhsbarSensor.Visible = true;

                labelTurnSensor.Text = "Off at %";
            }
            else if (cboxCurrentSensor.Checked)
            {
                cboxPressureSensor.Checked = false;
                cboxEncoder.Checked = false;
                labelTurnSensor.Visible = true;
                lblPercentFS.Visible = true;
                nudMaxCounts.Visible = false;
                pbarSensor.Visible = true;
                hsbarSensor.Visible = true;
                lblhsbarSensor.Visible = true;

                labelTurnSensor.Text = "Off at %";
            }
            else
            {
                cboxPressureSensor.Checked = false;
                cboxCurrentSensor.Checked = false;
                cboxEncoder.Checked = false;
                labelTurnSensor.Visible = false;
                lblPercentFS.Visible = false;
                nudMaxCounts.Visible = false;
                pbarSensor.Visible = false;
                hsbarSensor.Visible = false;
                lblhsbarSensor.Visible = false;
            }

            if (!ScreenHelper.IsOnScreen(Bounds))
            {
                Top = 0;
                Left = 0;
            }

            if (mf.isLightBarNotSteerBar) rbtnLightBar.Checked = true;
            else rbtnSteerBar.Checked = true;

            // Start Smart WAS Calibration data collection (fully automatic tuning keeps what it has learnt)
            if (!mf.SteerAutoOn) mf.smartWAS.Reset();
            mf.smartWAS.Start();
        }

        private void FormSteer_FormClosing(object sender, FormClosingEventArgs e)
        {
            // the smart features work through these settings' bars: they close with them
            steerClosing = true;
            if (smartFeatures != null && !smartFeatures.IsDisposed) smartFeatures.Close();

            // Stop Smart WAS Calibration data collection (it goes on in the background for fully automatic tuning)
            if (!mf.SteerAutoOn) mf.smartWAS.Stop();

            mf.vehicle.isInFreeDriveMode = false;

            Properties.ToolSettings.Default.setVehicle_goalPointLookAheadHold = mf.vehicle.goalPointLookAheadHold;
            Properties.ToolSettings.Default.setVehicle_goalPointLookAheadMult = mf.vehicle.goalPointLookAheadMult;
            Properties.ToolSettings.Default.setVehicle_goalPointAcquireFactor = mf.vehicle.goalPointAcquireFactor;

            Properties.ToolSettings.Default.stanleyHeadingErrorGain = mf.vehicle.stanleyHeadingErrorGain;
            Properties.ToolSettings.Default.stanleyDistanceErrorGain = mf.vehicle.stanleyDistanceErrorGain;
            Properties.ToolSettings.Default.stanleyIntegralGainAB = mf.vehicle.stanleyIntegralGainAB;
            Properties.ToolSettings.Default.purePursuitIntegralGainAB = mf.vehicle.purePursuitIntegralGain;
            Properties.VehicleSettings.Default.setVehicle_maxSteerAngle = mf.vehicle.maxSteerAngle;

            Properties.VehicleSettings.Default.setAS_countsPerDegree = mf.p_252.pgn[mf.p_252.countsPerDegree] = unchecked((byte)hsbarCountsPerDegree.Value);
            Properties.VehicleSettings.Default.setAS_ackerman = mf.p_252.pgn[mf.p_252.ackerman] = unchecked((byte)hsbarAckerman.Value);

            Properties.VehicleSettings.Default.setAS_wasOffset = hsbarWasOffset.Value;
            mf.p_252.pgn[mf.p_252.wasOffsetHi] = unchecked((byte)(hsbarWasOffset.Value >> 8));
            mf.p_252.pgn[mf.p_252.wasOffsetLo] = unchecked((byte)(hsbarWasOffset.Value));

            Properties.VehicleSettings.Default.setAS_highSteerPWM = mf.p_252.pgn[mf.p_252.highPWM] = unchecked((byte)hsbarHighSteerPWM.Value);
            Properties.VehicleSettings.Default.setAS_lowSteerPWM = mf.p_252.pgn[mf.p_252.lowPWM] = unchecked((byte)(hsbarHighSteerPWM.Value / 3));
            Properties.VehicleSettings.Default.setAS_Kp = mf.p_252.pgn[mf.p_252.gainProportional] = unchecked((byte)hsbarProportionalGain.Value);
            Properties.VehicleSettings.Default.setAS_minSteerPWM = mf.p_252.pgn[mf.p_252.minPWM] = unchecked((byte)hsbarMinPWM.Value);

            Properties.ToolSettings.Default.setAS_deadZoneHeading = mf.vehicle.deadZoneHeading;
            Properties.ToolSettings.Default.setAS_deadZoneDelay = mf.vehicle.deadZoneDelay;

            Properties.VehicleSettings.Default.setAS_ModeXTE = mf.vehicle.modeXTE;
            Properties.VehicleSettings.Default.setAS_ModeTime = mf.vehicle.modeTime;

            Properties.Settings.Default.setWindow_steerSettingsLocation = Location;

            Properties.ToolSettings.Default.setAS_uTurnCompensation = mf.vehicle.uturnCompensation;

            // Do not persist settings in Easy Drive mode
            if (!mf.isEasyDriveMode)
            {
                mf.SaveHybridBiasForSwitch();   // a hand-moved zero shifted the offset: both are kept together
                Properties.VehicleSettings.Default.Save();
                Properties.ToolSettings.Default.Save();
                Properties.Settings.Default.Save();
            }
        }

        private void Timer1_Tick(object sender, EventArgs e)
        {
            if (tabMpc != null && tabControl1.SelectedTab == tabMpc) ShowMpcValues();
            if (tabAdaptive != null && tabControl1.SelectedTab == tabAdaptive) ShowAdaptiveValues();
            if (isSA)
            {
                //bool isSame = Math.PI - Math.Abs(Math.Abs(cH - mf.gpsHeading) - Math.PI) < (glm.PIBy2+0.1);
                dist = glm.Distance(startFix, mf.pivotAxlePos);
                cntr++;
                if (dist > diameter)
                {
                    diameter = dist;
                    cntr = 0;
                }
                lblDiameter.Text = diameter.ToString("N2") + " m";

                if (cntr > 9)
                {
                    steerAngleRight = Math.Atan(mf.vehicle.VehicleConfig.Wheelbase / ((diameter - mf.vehicle.VehicleConfig.TrackWidth * 0.5) / 2));
                    steerAngleRight = glm.toDegrees(steerAngleRight);
                    //steerAngleLeft = Math.Atan(mf.vehicle.wheelbase / (diameter / 2 ));
                    //steerAngleLeft = glm.toDegrees(steerAngleLeft);

                    ShowSteerAngleValue(steerAngleRight.ToString("N1") + "\u00B0");
                    //lblCalcSteerAngleOuter.Text = steerAngleLeft.ToString("N1") + "\u00B0";
                    lblDiameter.Text = diameter.ToString("N2") + " m";
                    btnStartSA.Image = Properties.Resources.BoundaryRecord;
                    isSA = false;
                }
            }

            double actAng = mf.mc.actualSteerAngleDegrees * 5;
            if (actAng > 0)
            {
                if (actAng > 49) actAng = 49;
                CExtensionMethods.SetProgressNoAnimation(pbarRight, (int)actAng);
                pbarLeft.Value = 0;
            }
            else
            {
                if (actAng < -49) actAng = -49;
                pbarRight.Value = 0;
                CExtensionMethods.SetProgressNoAnimation(pbarLeft, (int)-actAng);
            }

            lblSteerAngle.Text = mf.SetSteerAngle;
            lblSteerAngleActual.Text = mf.mc.actualSteerAngleDegrees.ToString("N1") + "\u00B0";
            lblActualSteerAngleUpper.Text = lblSteerAngleActual.Text;
            double err = (mf.mc.actualSteerAngleDegrees - mf.guidanceLineSteerAngle * 0.01);
            lblError.Text = Math.Abs(err).ToString("N1") + "\u00B0";
            if (err > 0) lblError.ForeColor = Color.Red;
            else lblError.ForeColor = mf.isDay ? Color.DarkGreen : Color.LimeGreen;

            lblAV_Act.Text = mf.actAngVel.ToString("N1");
            lblAV_Set.Text = mf.setAngVel.ToString("N1");

            lblPWMDisplay.Text = mf.mc.pwmDisplay.ToString();

            counter++;

            if (toSend && counter > 4)
            {
                mf.p_252.pgn[mf.p_252.countsPerDegree] = unchecked((byte)hsbarCountsPerDegree.Value);
                mf.p_252.pgn[mf.p_252.ackerman] = unchecked((byte)hsbarAckerman.Value);

                mf.p_252.pgn[mf.p_252.wasOffsetHi] = unchecked((byte)(hsbarWasOffset.Value >> 8));
                mf.p_252.pgn[mf.p_252.wasOffsetLo] = unchecked((byte)(hsbarWasOffset.Value));

                mf.p_252.pgn[mf.p_252.highPWM] = unchecked((byte)hsbarHighSteerPWM.Value);
                mf.p_252.pgn[mf.p_252.lowPWM] = unchecked((byte)(hsbarHighSteerPWM.Value / 3));
                mf.p_252.pgn[mf.p_252.gainProportional] = unchecked((byte)hsbarProportionalGain.Value);
                mf.p_252.pgn[mf.p_252.minPWM] = unchecked((byte)hsbarMinPWM.Value);
                // the speed dependent Kp works from the settings: they get the bars, and it sends its Kp again after this
                PutBarsInSettings();
                mf.SendSpeedKpAgain();

                mf.SendPgnToLoop(mf.p_252.pgn);
                toSend = false;
                counter = 0;
            }

            if (secondCntr++ > 2)
            {
                secondCntr = 0;

                if (tabControl1.SelectedTab == tabPPAdv)
                {
                    lblHoldAdv.Text = mf.vehicle.goalPointLookAheadHold.ToString("N1");
                    lblAcqAdv.Text = (mf.vehicle.goalPointLookAheadHold * mf.vehicle.goalPointAcquireFactor).ToString("N1");
                    lblDistanceAdv.Text = mf.vehicle.goalDistance.ToString("N1");
                    lblAcquirePP.Text = lblAcqAdv.Text;
                }
                //else if (tabControl1.SelectedTab == tabPP)
                //{
                //    lblHoldAdv.Text = mf.vehicle.goalPointLookAheadHold.ToString("N1");
                //    lblAcqAdv.Text = (mf.vehicle.goalPointLookAheadHold * mf.vehicle.goalPointAcquireFactor).ToString("N1");
                //    lblDistanceAdv.Text = mf.vehicle.goalDistance.ToString("N1");
                //}
            }

            //if (hsbarMinPWM.Value > hsbarLowSteerPWM.Value) lblMinPWM.ForeColor = Color.OrangeRed;
            //else lblMinPWM.ForeColor = SystemColors.ControlText;

            if (mf.mc.sensorData != -1)
            {
                if (mf.mc.sensorData < 0 || mf.mc.sensorData > 255) mf.mc.sensorData = 0;
                CExtensionMethods.SetProgressNoAnimation(pbarSensor, mf.mc.sensorData);
                if (nudMaxCounts.Visible == false)
                    lblPercentFS.Text = ((int)((double)mf.mc.sensorData * 0.3921568627)).ToString() + "%";
                else
                    lblPercentFS.Text = mf.mc.sensorData.ToString();
            }

            // Update Smart WAS Calibration status
            UpdateSmartWASStatus();
        }

        #region Tab Sensors

        private void EnableAlert_Click(object sender, EventArgs e)
        {
            pboxSendSteer.Visible = true;
            btnClose.Enabled = false;

            if (sender is CheckBox checkbox)
            {
                if (checkbox.Name == "cboxEncoder" || checkbox.Name == "cboxPressureSensor"
                    || checkbox.Name == "cboxCurrentSensor")
                {
                    if (!checkbox.Checked)
                    {
                        cboxPressureSensor.Checked = false;
                        cboxCurrentSensor.Checked = false;
                        cboxEncoder.Checked = false;
                        labelTurnSensor.Visible = false;
                        lblPercentFS.Visible = false;
                        nudMaxCounts.Visible = false;
                        pbarSensor.Visible = false;
                        hsbarSensor.Visible = false;
                        lblhsbarSensor.Visible = false;
                        return;
                    }

                    if (checkbox == cboxPressureSensor)
                    {
                        cboxEncoder.Checked = false;
                        cboxCurrentSensor.Checked = false;
                        labelTurnSensor.Visible = true;
                        lblPercentFS.Visible = true;
                        nudMaxCounts.Visible = false;
                        pbarSensor.Visible = true;
                        labelTurnSensor.Text = "Off at %";
                        hsbarSensor.Visible = true;
                        lblhsbarSensor.Visible = true;
                    }
                    else if (checkbox == cboxCurrentSensor)
                    {
                        cboxPressureSensor.Checked = false;
                        cboxEncoder.Checked = false;
                        labelTurnSensor.Visible = true;
                        lblPercentFS.Visible = true;
                        nudMaxCounts.Visible = false;
                        hsbarSensor.Visible = true;
                        pbarSensor.Visible = true;
                        labelTurnSensor.Text = "Off at %";
                        lblhsbarSensor.Visible = true;
                    }
                    else if (checkbox == cboxEncoder)
                    {
                        cboxPressureSensor.Checked = false;
                        cboxCurrentSensor.Checked = false;
                        labelTurnSensor.Visible = true;
                        lblPercentFS.Visible = false;
                        nudMaxCounts.Visible = true;
                        pbarSensor.Visible = false;
                        hsbarSensor.Visible = false;
                        lblhsbarSensor.Visible = false;
                        labelTurnSensor.Text = gStr.gsEncoderCounts;
                    }
                }
            }
        }

        private void nudMaxCounts_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                pboxSendSteer.Visible = true;
                btnClose.Enabled = false;

            }
        }

        private void hsbarSensor_Scroll(object sender, ScrollEventArgs e)
        {
            pboxSendSteer.Visible = true;
            btnClose.Enabled = false;
            lblhsbarSensor.Text = ((int)((double)hsbarSensor.Value * 0.3921568627)).ToString() + "%";
        }

        #endregion


        #region Tab Settings

        private void tabSettings_Enter(object sender, EventArgs e)
        {
            cboxSteerInReverse.Checked = Properties.VehicleSettings.Default.setAS_isSteerInReverse;

            btnStanleyPure.Image = FormGPS.SteerModeImage(mf.SteerMode);
        }

        private void tabSettings_Leave(object sender, EventArgs e)
        {
            Properties.VehicleSettings.Default.setAS_isSteerInReverse = cboxSteerInReverse.Checked;
            if (!mf.isEasyDriveMode) Properties.VehicleSettings.Default.Save();
        }

        private void hsbarUTurnCompensation_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.uturnCompensation = SteerBar.FromBar(hsbarUTurnCompensation.Value, 10);
            lblUTurnCompensation.Text = (hsbarUTurnCompensation.Value - 10).ToString();
        }

        private void cboxSteerInReverse_Click(object sender, EventArgs e)
        {
            Properties.VehicleSettings.Default.setAS_isSteerInReverse = cboxSteerInReverse.Checked;
            mf.isSteerInReverse = cboxSteerInReverse.Checked;
        }

        private void hsbarSideHillComp_ValueChanged(object sender, EventArgs e)
        {
            double deg = SteerBar.FromBar(hsbarSideHillComp.Value, 100);
            lblSideHillComp.Text = (deg.ToString("N2") + "\u00B0");
            Properties.VehicleSettings.Default.setAS_sideHillComp = deg;
            mf.gyd.sideHillCompFactor = deg;
        }

        private void btnStanleyPure_Click(object sender, EventArgs e)
        {
            // pure pursuit, Stanley, MPC (model predictive) and round again
            mf.NextSteerMode();
            if (!mf.isEasyDriveMode) Properties.VehicleSettings.Default.Save();
            ShowSteerMode();
        }

        // the mode's picture and its tabs (also when the smart features changed the mode)
        private void ShowSteerMode()
        {
            btnStanleyPure.Image = FormGPS.SteerModeImage(mf.SteerMode);

            tabControl1.TabPages.Remove(tabPP);
            tabControl1.TabPages.Remove(tabPPAdv);
            tabControl1.TabPages.Remove(tabGain);
            tabControl1.TabPages.Remove(tabSteer);
            tabControl1.TabPages.Remove(tabStan);
            tabControl1.TabPages.Remove(tabMpc);
            tabControl1.TabPages.Remove(tabAdaptive);

            // the adaptive switch only goes with pure pursuit
            bool pure = mf.PurePursuitSteers;
            labelAdaptive.Visible = cboxAdaptive.Visible = pure;
            cboxAdaptive.Checked = mf.AdaptivePpOn;

            if (mf.isStanleyUsed)
            {
                this.tabControl1.ItemSize = new System.Drawing.Size(105, 48);
                tabControl1.TabPages.Add(tabStan);
                tabControl1.TabPages.Add(tabGain);
                tabControl1.TabPages.Add(tabSteer);
            }
            else if (mf.isMpcUsed || mf.isLqrUsed || mf.isHybridUsed)
            {
                // MPC has no look-ahead or integral: its own tab with its style and what it knows
                ShowMpcValues();
                this.tabControl1.ItemSize = new System.Drawing.Size(105, 48);
                tabControl1.TabPages.Add(tabMpc);
                tabControl1.TabPages.Add(tabGain);
                tabControl1.TabPages.Add(tabSteer);
            }
            else
            {
                tabControl1.TabPages.Add(tabPP);
                if (mf.AdaptivePpOn)
                {
                    ShowAdaptiveValues();
                    tabControl1.TabPages.Add(tabAdaptive);
                }
                tabControl1.TabPages.Add(tabGain);
                tabControl1.TabPages.Add(tabSteer);
                tabControl1.TabPages.Add(tabPPAdv);

                // five tabs share the width when the adaptive one is there
                this.tabControl1.ItemSize = new System.Drawing.Size(mf.AdaptivePpOn ? 71 : 89, 48);
            }
        }

        #endregion


        #region Alarms Tab

        private void tabAlarm_Enter(object sender, EventArgs e)
        {
            if (mf.isMetric)
            {
                nudMaxSteerSpeed.Value = (decimal)(Properties.VehicleSettings.Default.setAS_maxSteerSpeed);
                nudMinSteerSpeed.Value = (decimal)(Properties.VehicleSettings.Default.setAS_minSteerSpeed);
                nudGuidanceSpeedLimit.Value = (decimal)Properties.VehicleSettings.Default.setAS_functionSpeedLimit;
                label160.Text = label163.Text = label166.Text = "kmh";
            }
            else
            {
                nudMaxSteerSpeed.Value = (decimal)Speed.KmhToMph(Properties.VehicleSettings.Default.setAS_maxSteerSpeed);
                nudMinSteerSpeed.Value = (decimal)Speed.KmhToMph(Properties.VehicleSettings.Default.setAS_minSteerSpeed);
                nudGuidanceSpeedLimit.Value = (decimal)Speed.KmhToMph(Properties.VehicleSettings.Default.setAS_functionSpeedLimit);
                label160.Text = label163.Text = label166.Text = "mph";
            }

            label20.Text = mf.unitsInCm;
        }

        private void tabAlarm_Leave(object sender, EventArgs e)
        {
            if (!mf.isEasyDriveMode) Properties.Settings.Default.Save();
        }


        private void nudMinSteerSpeed_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                Properties.VehicleSettings.Default.setAS_minSteerSpeed = ((double)nudMinSteerSpeed.Value);
                if (!mf.isMetric) Properties.VehicleSettings.Default.setAS_minSteerSpeed = Speed.MphToKmh(Properties.VehicleSettings.Default.setAS_minSteerSpeed);
                mf.vehicle.minSteerSpeed = Properties.VehicleSettings.Default.setAS_minSteerSpeed;
            }
        }

        private void nudMaxSteerSpeed_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                Properties.VehicleSettings.Default.setAS_maxSteerSpeed = ((double)nudMaxSteerSpeed.Value);
                if (!mf.isMetric) Properties.VehicleSettings.Default.setAS_maxSteerSpeed = Speed.MphToKmh(Properties.VehicleSettings.Default.setAS_maxSteerSpeed);
                mf.vehicle.maxSteerSpeed = Properties.VehicleSettings.Default.setAS_maxSteerSpeed;
            }
        }

        private void nudGuidanceSpeedLimit_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                Properties.VehicleSettings.Default.setAS_functionSpeedLimit = ((double)nudGuidanceSpeedLimit.Value);
                if (!mf.isMetric) Properties.VehicleSettings.Default.setAS_functionSpeedLimit = Speed.MphToKmh(Properties.VehicleSettings.Default.setAS_functionSpeedLimit);
                mf.vehicle.functionSpeedLimit = Properties.VehicleSettings.Default.setAS_functionSpeedLimit;
            }
        }

        #endregion


        #region Tab On the Line

        private void tabOnTheLine_Enter(object sender, EventArgs e)
        {
            chkDisplayLightbar.Checked = mf.isLightbarOn;
            if (chkDisplayLightbar.Checked) { chkDisplayLightbar.Image = Resources.SwitchOn; }
            else { chkDisplayLightbar.Image = Resources.SwitchOff; }

            if (mf.isMetric)
            {
                nudSnapDistance.DecimalPlaces = 0;
                nudSnapDistance.Value = (int)Math.Round((double)Properties.ToolSettings.Default.setAS_snapDistance * mf.cm2CmOrIn);
            }
            else
            {
                nudSnapDistance.DecimalPlaces = 1;
                nudSnapDistance.Value = (decimal)Math.Round(((double)Properties.ToolSettings.Default.setAS_snapDistance * mf.cm2CmOrIn), 1, MidpointRounding.AwayFromZero);
            }

            nudGuidanceLookAhead.Value = (decimal)Properties.Settings.Default.setAS_guidanceLookAheadTime;

            nudLineWidth.Value = Properties.Settings.Default.setDisplay_lineWidth;

            nudcmPerPixel.Value = Properties.Settings.Default.setDisplay_lightbarCmPerPixel;

            label20.Text = mf.unitsInCm;
            label43.Text = mf.unitsInCm;
        }

        private void tabOnTheLine_Leave(object sender, EventArgs e)
        {
            if (!mf.isEasyDriveMode) Properties.Settings.Default.Save();
        }

        private void nudcmPerPixel_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                Properties.Settings.Default.setDisplay_lightbarCmPerPixel = ((int)nudcmPerPixel.Value);
                mf.lightbarCmPerPixel = Properties.Settings.Default.setDisplay_lightbarCmPerPixel;
            }
        }

        private void nudLineWidth_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                Properties.Settings.Default.setDisplay_lineWidth = (int)nudLineWidth.Value;
                mf.ABLine.lineWidth = Properties.Settings.Default.setDisplay_lineWidth;
            }
        }

        private void nudSnapDistance_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                Properties.ToolSettings.Default.setAS_snapDistance = ((double)nudSnapDistance.Value * mf.inOrCm2Cm);
                mf.ABLine.snapDistance = Properties.ToolSettings.Default.setAS_snapDistance;
            }
        }

        private void nudGuidanceLookAhead_Click(object sender, EventArgs e)
        {
            if (((NudlessNumericUpDown)sender).ShowKeypad(this))
            {
                Properties.Settings.Default.setAS_guidanceLookAheadTime = ((double)nudGuidanceLookAhead.Value);
                mf.guidanceLookAheadTime = Properties.Settings.Default.setAS_guidanceLookAheadTime;
            }
        }

        private void rbtnLightBar_Click(object sender, EventArgs e)
        {
            mf.isLightBarNotSteerBar = true;
            Properties.Settings.Default.setMenu_isLightbarNotSteerBar = mf.isLightBarNotSteerBar;
            if (!mf.isEasyDriveMode) Properties.Settings.Default.Save();
        }

        private void rbtnSteerBar_Click(object sender, EventArgs e)
        {
            mf.isLightBarNotSteerBar = false;
            Properties.Settings.Default.setMenu_isLightbarNotSteerBar = mf.isLightBarNotSteerBar;
            if (!mf.isEasyDriveMode) Properties.Settings.Default.Save();
        }

        private void chkDisplayLightbar_Click(object sender, EventArgs e)
        {
            if (chkDisplayLightbar.Checked) { chkDisplayLightbar.Image = Resources.SwitchOn; }
            else { chkDisplayLightbar.Image = Resources.SwitchOff; }

            Properties.Settings.Default.setMenu_isLightbarOn = chkDisplayLightbar.Checked;
            if (!mf.isEasyDriveMode) Properties.Settings.Default.Save();
            mf.isLightbarOn = chkDisplayLightbar.Checked;
        }

        #endregion


        //main first tabform 
        #region Gain

        private void hsbarMinPWM_ValueChanged(object sender, EventArgs e)
        {
            lblMinPWM.Text = unchecked((byte)hsbarMinPWM.Value).ToString();
            toSend = true;
            counter = 0;
        }

        private void hsbarProportionalGain_ValueChanged(object sender, EventArgs e)
        {
            lblProportionalGain.Text = unchecked((byte)hsbarProportionalGain.Value).ToString();
            toSend = true;
            counter = 0;
        }

        private void hsbarHighSteerPWM_ValueChanged(object sender, EventArgs e)
        {
            //if (hsbarLowSteerPWM.Value > hsbarHighSteerPWM.Value) hsbarLowSteerPWM.Value = hsbarHighSteerPWM.Value;
            lblHighSteerPWM.Text = unchecked((byte)hsbarHighSteerPWM.Value).ToString();
            toSend = true;
            counter = 0;
        }


        //private void hsbarLowSteerPWM_ValueChanged(object sender, EventArgs e)
        //{
        //    if (hsbarLowSteerPWM.Value > hsbarHighSteerPWM.Value) hsbarHighSteerPWM.Value = hsbarLowSteerPWM.Value;
        //    lblLowSteerPWM.Text = unchecked((byte)hsbarLowSteerPWM.Value).ToString();
        //    toSend = true;
        //    counter = 0;
        //}

        #endregion Gain

        #region Steer

        private void hsbarAckerman_ValueChanged(object sender, EventArgs e)
        {
            NoteSensorScale();
            lblAckerman.Text = unchecked((byte)hsbarAckerman.Value).ToString();
            toSend = true;
            counter = 0;
        }

        private void hsbarMaxSteerAngle_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.maxSteerAngle = hsbarMaxSteerAngle.Value;
            lblMaxSteerAngle.Text = hsbarMaxSteerAngle.Value.ToString();
        }

        private void hsbarCountsPerDegree_ValueChanged(object sender, EventArgs e)
        {
            NoteSensorScale();
            lblCountsPerDegree.Text = unchecked((byte)hsbarCountsPerDegree.Value).ToString();
            lblSteerAngleSensorZero.Text = (hsbarWasOffset.Value / (double)(hsbarCountsPerDegree.Value)).ToString("N2");
            toSend = true;
            counter = 0;
        }

        private void hsbarSteerAngleSensorZero_ValueChanged(object sender, EventArgs e)
        {
            // a zero moved by hand moves the hybrid offset back by the same angle (tuning that wrote it already did)
            int wasNow = hsbarWasOffset.Value;
            if (!wasZeroQuiet) mf.HandWasZeroChanged(wasZeroKnown, wasNow, unchecked((byte)hsbarCountsPerDegree.Value), hsbarAckerman.Value);
            wasZeroKnown = wasNow;
            lblSteerAngleSensorZero.Text = (hsbarWasOffset.Value / (double)(hsbarCountsPerDegree.Value)).ToString("N2");
            toSend = true;
            counter = 0;
        }

        // a scale moved by hand scales the hybrid offset with the reading (tuning that wrote it already did)
        private void NoteSensorScale()
        {
            int cpd = hsbarCountsPerDegree.Value, ackermann = hsbarAckerman.Value;
            if (!wasZeroQuiet) mf.HandWasScaleChanged(cpdKnown, cpd, ackermannKnown, ackermann);
            cpdKnown = cpd;
            ackermannKnown = ackermann;
        }

        private int cpdKnown, ackermannKnown;   // the scale the bars showed before the last change
        private int wasZeroKnown;      // the zero the bar showed before the last change
        private bool wasZeroQuiet;     // the bar is set from values already handled (no hybrid offset shift)

        private void SetWasBarQuietly(int counts)
        {
            wasZeroQuiet = true;
            try { hsbarWasOffset.Value = Clamp(hsbarWasOffset, counts); }
            finally { wasZeroQuiet = false; }
        }

        private void btnZeroWAS_Click(object sender, EventArgs e)
        {
            // the step that brings this reading to 0 the way the module applies it (Ackermann on the left side)
            int old = hsbarWasOffset.Value;
            int offset = old + CWasZeroMath.CountsToMove(mf.mc.actualSteerAngleDegrees, 0, hsbarCountsPerDegree.Value, hsbarAckerman.Value, mf.WasOffsetScale);
            if (Clamp(hsbarWasOffset, offset) != offset)
            {
                FormDialog.Show("Exceeded Range", "Excessive Steer Angle - Cannot Zero", DialogSeverity.Error);
                Log.EventWriter("Excessive Steer Angle, No Zero " + offset);
            }
            else
            {
                SetWasBarQuietly(offset);
                mf.WasZeroButton(old, offset, hsbarCountsPerDegree.Value, hsbarAckerman.Value);
            }
        }

        private System.Drawing.Font steerAngleValueFont;
        private int steerAngleValueLeft = -1;

        // The steer angle value also shows the "Drive Steady" instruction while the circle is recorded. The
        // instruction takes the whole row next to the record button (the "Steer Angle:" caption steps aside for it),
        // and a translation still too wide for that is written smaller instead of being cut off.
        private void ShowSteerAngleValue(string text, bool instruction = false)
        {
            Label value = lblCalcSteerAngleInner;
            if (steerAngleValueFont == null)
            {
                steerAngleValueFont = value.Font;
                steerAngleValueLeft = value.Left;
            }
            labelSteerAngle.Visible = !instruction;
            value.Left = instruction ? btnStartSA.Right + 10 : steerAngleValueLeft;
            value.Text = text;

            int room = value.Parent.ClientSize.Width - value.Left - 4;
            System.Drawing.Font font = steerAngleValueFont;
            float size = font.Size;
            while (size > 9f && TextRenderer.MeasureText(text, font).Width > room)
            {
                size -= 0.5f;
                if (!ReferenceEquals(font, steerAngleValueFont)) font.Dispose();
                font = new System.Drawing.Font(steerAngleValueFont.FontFamily, size, steerAngleValueFont.Style, steerAngleValueFont.Unit);
            }
            System.Drawing.Font old = value.Font;
            value.Font = font;
            if (!ReferenceEquals(old, steerAngleValueFont) && !ReferenceEquals(old, font)) old.Dispose();
        }

        private void btnStartSA_Click(object sender, EventArgs e)
        {
            if (!isSA)
            {
                isSA = true;
                startFix = mf.pivotAxlePos;
                dist = 0;
                diameter = 0;
                cntr = 0;
                btnStartSA.Image = Properties.Resources.boundaryStop;
                lblDiameter.Text = "0";
                ShowSteerAngleValue(AgLibrary.Localization.UiTranslator.TrText("Drive Steady"), true);
                //lblCalcSteerAngleOuter.Text = "Consistent Steering Angle!!";
            }
            else
            {
                isSA = false;
                ShowSteerAngleValue("0.0" + "\u00B0");
                //lblCalcSteerAngleOuter.Text = "0.0" + "\u00B0";
                btnStartSA.Image = Properties.Resources.BoundaryRecord;
            }
        }

        #endregion Steer

        # region Stanley

        private void hsbarStanleyGain_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.stanleyDistanceErrorGain = SteerBar.FromBar(hsbarStanleyGain.Value, 10);
            lblStanleyGain.Text = mf.vehicle.stanleyDistanceErrorGain.ToString();
        }

        private void hsbarHeadingErrorGain_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.stanleyHeadingErrorGain = SteerBar.FromBar(hsbarHeadingErrorGain.Value, 10);
            lblHeadingErrorGain.Text = mf.vehicle.stanleyHeadingErrorGain.ToString();
        }

        private void hsbarIntegral_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.stanleyIntegralGainAB = SteerBar.FromBar(hsbarIntegral.Value, 100);
            lblIntegralPercent.Text = hsbarIntegral.Value.ToString();
        }

        #endregion

        #region Pure

        private void hsbarHoldLookAhead_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.goalPointLookAheadHold = SteerBar.FromBar(hsbarHoldLookAhead.Value, 10);
            lblHoldLookAhead.Text = mf.vehicle.goalPointLookAheadHold.ToString();
            lblAcquirePP.Text = (mf.vehicle.goalPointLookAheadHold * mf.vehicle.goalPointAcquireFactor).ToString("N1");
        }

        private void hsbarIntegralPurePursuit_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.purePursuitIntegralGain = SteerBar.FromBar(hsbarIntegralPurePursuit.Value, 100);
            lblPureIntegral.Text = hsbarIntegralPurePursuit.Value.ToString();
        }

        private void hsbarLookAheadMult_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.goalPointLookAheadMult = SteerBar.FromBar(hsbarLookAheadMult.Value, 10);
            lblLookAheadMult.Text = mf.vehicle.goalPointLookAheadMult.ToString();
        }

        private void hsbarAcquireFactor_ValueChanged(object sender, EventArgs e)
        {
            mf.vehicle.goalPointAcquireFactor = SteerBar.FromBar(hsbarAcquireFactor.Value, 100);
            lblAcquireFactor.Text = mf.vehicle.goalPointAcquireFactor.ToString();
        }

        private void nudDeadZoneHeading_Click(object sender, EventArgs e)
        {
            ((NudlessNumericUpDown)sender).ShowKeypad(this);
            mf.vehicle.deadZoneHeading = (int)(nudDeadZoneHeading.Value * 100);
        }

        private void nudDeadZoneDelay_Click(object sender, EventArgs e)
        {
            ((NudlessNumericUpDown)sender).ShowKeypad(this);
            mf.vehicle.deadZoneDelay = (int)(nudDeadZoneDelay.Value);
        }

        private void expandWindow_Click(object sender, EventArgs e)
        {
            if (windowSizeState++ > 0) windowSizeState = 0;
            if (windowSizeState == 1)
            {
                this.Size = new System.Drawing.Size(918, 673);
                btnExpand.Image = Properties.Resources.ArrowLeft;
            }
            else if (windowSizeState == 0)
            {
                this.Size = new System.Drawing.Size(392, 492);
                btnExpand.Image = Properties.Resources.ArrowRight;
            }
        }


        #endregion

        #region Free Drive

        private void btnFreeDrive_Click(object sender, EventArgs e)
        {
            if (mf.vehicle.isInFreeDriveMode)
            {
                //turn OFF free drive mode
                btnFreeDrive.Image = Properties.Resources.SteerDriveOff;
                btnFreeDrive.BackColor = Color.FromArgb(50, 50, 70);
                mf.vehicle.isInFreeDriveMode = false;
                btnSteerAngleDown.Enabled = false;
                btnSteerAngleUp.Enabled = false;
                //hSBarFreeDrive.Value = 0;
                mf.vehicle.driveFreeSteerAngle = 0;
            }
            else
            {
                //turn ON free drive mode
                btnFreeDrive.Image = Properties.Resources.SteerDriveOn;
                btnFreeDrive.BackColor = Color.LightGreen;
                mf.vehicle.isInFreeDriveMode = true;
                btnSteerAngleDown.Enabled = true;
                btnSteerAngleUp.Enabled = true;
                //hSBarFreeDrive.Value = 0;
                mf.vehicle.driveFreeSteerAngle = 0;
                lblSteerAngle.Text = "0";
            }
        }

        private void btnFreeDriveZero_Click(object sender, EventArgs e)
        {
            if (mf.vehicle.driveFreeSteerAngle == 0)
                mf.vehicle.driveFreeSteerAngle = 5;
            else mf.vehicle.driveFreeSteerAngle = 0;
            //hSBarFreeDrive.Value = mf.driveFreeSteerAngle;
        }

        private void btnSteerAngleUp_MouseDown(object sender, MouseEventArgs e)
        {
            mf.vehicle.driveFreeSteerAngle++;
            if (mf.vehicle.driveFreeSteerAngle > 40) mf.vehicle.driveFreeSteerAngle = 40;
        }

        private void btnSteerAngleDown_MouseDown(object sender, MouseEventArgs e)
        {
            mf.vehicle.driveFreeSteerAngle--;
            if (mf.vehicle.driveFreeSteerAngle < -40) mf.vehicle.driveFreeSteerAngle = -40;
        }

        #endregion

        private void btnSendSteerConfigPGN_Click(object sender, EventArgs e)
        {
            SaveSettings();
            mf.SendPgnToLoop(mf.p_251.pgn);
            pboxSendSteer.Visible = false;
            btnClose.Enabled = true;
            Log.EventWriter("Steer Form, Send and Save Pressed");

            mf.TimedMessageBox(2000, gStr.gsAutoSteerPort, "Settings Sent To Steer Module");
        }

        private void btnClose_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void SaveSettings()
        {
            int set = 1;
            int reset = 2046;
            int sett = 0;

            if (chkInvertWAS.Checked) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (chkSteerInvertRelays.Checked) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (chkInvertSteer.Checked) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxConv.Text == AgLibrary.Localization.UiTranslator.TrText("Single")) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxMotorDrive.Text == AgLibrary.Localization.UiTranslator.TrText("Cytron")) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxSteerEnable.Text == AgLibrary.Localization.UiTranslator.TrText("Switch")) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxSteerEnable.Text == AgLibrary.Localization.UiTranslator.TrText("Button")) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxEncoder.Checked) sett |= set;
            else sett &= reset;

            //set = (set << 1);
            //reset = (reset << 1);
            //reset = (reset + 1);
            //if ( ) sett |= set;
            //else sett &= reset;

            Properties.VehicleSettings.Default.setArdSteer_setting0 = (byte)sett;
            Properties.VehicleSettings.Default.setArdMac_isDanfoss = cboxDanfoss.Checked;

            if (cboxCurrentSensor.Checked || cboxPressureSensor.Checked)
            {
                Properties.VehicleSettings.Default.setArdSteer_maxPulseCounts = (byte)hsbarSensor.Value;
            }
            else
            {
                Properties.VehicleSettings.Default.setArdSteer_maxPulseCounts = (byte)nudMaxCounts.Value;
            }

            // Settings1
            set = 1;
            reset = 2046;
            sett = 0;

            if (cboxDanfoss.Checked) sett |= set;
            else sett &= reset;

            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxPressureSensor.Checked) sett |= set;
            else sett &= reset;

            //bit 2
            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxCurrentSensor.Checked) sett |= set;
            else sett &= reset;

            //bit 3
            set <<= 1;
            reset <<= 1;
            reset += 1;
            if (cboxXY.Text == "Y") sett |= set;
            else sett &= reset;

            Properties.VehicleSettings.Default.setArdSteer_setting1 = (byte)sett;

            if (!mf.isEasyDriveMode) Properties.VehicleSettings.Default.Save();

            mf.p_251.pgn[mf.p_251.set0] = Properties.VehicleSettings.Default.setArdSteer_setting0;
            mf.p_251.pgn[mf.p_251.set1] = Properties.VehicleSettings.Default.setArdSteer_setting1;
            mf.p_251.pgn[mf.p_251.maxPulse] = Properties.VehicleSettings.Default.setArdSteer_maxPulseCounts;
            mf.p_251.pgn[mf.p_251.minSpeed] = unchecked((byte)(Properties.VehicleSettings.Default.setAS_minSteerSpeed * 10));

            if (Properties.Settings.Default.setAS_isConstantContourOn)
                mf.p_251.pgn[mf.p_251.angVel] = 1;
            else mf.p_251.pgn[mf.p_251.angVel] = 0;

            pboxSendSteer.Visible = false;
        }


        private void btnSteerWizard_Click(object sender, EventArgs e)
        {
            Close();
            Form form = new FormSteerWiz(mf);
            form.Show(mf);
        }

        private void btnVehicleReset_Click(object sender, EventArgs e)
        {
            DialogResult result = FormDialog.ShowQuestion(
                "Reset This Page to Defaults",
                "Are you Sure");

            if (result == DialogResult.OK)
            {
                Log.EventWriter("Steer Form - Steer Settings Set to Default");

                mf.TimedMessageBox(2000, "Reset To Default", "Values Set to Inital Default");
                Properties.VehicleSettings.Default.setVehicle_maxSteerAngle = mf.vehicle.maxSteerAngle
                    = 45;

                Properties.VehicleSettings.Default.setAS_countsPerDegree = 110;

                Properties.VehicleSettings.Default.setAS_ackerman = 100;

                Properties.VehicleSettings.Default.setAS_wasOffset = 3;

                Properties.VehicleSettings.Default.setAS_highSteerPWM = 180;
                Properties.VehicleSettings.Default.setAS_Kp = 50;
                Properties.VehicleSettings.Default.setAS_minSteerPWM = 25;

                Properties.VehicleSettings.Default.setArdSteer_setting0 = 56;
                Properties.VehicleSettings.Default.setArdSteer_setting1 = 0;
                Properties.VehicleSettings.Default.setArdMac_isDanfoss = false;

                Properties.VehicleSettings.Default.setArdSteer_maxPulseCounts = 3;

                Properties.ToolSettings.Default.setVehicle_goalPointAcquireFactor = 0.85;
                Properties.ToolSettings.Default.setVehicle_goalPointLookAheadHold = 3;
                Properties.ToolSettings.Default.setVehicle_goalPointLookAheadMult = 1.5;

                Properties.ToolSettings.Default.stanleyHeadingErrorGain = 1;
                Properties.ToolSettings.Default.stanleyDistanceErrorGain = 1;
                Properties.ToolSettings.Default.stanleyIntegralGainAB = 0;

                Properties.ToolSettings.Default.purePursuitIntegralGainAB = 0;

                Properties.VehicleSettings.Default.setAS_sideHillComp = 0;

                Properties.ToolSettings.Default.setAS_uTurnCompensation = 1;

                Properties.VehicleSettings.Default.setIMU_invertRoll = false;

                Properties.VehicleSettings.Default.setIMU_rollZero = 0;

                Properties.VehicleSettings.Default.setAS_minSteerSpeed = 0;
                Properties.VehicleSettings.Default.setAS_maxSteerSpeed = 15;
                Properties.VehicleSettings.Default.setAS_functionSpeedLimit = 12;
                Properties.Settings.Default.setDisplay_lightbarCmPerPixel = 5;
                Properties.Settings.Default.setDisplay_lineWidth = 2;
                Properties.ToolSettings.Default.setAS_snapDistance = 20;
                Properties.Settings.Default.setAS_guidanceLookAheadTime = 1.5;
                Properties.ToolSettings.Default.setAS_uTurnCompensation = 1;

                Properties.ToolSettings.Default.setVehicle_isStanleyUsed = false;
                mf.isStanleyUsed = false;
                Properties.ToolSettings.Default.setVehicle_isMpcUsed = false;
                mf.isMpcUsed = false;
                Properties.ToolSettings.Default.setVehicle_isLqrUsed = false;
                mf.isLqrUsed = false;
                Properties.ToolSettings.Default.setVehicle_isHybridUsed = false;
                mf.isHybridUsed = false;

                Properties.VehicleSettings.Default.setAS_isSteerInReverse = false;
                mf.isSteerInReverse = false;

                // the scale and the zero moved by the reset move the hybrid offset with them, all are kept together
                mf.HandWasScaleChanged(cpdKnown, 110, ackermannKnown, 100);
                cpdKnown = 110;
                ackermannKnown = 100;
                mf.HandWasZeroChanged(wasZeroKnown, Properties.VehicleSettings.Default.setAS_wasOffset, 110, 100);
                wasZeroKnown = Properties.VehicleSettings.Default.setAS_wasOffset;
                mf.SaveHybridBiasForSwitch();

                //save current vehicle and tool (nothing is saved in Easy Drive)
                if (!mf.isEasyDriveMode)
                {
                    Properties.VehicleSettings.Default.Save();
                    Properties.ToolSettings.Default.Save();
                }

                mf.vehicle = new CVehicle(mf);

                FormSteer_Load(this, e);

                toSend = true; counter = 6;

                pboxSendSteer.Visible = true;

                tabControl1.SelectTab(1);
                tabControl1.SelectTab(0);
                tabSteerSettings.SelectTab(1);
                tabSteerSettings.SelectTab(0);
            }
        }

        #region Smart features menu

        // in place of the Smart WAS box: one button for the smart helpers - Smart WAS, steering geometry calibration
        // and steering auto-tune - all in one window
        private void AddSmartMenu()
        {
            var open = new Button
            {
                Text = AgLibrary.Localization.UiTranslator.TrText("Smart features"),
                Location = grpSmartWAS.Location,
                Size = new Size(150, grpSmartWAS.Height),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(246, 248, 251),
                UseVisualStyleBackColor = false,
                Font = new Font("Segoe UI Semibold", 12f),
                Image = Properties.Resources.ST_SmartFeatures,
                ImageAlign = ContentAlignment.TopCenter,
                TextAlign = ContentAlignment.BottomCenter,
                TextImageRelation = TextImageRelation.ImageAboveText,
                Padding = new Padding(4, 30, 4, 30)
            };
            open.FlatAppearance.BorderColor = Color.FromArgb(205, 211, 220);
            grpSmartWAS.Visible = false;
            open.Click += (s, e) => OpenSmartFeatures();
            tabSettings.Controls.Add(open);
            open.BringToFront();
        }

        private FormSmartFeatures smartFeatures;

        private bool steerClosing;

        // not modal: the program stays usable while it is open. These steer settings step aside while it is open
        // (hidden, not closed: its values go through their bars) and come back where they were when it closes; it
        // closes with them. A second press only brings it to the front.
        private void OpenSmartFeatures()
        {
            if (smartFeatures != null && !smartFeatures.IsDisposed)
            {
                smartFeatures.Activate();
                return;
            }
            smartFeatures = new FormSmartFeatures(mf, SmartTuneValues());
            smartFeatures.FormClosed += (s, e) =>
            {
                smartFeatures = null;
                if (steerClosing || IsDisposed) return;
                ShowSteerMode();
                Show();
                Activate();
            };

            // in place of these settings: centred on them, kept on the screen
            Rectangle area = Screen.FromControl(this).WorkingArea;
            smartFeatures.StartPosition = FormStartPosition.Manual;
            int x = Left + (Width - smartFeatures.Width) / 2, y = Top + (Height - smartFeatures.Height) / 2;
            smartFeatures.Location = new Point(
                Math.Max(area.Left, Math.Min(x, area.Right - smartFeatures.Width)),
                Math.Max(area.Top, Math.Min(y, area.Bottom - smartFeatures.Height)));

            smartFeatures.Show(mf);   // owned by the main window: it stays while these are hidden
            Hide();
        }

        // everything goes through the bars and boxes: their handlers send to the module, save and keep the labels right
        private SteerTuneValues SmartTuneValues()
        {
            return new SteerTuneValues
            {
                Kp = () => hsbarProportionalGain.Value,
                MinPwm = () => hsbarMinPWM.Value,
                SetMotor = (kp, pwm) =>
                {
                    hsbarProportionalGain.Value = Clamp(hsbarProportionalGain, kp);
                    hsbarMinPWM.Value = Clamp(hsbarMinPWM, pwm);
                },
                Hold = () => SteerBar.FromBar(hsbarHoldLookAhead.Value, 10),
                HoldMin = hsbarHoldLookAhead.Minimum * 0.1,
                HoldMax = hsbarHoldLookAhead.Maximum * 0.1,
                SetHold = hold => hsbarHoldLookAhead.Value = Clamp(hsbarHoldLookAhead, (int)Math.Round(hold * 10)),
                SideHill = () => SteerBar.FromBar(hsbarSideHillComp.Value, 100),
                SideHillMin = hsbarSideHillComp.Minimum * 0.01,
                SideHillMax = hsbarSideHillComp.Maximum * 0.01,
                SetSideHill = comp => hsbarSideHillComp.Value = Clamp(hsbarSideHillComp, (int)Math.Round(comp * 100)),
                // the dead zone boxes only pass their value on when clicked: set the vehicle too (saved on close)
                DeadZone = () => (double)nudDeadZoneHeading.Value,
                DeadZoneMin = (double)nudDeadZoneHeading.Minimum,
                DeadZoneMax = (double)nudDeadZoneHeading.Maximum,
                DeadZoneDelay = () => (int)nudDeadZoneDelay.Value,
                DelayMin = (int)nudDeadZoneDelay.Minimum,
                DelayMax = (int)nudDeadZoneDelay.Maximum,
                SetDeadZone = (zone, delay) =>
                {
                    nudDeadZoneHeading.Value = Math.Max(nudDeadZoneHeading.Minimum, Math.Min(nudDeadZoneHeading.Maximum, (decimal)Math.Round(zone, 1)));
                    nudDeadZoneDelay.Value = Math.Max(nudDeadZoneDelay.Minimum, Math.Min(nudDeadZoneDelay.Maximum, delay));
                    mf.vehicle.deadZoneHeading = (int)(nudDeadZoneHeading.Value * 100);
                    mf.vehicle.deadZoneDelay = (int)nudDeadZoneDelay.Value;
                },
                SpeedFactor = () => SteerBar.FromBar(hsbarLookAheadMult.Value, 10),
                SpeedFactorMin = hsbarLookAheadMult.Minimum * 0.1,
                SpeedFactorMax = hsbarLookAheadMult.Maximum * 0.1,
                SetSpeedFactor = f => hsbarLookAheadMult.Value = Clamp(hsbarLookAheadMult, (int)Math.Round(f * 10)),
                Cpd = () => hsbarCountsPerDegree.Value,
                Ackermann = () => hsbarAckerman.Value,
                SetGeometry = (cpd, ackermann) =>
                {
                    hsbarCountsPerDegree.Value = Clamp(hsbarCountsPerDegree, cpd);
                    hsbarAckerman.Value = Clamp(hsbarAckerman, ackermann);
                },
                SetWasOffset = wasOffset => SetWasBarQuietly(wasOffset),
                AcquireFactor = () => SteerBar.FromBar(hsbarAcquireFactor.Value, 100),
                AcquireMin = hsbarAcquireFactor.Minimum * 0.01,
                AcquireMax = hsbarAcquireFactor.Maximum * 0.01,
                SetAcquireFactor = f => hsbarAcquireFactor.Value = Clamp(hsbarAcquireFactor, (int)Math.Round(f * 100)),
                Integral = () => SteerBar.FromBar(hsbarIntegralPurePursuit.Value, 100),
                IntegralMin = hsbarIntegralPurePursuit.Minimum * 0.01,
                IntegralMax = hsbarIntegralPurePursuit.Maximum * 0.01,
                SetIntegral = g => hsbarIntegralPurePursuit.Value = Clamp(hsbarIntegralPurePursuit, (int)Math.Round(g * 100)),
                UTurnComp = () => SteerBar.FromBar(hsbarUTurnCompensation.Value, 10),
                UTurnMin = hsbarUTurnCompensation.Minimum * 0.1,
                UTurnMax = hsbarUTurnCompensation.Maximum * 0.1,
                SetUTurnComp = c => hsbarUTurnCompensation.Value = Clamp(hsbarUTurnCompensation, (int)Math.Round(c * 10)),
                ApplySmartWas = () => btnSmartZeroWAS_Click(this, EventArgs.Empty)
            };
        }

        /// <summary>
        /// Fully automatic tuning changed the values while this window is open: the bars and boxes show them, so
        /// closing the window keeps them instead of writing the old ones back.
        /// </summary>
        internal void ShowSteerValues(SteerBaseline v)
        {
            if (IsDisposed) return;
            hsbarProportionalGain.Value = Clamp(hsbarProportionalGain, v.Kp);
            hsbarMinPWM.Value = Clamp(hsbarMinPWM, v.MinPwm);
            wasZeroQuiet = true;   // the offset is scaled with them already
            try
            {
                hsbarCountsPerDegree.Value = Clamp(hsbarCountsPerDegree, v.Cpd);
                hsbarAckerman.Value = Clamp(hsbarAckerman, v.Ackermann);
            }
            finally { wasZeroQuiet = false; }
            SetWasBarQuietly(v.WasOffset);
            hsbarHoldLookAhead.Value = Clamp(hsbarHoldLookAhead, (int)Math.Round(v.Hold * 10));
            hsbarLookAheadMult.Value = Clamp(hsbarLookAheadMult, (int)Math.Round(v.SpeedFactor * 10));
            hsbarSideHillComp.Value = Clamp(hsbarSideHillComp, (int)Math.Round(v.SideHill * 100));
            nudDeadZoneHeading.Value = Math.Max(nudDeadZoneHeading.Minimum, Math.Min(nudDeadZoneHeading.Maximum, (decimal)(v.DeadZoneHeading * 0.01)));
            nudDeadZoneDelay.Value = Math.Max(nudDeadZoneDelay.Minimum, Math.Min(nudDeadZoneDelay.Maximum, v.DeadZoneDelay));
            if (v.HasExtras)
            {
                hsbarAcquireFactor.Value = Clamp(hsbarAcquireFactor, (int)Math.Round(v.AcquireFactor * 100));
                hsbarIntegralPurePursuit.Value = Clamp(hsbarIntegralPurePursuit, (int)Math.Round(v.Integral * 100));
                hsbarUTurnCompensation.Value = Clamp(hsbarUTurnCompensation, (int)Math.Round(v.UTurnComp * 10));
            }
        }

        /// <summary>
        /// The bars that only go to the module while the window is open (gain, PWM, counts, Ackermann, WAS zero) are
        /// put into the settings now (not saved), so fully automatic tuning works from what the tractor really has
        /// and does not put the old values back over a bar just moved.
        /// </summary>
        internal void PutBarsInSettings()
        {
            if (IsDisposed) return;
            var vs = Properties.VehicleSettings.Default;
            vs.setAS_Kp = unchecked((byte)hsbarProportionalGain.Value);
            vs.setAS_minSteerPWM = unchecked((byte)hsbarMinPWM.Value);
            vs.setAS_countsPerDegree = unchecked((byte)hsbarCountsPerDegree.Value);
            vs.setAS_ackerman = unchecked((byte)hsbarAckerman.Value);
            vs.setAS_wasOffset = hsbarWasOffset.Value;
        }

        private static int Clamp(ScrollBar bar, int value)
        {
            return Math.Max(bar.Minimum, Math.Min(bar.Maximum, value));
        }

        #endregion

        #region Smart WAS Calibration

        /// <summary>
        /// Smart WAS Zero button click - applies the recommended offset
        /// </summary>
        private void btnSmartZeroWAS_Click(object sender, EventArgs e)
        {
            if (!mf.smartWAS.HasValidCalibration)
            {
                return;
            }

            double recommendedOffset = mf.smartWAS.RecommendedOffset;
            // the step that brings the straight-ahead reading to 0 the way the module applies it (Ackermann on the left
            // side, the Fendt CANBUS counts 10 times finer)
            int scale = mf.WasOffsetScale;
            int offsetCounts = CWasZeroMath.CountsToMove(-recommendedOffset, 0, hsbarCountsPerDegree.Value, hsbarAckerman.Value, scale);

            // refused when the new zero would leave the scrollbar's range (setting Value there threw, and a clamped zero
            // is not the one wanted). How big a step may be, HasValidCalibration says (10 degrees): it was half a degree
            // here, so the button showed a zero it then refused
            int newOffset = hsbarWasOffset.Value + offsetCounts;
            if (Clamp(hsbarWasOffset, newOffset) != newOffset)
            {
                mf.TimedMessageBox(3000, "Exceeded Range", "Offset too large - cannot apply");
                Log.EventWriter($"Smart WAS: Offset {offsetCounts} too large, rejected");
                return;
            }

            // Apply the offset
            hsbarWasOffset.Value = newOffset;

            // Apply correction to collected data to prevent double-correction
            mf.smartWAS.ApplyOffsetCorrection(recommendedOffset);
            mf.ResetLineTuners();   // the pull to one side this zero removes must not still count

            // Show confirmation
            mf.TimedMessageBox(2500, "Smart WAS Zero",
                $"Applied {recommendedOffset:F2}° ({offsetCounts} counts)");

            Log.EventWriter($"Smart WAS: Applied {recommendedOffset:F2}° ({offsetCounts} counts)");

            toSend = true;
            counter = 6;
        }

        /// <summary>
        /// Update the Smart WAS status display
        /// </summary>
        private void UpdateSmartWASStatus()
        {
            lblSmartCalSamples.Text = $"Samples: {mf.smartWAS.SampleCount}";
            lblSmartCalConfidence.Text = $"Confidence: {mf.smartWAS.Confidence:F0}%";

            if (mf.smartWAS.IsCollecting)
            {
                if (mf.smartWAS.HasValidCalibration)
                {
                    lblSmartCalStatus.Text = AgLibrary.Localization.UiTranslator.TrText("Ready to Apply");
                    lblSmartCalStatus.ForeColor = Color.Green;
                    btnSmartZeroWAS.Text = $"{mf.smartWAS.RecommendedOffset:+0.0;-0.0}°";
                    btnSmartZeroWAS.Enabled = true;
                }
                else
                {
                    lblSmartCalStatus.Text = AgLibrary.Localization.UiTranslator.TrText("Collecting...");
                    lblSmartCalStatus.ForeColor = Color.Orange;
                    btnSmartZeroWAS.Text = "";
                    btnSmartZeroWAS.Enabled = false;
                }
            }
            else
            {
                lblSmartCalStatus.Text = "Stopped";
                lblSmartCalStatus.ForeColor = Color.Gray;
                btnSmartZeroWAS.Text = "";
                btnSmartZeroWAS.Enabled = false;
            }
        }

        #endregion
    }
}