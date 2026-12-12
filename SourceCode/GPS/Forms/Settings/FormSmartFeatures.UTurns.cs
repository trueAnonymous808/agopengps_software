using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The U-turns page: smooth (continuous-curvature) turns, and the turn line moved in so the implement stays inside
    // the boundary. Both off = the original U-turns. Saved with the tool profile.
    public partial class FormSmartFeatures
    {
        private CheckBox uTurnSmoothSwitch, uTurnToolSwitch;
        private Label uTurnInsetState;
        private CheckBox uTurnPreviewSwitch, uTurnCountdownSwitch, uTurnFallbackSwitch, uTurnUOnlySwitch, uTurnKSwitch, uTurnOneSwitch;

        private void BuildUTurnsPage(Panel page, int colW)
        {
            // all six switches fit on one page: no scroll bar, so the full page width is used
            page.AutoScroll = false;
            colW = page.ClientSize.Width - 2;
            const int Step = 6, NoteY = 34, SwitchY = 36;
            const float NoteSize = 8.5f;
            int textW = colW - SwitchW - 24;
            int switchX = colW - SwitchW - 10;
            int y = 0;

            Label Note(string text, int h)
            {
                var note = Lbl(10, NoteY, textW, h, NoteSize, false);
                note.Text = text;
                note.ForeColor = Color.Gray;
                return note;
            }

            Panel smooth = Card(page, 0, y, colW, 84, SmartIcons.UTurn(), Tr("Smooth turns"));
            uTurnSmoothSwitch = HelperSwitch(switchX, SwitchY, mf.yt.isSmoothTurn,
                on => { mf.SetSmartUTurn(on, mf.yt.isToolInside); ShowUTurns(); });
            smooth.Controls.AddRange(new Control[] { Note(Tr("The steering eases into and out of every turn arc, as fast as it can follow."), 36), uTurnSmoothSwitch });
            y += 84 + Step;

            Panel tool = Card(page, 0, y, colW, 104, SmartIcons.UTurn(), Tr("Implement stays inside the boundary"));
            uTurnInsetState = Lbl(10, 80, colW - 20, 20, 9f, true);
            uTurnToolSwitch = HelperSwitch(switchX, SwitchY, mf.yt.isToolInside,
                on => { mf.SetSmartUTurn(mf.yt.isSmoothTurn, on); ShowUTurns(); });
            tool.Controls.AddRange(new Control[] { Note(Tr("Each turn is held back so the implement's outer corners keep the set distance from the boundary."), 46), uTurnInsetState, uTurnToolSwitch });
            y += 104 + Step;

            Panel preview = Card(page, 0, y, colW, 82, SmartIcons.UTurn(), Tr("Turn preview with the implement"));
            uTurnPreviewSwitch = HelperSwitch(switchX, SwitchY, mf.yt.isPreview,
                on => { mf.SetSmartUTurnAssist(on, mf.yt.isCountdown, mf.yt.isFallback, mf.yt.isUOnly); ShowUTurns(); });
            preview.Controls.AddRange(new Control[] { Note(Tr("The implement's path is drawn ahead of each turn: green fits, yellow fits after a change, red does not fit."), 46), uTurnPreviewSwitch });
            y += 82 + Step;

            Panel countdown = Card(page, 0, y, colW, 82, SmartIcons.UTurn(), Tr("Countdown and speed warning"));
            uTurnCountdownSwitch = HelperSwitch(switchX, SwitchY, mf.yt.isCountdown,
                on => { mf.SetSmartUTurnAssist(mf.yt.isPreview, on, mf.yt.isFallback, mf.yt.isUOnly); ShowUTurns(); });
            countdown.Controls.AddRange(new Control[] { Note(Tr("The distance to the turn changes colour; when you are too fast for the planned turn you are warned and the turn is planned again."), 46), uTurnCountdownSwitch });
            y += 82 + Step;

            int fallbackH = page.ClientSize.Height - y - 2;   // the rest of the page
            Panel fallback = Card(page, 0, y, colW, fallbackH, SmartIcons.UTurn(), Tr("Another turn when one does not fit"));
            uTurnFallbackSwitch = HelperSwitch(switchX, SwitchY, mf.yt.isFallback,
                on => { mf.SetSmartUTurnAssist(mf.yt.isPreview, mf.yt.isCountdown, on, mf.yt.isUOnly); ShowUTurns(); });
            // three options side by side under the note: U-turns only, the one-sided omega and the reversing K-turn
            int optW = (colW - 20) / 3;
            int colX2 = 10 + optW, colX3 = 10 + 2 * optW;
            int optY = fallbackH - 80;
            var uOnlyLabel = Lbl(10, optY, optW - 10, 30, 8.5f, true);
            uOnlyLabel.Text = Tr("U-turns only (no omega)");
            uOnlyLabel.TextAlign = ContentAlignment.BottomLeft;
            uTurnUOnlySwitch = HelperSwitch(10, optY + 32, mf.yt.isUOnly,
                on => { mf.SetSmartUTurnAssist(mf.yt.isPreview, mf.yt.isCountdown, mf.yt.isFallback, on); ShowUTurns(); });
            var oneLabel = Lbl(colX2, optY, optW - 10, 30, 8.5f, true);
            oneLabel.Text = Tr("Omega to the field side only");
            oneLabel.TextAlign = ContentAlignment.BottomLeft;
            uTurnOneSwitch = HelperSwitch(colX2, optY + 32, mf.yt.isOneSided, on => { mf.SetOneSided(on); ShowUTurns(); });
            var kLabel = Lbl(colX3, optY, optW - 10, 30, 8.5f, true);
            kLabel.Text = Tr("K-turn with reversing (mounted)");
            kLabel.TextAlign = ContentAlignment.BottomLeft;
            uTurnKSwitch = HelperSwitch(colX3, optY + 32, mf.yt.isKFallback, on => { mf.SetKFallback(on); ShowUTurns(); });
            fallback.Controls.AddRange(new Control[] { Note(Tr("If a turn does not fit, the other shape is tried, then one more skipped row."), 30), uTurnFallbackSwitch, uOnlyLabel, uTurnUOnlySwitch, oneLabel, uTurnOneSwitch, kLabel, uTurnKSwitch });
        }

        private void ShowUTurns()
        {
            if (uTurnSmoothSwitch == null || IsDisposed) return;
            uTurnSmoothSwitch.Text = mf.yt.isSmoothTurn ? Tr("On") : Tr("Off");
            uTurnToolSwitch.Text = mf.yt.isToolInside ? Tr("On") : Tr("Off");
            uTurnPreviewSwitch.Text = mf.yt.isPreview ? Tr("On") : Tr("Off");
            uTurnCountdownSwitch.Text = mf.yt.isCountdown ? Tr("On") : Tr("Off");
            uTurnFallbackSwitch.Text = mf.yt.isFallback ? Tr("On") : Tr("Off");
            uTurnUOnlySwitch.Text = mf.yt.isUOnly ? Tr("On") : Tr("Off");
            uTurnKSwitch.Text = mf.yt.isKFallback ? Tr("On") : Tr("Off");
            uTurnOneSwitch.Text = mf.yt.isOneSided ? Tr("On") : Tr("Off");

            if (!mf.yt.isToolInside) uTurnInsetState.Text = Tr("Off");
            else if (mf.yt.uTurnStyle != 0) uTurnInsetState.Text = Tr("Not used with K-turns");
            else uTurnInsetState.Text = Tr("Turns held back for the implement:") + " "
                    + (mf.yt.toolInset * mf.m2FtOrM).ToString("0.0") + " " + mf.unitsFtM;
        }
    }
}
