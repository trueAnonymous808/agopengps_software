using AgOpenGPS.Controls;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Helpers;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace AgOpenGPS
{
    public partial class FormTram : Form
    {
        //access to the main GPS form and all its variables
        private readonly FormGPS mf = null;

        private bool isSaving;
        private static bool isCurve;

        // The tram lines as they were, for Cancel (which used to delete the ones the field had)
        private readonly List<List<vec2>> oldList = new List<List<vec2>>();
        private readonly List<vec2> oldOuter = new List<vec2>(), oldInner = new List<vec2>();
        private int oldDisplayMode;

        public FormTram(Form callingForm, bool Curve)
        {
            //get copy of the calling main form
            mf = callingForm as FormGPS;
            InitializeComponent();

            this.Text = gStr.gsSimpleTramLines;
            labelPasses.Text = gStr.gsPasses;
            labelMode.Text = gStr.gsMode;
            labelAlpha.Text = gStr.gsAlpha;
            labelSeed.Text = gStr.gsWorkWidth;
            labelSprayWidth.Text = gStr.gsTramWidth;
            labelTrack.Text = gStr.gsTrack;
            lblTramWidth.Text = (mf.tram.tramWidth * mf.m2FtOrM).ToString("N2") + mf.unitsFtM;
            lblSeedWidth.Text = (mf.tool.width * mf.m2FtOrM).ToString("N2") + mf.unitsFtM;

            nudPasses.Controls[0].Enabled = false;

            isCurve = Curve;
        }

        private void FormTram_Load(object sender, EventArgs e)
        {
            foreach (List<vec2> line in mf.tram.tramList) oldList.Add(new List<vec2>(line));
            oldOuter.AddRange(mf.tram.tramBndOuterArr);
            oldInner.AddRange(mf.tram.tramBndInnerArr);
            oldDisplayMode = (int)mf.tram.displayMode;

            tbarTramAlpha.Value = SteerBar.ToBar(mf.tram.alpha, 100);
            lblAplha.Text = tbarTramAlpha.Value.ToString() + "%";

            if (Properties.Settings.Default.setTram_passes < 1)
            {
                Properties.Settings.Default.setTram_passes = 1;
                Properties.Settings.Default.Save();
            }
            nudPasses.Value = Properties.Settings.Default.setTram_passes;
            nudPasses.ValueChanged += nudPasses_ValueChanged;

            lblTrack.Text = (mf.vehicle.VehicleConfig.TrackWidth * mf.m2FtOrM).ToString("N2") + mf.unitsFtM;

            mf.tool.halfWidth = mf.tool.SwathWidth / 2.0;

            //if off, turn it on because they obviously want a tram.
            mf.tram.generateMode = 0;

            if (mf.tram.tramList.Count > 0 && mf.tram.tramBndOuterArr.Count > 0)
                mf.tram.generateMode = 0;
            else if (mf.tram.tramBndOuterArr.Count == 0)
                mf.tram.generateMode = 1;
            else if (mf.tram.tramList.Count == 0)
                mf.tram.generateMode = 2;
            else mf.tram.generateMode = 0;

            if (mf.bnd.bndList.Count == 0) mf.tram.generateMode = 1;

            switch (mf.tram.generateMode)
            {
                case 0:
                    btnMode.BackgroundImage = Properties.Resources.TramAll;
                    break;

                case 1:
                    btnMode.BackgroundImage = Properties.Resources.TramLines;
                    break;

                case 2:
                    btnMode.BackgroundImage = Properties.Resources.TramOuter;
                    break;

                default:
                    break;
            }

            if (mf.bnd.bndList.Count == 0) btnMode.Enabled = false;

            mf.CloseTopMosts();

            if (mf.tram.tramList.Count > 0 || mf.tram.tramBndOuterArr.Count > 0)
            {
                //don't rebuild as trams exist
            }
            else
            {
                MoveBuildTramLine(0);
            }

            if (!ScreenHelper.IsOnScreen(Bounds))
            {
                Top = 0;
                Left = 0;
            }
        }

        private void FormTram_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!isSaving)
            {
                mf.tram.tramArr = new List<vec2>();
                mf.tram.tramList.Clear();
                mf.tram.tramList.AddRange(oldList);
                mf.tram.tramBndOuterArr.Clear();
                mf.tram.tramBndOuterArr.AddRange(oldOuter);
                mf.tram.tramBndInnerArr.Clear();
                mf.tram.tramBndInnerArr.AddRange(oldInner);

                mf.tram.displayMode = oldDisplayMode;
            }

            for (int i = 0; i < mf.tram.tramList.Count; i++)
            {
                mf.tram.tramList[i].ReducePointsByAngle(0.01, 100);
            }

            mf.FileSaveTram();
            mf.PanelUpdateRightAndBottom();
            mf.FixTramModeButton();

            Properties.Settings.Default.setTram_alpha = mf.tram.alpha;
            Properties.Settings.Default.Save();
        }

        private void MoveBuildTramLine(double Dist)
        {
            mf.tram.displayMode = 1;

            if (isCurve)
            {
                //if (Dist != 0)
                //    mf.trk.NudgeRefCurve(Dist);
                mf.curve.BuildTram();
            }
            else
            {
                //if (Dist != 0)
                //    mf.trk.NudgeRefABLine(Dist);
                mf.ABLine.BuildTram();
            }
        }

        private void btnExit_Click(object sender, EventArgs e)
        {
            isSaving = true;
            Close();
        }

        private void nudPasses_ValueChanged(object sender, EventArgs e)
        {
            mf.tram.passes = (int)nudPasses.Value;
            Properties.Settings.Default.setTram_passes = mf.tram.passes;
            Properties.Settings.Default.Save();
            MoveBuildTramLine(0);
        }

        private void nudPasses_Click(object sender, EventArgs e)
        {
            ((NudlessNumericUpDown)sender).ShowKeypad(this);
        }
        private void btnUpTrams_Click(object sender, EventArgs e)
        {
            nudPasses.UpButton();
        }

        private void btnDnTrams_Click(object sender, EventArgs e)
        {
            nudPasses.DownButton();
        }

        private void btnSwapAB_Click(object sender, EventArgs e)
        {
            CTrk line = mf.trk.gArr[mf.trk.idx];
            line.Reverse();
            mf.ABLine.isABValid = false;
            mf.curve.isCurveValid = false;

            if (line.mode == TrackMode.AB)
            {
                double e1 = Math.Sin(line.heading) * mf.ABLine.abLength, n1 = Math.Cos(line.heading) * mf.ABLine.abLength;
                line.endPtA = new vec2(line.ptA.easting - e1, line.ptA.northing - n1);
                line.endPtB = new vec2(line.ptB.easting + e1, line.ptB.northing + n1);
            }

            mf.FileSaveTracks();

            mf.tram.tramArr?.Clear();
            mf.tram.tramList?.Clear();
            mf.tram.tramBndOuterArr?.Clear();
            mf.tram.tramBndInnerArr?.Clear();

            MoveBuildTramLine(0);
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {

            Close();
        }

        private void btnMode_Click(object sender, EventArgs e)
        {
            mf.tram.generateMode++;
            if (mf.tram.generateMode > 2) mf.tram.generateMode = 0;

            switch (mf.tram.generateMode)
            {
                case 0:
                    btnMode.BackgroundImage = Properties.Resources.TramAll;
                    break;

                case 1:
                    btnMode.BackgroundImage = Properties.Resources.TramLines;
                    break;

                case 2:
                    btnMode.BackgroundImage = Properties.Resources.TramOuter;
                    break;

                default:
                    break;
            }

            MoveBuildTramLine(0);
        }

        private void tbarTramAlpha_Scroll(object sender, EventArgs e)
        {
            mf.tram.alpha = SteerBar.FromBar(tbarTramAlpha.Value, 100);
            lblAplha.Text = tbarTramAlpha.Value.ToString() + "%";
        }
    }
}