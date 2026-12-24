using AgOpenGPS.Core.Translations;
using AgLibrary.Logging;
using AgOpenGPS.Core.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The field planner: lays out the program's own AB line, U-turns, headland (at the ends, all around or on chosen
    // sides) and work order ahead of the work, instead of by hand. The window is FormFieldPlan; the plan CFieldPlanner.
    public partial class FormGPS
    {
        /// <summary>The turn speed the headland is planned for (km/h): turns at the field end slower than this fit in it.</summary>
        public const double FieldPlanTurnKmh = 10;

        /// <summary>The work speed the plans' times are worked out with (km/h).</summary>
        public const double FieldPlanWorkKmh = 8;

        public void OpenFieldPlanner()
        {
            foreach (Form f in Application.OpenForms)
                if (f is FormFieldPlan open)
                {
                    open.Activate();
                    return;
                }
            new FormFieldPlan(this).Show(this);
        }

        /// <summary>The field's outer boundary (local east, north), or null when there is none.</summary>
        public List<vec2> FieldPlanFence()
        {
            if (bnd.bndList.Count == 0 || bnd.bndList[0].fenceLine.Count < 3) return null;
            return bnd.bndList[0].fenceLine.Select(p => new vec2(p.easting, p.northing)).ToList();
        }

        // the inner boundaries that are not driven through, with their index in bndList
        private List<int> FieldPlanObstacleIndexes()
        {
            var list = new List<int>();
            for (int i = 1; i < bnd.bndList.Count; i++)
                if (!bnd.bndList[i].isDriveThru && bnd.bndList[i].fenceLine.Count >= 3) list.Add(i);
            return list;
        }

        /// <summary>The field and the machine as the planner sees them (the farmer's choices are set by the window).</summary>
        public PlanSetup FieldPlanSetup()
        {
            var s = new PlanSetup
            {
                Fence = FieldPlanFence(),
                SwathM = tool.SwathWidth,
                RadiusM = yt.youTurnRadius,
                Sigma = FieldPlanSigma(),
                TurnLineM = yt.uturnDistanceFromBoundary,
                InsetM = yt.isToolInside ? yt.ComputeToolInset() : 0,
                UOnly = yt.isUOnly,
                OneSided = true,
                WorkKmh = FieldPlanWorkKmh,
                TurnKmh = FieldPlanTurnKmh,
                Near = new vec2(pivotAxlePos.easting, pivotAxlePos.northing),
                Headland = PlanHeadland.Auto,
            };
            foreach (int i in FieldPlanObstacleIndexes())
                s.Obstacles.Add(bnd.bndList[i].fenceLine.Select(p => new vec2(p.easting, p.northing)).ToList());
            return s;
        }

        // the turn's sharpness at the planned turn speed
        private double FieldPlanSigma()
        {
            double sigma = CTurnShape.Sharpness(SteerTurnRateDegS, FieldPlanTurnKmh / 3.6, vehicle.VehicleConfig.Wheelbase, yt.youTurnRadius);
            return double.IsNaN(sigma) ? 1.0 / (yt.youTurnRadius * yt.youTurnRadius) : sigma;
        }

        /// <summary>What is missing before the field can be planned or the plan driven (English; empty: all there).</summary>
        public List<string> FieldPlanChecklist()
        {
            var missing = new List<string>();
            if (!isJobStarted) missing.Add("Open a field first");
            else if (bnd.bndList.Count == 0 || bnd.bndList[0].fenceLine.Count < 3) missing.Add("A field boundary is needed");
            if (!(tool.SwathWidth > 0.5)) missing.Add("Set the implement width (Settings, Tool)");
            if (!(yt.youTurnRadius > 0.5)) missing.Add("Set the U-turn radius (U-turn settings)");
            if (pn.fixQuality != 4) missing.Add("No RTK fix: the plan is made, but drive it with RTK");
            return missing;
        }

        /// <summary>The names the planner's tracks get (translated), so a new plan replaces the old one.</summary>
        private static string PlanName => AgLibrary.Localization.UiTranslator.TrText("Field plan");
        private static string SidePassPrefix => AgLibrary.Localization.UiTranslator.TrText("Side pass") + " ";
        private static string HeadlandPassName => AgLibrary.Localization.UiTranslator.TrText("Headland pass");

        /// <summary>
        /// Use the plan: its first pass as the AB line (selected), the side passes and the headland pass as lines to pick
        /// later, the work order (skip 0 or the blocks), the fallback with the one-sided omega, and the headland - the
        /// U-turn strip at the ends, or the program's own headland line all around or on the chosen sides. Returns null
        /// when done, else why not (English).
        /// </summary>
        public string ApplyFieldPlan(PlanSetup s, PlanResult r)
        {
            if (yt.isYouTurnTriggered) return "Not while a U-turn is being driven";
            if (bnd.bndList.Count == 0) return "A field boundary is needed";
            if (r == null || !r.Ok) return "This plan cannot be used";
            if (s.Order == PlanOrder.Blocks && r.Skip > cboxpRowWidth.Items.Count)
                return "The blocks need a bigger skip than the program has: use the next pass";

            // the tracks: the old plan's go, the current line stays if it is not one of them
            // another line: the steering is not swung over to it
            if (isBtnAutoSteerOn)
            {
                PressAutoSteer();
                TimedMessageBox(2000, gStr.gsGuidanceStopped, "Track Changed");
            }
            if (yt.isYouTurnBtnOn) PressAutoYouTurn();

            CTrk current = trk.idx >= 0 && trk.idx < trk.gArr.Count ? trk.gArr[trk.idx] : null;
            trk.gArr.RemoveAll(t => t.name == PlanName || t.name == HeadlandPassName || (t.name != null && t.name.StartsWith(SidePassPrefix)));
            if (current != null && !trk.gArr.Contains(current)) current = null;

            CFieldPlanner.Range(r.Fence, r.Heading, out _, out _, out double minA, out double maxA);
            int n = 0;
            foreach (PlanLane lane in r.Lanes.Where(l => l.IsSide))
                trk.gArr.Add(new CTrk
                {
                    name = SidePassPrefix + (++n),
                    mode = TrackMode.AB,
                    ptA = CFieldPlanner.Point(r.Heading, lane.Cross, minA),
                    ptB = CFieldPlanner.Point(r.Heading, lane.Cross, maxA),
                    heading = r.Heading,
                    isVisible = true
                });
            if (r.Headland != PlanHeadland.Ends && r.RingLines.Count > 0) trk.gArr.Add(HeadlandPassTrack(r.RingLines[0]));
            trk.gArr.Add(new CTrk { name = PlanName, mode = TrackMode.AB, ptA = r.FirstA, ptB = r.FirstB, heading = r.Heading, isVisible = true });
            trk.isAutoTrack = false;
            trk.idx = trk.gArr.Count - 1;
            ABLine.isABValid = false;
            curve.isCurveValid = false;
            twoSecondCounter = 100;

            // the work order: into the next line (skip 0), or the blocks (the alternating skip, U-turns only)
            if (s.Order == PlanOrder.Blocks)
            {
                yt.skipMode = SkipMode.Alternative;
                btnYouSkipEnable.Image = Properties.Resources.YouSkipOn;
                yt.rowSkipsWidth = r.Skip;
            }
            else
            {
                yt.skipMode = SkipMode.Normal;
                btnYouSkipEnable.Image = Properties.Resources.YouSkipOff;
                yt.rowSkipsWidth = 1;
            }
            yt.Set_Alternate_skips();
            Properties.ToolSettings.Default.set_youSkipWidth = yt.rowSkipsWidth;
            Properties.ToolSettings.Default.Save();
            if (cboxpRowWidth.Items.Count >= yt.rowSkipsWidth && cboxpRowWidth.SelectedIndex != yt.rowSkipsWidth - 1)
                cboxpRowWidth.SelectedIndex = yt.rowSkipsWidth - 1;
            if (!yt.isFallback) SetSmartUTurnAssist(yt.isPreview, yt.isCountdown, true, yt.isUOnly);
            if (!yt.isOneSided) SetOneSided(true);

            // the headland
            bool hadOwn = bnd.HasOwnHeadland;
            if (hadOwn) BackUpHeadland();
            if (r.Headland == PlanHeadland.Ends)
            {
                // the U-turn strip works only where the field has no headland of its own
                foreach (CBoundaryList b in bnd.bndList) b.hdLine.Clear();
                if (hadOwn) FileSaveHeadland();
                bnd.isHeadlandOn = false;
                if (!bnd.isTurnHeadland) SetTurnHeadland(true);
                bnd.turnHeadNeed = r.EndNeedM;
                bnd.turnStripHeading = r.Heading;
                FileSaveTurnHeadland();
                CreateTurnStripTracks();
            }
            else
            {
                bool cw = CPlanGeometry.SignedArea(FieldPlanFence()) < 0;
                bnd.bndList[0].hdLine.Clear();
                bnd.bndList[0].hdLine.AddRange(HeadlandLine(r.WorkArea, cw));
                List<int> inner = FieldPlanObstacleIndexes();
                for (int i = 1; i < bnd.bndList.Count; i++) bnd.bndList[i].hdLine.Clear();
                if (s.AroundObstacles)
                    for (int j = 0; j < inner.Count && j < r.ObstacleAreas.Count; j++)
                        bnd.bndList[inner[j]].hdLine.AddRange(HeadlandLine(r.ObstacleAreas[j], CPlanGeometry.SignedArea(bnd.bndList[inner[j]].fenceLine.Select(p => new vec2(p.easting, p.northing)).ToList()) < 0));
                FileSaveHeadland();
                bnd.isHeadlandOn = true;
                btnHeadlandOnOff.Image = Properties.Resources.HeadlandOn;
                bnd.isSectionControlledByHeadland = true;
                Properties.ToolSettings.Default.setHeadland_isSectionControlled = true;
                Properties.ToolSettings.Default.Save();
                PanelsAndOGLSize();
            }

            FileSaveTracks();
            SaveFieldPlan(s, r);
            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();
            PanelUpdateRightAndBottom();
            Log.EventWriter("Field plan used: heading " + (r.Heading * 180 / Math.PI).ToString("0.0", CultureInfo.InvariantCulture)
                + ", headland " + r.Headland + " " + r.HeadlandM.ToString("0.0", CultureInfo.InvariantCulture) + " m, " + s.Order
                + " (skip " + r.Skip + "), " + r.MainLanes + " passes, " + r.SideStart + "+" + r.SideFar + " side passes");
            return null;
        }

        // the headland line as the program keeps it: a point every metre or so, with headings, the fence's way round
        private static List<vec3> HeadlandLine(List<vec2> ring, bool clockwise)
        {
            var pts = CPlanGeometry.Densify(ring, 1.0).Select(p => new vec3(p.easting, p.northing, 0)).ToList();
            if (clockwise) pts.Reverse();
            CABCurve.CalculateHeadings(ref pts);
            return pts;
        }

        // the first headland pass as a boundary curve: the next ones are its neighbours, as with any curve
        private CTrk HeadlandPassTrack(List<vec2> ring)
        {
            var pts = CPlanGeometry.Densify(ring, 1.6).Select(p => new vec3(p.easting, p.northing, 0)).ToList();
            CABCurve.CalculateHeadings(ref pts);
            pts.Add(new vec3(pts[0]));
            var t = new CTrk
            {
                name = HeadlandPassName,
                mode = TrackMode.bndCurve,
                ptA = new vec2(pts[0].easting, pts[0].northing),
                ptB = new vec2(pts[pts.Count - 2].easting, pts[pts.Count - 2].northing),
                heading = 0,
                isVisible = true
            };
            foreach (vec3 p in pts) t.curvePts.Add(p);
            return t;
        }

        // the field's own headland is kept in a copy before the plan replaces it
        private void BackUpHeadland()
        {
            try
            {
                string dir = GetFieldDir(true);
                string file = Path.Combine(dir, "Headland.txt");
                if (File.Exists(file)) File.Copy(file, Path.Combine(dir, "Headland_before_plan.txt"), true);
            }
            catch (Exception ex)
            {
                Log.EventWriter("Headland copy not made: " + ex.Message);
            }
        }

        // ---------------- the plan's choices, kept with the field ----------------

        private string FieldPlanFile => Path.Combine(GetFieldDir(true), "FieldPlan.txt");

        private void SaveFieldPlan(PlanSetup s, PlanResult r)
        {
            if (!isJobStarted) return;
            try
            {
                var c = CultureInfo.InvariantCulture;
                File.WriteAllLines(FieldPlanFile, new[]
                {
                    "Heading=" + r.Heading.ToString("0.000000", c),
                    "Headland=" + s.Headland,
                    "Rings=" + s.Rings,
                    "Order=" + s.Order,
                    "SidePasses=" + s.SidePasses,
                    "StartFar=" + s.StartFar,
                    "LeftoverAtStart=" + s.LeftoverAtStart,
                    "AroundObstacles=" + s.AroundObstacles,
                    "Chosen=" + string.Join(",", s.ChosenSides.OrderBy(i => i)),
                    "Swath=" + s.SwathM.ToString("0.000", c),
                });
            }
            catch (Exception ex)
            {
                Log.EventWriter("FieldPlan.txt not saved: " + ex.Message);
            }
        }

        /// <summary>The field's saved plan choices into the setup; the heading it was made at (NaN none) and its implement width (0 none).</summary>
        public void LoadFieldPlan(PlanSetup s, out double heading, out double swath)
        {
            heading = double.NaN;
            swath = 0;
            if (!isJobStarted) return;
            try
            {
                if (!File.Exists(FieldPlanFile)) return;
                var c = CultureInfo.InvariantCulture;
                foreach (string line in File.ReadAllLines(FieldPlanFile))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "Heading": if (double.TryParse(v, NumberStyles.Float, c, out double h)) heading = h; break;
                        case "Headland": if (Enum.TryParse(v, out PlanHeadland hd)) s.Headland = hd; break;
                        case "Rings": if (int.TryParse(v, out int rings)) s.Rings = Math.Max(0, rings); break;
                        case "Order": if (Enum.TryParse(v, out PlanOrder o)) s.Order = o; break;
                        case "SidePasses": if (bool.TryParse(v, out bool sp)) s.SidePasses = sp; break;
                        case "StartFar": if (bool.TryParse(v, out bool sf)) s.StartFar = sf; break;
                        case "LeftoverAtStart": if (bool.TryParse(v, out bool la)) s.LeftoverAtStart = la; break;
                        case "AroundObstacles": if (bool.TryParse(v, out bool ao)) s.AroundObstacles = ao; break;
                        case "Chosen":
                            s.ChosenSides.Clear();
                            foreach (string part in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                                if (int.TryParse(part, out int side)) s.ChosenSides.Add(side);
                            break;
                        case "Swath": if (double.TryParse(v, NumberStyles.Float, c, out double w)) swath = w; break;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.EventWriter("FieldPlan.txt not read: " + ex.Message);
            }
        }
    }
}
