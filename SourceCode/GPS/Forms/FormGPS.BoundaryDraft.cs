using AgLibrary.Logging;
using AgOpenGPS.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The boundary being driven: kept with the field by the minute save, and offered again after a power cut.
    public partial class FormGPS
    {
        private int draftSavedCount;

        /// <summary>The minute save, and before the field closes.</summary>
        private void SaveBoundaryDraft()
        {
            // an empty recording changes nothing: a kept one stays until it is gone on with, or another one replaces it
            if (!bnd.isBndBeingMade || isEasyDriveMode || bnd.bndBeingMadePts.Count == 0 || bnd.bndBeingMadePts.Count == draftSavedCount) return;
            try
            {
                BoundaryDraftFiles.Save(GetFieldDir(true), bnd.bndBeingMadePts);
                draftSavedCount = bnd.bndBeingMadePts.Count;
            }
            catch (Exception ex)
            {
                Log.EventWriter("Boundary being recorded not saved: " + ex.Message);
            }
        }

        /// <summary>The points of a recording that was cut off on this field; empty: none.</summary>
        public List<vec3> LoadBoundaryDraft()
        {
            draftSavedCount = 0;
            if (!isJobStarted || isEasyDriveMode) return new List<vec3>();
            try { return BoundaryDraftFiles.Load(GetFieldDir()); }
            catch (Exception ex)
            {
                Log.EventWriter("Boundary recording not read: " + ex.Message);
                return new List<vec3>();
            }
        }

        /// <summary>Finished or thrown away by the driver.</summary>
        public void DropBoundaryDraft()
        {
            draftSavedCount = 0;
            if (!isJobStarted || isEasyDriveMode) return;
            try { BoundaryDraftFiles.Save(GetFieldDir(true), null); }
            catch (Exception ex) { Log.EventWriter("Boundary recording not removed: " + ex.Message); }
        }

        // the field closes while its boundary is being recorded: its points must not go on into the next field
        private void EndBoundaryRecording()
        {
            bnd.isOkToAddPoints = false;
            bnd.isBndBeingMade = false;
            bnd.bndBeingMadePts.Clear();
            draftSavedCount = 0;
            foreach (FormBoundaryPlayer player in Application.OpenForms.OfType<FormBoundaryPlayer>().ToList()) player.CloseWithField();
        }
    }
}
