using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The Headland page: the U-turn strip. The field ends where the turns are made are left unworked - the sections
    // switch off at a straight line before each turn and on again after it - to be worked around the field later.
    // Off = the original behaviour (the sections work through the turns). Saved with the tool profile.
    public partial class FormSmartFeatures
    {
        private CheckBox turnStripSwitch, stripSlowerSwitch, stripDistanceSwitch, stripLineSwitch;
        private Label turnStripState;
        private Button turnStripReset, turnStripTracks, turnStripLess, turnStripMore;
        private Label turnStripTracksState;

        private void BuildHeadlandPage(Panel page, int colW)
        {
            page.AutoScroll = false;
            colW = page.ClientSize.Width - 2;
            // touch: every switch and button at least SwitchW x SwitchH, the on / off switch alone top right,
            // the depth row (state, Set again, - / +) at the bottom of the card
            const int G = 8, StepW = 56;
            int textW = colW - SwitchW - 28;

            const int StripH = 168;
            Panel strip = Card(page, 0, 0, colW, StripH, SmartIcons.Headland(), Tr("U-turn strip at the field ends"));
            var note = Lbl(10, 36, textW, 72, 8.5f, false);
            note.Text = Tr("Before every U-turn the sections switch off at a straight line, and on again at the same line after it. The strip is a whole number of implement widths deep, so working around the field later fills it with no gap and no overlap.");
            note.ForeColor = Color.Gray;
            turnStripSwitch = HelperSwitch(colW - SwitchW - 10, 36, mf.bnd.isTurnHeadland, on => { mf.SetTurnHeadland(on); ShowHeadland(); });
            // the depth by hand, in whole implement widths (the first U-turn sets it otherwise)
            int rowY = StripH - SwitchH - 12;
            turnStripMore = Tile("+", colW - StepW - 10, rowY, StepW, SwitchH, 16f);
            turnStripMore.Click += (s, e) => { mf.StepTurnStripPasses(1); ShowHeadland(); };
            turnStripLess = Tile("−", colW - 2 * StepW - 16, rowY, StepW, SwitchH, 16f);
            turnStripLess.Click += (s, e) => { mf.StepTurnStripPasses(-1); ShowHeadland(); };
            turnStripReset = Tile(Tr("Set again"), colW - 2 * StepW - SwitchW - 28, rowY, SwitchW, SwitchH, 10f);
            turnStripReset.Click += (s, e) => { mf.ResetTurnHeadland(); ShowHeadland(); };
            turnStripState = Lbl(10, rowY, colW - 2 * StepW - SwitchW - 46, SwitchH, 9.5f, true);
            turnStripState.TextAlign = ContentAlignment.MiddleLeft;
            strip.Controls.AddRange(new Control[] { note, turnStripState, turnStripSwitch, turnStripReset, turnStripLess, turnStripMore });

            int y = StripH + G;
            const int HowH = 96;
            Panel how = Card(page, 0, y, colW, HowH, SmartIcons.UTurn(), Tr("How deep"));
            var howNote = Lbl(10, 36, colW - 22, HowH - 40, 8.5f, false);
            howNote.Text = Tr("The first U-turn sets the depth: where it leaves the line, rounded up to whole implement widths. Then it stays: the next turns are planned slow enough to start inside the strip, and if you drive faster you are told to slow down. Only the field ends are left; the passes along the sides are worked as usual.");
            howNote.ForeColor = Color.Gray;
            how.Controls.Add(howNote);

            y += HowH + G;
            const int LinesH = 104;
            Panel lines = Card(page, 0, y, colW, LinesH, SmartIcons.Headland(), Tr("Lines to work the strip"));
            var linesNote = Lbl(10, 36, textW, 40, 8.5f, false);
            linesNote.Text = Tr("One line along each field end. The first pass has the implement's edge on the boundary, and whole passes fill the strip exactly up to the cut line.");
            linesNote.ForeColor = Color.Gray;
            turnStripTracks = Tile(Tr("Make lines"), colW - SwitchW - 10, 36, SwitchW, 56, 10f);
            turnStripTracks.Click += (s, e) =>
            {
                int n = mf.CreateTurnStripTracks();
                turnStripTracksState.Text = n > 0 ? Tr("Lines made:") + " " + n : Tr("No strip yet");
            };
            turnStripTracksState = Lbl(10, 76, textW, 22, 9.5f, true);
            lines.Controls.AddRange(new Control[] { linesNote, turnStripTracks, turnStripTracksState });

            // the strip parts, each switchable on its own (they act only while the strip itself is on):
            // three columns, the name above a wide switch
            y += LinesH + G;
            const int PartsH = 120;
            Panel parts = Card(page, 0, y, colW, PartsH, SmartIcons.Headland(), Tr("Strip parts"));
            int partW = (colW - 20) / 3;
            string[] partNames = { Tr("Slower later turns"), Tr("Distance to the cut line"), Tr("Cut line on the map") };
            var partSwitches = new CheckBox[3];
            for (int i = 0; i < 3; i++)
            {
                var name = Lbl(10 + i * partW, 36, partW - 12, 32, 8.5f, false);
                name.Text = partNames[i];
                name.ForeColor = Color.Gray;
                name.TextAlign = ContentAlignment.BottomLeft;
                int part = i;
                partSwitches[i] = HelperSwitch(10 + i * partW, 70, PartOn(i), on => { SetPart(part, on); ShowHeadland(); });
                partSwitches[i].Width = partW - 12;
                parts.Controls.AddRange(new Control[] { name, partSwitches[i] });
            }
            stripSlowerSwitch = partSwitches[0];
            stripDistanceSwitch = partSwitches[1];
            stripLineSwitch = partSwitches[2];
        }

        private bool PartOn(int part)
        {
            return part == 0 ? mf.bnd.isTurnStripSlower : part == 1 ? mf.bnd.isTurnStripDistance : mf.bnd.isTurnStripLine;
        }

        private void SetPart(int part, bool on)
        {
            mf.SetTurnStripParts(part == 0 ? on : mf.bnd.isTurnStripSlower,
                part == 1 ? on : mf.bnd.isTurnStripDistance,
                part == 2 ? on : mf.bnd.isTurnStripLine);
        }

        private void ShowHeadland()
        {
            if (turnStripSwitch == null || IsDisposed) return;
            turnStripSwitch.Text = mf.bnd.isTurnHeadland ? Tr("On") : Tr("Off");
            CheckBox[] partSwitches = { stripSlowerSwitch, stripDistanceSwitch, stripLineSwitch };
            for (int i = 0; i < 3; i++)
            {
                partSwitches[i].Text = PartOn(i) ? Tr("On") : Tr("Off");
                if (partSwitches[i].Enabled != mf.bnd.isTurnHeadland) partSwitches[i].Enabled = mf.bnd.isTurnHeadland;
            }
            bool canReset = mf.bnd.isTurnHeadland && mf.bnd.turnHeadNeed > 0;
            if (turnStripReset.Enabled != canReset) turnStripReset.Enabled = canReset;
            bool canStep = mf.bnd.isTurnHeadland && !mf.bnd.HasOwnHeadland;
            if (turnStripLess.Enabled != (canStep && canReset)) turnStripLess.Enabled = canStep && canReset;
            if (turnStripMore.Enabled != canStep) turnStripMore.Enabled = canStep;
            bool canLines = mf.bnd.IsTurnStripSet;
            if (turnStripTracks.Enabled != canLines) turnStripTracks.Enabled = canLines;

            string text;
            double width = mf.bnd.TurnHeadlandWidth;
            double swath = mf.tool.width - mf.tool.overlap;
            if (!mf.bnd.isTurnHeadland) text = Tr("Off");
            else if (mf.bnd.bndList.Count == 0) text = Tr("Needs a field boundary");
            else if (mf.bnd.HasOwnHeadland) text = Tr("The field has its own headland: that one switches the sections");
            else if (width <= 0) text = Tr("The depth is set at the first U-turn");
            else text = Tr("Strip depth:") + " " + (width * mf.m2FtOrM).ToString("0.0") + " " + mf.unitsFtM
                    + "  (" + System.Math.Round(width / swath) + " × " + (swath * mf.m2FtOrM).ToString("0.0") + " " + mf.unitsFtM + ")";
            if (turnStripState.Text != text) turnStripState.Text = text;
        }
    }
}
