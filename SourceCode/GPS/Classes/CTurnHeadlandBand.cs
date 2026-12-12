using AgLibrary.Logging;
using OpenTK.Graphics.OpenGL;
using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    // The U-turn strip (Smart features, Headland): the field ends where the turns are made are left unworked. The
    // first turn of the field sets its depth (whole implement widths), and it works through the headland section
    // control - in place of a headland the field does not have. Measured along the lines (CTurnStrip).
    public partial class CBoundary
    {
        /// <summary>The switch: leave the turn strip at the field ends unworked.</summary>
        public bool isTurnHeadland;

        /// <summary>Later turns are planned slower so they start inside the strip (off: they start where they do).</summary>
        public bool isTurnStripSlower = true;

        /// <summary>The distance to the cut line is shown in the headland distance box.</summary>
        public bool isTurnStripDistance = true;

        /// <summary>The cut line is drawn on the map (the sections switch at it either way).</summary>
        public bool isTurnStripLine = true;

        /// <summary>How deep the field's first turn started, from the field end (m); 0 = not yet. Saved with the field.</summary>
        public double turnHeadNeed;

        /// <summary>The heading of the field's lines the strip is cut for (NaN: none yet). Saved with the field.</summary>
        public double turnStripHeading = double.NaN;

        // the current line runs across the field's lines (a pass in the strip): the strip does nothing then
        private bool isStripAcross;

        private double builtBandWidth, builtBandHeading = double.NaN;
        private int builtBandCount = -1;

        /// <summary>The strip's depth: whole implement widths that hold the turns. 0 until a turn was seen.</summary>
        public double TurnHeadlandWidth => CTurnHeadland.Width(turnHeadNeed, mf.tool.width - mf.tool.overlap);

        /// <summary>True if the field has a headland of its own (that one is used, never the strip).</summary>
        public bool HasOwnHeadland => bndList.Count > 0 && bndList[0].hdLine.Count > 0;

        /// <summary>The strip switches the sections now: switch on, U-turn on, no headland of the field's own.</summary>
        public bool IsTurnHeadlandActive => isTurnHeadland && mf.yt.isYouTurnBtnOn && !HasOwnHeadland
            && bndList.Count > 0 && turnStrip.HasCut && !isStripAcross;

        /// <summary>The sections are switched by a headland line: the field's own headland, or the turn strip.</summary>
        public bool IsHeadlandSectionControl => (isHeadlandOn && isSectionControlledByHeadland) || IsTurnHeadlandActive;

        // the strip of the current field and line
        private readonly CTurnStrip turnStrip = new CTurnStrip();

        /// <summary>True if the point is in the U-turn strip (the turns' part of the field end, left unworked).</summary>
        public bool IsInTurnStrip(vec2 pt) => turnStrip.InStrip(pt.easting, pt.northing);

        // the heading the lines run at: only straight and curved tracks have field ends to leave
        private bool TrackHeading(out double heading, out bool isCurve)
        {
            heading = 0;
            isCurve = false;
            CTrack trk = mf.trk;
            if (trk == null || trk.idx < 0 || trk.idx >= trk.gArr.Count) return false;
            CTrk t = trk.gArr[trk.idx];
            if (t.mode != TrackMode.AB && t.mode != TrackMode.Curve) return false;
            heading = t.heading;
            isCurve = t.mode == TrackMode.Curve;
            return true;
        }

        /// <summary>Every frame: the strip made again when its depth, the line's heading or the boundaries changed.</summary>
        public void KeepTurnHeadland()
        {
            double heading = double.NaN;
            bool on = isTurnHeadland && TrackHeading(out heading, out _);
            // a line across the field's lines works the strip: keep the strip of the field's lines, switched off.
            // Until the depth is set the strip follows the chosen line, so the first turn is measured along it.
            isStripAcross = on && CTurnHeadland.IsAcross(heading, turnStripHeading, turnHeadNeed > 0);
            if (isStripAcross) heading = turnStripHeading;
            else if (on && (double.IsNaN(turnStripHeading) || Math.Abs(heading - turnStripHeading) > 1e-9))
            {
                turnStripHeading = heading;
                if (turnHeadNeed > 0) mf.FileSaveTurnHeadland();
            }
            double width = on ? TurnHeadlandWidth : 0;
            if (!on) heading = double.NaN;

            if (width == builtBandWidth && bndList.Count == builtBandCount
                && (double.IsNaN(heading) ? double.IsNaN(builtBandHeading) : Math.Abs(heading - builtBandHeading) < 1e-6)) return;

            builtBandWidth = width;
            builtBandHeading = heading;
            builtBandCount = bndList.Count;
            if (!on) { turnStrip.Clear(); return; }

            // the outer fence first, then the inner ones that are not driven through
            var fences = new List<List<vec3>>();
            foreach (CBoundaryList b in bndList)
                if (!b.isDriveThru) fences.Add(b.fenceLine);
            turnStrip.Build(fences, heading, width);
        }

        /// <summary>How deep a turn starts: where its path leaves the line, from the nearest field end (m); MaxValue if unknown.</summary>
        public double TurnStartDepth(List<vec3> path)
        {
            if (path == null || path.Count < 3 || bndList.Count == 0) return double.MaxValue;
            if (!TrackHeading(out double heading, out bool isCurve)) return double.MaxValue;

            List<vec3> curList = mf.curve.curList;
            Func<vec3, double> offLine = isCurve && curList.Count > 1
                ? (p => CTurnHeadland.PolylineDistance(curList, p))
                : CTurnHeadland.StraightOffLine(path[0], heading);
            vec3 departure = path[CTurnHeadland.DepartureIndex(path, offLine)];

            // the field end this line runs into, square to it (the same measure as the strip)
            KeepTurnHeadland();
            return turnStrip.StartDepth(departure.easting, departure.northing);
        }

        /// <summary>The strip in use for the turns: switch on, no headland of the field's own, its depth known.</summary>
        public bool IsTurnStripSet => isTurnHeadland && !HasOwnHeadland && TurnHeadlandWidth > 0;

        /// <summary>True if this turn starts inside the strip (always while there is no strip yet).</summary>
        public bool TurnFitsStrip(List<vec3> path)
        {
            if (!IsTurnStripSet) return true;
            return CTurnHeadland.Fits(TurnStartDepth(path), TurnHeadlandWidth);
        }

        /// <summary>
        /// A turn was just made: the first one of the field sets the strip's depth, which then stays (later turns are
        /// planned slow enough to start inside it), so the cut line never moves while the field is worked.
        /// </summary>
        public void NoteTurn(List<vec3> path)
        {
            if (!isTurnHeadland || HasOwnHeadland || turnHeadNeed > 0) return;
            double need = CTurnHeadland.Learn(0, TurnStartDepth(path));
            if (!(need > 0)) return;

            turnHeadNeed = need;
            mf.FileSaveTurnHeadland();
            double width = TurnHeadlandWidth;
            Log.EventWriter("U-turn strip: the turn starts " + need.ToString("0.0") + " m from the field end, the strip is "
                + width.ToString("0.0") + " m (" + Math.Round(width / (mf.tool.width - mf.tool.overlap)) + " implement widths)");
        }

        /// <summary>The strip's depth is set again by the next U-turn (Smart features).</summary>
        public void ResetTurnHeadland()
        {
            turnHeadNeed = 0;
            turnStripHeading = double.NaN;
            mf.FileSaveTurnHeadland();
            Log.EventWriter("U-turn strip: set again at the next U-turn");
        }

        /// <summary>The lines to work the strip on afterwards: one per field end, the first pass's edge on the boundary.</summary>
        public List<CTurnStrip.PassLine> TurnStripPassLines()
        {
            KeepTurnHeadland();
            return turnStrip.EndPassLines(mf.tool.width - mf.tool.overlap);
        }

        /// <summary>
        /// How far ahead the cut line is from the tool (m): leaving the strip and in the turn, where the next line is
        /// worked from; otherwise the line at the field end ahead. Null when the strip does not switch the sections.
        /// </summary>
        public double? TurnStripDistance()
        {
            if (!isTurnStripDistance || isHeadlandOn || !IsTurnHeadlandActive) return null;
            double d;
            List<vec3> path = mf.yt.ytList;
            // the turn path starts with a run-in on the line: until the implement is in the strip, the cut line ahead
            bool toolInStrip = turnStrip.InStrip(mf.toolPivotPos.easting, mf.toolPivotPos.northing);
            if (mf.yt.isYouTurnTriggered && toolInStrip && path != null && path.Count > 1)
            {
                // in the turn: the rest of the turn, then from its end out of the strip to where the next line is
                // worked, and the implement that far behind the vehicle (ahead of it when mounted at the front)
                int at = Math.Min(Math.Max(0, mf.yt.TurnPathIndex), path.Count - 1);
                vec3 end = path[path.Count - 1];
                double rest = Math.Max(0, CTurnHeadland.PathLengthFrom(path, at) - glm.Distance(path[at], mf.pivotAxlePos));
                double behind = glm.Distance(mf.pivotAxlePos, mf.toolPivotPos) * (mf.tool.isToolFrontFixed ? -1 : 1);
                d = rest + turnStrip.DistanceOutOfStrip(end.easting, end.northing, end.heading) + behind;
            }
            else d = turnStrip.DistanceToCut(mf.toolPivotPos.easting, mf.toolPivotPos.northing, mf.toolPivotPos.heading);
            return double.IsNaN(d) ? (double?)null : d;
        }

        /// <summary>The cut line on the map (only while the strip switches the sections).</summary>
        public void DrawTurnHeadland(float lineWidth)
        {
            if (!isTurnStripLine || !IsTurnHeadlandActive) return;
            GL.LineWidth(lineWidth * 3);
            GL.Color4(0, 0, 0, 0.8f);
            DrawCutLines();
            GL.LineWidth(lineWidth);
            GL.Color4(1.0f, 0.62f, 0.15f, 1.0f);
            DrawCutLines();
        }

        /// <summary>The cut line into the section control picture, in the headland line's colour (250 green).</summary>
        public void DrawTurnHeadlandForSections()
        {
            if (!IsTurnHeadlandActive) return;
            GL.LineWidth(3);
            GL.Color3((byte)0, (byte)250, (byte)0);
            DrawCutLines();
        }

        // only the cut lines across the field ends: along the sides the strip's polygon is the fence itself
        private void DrawCutLines()
        {
            GL.Begin(PrimitiveType.Lines);
            foreach (vec3 p in turnStrip.CutPoints) GL.Vertex3(p.easting, p.northing, 0);
            GL.End();
        }
    }
}
