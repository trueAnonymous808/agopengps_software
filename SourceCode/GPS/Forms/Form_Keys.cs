using System;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using AgOpenGPS.Forms;
using AgOpenGPS.Helpers;

namespace AgOpenGPS
{
    public partial class Form_Keys : Form
    {
        //class variables
        private readonly FormGPS mf = null;

        public Form_Keys(Form callingForm)
        {
            mf = callingForm as FormGPS;

            InitializeComponent();
        }

        private void btnEditShortcut_Click(object sender, EventArgs e)
        {
            EditShortcut((Button)sender);
        }

        private Button editing;     // the button waiting for its key
        private string editingOld;  // the key it had

        private Button[] KeyButtons => new[]
        {
            btnAutosteer, btnCycleLines, btnFieldMenu, btnNewFlag, btnManualSection, btnAutoSection, btnSnapToPivot,
            btnMoveLineLeft, btnMoveLineRight, btnVehicleSettings, btnSteerWizard, btnSection1, btnSection2, btnSection3,
            btnSection4, btnSection5, btnSection6, btnSection7, btnSection8
        };

        private void EditShortcut(Button btn)
        {
            if (editing != null) editing.Text = editingOld;   // another one was waiting: it keeps its key
            editing = btn;
            editingOld = btn.Text;
            lblAutosteer.Text = AgLibrary.Localization.UiTranslator.TrText("Press New Shortcut Key");
            btn.Text = "...";
            tboxKey.TextChanged -= tboxKey_TextChanged;
            tboxKey.Text = "";
            tboxKey.TextChanged += tboxKey_TextChanged;
            tboxKey.Focus();
        }

        private void tboxKey_TextChanged(object sender, EventArgs e)
        {
            tboxKey.TextChanged -= tboxKey_TextChanged;
            if (tboxKey.Text.Length > 1)
            {
                tboxKey.Text = "";
                tboxKey.TextChanged += tboxKey_TextChanged;
                return;
            }

            tboxKey.Text = Regex.Replace(tboxKey.Text, "[^0-9a-zA-Z]", "");
            if (tboxKey.Text.Length > 0)
            {
                lblAutosteer.Text = AgLibrary.Localization.UiTranslator.TrText("Press Button to Edit Shortcut");
                string but = tboxKey.Text.ToUpper();

                if (editing != null)
                {
                    // a key does one thing: the button that had it gets this one's old key
                    foreach (Button other in KeyButtons)
                        if (other != editing && other.Text == but) other.Text = editingOld;
                    editing.Text = but;
                    editing = null;
                }
                tboxKey.Text = but;
            }
            else
            {
                FormDialog.Show("Alphanumeric Only", "A to Z and 0 to 9", DialogSeverity.Error);
            }
            tboxKey.TextChanged += tboxKey_TextChanged;
        }

        private void Form_Keys_Load(object sender, EventArgs e)
        {
            LoadButtonText();

            if (!ScreenHelper.IsOnScreen(Bounds))
            {
                Top = 0;
                Left = 0;
            }

        }

        private void Form_Keys_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (editing != null) editing.Text = editingOld;   // closed while waiting for a key

            Properties.Settings.Default.setKey_hotkeys =
                btnAutosteer.Text + btnCycleLines.Text + btnFieldMenu.Text +
                btnNewFlag.Text + btnManualSection.Text + btnAutoSection.Text +
                btnSnapToPivot.Text + btnMoveLineLeft.Text + btnMoveLineRight.Text +
                btnVehicleSettings.Text + btnSteerWizard.Text +
                btnSection1.Text + btnSection2.Text + btnSection3.Text + btnSection4.Text +
                btnSection5.Text + btnSection6.Text + btnSection7.Text + btnSection8.Text;
            Properties.Settings.Default.Save();

            mf.hotkeys = Properties.Settings.Default.setKey_hotkeys.ToCharArray();
        }

        private void btnReset_Click(object sender, EventArgs e)
        {
            Properties.Settings.Default.setKey_hotkeys = "ACFGMNPTYVW12345678";
            Properties.Settings.Default.Save();
            mf.hotkeys = Properties.Settings.Default.setKey_hotkeys.ToCharArray();
            LoadButtonText();
        }

        private void LoadButtonText()
        {
            editing = null;
            btnAutosteer.Text = mf.hotkeys[0].ToString();
            btnCycleLines.Text = mf.hotkeys[1].ToString();
            btnFieldMenu.Text = mf.hotkeys[2].ToString();
            btnNewFlag.Text = mf.hotkeys[3].ToString();
            btnManualSection.Text = mf.hotkeys[4].ToString();
            btnAutoSection.Text = mf.hotkeys[5].ToString();
            btnSnapToPivot.Text = mf.hotkeys[6].ToString();
            btnMoveLineLeft.Text = mf.hotkeys[7].ToString();
            btnMoveLineRight.Text = mf.hotkeys[8].ToString();
            btnVehicleSettings.Text = mf.hotkeys[9].ToString();
            btnSteerWizard.Text = mf.hotkeys[10].ToString();
            btnSection1.Text = mf.hotkeys[11].ToString();
            btnSection2.Text = mf.hotkeys[12].ToString();
            btnSection3.Text = mf.hotkeys[13].ToString();
            btnSection4.Text = mf.hotkeys[14].ToString();
            btnSection5.Text = mf.hotkeys[15].ToString();
            btnSection6.Text = mf.hotkeys[16].ToString();
            btnSection7.Text = mf.hotkeys[17].ToString();
            btnSection8.Text = mf.hotkeys[18].ToString();
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            if ((btnAutosteer.Text == "...") ||
            (btnCycleLines.Text == "...") ||
            (btnFieldMenu.Text == "...") ||
            (btnNewFlag.Text == "...") ||
            (btnManualSection.Text == "...") ||
            (btnAutoSection.Text == "...") ||
            (btnSnapToPivot.Text == "...") ||
            (btnMoveLineLeft.Text == "...") ||
            (btnMoveLineRight.Text == "...") ||
            (btnVehicleSettings.Text == "...") ||
            (btnSteerWizard.Text == "...") ||
            (btnSection1.Text == "...") ||
            (btnSection2.Text == "...") ||
            (btnSection3.Text == "...") ||
            (btnSection4.Text == "...") ||
            (btnSection5.Text == "...") ||
            (btnSection6.Text == "...") ||
            (btnSection7.Text == "...") ||
            (btnSection8.Text == "..."))
            {
                FormDialog.Show("HoyKey Incomplete", "Finish Setting All, or Reset to Default", DialogSeverity.Error);
            }

            else Close();


        }
    }
}