using AgLibrary.Logging;
using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    // The two smart U-turn switches of the Smart features window: smooth turns and the implement kept inside
    // the boundary. Saved with the tool profile; the turn lines are rebuilt because the implement inset may change.
    public partial class FormGPS
    {
        public void SetSmartUTurn(bool smooth, bool toolInside)
        {
            yt.isSmoothTurn = smooth;
            yt.isToolInside = toolInside;
            Properties.ToolSettings.Default.setYouTurn_isSmooth = smooth;
            Properties.ToolSettings.Default.setYouTurn_isToolInside = toolInside;
            Properties.ToolSettings.Default.Save();

            bnd.BuildTurnLines();
            // never the turn being driven (the window stays open while driving): clearing it would end the turn
            // halfway and steer straight for the next line; the new switches apply from the next turn on
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
            btnAutoYouTurn.Image = YouTurnButtonImage(yt.isYouTurnBtnOn);
        }

        /// <summary>The turn assistance switches: preview, countdown, fallback and U-turns only. The planned turn is made again.</summary>
        public void SetSmartUTurnAssist(bool preview, bool countdown, bool fallback, bool uOnly)
        {
            yt.isPreview = preview;
            yt.isCountdown = countdown;
            yt.isFallback = fallback;
            yt.isUOnly = uOnly;
            Properties.ToolSettings.Default.setYouTurn_isPreview = preview;
            Properties.ToolSettings.Default.setYouTurn_isCountdown = countdown;
            Properties.ToolSettings.Default.setYouTurn_isFallback = fallback;
            Properties.ToolSettings.Default.setYouTurn_isUOnly = uOnly;
            Properties.ToolSettings.Default.Save();

            // never the turn being driven: the new switches apply from the next turn on
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
            btnAutoYouTurn.Image = YouTurnButtonImage(yt.isYouTurnBtnOn);
        }

        /// <summary>The fallback's one-sided omega (into the next line, no bulge to the boundary side, no reversing).</summary>
        public void SetOneSided(bool on)
        {
            yt.isOneSided = on;
            Properties.ToolSettings.Default.setYouTurn_isOneSided = on;
            Properties.ToolSettings.Default.Save();
            // never the turn being driven: from the next turn on
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
            btnAutoYouTurn.Image = YouTurnButtonImage(yt.isYouTurnBtnOn);
        }

        /// <summary>The fallback's reversing K-turn (before a skipped row; mounted implements only).</summary>
        public void SetKFallback(bool on)
        {
            yt.isKFallback = on;
            Properties.ToolSettings.Default.setYouTurn_isKFallback = on;
            Properties.ToolSettings.Default.Save();
            // never the turn being driven: from the next turn on
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
            btnAutoYouTurn.Image = YouTurnButtonImage(yt.isYouTurnBtnOn);
        }

        /// <summary>The boundary section switch: a section stays on while at least half of it is inside the boundary.</summary>
        public void SetSectionHalfIn(bool on)
        {
            tool.isSectionHalfIn = on;
            Properties.ToolSettings.Default.setTool_isSectionHalfIn = on;
            Properties.ToolSettings.Default.Save();
        }

        /// <summary>The U-turn strip switch: the field ends where the turns are made are left unworked (Smart features, Headland).</summary>
        public void SetTurnHeadland(bool on)
        {
            bnd.isTurnHeadland = on;
            Properties.ToolSettings.Default.setYouTurn_isTurnHeadland = on;
            Properties.ToolSettings.Default.Save();
            btnAutoYouTurn.Image = YouTurnButtonImage(yt.isYouTurnBtnOn);
            // the planned turn is made again with or without the strip (never the turn being driven)
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
        }

        /// <summary>
        /// The strip's depth set by hand, one implement width deeper (+1) or shallower (-1); below one width it is
        /// set by the next U-turn again. Saved with the field.
        /// </summary>
        public void StepTurnStripPasses(int delta)
        {
            double swath = tool.width - tool.overlap;
            double need = CTurnHeadland.StepPasses(bnd.turnHeadNeed, swath, delta);
            if (need == bnd.turnHeadNeed) return;
            if (need > 0)
            {
                bnd.turnHeadNeed = need;
                FileSaveTurnHeadland();
                Log.EventWriter("U-turn strip: set by hand to " + Math.Round(need / swath) + " implement widths (" + need.ToString("0.0") + " m)");
            }
            else bnd.ResetTurnHeadland();
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
        }

        /// <summary>
        /// The U-turn strip parts, each on its own: later turns planned slower to start inside the strip, the distance
        /// to the cut line, the cut line drawn on the map. Saved with the tool profile.
        /// </summary>
        public void SetTurnStripParts(bool slower, bool distance, bool line)
        {
            bnd.isTurnStripSlower = slower;
            bnd.isTurnStripDistance = distance;
            bnd.isTurnStripLine = line;
            Properties.ToolSettings.Default.setYouTurn_isStripSlower = slower;
            Properties.ToolSettings.Default.setYouTurn_isStripDistance = distance;
            Properties.ToolSettings.Default.setYouTurn_isStripLine = line;
            Properties.ToolSettings.Default.Save();
            // the planned turn is made again with or without the slower planning (never the turn being driven)
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
        }

        /// <summary>The U-turn strip's depth is set again by the next U-turn (the planned turn is made again for it).</summary>
        public void ResetTurnHeadland()
        {
            bnd.ResetTurnHeadland();
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
        }

        /// <summary>
        /// Make the lines to work the U-turn strip on (one per field end, the first pass's edge on the boundary, so
        /// whole passes fill the strip up to the cut line). Earlier ones are replaced. Returns how many were made.
        /// </summary>
        public int CreateTurnStripTracks()
        {
            List<CTurnStrip.PassLine> lines = bnd.TurnStripPassLines();
            if (lines.Count == 0) return 0;

            string prefix = AgLibrary.Localization.UiTranslator.TrText("Strip pass") + " ";
            CTrk current = trk.idx >= 0 && trk.idx < trk.gArr.Count ? trk.gArr[trk.idx] : null;
            trk.gArr.RemoveAll(t => t.name != null && t.name.StartsWith(prefix) && t != current);

            int n = 0;
            foreach (CTurnStrip.PassLine line in lines)
            {
                var t = new CTrk { name = prefix + (++n) };
                vec3 a = line.Points[0], b = line.Points[line.Points.Count - 1];
                if (line.IsStraight)
                {
                    t.mode = TrackMode.AB;
                    t.ptA = new vec2(a.easting, a.northing);
                    t.ptB = new vec2(b.easting, b.northing);
                    t.heading = Math.Atan2(b.easting - a.easting, b.northing - a.northing);
                    if (t.heading < 0) t.heading += glm.twoPI;
                }
                else
                {
                    var pts = new List<vec3>(line.Points);
                    CABCurve.MakePointMinimumSpacing(ref pts, 1.6);
                    CABCurve.CalculateHeadings(ref pts);
                    double x = 0, y = 0;
                    foreach (vec3 p in pts) { x += Math.Cos(p.heading); y += Math.Sin(p.heading); }
                    t.heading = Math.Atan2(y, x);
                    if (t.heading < 0) t.heading += glm.twoPI;
                    curve.AddFirstLastPoints(ref pts);
                    CABCurve.CalculateHeadings(ref pts);
                    t.mode = TrackMode.Curve;
                    t.ptA = new vec2(pts[0].easting, pts[0].northing);
                    t.ptB = new vec2(pts[pts.Count - 1].easting, pts[pts.Count - 1].northing);
                    foreach (vec3 p in pts) t.curvePts.Add(new vec3(p));
                }
                trk.gArr.Add(t);
            }
            trk.idx = current == null ? -1 : trk.gArr.IndexOf(current);
            FileSaveTracks();
            Log.EventWriter("U-turn strip: " + n + " lines made to work the strip on");
            return n;
        }

        private System.Drawing.Image youTurnOnSmart, youTurnOffSmart;

        /// <summary>The U-turn button picture: green on / red off, with sparkles while a smart U-turn switch is on.</summary>
        public System.Drawing.Image YouTurnButtonImage(bool on)
        {
            if (!yt.isSmoothTurn && !yt.isToolInside && !yt.isPreview && !yt.isCountdown && !yt.isFallback && !yt.isUOnly && !yt.isKFallback && !yt.isOneSided && !bnd.isTurnHeadland)
                return on ? Properties.Resources.Youturn80 : Properties.Resources.YouTurnNo;
            if (on) return youTurnOnSmart ?? (youTurnOnSmart = UiIcons.WithSparkles(Properties.Resources.Youturn80));
            return youTurnOffSmart ?? (youTurnOffSmart = UiIcons.WithSparkles(Properties.Resources.YouTurnNo));
        }
    }
}
