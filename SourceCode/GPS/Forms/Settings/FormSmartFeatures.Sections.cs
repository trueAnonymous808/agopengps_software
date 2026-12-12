using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The Sections page: how the sections behave at the field boundary. Off = the original behaviour (Off When Out
    // from the tool settings). Saved with the tool profile.
    public partial class FormSmartFeatures
    {
        private CheckBox halfInSwitch;

        private void BuildSectionsPage(Panel page, int colW)
        {
            page.AutoScroll = false;
            colW = page.ClientSize.Width - 2;
            int textW = colW - SwitchW - 24;

            Panel edge = Card(page, 0, 0, colW, 110, SmartIcons.Boundary(), Tr("Sections at the field boundary"));
            var edgeNote = Lbl(10, 34, textW, 68, 8.5f, false);
            edgeNote.Text = Tr("A section partly outside the boundary stays on while at least half of it is inside, so no unworked strip is left along the boundary. Off: it switches off as soon as one end is outside.");
            edgeNote.ForeColor = Color.Gray;
            halfInSwitch = HelperSwitch(colW - SwitchW - 10, 36, mf.tool.isSectionHalfIn, on => { mf.SetSectionHalfIn(on); ShowSections(); });
            edge.Controls.AddRange(new Control[] { edgeNote, halfInSwitch });
        }

        private void ShowSections()
        {
            if (halfInSwitch == null || IsDisposed) return;
            halfInSwitch.Text = mf.tool.isSectionHalfIn ? Tr("On") : Tr("Off");
        }
    }
}
