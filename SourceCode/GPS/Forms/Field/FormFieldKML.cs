using AgLibrary.Logging;
using AgOpenGPS.Controls;
using AgOpenGPS.Core.Models;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Forms;
using AgOpenGPS.Helpers;
using AgOpenGPS.IO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AgOpenGPS
{
    public partial class FormFieldKML : Form
    {
        //class variables
        private readonly FormGPS mf = null;

        private double latK, lonK;
        private List<Wgs84> fieldOutline;
        private String fileName;

        public FormFieldKML(Form _callingForm)
        {
            //get copy of the calling main form
            mf = _callingForm as FormGPS;

            InitializeComponent();

            labelFieldname.Text = gStr.gsEnterFieldName;
            this.Text = gStr.gsCreateNewField;
        }

        private void FormFieldDir_Load(object sender, EventArgs e)
        {
            btnSave.Enabled = false;

            if (!ScreenHelper.IsOnScreen(Bounds))
            {
                Top = 0;
                Left = 0;
            }
        }

        private void tboxFieldName_TextChanged(object sender, EventArgs e)
        {
            TextBox textboxSender = (TextBox)sender;
            int cursorPosition = textboxSender.SelectionStart;
            textboxSender.Text = Regex.Replace(textboxSender.Text, glm.fileRegex, "");
            textboxSender.SelectionStart = cursorPosition;

            if (String.IsNullOrEmpty(tboxFieldName.Text.Trim()))
            {
                btnLoadKML.Enabled = false;
            }
            else
            {
                btnLoadKML.Enabled = true;
            }
        }

        private void btnSerialCancel_Click(object sender, EventArgs e)
        {
            Close();
        }

        private async void btnSave_Click(object sender, EventArgs e)
        {
            if (mf.isJobStarted)
            {
                await mf.FileSaveEverythingBeforeClosingField();
                // the save failed and the field is still open: do not open another over it
                if (mf.isJobStarted) return;
            }

            //reset sim and world to kml position; stop if no new field was made
            if (!CreateNewField()) return;

            //Load the outer boundary
            AddOuterBoundary();

            DialogResult = DialogResult.OK;
            Close();
        }

        private void tboxFieldName_Click(object sender, EventArgs e)
        {
            if (mf.isKeyboardOn)
            {
                ((TextBox)sender).ShowKeyboard(this);
                btnSerialCancel.Focus();
            }
        }

        private void btnLoadKML_Click(object sender, EventArgs e)
        {
            //create the dialog instance
            OpenFileDialog ofd = new OpenFileDialog
            {
                //set the filter to text KML only
                Filter = "KML files (*.KML)|*.KML",

                //the initial directory, fields, for the open dialog
                InitialDirectory = RegistrySettings.fieldsDirectory
            };

            //was a file selected
            if (ofd.ShowDialog() == DialogResult.Cancel) return;

            if (tboxFieldName.Text.Length == 0)
            {
                tboxFieldName.Text = System.IO.Path.GetFileNameWithoutExtension(ofd.FileName);
            }
            fileName = ofd.FileName;
            // the first outline is the field; its middle is the new field's origin
            List<Wgs84> outline = null;
            try
            {
                outline = KmlFiles.ReadRings(fileName).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Log.EventWriter("New Field, Error Reading KML " + ex);
            }

            if (outline == null)
            {
                // (no outline: no field at latitude and longitude 0, and another file can be chosen)
                btnSave.Enabled = false;
                FormDialog.Show(gStr.gsErrorreadingKML, gStr.gsChooseBuildDifferentone, DialogSeverity.Error);
                Log.EventWriter("New Field, no outline in the KML");
                return;
            }

            latK = outline.Average(p => p.Latitude);
            lonK = outline.Average(p => p.Longitude);
            fieldOutline = outline;
            btnSave.Enabled = true;
            btnLoadKML.Enabled = false;
        }

        private void btnAddDate_Click(object sender, EventArgs e)
        {
            tboxFieldName.Text += " " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private void btnAddTime_Click(object sender, EventArgs e)
        {
            tboxFieldName.Text += " " + DateTime.Now.ToString("HH-mm", CultureInfo.InvariantCulture);
        }

        private void AddOuterBoundary()
        {
            CBoundaryList New = new CBoundaryList();
            foreach (Wgs84 point in fieldOutline)
            {
                New.fenceLine.Add(new vec3(mf.AppModel.LocalPlane.ConvertWgs84ToGeoCoord(point)));
            }

            //build the boundary, make sure is clockwise for outer counter clockwise for inner
            New.CalculateFenceArea(mf.bnd.bndList.Count);
            New.FixFenceLine(mf.bnd.bndList.Count);
            mf.bnd.bndList.Add(New);

            mf.btnABDraw.Visible = true;
            mf.FileSaveBoundary();
            mf.bnd.BuildTurnLines();
            mf.fd.UpdateFieldBoundaryGUIAreas();
            mf.CalculateMinMax();
            mf.bnd.isOkToAddPoints = false;
        }

        private bool CreateNewField()
        {
            //fill something in
            if (String.IsNullOrEmpty(tboxFieldName.Text.Trim()))
            {
                Close();
                return false;
            }

            //append date time to name
            // an existing field: say so before the job opens on its folder (closing it would save over the real one)
            if (Directory.Exists(Path.Combine(RegistrySettings.fieldsDirectory, tboxFieldName.Text.Trim())))
            {
                FormDialog.Show(gStr.gsChooseADifferentName, gStr.gsDirectoryExists, DialogSeverity.Error);
                return false;
            }

            mf.currentFieldDirectory = tboxFieldName.Text.Trim();

            //get the directory and make sure it exists, create if not
            string directoryName = Path.Combine(RegistrySettings.fieldsDirectory, mf.currentFieldDirectory);

            mf.menustripLanguage.Enabled = false;
            //if no template set just make a new file.
            try
            {
                //start a new job
                mf.JobNew();

                //create it for first save
                if ((!string.IsNullOrEmpty(directoryName)) && (Directory.Exists(directoryName)))
                {
                    FormDialog.Show(gStr.gsChooseADifferentName, gStr.gsDirectoryExists, DialogSeverity.Error);
                    return false;
                }
                else
                {
                    mf.pn.DefineLocalPlane(new Wgs84(latK, lonK), true);

                    //make sure directory exists, or create it
                    if ((!string.IsNullOrEmpty(directoryName)) && (!Directory.Exists(directoryName)))
                    { Directory.CreateDirectory(directoryName); }

                    //create the field file header info
                    if (!mf.isJobStarted)
                    {
                        FormDialog.Show(gStr.gsFieldNotOpen, gStr.gsCreateNewField, DialogSeverity.Error);
                        return false;
                    }
                    string myFileName;

                    //get the directory and make sure it exists, create if not
                    directoryName = Path.Combine(RegistrySettings.fieldsDirectory, mf.currentFieldDirectory);

                    if ((directoryName.Length > 0) && (!Directory.Exists(directoryName)))
                    { Directory.CreateDirectory(directoryName); }

                    myFileName = "Field.txt";

                    using (StreamWriter writer = new StreamWriter(Path.Combine(directoryName, myFileName)))
                    {
                        //Write out the date
                        writer.WriteLine(DateTime.Now.ToString("yyyy-MMMM-dd hh:mm:ss tt", CultureInfo.InvariantCulture));

                        writer.WriteLine("$FieldDir");
                        writer.WriteLine("KML Derived");

                        //write out the easting and northing Offsets
                        writer.WriteLine("$Offsets");
                        writer.WriteLine("0,0");

                        writer.WriteLine("Convergence");
                        writer.WriteLine("0");

                        writer.WriteLine("StartFix");
                        writer.WriteLine(
                            mf.AppModel.LocalPlane.Origin.Latitude.ToString(CultureInfo.InvariantCulture) + "," +
                            mf.AppModel.LocalPlane.Origin.Longitude.ToString(CultureInfo.InvariantCulture));
                    }

                    mf.FileCreateSections();
                    mf.FileCreateRecPath();
                    mf.FileCreateContour();
                    mf.FileCreateElevation();
                    mf.FileSaveFlags();
                    //mf.FileSaveABLine();
                    //mf.FileSaveCurveLine();
                    //mf.FileSaveHeadland();
                }
            }
            catch (Exception ex)
            {
                Log.EventWriter("Creating new kml field " + ex.ToString());

                FormDialog.Show(gStr.gsError, ex.ToString(), DialogSeverity.Error);
                mf.currentFieldDirectory = "";
                return false;
            }

            return true;
        }
    }
}