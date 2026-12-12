using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    public partial class CBoundary
    {
        //copy of the mainform address
        private readonly FormGPS mf;



        public List<CBoundaryList> bndList = new List<CBoundaryList>();

        //constructor
        public CBoundary(FormGPS _f)
        {
            mf = _f;
            turnSelected = 0;
            isHeadlandOn = false;
            isSectionControlledByHeadland = Properties.ToolSettings.Default.setHeadland_isSectionControlled;
            isTurnHeadland = Properties.ToolSettings.Default.setYouTurn_isTurnHeadland;
            isTurnStripSlower = Properties.ToolSettings.Default.setYouTurn_isStripSlower;
            isTurnStripDistance = Properties.ToolSettings.Default.setYouTurn_isStripDistance;
            isTurnStripLine = Properties.ToolSettings.Default.setYouTurn_isStripLine;
        }
    }
}
