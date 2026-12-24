using AgLibrary.Logging;
using OpenTK.Graphics.OpenGL;
using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    public enum SkipMode { Normal, Alternative, IgnoreWorkedTracks };

    public class CYouTurn
    {
        #region Fields
        //copy of the mainform address
        private readonly FormGPS mf;

        /// <summary>/// triggered right after youTurnTriggerPoint is set /// </summary>
        public bool isYouTurnTriggered, isGoingStraightThrough = false;

        /// <summary>  /// turning right or left?/// </summary>
        public bool isTurnLeft;
        private int semiCircleIndex = -1;

        /// <summary> /// Is the youturn button enabled? /// </summary>
        public bool isYouTurnBtnOn;

        public double youTurnRadius;

        public int rowSkipsWidth = 1, uTurnSmoothing;

        public bool previousBigSkip = true;
        public SkipMode skipMode = SkipMode.Normal;
        public int rowSkipsWidth2 = 3, turnSkips = 2;

        /// <summary>  /// distance from headland as offset where to start turn shape /// </summary>
        public int youTurnStartOffset;

        //guidance values
        public double distanceFromCurrentLine, uturnDistanceFromBoundary;

        private int A, B;
        private bool isHeadingSameWay = true;
        public bool isTurnCreationTooClose = false, isTurnCreationNotCrossingError = false, turnTooCloseTrigger = false;

        public vec2 goalPointYT = new vec2(0, 0);
        public vec2 radiusPointYT = new vec2(0, 0);
        public double steerAngleYT, rEastYT, rNorthYT, ppRadiusYT;

        //list of points for scaled and rotated YouTurn line, used for pattern, dubins, abcurve, abline
        public List<vec3> ytList = new List<vec3>();
        private List<vec3> ytList2 = new List<vec3>();

        //next curve or line to build out turn and point over
        public List<vec3> nextCurve = new List<vec3>();

        //if we continue on the same line or change to the next one after the uTurn
        public bool isOutSameCurve;

        public int uTurnStyle = 0;

        //is UTurn pattern in or out of bounds
        public bool isOutOfBounds = false;

        //sequence of operations of finding the next turn 0 to 3
        public int youTurnPhase;

        // Returns 1 if the lines intersect, otherwis
        public double iE = 0, iN = 0;

        // the list of possible bounds points
        public List<CClose> turnClosestList = new List<CClose>();

        //point at the farthest turn segment from pivotAxle
        public CClose closestTurnPt = new CClose();

        //where the in and out tangents cross for Albin curve
        public CClose inClosestTurnPt = new CClose();
        public CClose outClosestTurnPt = new CClose();
        public CClose startOfTurnPt = new CClose();

        //how far should the distance between points on the uTurn be
        private double pointSpacing;

        // Saved state before YouTurnTrigger, used to restore on mid-turn cancel
        private int savedCurvePathsAway, savedABLinePathsAway;
        private bool savedCurveHeadingSameWay, savedABLineHeadingSameWay;
        private bool savedIsTurnLeft;
        private bool? savedWorkSide;

        // the side of the field the work moves to (CTurnSide), kept for the track it was set on
        private bool? workSide;
        private int workSideTrack = -1;

        private bool LineHeadingSameWay()
        {
            bool isAB = mf.trk.idx >= 0 && mf.trk.idx < mf.trk.gArr.Count && mf.trk.gArr[mf.trk.idx].mode == TrackMode.AB;
            return isAB ? mf.ABLine.isHeadingSameWay : mf.curve.isHeadingSameWay;
        }

        /// <summary>Remember the side the work moves to from the turn direction now set (arrows, automatic turn).</summary>
        public void RememberTurnSide()
        {
            workSide = CTurnSide.Side(isTurnLeft, LineHeadingSameWay());
            workSideTrack = mf.trk.idx;
        }

        // before a new turn is built: the direction that goes to the work side the way the tractor drives now,
        // so a turn finished by hand does not send the next one back onto the worked pass
        private void TurnToWorkSide()
        {
            if (isYouTurnTriggered || youTurnPhase != 0) return;
            if (workSide == null || workSideTrack != mf.trk.idx) { RememberTurnSide(); return; }
            isTurnLeft = CTurnSide.TurnLeft(workSide.Value, LineHeadingSameWay());
        }
        private int savedRowSkipsWidth, savedTurnSkips;
        private bool savedPreviousBigSkip;

        // True while howManyPathsAway / isHeadingSameWay already point at the next pass (set by YouTurnTrigger)
        private bool isPathAdvancedForTurn;

        /// <summary>
        /// True from YouTurnTrigger until the turn completes or is cancelled. During this window
        /// ABLine/curve howManyPathsAway and isHeadingSameWay already describe the pass after the turn,
        /// while the vehicle and implement are still finishing the current pass or are in the headland.
        /// </summary>
        public bool IsPathAdvancedForTurn => isYouTurnTriggered && isPathAdvancedForTurn;

        // Pass the vehicle was on when the turn was triggered
        public int PreTriggerABLinePathsAway => savedABLinePathsAway;
        public bool PreTriggerABLineHeadingSameWay => savedABLineHeadingSameWay;
        public int PreTriggerCurvePathsAway => savedCurvePathsAway;
        public bool PreTriggerCurveHeadingSameWay => savedCurveHeadingSameWay;
        #endregion

        //constructor
        public CYouTurn(FormGPS _f)
        {
            mf = _f;

            uturnDistanceFromBoundary = Properties.ToolSettings.Default.set_youTurnDistanceFromBoundary;

            //how far before or after boundary line should turn happen
            youTurnStartOffset = Properties.ToolSettings.Default.set_youTurnExtensionLength;

            rowSkipsWidth = Properties.ToolSettings.Default.set_youSkipWidth;
            Set_Alternate_skips();

            ytList.Capacity = 128;

            youTurnRadius = Properties.ToolSettings.Default.set_youTurnRadius;

            uTurnStyle = Properties.ToolSettings.Default.set_uTurnStyle;

            uTurnSmoothing = (int)Properties.ToolSettings.Default.setAS_uTurnSmoothing;

            isSmoothTurn = Properties.ToolSettings.Default.setYouTurn_isSmooth;
            isToolInside = Properties.ToolSettings.Default.setYouTurn_isToolInside;
            isPreview = Properties.ToolSettings.Default.setYouTurn_isPreview;
            isCountdown = Properties.ToolSettings.Default.setYouTurn_isCountdown;
            isFallback = Properties.ToolSettings.Default.setYouTurn_isFallback;
            isUOnly = Properties.ToolSettings.Default.setYouTurn_isUOnly;
            isKFallback = Properties.ToolSettings.Default.setYouTurn_isKFallback;
            isOneSided = Properties.ToolSettings.Default.setYouTurn_isOneSided;
        }

        /// <summary>Wide and omega turns with continuous curvature (CTurnShape); off: the old circle and Dubins shapes.</summary>
        public bool isSmoothTurn = true;

        /// <summary>The turn line is moved in by the implement's overhang so the implement stays inside the boundary.</summary>
        public bool isToolInside = true;

        /// <summary>The implement's path is drawn ahead of each turn (green fits, yellow fits after a change, red does not).</summary>
        public bool isPreview = true;

        /// <summary>The distance to the turn changes colour; too fast for the planned turn: warning and a new plan.</summary>
        public bool isCountdown = true;

        /// <summary>A turn that does not fit is replaced by the other shape, then by one more skipped row.</summary>
        public bool isFallback = true;

        /// <summary>The fallback tries U-turns only (no omega turns).</summary>
        public bool isUOnly = false;

        /// <summary>The fallback may use a reversing K-turn into the same next line before a row is skipped (mounted implements).</summary>
        public bool isKFallback = false;

        /// <summary>The fallback may use a one-sided omega into the same next line (no bulge to the boundary side, no reversing).</summary>
        public bool isOneSided = true;

        /// <summary>The turn being built is the fallback's one-sided omega.</summary>
        private bool OneSidedNow => FallbackOn && fitChain != null && fitCandidate.Shape == TurnShapePick.OneSided;

        /// <summary>The turn being built or driven is a K-turn: the K-turn style, or the fallback's K-turn candidate.</summary>
        public bool IsKTurnNow => uTurnStyle == 1 || (FallbackOn && fitChain != null && fitCandidate.Shape == TurnShapePick.KTurn);

        /// <summary>The inset (m) the current turn lines were built with: 0 when off or for K-turns.</summary>
        public double toolInset;

        /// <summary>How far the turn line must move in for the current implement, vehicle and U-turn settings.</summary>
        // every point of the turn being built must also be clear this far further on, towards the headland
        // (CToolSweep.Push): the turn is held back for the implement, the turn line stays where it is
        private double pushE, pushN;

        // set when this turn does not fit held back: it is built the old way instead
        private bool forceNoPush;

        // the direction of travel into the headland of the turn being built (for the built-turn check)
        private double pushTravel = double.NaN;

        // extra hold-back along the travel for this turn, found by checking the built turn (CheckImplementInside)
        private double holdExtra;
        private int holdRounds;
        private bool fitWarned;
        // the extra hold-back of the last turn that was built, and whether a failed round went back to it
        private double lastBuiltExtra;
        private bool holdRestored;

        // the fallback order for this turn (isFallback, U-turns only): built when the turn's build starts, moved on
        // when a candidate does not fit, cleared in ResetCreatedYouTurn
        private List<TurnCandidate> fitChain;
        private int fitIndex;
        // the skip before this turn's extra skip; -1 = no extra skip was applied (nothing to restore)
        private int fitSkipBase = -1;
        // the skip mode the extra skip was applied in: another mode sets its own skip, which is not overwritten
        private SkipMode fitSkipMode;
        private bool fitMessageShown;
        private bool fitSkipLogged;
        // the shape the last build of this turn chose (for the "U only" message)
        private bool fitBuiltWide;
        // the saved skip at the trigger, for a cancelled turn
        private int savedFitSkipBase = -1;

        /// <summary>The fallback candidate the current turn is built as (Auto, no extra skip without the fallback).</summary>
        public TurnCandidate fitCandidate => fitChain != null && fitIndex >= 0 && fitIndex < fitChain.Count ? fitChain[fitIndex] : default(TurnCandidate);

        /// <summary>The current turn is not the first estimate: another candidate, an extra skipped row, or held back further.</summary>
        public bool FitChanged => (fitChain != null && fitIndex > 0) || fitCandidate.ExtraSkip > 0 || holdExtra > 0;

        private bool FallbackOn => isFallback && uTurnStyle == 0;

        // the skip to go back to after this turn, -1 = leave rowSkipsWidth as it is
        private int FitSkipToRestore => fitSkipBase >= 0 && skipMode == fitSkipMode ? fitSkipBase : -1;

        /// <summary>
        /// The fallback for the turn being built (after the skip for it is worked out): builds the candidate order
        /// once per turn and applies the current candidate's extra skip to rowSkipsWidth. sideOffset is the turn
        /// offset part that does not depend on the skip; isAB for the worked-track lookup.
        /// </summary>
        private void ApplyFitCandidate(double sideOffset, bool isAB)
        {
            if (!FallbackOn) return;
            // not during the start wait: the order is made on the call where the build goes on, with its sharpness
            if (fitChain == null && mf.makeUTurnCounter < 4) return;
            double swath = mf.tool.width - mf.tool.overlap;
            if (fitChain == null)
            {
                int baseSkip = fitSkipBase >= 0 ? fitSkipBase : rowSkipsWidth;
                double sigma = TurnSigma();
                Func<int, bool> wideFor = k => CTurnShape.UseWideTurn(swath * (baseSkip + k) + sideOffset, youTurnRadius, sigma, isSmoothTurn);
                // a trailed implement cannot be reversed reliably: no K-turn for it
                bool kAllowed = isKFallback && !mf.tool.isToolTrailing && !mf.tool.isToolTBT;
                fitChain = CTurnFallback.Chain(wideFor(0), isUOnly, skipMode != SkipMode.Alternative, wideFor, kAllowed, isOneSided);
                fitIndex = 0;
            }

            TurnCandidate c = fitCandidate;
            if (c.ExtraSkip > 0 && fitSkipBase < 0)
            {
                fitSkipBase = rowSkipsWidth;
                fitSkipMode = skipMode;
            }
            // once an extra skip was applied, every later candidate of this turn starts from the same base
            if (fitSkipBase >= 0)
            {
                int skip = CTurnFallback.SkipFor(fitSkipBase, c.ExtraSkip);
                // "ignore worked tracks": the extra row must not be a worked one, look on from there
                if (skipMode == SkipMode.IgnoreWorkedTracks && c.ExtraSkip > 0)
                    skip = GetNextNotWorkedTrack(isTurnLeft, skip, isAB);
                rowSkipsWidth = skip;
            }
        }

        // wide or omega for the turn being built: the geometry's choice, unless the fallback candidate forces a shape
        // (also the speed rebuild: it re-plans the same turn, so it keeps the shape the slower turn was built with)
        private bool FitWide(bool geometryWide)
        {
            if (speedRebuild && speedBackup != null)
            {
                fitBuiltWide = speedBackup.FitBuiltWide;
                return fitBuiltWide;
            }
            // the shape is always recorded, the speed rebuild needs it with or without the fallback
            fitBuiltWide = (!FallbackOn || fitChain == null) ? geometryWide : CTurnFallback.IsWide(fitCandidate.Shape, geometryWide);
            return fitBuiltWide;
        }

        /// <summary>
        /// The current candidate does not fit: build the next one from the start (same start wait, no new one), if
        /// there is a next one and the turn still starts far enough ahead. Never past the last resort (today's turn).
        /// </summary>
        private bool TryNextCandidate(string why)
        {
            if (!FallbackOn || fitChain == null || fitIndex + 1 >= fitChain.Count || fitCandidate.LastResort) return false;
            if (ytList != null && ytList.Count > 0)
            {
                double ahead = (ytList[0].easting - mf.pivotAxlePos.easting) * Math.Sin(pushTravel)
                    + (ytList[0].northing - mf.pivotAxlePos.northing) * Math.Cos(pushTravel);
                if (!CToolSweep.CanHoldBackMore(false, 0, ahead, 0)) return false;
            }

            fitIndex++;
            // the hold-back starts again for the new candidate, as in ResetCreatedYouTurn
            forceNoPush = false;
            pushE = pushN = 0;
            holdExtra = 0;
            holdRounds = 0;
            lastBuiltExtra = 0;
            holdRestored = false;
            forceOldShapes = false;
            // the next candidate finds its own way out (as after ResetCreatedYouTurn), not this one's same-curve flag
            isOutSameCurve = false;
            isOutOfBounds = false;
            youTurnPhase = 0;
            TurnCandidate c = fitCandidate;
            Log.EventWriter("U-turn: " + why + ", trying " + (c.LastResort ? "the turn as built without the fallback" : c.Shape.ToString())
                + " skip +" + c.ExtraSkip);
            return true;
        }

        // once per turn, when the built turn is kept: a skipped row, or an omega although only U-turns were wanted
        private void AnnounceFitCandidate(bool fits)
        {
            if (!FallbackOn || fitChain == null || fitMessageShown || youTurnPhase != 10) return;
            TurnCandidate c = fitCandidate;
            if (c.ExtraSkip > 0)
            {
                if (!fitSkipLogged)
                {
                    fitSkipLogged = true;
                    Log.EventWriter("U-turn: built with " + c.ExtraSkip + " more row(s) skipped" + (fits ? "" : ", the implement still does not fit"));
                }
                if (!fits) return;
                fitMessageShown = true;
                mf.TimedMessageBox(3000, AgLibrary.Localization.UiTranslator.TrText("U-Turn"),
                    AgLibrary.Localization.UiTranslator.TrText("Turn did not fit, extra rows skipped:") + " " + c.ExtraSkip);
            }
            else if (c.Shape == TurnShapePick.OneSided && !c.LastResort)
            {
                fitMessageShown = true;
                Log.EventWriter("U-turn: the omega does not fit, one-sided omega used (no bulge to the boundary side)");
            }
            else if (c.Shape == TurnShapePick.KTurn && !c.LastResort)
            {
                fitMessageShown = true;
                Log.EventWriter("U-turn: no turn into the next line fits, K-turn used");
                mf.TimedMessageBox(3000, AgLibrary.Localization.UiTranslator.TrText("U-Turn"),
                    AgLibrary.Localization.UiTranslator.TrText("K-turn: reverse after the arc"));
            }
            else if (isUOnly && c.LastResort && !fitBuiltWide)
            {
                fitMessageShown = true;
                Log.EventWriter("U-turn: no U-turn fits, omega used");
                mf.TimedMessageBox(3000, AgLibrary.Localization.UiTranslator.TrText("U-Turn"),
                    AgLibrary.Localization.UiTranslator.TrText("No U-turn fits, omega used"));
            }
        }

        private void SetTurnPush(double travelHeading, double turnLineHeading)
        {
            pushTravel = travelHeading;
            if (forceNoPush) { pushE = pushN = 0; return; }
            CToolSweep.Push(toolInset, travelHeading, turnLineHeading, out pushE, out pushN);
            if (holdExtra > 0 && !double.IsNaN(travelHeading))
            {
                pushE += Math.Sin(travelHeading) * holdExtra;
                pushN += Math.Cos(travelHeading) * holdExtra;
            }
        }

        /// <summary>
        /// The built U-turn checked with the implement driven along it: if a corner would still get closer to a
        /// boundary than the set distance, the turn is held back that much more and built again (3 rounds at
        /// most); if it cannot be, the driver is warned once for this turn. Only with the switch on, U-turns only.
        /// </summary>
        public void CheckImplementInside()
        {
            // a kept-aside turn was put back during the build (speed rebuild or fallback): it was checked when built
            if (speedRestored)
            {
                speedRestored = false;
                return;
            }

            // this build's check result is not known yet (the preview works it out itself if the check does not run)
            lastChecked = false;
            bool rebuilding = speedRebuild;
            bool fits = CheckBuiltTurn();
            // this candidate is kept: an earlier one kept aside by the fallback is no longer needed
            if (youTurnPhase == 10) fitBackup = null;

            // the U-turn strip: a turn that would start before the strip's line is planned slower until it starts inside
            if (youTurnPhase == 10 && mf.bnd.isTurnStripSlower && !mf.bnd.TurnFitsStrip(ytList))
            {
                if (IsKTurnNow)
                {
                    // a K-turn is not planned for a speed: the next candidate, else it is kept as it is
                    if (TryNextCandidate("the K-turn starts before the U-turn strip")) return;
                }
                else if (rebuilding && speedRebuild)
                {
                    // the faster turn starts too deep: the slower one stays, and no faster than it for this turn
                    stripSpeedCapMs = speedBackup != null ? speedBackup.PlannedSpeedMs : plannedSpeedMs;
                    RestoreSpeedBackup("the turn would start before the U-turn strip", false);
                    return;
                }
                if (!rebuilding && !IsKTurnNow)
                {
                    double slower = CTurnHeadland.Slower(plannedSpeedMs);
                    if (!double.IsNaN(slower))
                    {
                        stripSpeedCapMs = slower;
                        isOutOfBounds = false;
                        youTurnPhase = 0;
                        return;
                    }
                    // even the slowest turn starts before the strip: the fallback's next turn (another shape, a row
                    // more), planned at the normal speed again; only the last one is kept as it is
                    if (TryNextCandidate("even the slowest turn starts before the U-turn strip"))
                    {
                        stripSpeedCapMs = double.NaN;
                        return;
                    }
                    if (!stripWarned)
                    {
                        stripWarned = true;
                        Log.EventWriter("U-turn strip: even the slowest turn starts before the strip, this turn is kept");
                    }
                }
            }
            if (rebuilding)
            {
                // the faster turn did not fit: the slower one was put back, nothing more to announce
                if (!speedRebuild) return;
                // the faster turn is built and kept: it is the turn now
                if (youTurnPhase == 10)
                {
                    speedRebuild = false;
                    speedBackup = null;
                }
            }
            AnnounceFitCandidate(fits);
        }

        // the check itself; false only when the built turn is kept although the implement does not fit
        private bool CheckBuiltTurn()
        {
            if (!isToolInside || IsKTurnNow || youTurnPhase != 10 || ytList == null || ytList.Count < 3) return true;
            bool checkable = ImplementTrack(out List<vec2> corners, out double shortfall);
            // the preview shows what this check found (a DoesNotFit kept below sets lastDoesNotFit)
            lastCorners = corners;
            lastShortfall = shortfall;
            lastDoesNotFit = false;
            lastChecked = true;
            if (!checkable) return true;

            // how far ahead of the tractor the turn starts: holding back further must leave it room to trigger
            double ahead = (ytList[0].easting - mf.pivotAxlePos.easting) * Math.Sin(pushTravel)
                + (ytList[0].northing - mf.pivotAxlePos.northing) * Math.Cos(pushTravel);
            double more = shortfall + CToolSweep.FitTolerance;

            switch (CToolSweep.Judge(shortfall, CToolSweep.CanHoldBackMore(forceNoPush, holdRounds, ahead, more)))
            {
                case CToolSweep.TurnFit.HoldBackMore:
                    // a speed rebuild never holds back further: the slower turn is kept
                    if (RestoreSpeedBackup("the implement needs more hold-back", false)) return true;
                    lastBuiltExtra = holdExtra;
                    holdExtra += more;
                    holdRounds++;
                    isOutOfBounds = false;
                    youTurnPhase = 0;
                    Log.EventWriter("U-turn: implement " + shortfall.ToString("0.00") + " m short, turn held back "
                        + holdExtra.ToString("0.00") + " m more");
                    break;

                case CToolSweep.TurnFit.DoesNotFit:
                    // a speed rebuild that does not fit: the slower turn is kept, never another candidate
                    if (RestoreSpeedBackup("the implement does not fit", false)) return true;
                    // the shortfall is to the turn line; past the boundary itself only beyond the set distance (red)
                    bool crosses = CTurnFallback.CrossesBoundary(shortfall, uturnDistanceFromBoundary);
                    // this built turn, kept aside in case no later candidate can be built (a turn is never lost)
                    SpeedBackup built = FallbackOn && fitChain != null ? TakeBuiltCandidate(crosses) : null;
                    // another shape or one more skipped row first (the fallback); the last one is today's turn
                    if (TryNextCandidate("implement does not fit"))
                    {
                        fitBackup = built;
                        break;
                    }
                    // the turn is kept although the implement does not fit: red when it crosses the boundary
                    lastDoesNotFit = crosses;
                    WarnDoesNotFit(shortfall);
                    return false;
            }
            return true;
        }

        // once per turn: the kept turn gets closer to the boundary than the set distance (message when it crosses it)
        private void WarnDoesNotFit(double shortfall)
        {
            if (fitWarned) return;
            fitWarned = true;
            Log.EventWriter("U-turn: the implement gets " + shortfall.ToString("0.00")
                + " m closer to the boundary than the set distance");
            if (CTurnFallback.CrossesBoundary(shortfall, uturnDistanceFromBoundary))
            {
                double crossing = shortfall - uturnDistanceFromBoundary;
                mf.TimedMessageBox(3000, AgLibrary.Localization.UiTranslator.TrText("U-Turn"),
                    AgLibrary.Localization.UiTranslator.TrText("The implement may cross the boundary in this turn:")
                    + " " + (crossing * mf.m2FtOrM).ToString("0.0") + " " + mf.unitsFtM);
            }
        }

        // the built candidate that does not fit, as it would be kept: its check, its red/yellow preview and the
        // fallback state it was built with (candidate, skip, hold-back)
        private SpeedBackup TakeBuiltCandidate(bool crosses)
        {
            SpeedBackup b = TakeBackup();
            b.LastDoesNotFit = crosses;
            b.LastChecked = true;
            b.PreviewCorners = lastCorners ?? new List<vec2>();
            b.PreviewColour = CTurnFallback.Preview(crosses, FitChanged);
            b.FitIndex = fitIndex;
            b.RowSkipsWidth = rowSkipsWidth;
            b.HoldExtra = holdExtra;
            b.HoldRounds = holdRounds;
            b.LastBuiltExtra = lastBuiltExtra;
            b.HoldRestored = holdRestored;
            b.ForceNoPush = forceNoPush;
            return b;
        }

        /// <summary>
        /// A later fallback candidate could not be built (no room left for the next one, or the last resort failed):
        /// the last candidate that was built is put back exactly as it was kept aside - phase 10, its preview, the
        /// does-not-fit warning as for any kept turn - instead of no turn at all. False when there is none.
        /// </summary>
        private bool RestoreFitBackup(string why)
        {
            SpeedBackup b = fitBackup;
            fitBackup = null;
            if (b == null) return false;

            fitIndex = b.FitIndex;
            rowSkipsWidth = b.RowSkipsWidth;
            holdExtra = b.HoldExtra;
            holdRounds = b.HoldRounds;
            lastBuiltExtra = b.LastBuiltExtra;
            holdRestored = b.HoldRestored;
            forceNoPush = b.ForceNoPush;
            PutBack(b);
            // called from the build: it is already smoothed and checked, Position must not redo it this frame
            speedRestored = true;
            Log.EventWriter("U-turn: " + why + ", the last turn that was built is kept");
            WarnDoesNotFit(b.LastShortfall);
            AnnounceFitCandidate(false);
            return true;
        }

        /// <summary>
        /// The implement's two outer corners along the built turn (pairs as CToolSweep.CornerTrack gives them) and
        /// how much further the turn would have to be held back so none is past the turn line it is built on. False
        /// when that turn cannot be measured (shortfall 0): round an obstacle back onto the same line (built the old
        /// way, the headland there lies the other way) or no turn line. Used by the built-turn check and the preview.
        /// </summary>
        private bool ImplementTrack(out List<vec2> corners, out double shortfall)
        {
            shortfall = 0;
            corners = (ytList == null || ytList.Count < 3) ? new List<vec2>() : CToolSweep.CornerTrack(ytList, ToolGeom(), 0.2);
            if (corners.Count == 0 || double.IsNaN(pushTravel) || isOutSameCurve) return false;
            int lineNum = inClosestTurnPt?.turnLineNum ?? -1;
            if (lineNum < 0 || lineNum >= mf.bnd.bndList.Count) return false;

            // only the turn line this turn is built on (not an island beside the pass), only across the strip
            // the tractor turns in (not the side of the field on the outermost pass)
            var lines = new List<List<vec3>> { mf.bnd.bndList[lineNum].turnLine };
            CToolSweep.LateralSpan(ytList, pushTravel, out double latMin, out double latMax);
            double maxBack = Math.Max(10, 2 * (toolInset + mf.tool.width));
            shortfall = CToolSweep.HoldBackShortfall(corners, lines, pushTravel, latMin, latMax, maxBack,
                c => mf.bnd.IsPointInsideTurnArea(new vec3(c.easting, c.northing, 0)) != 0);
            return true;
        }

        /// <summary>The implement's corner tracks along the planned turn (even index one corner, odd the other).</summary>
        public List<vec2> previewCorners = new List<vec2>();

        /// <summary>Green fits, yellow fits after a change (hold-back, shape, skip), red does not fit.</summary>
        public PreviewColour previewColour = PreviewColour.Green;

        // what the built-turn check of this build found (also kept for the preview with the implement switch off)
        private List<vec2> lastCorners;
        private double lastShortfall;
        private bool lastDoesNotFit;
        // the last* values belong to the turn built now (set by the check, or by the preview itself)
        private bool lastChecked;
        // the preview was put back with the slower turn by a speed rebuild: keep it as it is
        private bool previewRestored;

        /// <summary>
        /// The kept U-turn (style 0, phase 10) gets the implement past the boundary (beyond the set distance from it),
        /// from the built-turn check or the preview's own measurement - with or without the preview switch.
        /// </summary>
        public bool TurnDoesNotFit => !IsKTurnNow && youTurnPhase == 10 && lastChecked && lastDoesNotFit;

        /// <summary>
        /// The preview of the built U-turn (switch on, U-turn style 0, phase 10): the implement's corner tracks and
        /// their colour. Uses what CheckImplementInside found; with the implement switch off it measures the turn
        /// itself, red when a corner gets past the boundary (beyond the set distance from it). That measurement is
        /// also made for the countdown (TurnDoesNotFit) with the preview switch off; only the drawing needs the
        /// switch. Position calls it right after CheckImplementInside while the turn is still built.
        /// </summary>
        public void UpdatePreview()
        {
            bool restored = previewRestored;
            previewRestored = false;
            bool built = !IsKTurnNow && youTurnPhase == 10 && ytList != null && ytList.Count >= 3;

            // a turn put back (speed rebuild, fallback) brings its own check; nobody needs it with both switches off
            if (built && !restored && !lastChecked && (isPreview || isCountdown))
            {
                ImplementTrack(out lastCorners, out lastShortfall);
                lastDoesNotFit = CTurnFallback.CrossesBoundary(lastShortfall, uturnDistanceFromBoundary);
                lastChecked = true;
            }

            if (!isPreview || !built)
            {
                previewCorners = new List<vec2>();
                previewColour = PreviewColour.Green;
                return;
            }
            // the turn put back by a speed rebuild or the fallback brings its own preview
            if (restored) return;

            previewCorners = lastCorners ?? new List<vec2>();
            previewColour = CTurnFallback.Preview(lastDoesNotFit, FitChanged);
        }

        private ToolGeometry ToolGeom()
        {
            CTool t = mf.tool;
            return new ToolGeometry
            {
                HitchLength = t.hitchLength,
                IsTrailing = t.isToolTrailing,
                IsTBT = t.isToolTBT,
                TankHitchLength = t.tankTrailingHitchLength,
                TrailingHitchLength = t.trailingHitchLength,
                ToolToPivotLength = t.trailingToolToPivotLength,
                Width = t.width,
                Offset = t.offset
            };
        }

        private vec3 Pushed(vec3 p) => new vec3(p.easting + pushE, p.northing + pushN, p.heading);

        private bool PushOn => (pushE != 0 || pushN != 0) && !forceNoPush;

        // build this turn again from the start without the hold-back (a turn is never lost for it)
        private void RetryWithoutPush(string why)
        {
            // a speed rebuild is never built without the hold-back: the slower turn is kept
            if (RestoreSpeedBackup(why, true)) return;

            // a further hold-back that cannot be built: back to the last one that was, and no more rounds
            if (CToolSweep.RestoreLastHoldBack(holdRounds, holdRestored))
            {
                holdRestored = true;
                holdExtra = lastBuiltExtra;
                holdRounds = 3;
                pushE = pushN = 0;
                isOutOfBounds = false;
                youTurnPhase = 0;
                Log.EventWriter("U-turn: " + why + ", back to the last hold-back that was built");
                return;
            }
            forceNoPush = true;
            pushE = pushN = 0;
            isOutOfBounds = false;
            youTurnPhase = 0;
            Log.EventWriter("U-turn: " + why + ", this turn is built without the inset");
        }

        // a turn point is out if it is outside the turn area, or if the implement inset ahead of it is
        private bool TurnPointOut(vec3 p)
        {
            if (mf.bnd.IsPointInsideTurnArea(p) != 0) return true;
            return (pushE != 0 || pushN != 0) && mf.bnd.IsPointInsideTurnArea(Pushed(p)) != 0;
        }

        // the direction of travel along the curve at a curve point
        private double CurveTravelHeading(int curveIndex)
        {
            if (curveIndex < 0 || curveIndex >= mf.curve.curList.Count) return double.NaN;
            double h = mf.curve.curList[curveIndex].heading;
            if (!mf.curve.isHeadingSameWay) h += Math.PI;
            return h;
        }

        public double ComputeToolInset()
        {
            return CToolSweep.InsetFor(isToolInside, uTurnStyle, () =>
            {
                CTool t = mf.tool;
                var g = ToolGeom();
                double sigma = CTurnShape.Sharpness(mf.SteerTurnRateDegS, CToolSweep.ReferenceSpeedMs,
                    mf.vehicle.VehicleConfig.Wheelbase, youTurnRadius);
                return CToolSweep.TurnInset(g, youTurnRadius, sigma, t.width - t.overlap, isSmoothTurn);
            });
        }

        // the speed when the last U-turn was triggered: the next one is planned for at least this speed
        private double lastTriggerSpeedKmh = double.NaN;

        // the sharpness of the turn being built, held from its phase 0 so the turn type cannot flip halfway
        private readonly CTurnSigmaLatch sigmaLatch = new CTurnSigmaLatch();

        /// <summary>
        /// Sharpness (1/m^2) for the turn being built: the measured steering rate at the turn speed, worked out when
        /// the build starts (phase 0) and held until it is done. NaN if unknown.
        /// </summary>
        private double TurnSigma()
        {
            return sigmaLatch.Get(youTurnPhase, () =>
            {
                // the speed the turn is planned for, held with its sharpness (for the speed check)
                plannedSpeedMs = CTurnHeadland.Capped(CTurnShape.TurnSpeedMs(mf.avgSpeed, lastTriggerSpeedKmh), stripSpeedCapMs);
                return CTurnShape.Sharpness(mf.SteerTurnRateDegS, plannedSpeedMs, mf.vehicle.VehicleConfig.Wheelbase, youTurnRadius);
            });
        }

        /// <summary>The speed (m/s) the turn being built was planned for, latched with its sharpness; NaN until then.</summary>
        public double plannedSpeedMs = double.NaN;

        // the U-turn strip: this turn is planned no faster than this, so it starts inside the strip (NaN: no cap)
        private double stripSpeedCapMs = double.NaN;
        // the strip could not be kept even by the slowest turn (told once per turn)
        private bool stripWarned;

        // the speed rebuild (isCountdown): set while the waiting turn is built again for a higher speed
        private bool speedRebuild;
        // a speed rebuild of this turn was refused (the faster turn did not fit): no more for this turn
        private bool speedRebuildBlocked;
        // the "slow down" message was shown for this turn
        private bool speedWarned;
        // a kept-aside turn was put back during the build (speed rebuild or fallback): it is already smoothed and
        // checked, Position must not redo it
        private bool speedRestored;
        // the slower turn, kept until the faster one is built and fits
        private SpeedBackup speedBackup;
        // the fallback: the last candidate that was built but does not fit, kept until a later one is built and
        // kept (CheckImplementInside); put back by RestoreFitBackup when none can be. Never during a speed rebuild
        // (it only starts from a kept turn, and a speed rebuild never moves on to another candidate).
        private SpeedBackup fitBackup;

        // a built turn kept aside (speed rebuild: the slower turn; fallback: the last built candidate)
        private sealed class SpeedBackup
        {
            public List<vec3> YtList;
            public bool IsGoingStraightThrough;
            public double PlannedSpeedMs;
            public CClose InClosest, OutClosest;
            public List<vec3> NextCurve;
            public bool IsOutSameCurve;
            public double PushTravel, PushE, PushN;
            public bool FitBuiltWide, ForceOldShapes;
            // the turn's preview and the check it came from
            public List<vec2> PreviewCorners, LastCorners;
            public PreviewColour PreviewColour;
            public double LastShortfall;
            public bool LastDoesNotFit, LastChecked;
            // the fallback only: the candidate, its skip and its hold-back (a speed rebuild keeps them as they are)
            public int FitIndex, RowSkipsWidth, HoldRounds;
            public double HoldExtra, LastBuiltExtra;
            public bool HoldRestored, ForceNoPush;
        }

        // the built turn as it is now (ytList copied: the next build clears the list)
        private SpeedBackup TakeBackup()
        {
            return new SpeedBackup
            {
                YtList = new List<vec3>(ytList),
                IsGoingStraightThrough = isGoingStraightThrough,
                PlannedSpeedMs = plannedSpeedMs,
                InClosest = inClosestTurnPt == null ? null : new CClose(inClosestTurnPt),
                OutClosest = outClosestTurnPt == null ? null : new CClose(outClosestTurnPt),
                NextCurve = nextCurve,
                IsOutSameCurve = isOutSameCurve,
                PushTravel = pushTravel,
                PushE = pushE,
                PushN = pushN,
                FitBuiltWide = fitBuiltWide,
                ForceOldShapes = forceOldShapes,
                PreviewCorners = previewCorners,
                PreviewColour = previewColour,
                LastCorners = lastCorners,
                LastShortfall = lastShortfall,
                LastDoesNotFit = lastDoesNotFit,
                LastChecked = lastChecked
            };
        }

        // the kept-aside turn becomes the built turn again (phase 10, with its own preview, which UpdatePreview keeps)
        private void PutBack(SpeedBackup b)
        {
            ytList = b.YtList;
            isGoingStraightThrough = b.IsGoingStraightThrough;
            plannedSpeedMs = b.PlannedSpeedMs;
            inClosestTurnPt = b.InClosest;
            outClosestTurnPt = b.OutClosest;
            nextCurve = b.NextCurve;
            isOutSameCurve = b.IsOutSameCurve;
            pushTravel = b.PushTravel;
            pushE = b.PushE;
            pushN = b.PushN;
            fitBuiltWide = b.FitBuiltWide;
            forceOldShapes = b.ForceOldShapes;
            previewCorners = b.PreviewCorners ?? new List<vec2>();
            previewColour = b.PreviewColour;
            lastCorners = b.LastCorners;
            lastShortfall = b.LastShortfall;
            lastDoesNotFit = b.LastDoesNotFit;
            lastChecked = b.LastChecked;
            previewRestored = true;
            isOutOfBounds = false;
            youTurnPhase = 10;
        }

        /// <summary>The tractor is more than the margin faster than the speed the current turn was planned for.</summary>
        public bool IsTooFast(double avgSpeedKmh)
        {
            return !double.IsNaN(plannedSpeedMs) && CTurnSpeed.TooFast(avgSpeedKmh / 3.6, plannedSpeedMs);
        }

        /// <summary>
        /// Called every frame while a built U-turn waits for its trigger (countdown switch on, U-turn style 0): too
        /// fast for the speed it was planned for -> build it again for the real speed while that can still be done
        /// (smooth turns, more than 20 m ahead, same candidate, skip and hold-back, no start wait), else tell the
        /// driver once to slow down. The turn is never refused for speed.
        /// </summary>
        public void CheckSpeed(double avgSpeedKmh, double distToTurnM)
        {
            if (!isCountdown || IsKTurnNow || youTurnPhase != 10 || isYouTurnTriggered || ytList == null || ytList.Count < 3) return;

            bool tooFast = IsTooFast(avgSpeedKmh);
            double newPlannedMs = CTurnShape.TurnSpeedMs(avgSpeedKmh, lastTriggerSpeedKmh);
            // a turn built with the old shapes (smooth pieces overlapped) does not depend on the speed either
            bool rebuild = CTurnSpeed.ShouldRebuild(tooFast, isSmoothTurn && !forceOldShapes, isYouTurnTriggered,
                distToTurnM, newPlannedMs, plannedSpeedMs);
            // the U-turn strip caps the turn speed: faster would start before the strip, so only "slow down" is left
            bool stripCapped = !double.IsNaN(stripSpeedCapMs) && newPlannedMs > stripSpeedCapMs + 0.01;

            switch (CTurnSpeed.Action(tooFast, rebuild, speedRebuildBlocked || stripCapped, speedWarned))
            {
                case TurnSpeedAction.Rebuild:
                    speedBackup = TakeBackup();
                    speedRebuild = true;
                    Log.EventWriter("U-turn: too fast for the planned " + (plannedSpeedMs * 3.6).ToString("0.0")
                        + " km/h, built again for " + (newPlannedMs * 3.6).ToString("0.0") + " km/h");
                    // from the start, no reset: the candidate, its skip and the hold-back stay; the sharpness is
                    // worked out again at phase 0 for the current speed
                    isOutOfBounds = false;
                    youTurnPhase = 0;
                    break;

                case TurnSpeedAction.SlowDown:
                    speedWarned = true;
                    double kmh = plannedSpeedMs * 3.6;
                    Log.EventWriter("U-turn: too fast for the planned " + kmh.ToString("0.0") + " km/h, no new plan possible");
                    string limit = mf.isMetric
                        ? kmh.ToString("0") + " " + AgOpenGPS.Core.Translations.gStr.gsKmH
                        : AgOpenGPS.Core.Models.Speed.KmhToMph(kmh).ToString("0.0") + " " + AgOpenGPS.Core.Translations.gStr.gsMPH;
                    mf.TimedMessageBox(2000, AgOpenGPS.Core.Translations.gStr.gsTooFast,
                        AgOpenGPS.Core.Translations.gStr.gsSlowDownBelow + " " + limit);
                    break;
            }
        }

        /// <summary>
        /// Position is about to drop a turn that is being built (far off the line): during a speed rebuild the slower
        /// turn is put back instead (already smoothed and checked). False when no speed rebuild is running.
        /// </summary>
        public bool KeepSlowerTurn()
        {
            return RestoreSpeedBackup("the build was stopped (far off the line)", true);
        }

        /// <summary>
        /// During a speed rebuild: the faster turn could not be built or does not fit where the slower one did, so the
        /// slower turn is put back exactly as it was. No other candidate, no further hold-back and no more speed
        /// rebuilds for this turn (only the slow-down warning is left). inBuild: called from the build, so Position
        /// would smooth and check the turn again this frame (it must not).
        /// </summary>
        private bool RestoreSpeedBackup(string why, bool inBuild)
        {
            if (!speedRebuild) return false;
            speedRebuild = false;
            speedRebuildBlocked = true;
            SpeedBackup b = speedBackup;
            speedBackup = null;
            if (b == null) return false;

            // with its own preview, not the faster turn's (UpdatePreview keeps it)
            PutBack(b);
            speedRestored = inBuild;
            Log.EventWriter("U-turn: " + why + " at the higher speed, the slower turn is kept");
            return true;
        }

        // set for one turn when the smooth wide-turn pieces would overlap: that turn is built with the old shapes
        private bool forceOldShapes;
        // the pieces of the wide turn being built are smooth ones (the overlap guard only applies to them)
        private bool widePiecesSmooth;

        /// <summary>
        /// The old wide-turn piece: half a circle of youTurnRadius from start (the placement keeps the part up to
        /// the turn line).
        /// </summary>
        private List<vec3> CirclePiece(vec3 start, bool turnLeft)
        {
            var list = new List<vec3> { start };
            vec3 pos = start;
            double head = start.heading;
            while (Math.Abs(head - pos.heading) < Math.PI)
            {
                pos.easting += pointSpacing * Math.Sin(pos.heading);
                pos.northing += pointSpacing * Math.Cos(pos.heading);
                pos.heading += (pointSpacing / youTurnRadius) * (turnLeft ? -1.0 : 1.0);
                list.Add(pos);
            }
            return list;
        }

        /// <summary>
        /// A wide-turn piece from start before placement: the smooth piece ending along a turn line of heading
        /// lineHeading, or the old half circle (smooth off, this turn forced to the old shapes, or no smooth piece).
        /// </summary>
        private List<vec3> PieceShape(vec3 start, bool turnLeft, double lineHeading, out bool smooth)
        {
            smooth = false;
            if (isSmoothTurn && !forceOldShapes && !double.IsNaN(lineHeading))
            {
                double theta = CTurnShape.PieceAngle(start.heading, lineHeading, turnLeft);
                var shape = CTurnShape.WidePiece(theta, youTurnRadius, TurnSigma(), pointSpacing, turnLeft);
                if (shape != null)
                {
                    smooth = true;
                    return CTurnShape.Place(shape, start);
                }
            }
            return CirclePiece(start, turnLeft);
        }

        /// <summary>
        /// Builds and places a wide-turn piece. A smooth piece must end along the turn line where it touches it: if
        /// the line runs more than 2 degrees off there, the piece is rebuilt for that heading (3 rounds at most);
        /// still off, or no smooth piece, and the old half circle is placed instead. place: the caller's placement
        /// (MoveTurnInsideTurnLine with its flags); an empty result means it could not be placed.
        /// </summary>
        private List<vec3> PlacePiece(vec3 start, bool turnLeft, double lineHeading, Func<List<vec3>, bool, List<vec3>> place, out bool smooth)
        {
            for (int round = 0; round < 3; round++)
            {
                var shape = PieceShape(start, turnLeft, lineHeading, out smooth);
                if (!smooth) break;
                var placed = place(shape, true);
                if (placed.Count == 0) break;
                // looked up where the turn is held back to (the piece end is the hold-back away from the line)
                double touched = TurnLineHeadingNear(Pushed(placed[placed.Count - 1]));
                if (double.IsNaN(touched)) break;
                double want = CTurnShape.PieceAngle(start.heading, touched, turnLeft);
                double have = CTurnShape.PieceAngle(start.heading, lineHeading, turnLeft);
                if (Math.Abs(want - have) <= 2 * Math.PI / 180) return placed;
                lineHeading = touched;
            }
            smooth = false;
            return place(CirclePiece(start, turnLeft), false);
        }

        /// <summary>The heading of the turn-line point nearest pt (any boundary), NaN without turn lines.</summary>
        private double TurnLineHeadingNear(vec3 pt)
        {
            double best = double.MaxValue, heading = double.NaN;
            for (int b = 0; b < mf.bnd.bndList.Count; b++)
            {
                var line = mf.bnd.bndList[b].turnLine;
                for (int i = 0; i < line.Count; i++)
                {
                    double d = glm.DistanceSquared(line[i], pt);
                    if (d < best) { best = d; heading = line[i].heading; }
                }
            }
            return heading;
        }

        /// <summary>
        /// Do the smooth entry and exit pieces overlap along the turn line (the exit's join point behind the entry's
        /// along the entry's end heading)? Then the joined turn would run backwards.
        /// </summary>
        private static bool PiecesOverlap(vec3 entryEnd, vec3 exitEnd)
        {
            return (exitEnd.easting - entryEnd.easting) * Math.Sin(entryEnd.heading)
                + (exitEnd.northing - entryEnd.northing) * Math.Cos(entryEnd.heading) < 0;
        }

        /// <summary>
        /// The smooth omega in the local frame (start at the origin heading north) for a gap of turnOffset to the turn
        /// side, or null (smooth off, a gap on the wrong side, or no shape): then the Dubins path is used.
        /// </summary>
        private List<vec3> SmoothOmegaShape(double turnOffset)
        {
            // the fallback's one-sided omega is always the smooth shape (there is no Dubins one)
            if (OneSidedNow) return CTurnShape.OneSidedOmega(turnOffset, youTurnRadius, TurnSigma(), pointSpacing, isTurnLeft);
            if (!isSmoothTurn || !(turnOffset > 0)) return null;
            return CTurnShape.Omega(turnOffset, youTurnRadius, TurnSigma(), pointSpacing, isTurnLeft);
        }

        //find next not worked lane after the defined lanes to skip
        private int GetNextNotWorkedTrack(bool isTurnLeft, int rowSkipsWidth, bool isAB)
        {
            // no active track (idx is -1 right after a field closes): nothing to look up
            if (mf.trk.idx < 0 || mf.trk.idx >= mf.trk.gArr.Count) return rowSkipsWidth;

            int goalLane;

            if (isAB)
            {

                if ((isTurnLeft && !mf.ABLine.isHeadingSameWay) || (!isTurnLeft && mf.ABLine.isHeadingSameWay))
                    goalLane = mf.ABLine.howManyPathsAway + rowSkipsWidth;
                else
                    goalLane = mf.ABLine.howManyPathsAway - rowSkipsWidth;

                while (mf.trk.gArr[mf.trk.idx].workedTracks.Contains(goalLane))
                {
                    rowSkipsWidth++;
                    if ((isTurnLeft && !mf.ABLine.isHeadingSameWay) || (!isTurnLeft && mf.ABLine.isHeadingSameWay))
                        goalLane++;
                    else
                        goalLane--;
                }
            }
            else
            {
                if ((isTurnLeft && !mf.curve.isHeadingSameWay) || (!isTurnLeft && mf.curve.isHeadingSameWay))
                    goalLane = mf.curve.howManyPathsAway + rowSkipsWidth;
                else
                    goalLane = mf.curve.howManyPathsAway - rowSkipsWidth;

                while (mf.trk.gArr[mf.trk.idx].workedTracks.Contains(goalLane))
                {
                    rowSkipsWidth++;
                    if ((isTurnLeft && !mf.curve.isHeadingSameWay) || (!isTurnLeft && mf.curve.isHeadingSameWay))
                        goalLane++;
                    else
                        goalLane--;
                }
            }


            return rowSkipsWidth;
        }

        //Finds the point where an AB Curve crosses the turn line
        public bool BuildCurveDubinsYouTurn()
        {
            TurnToWorkSide();

            //if mode is skip workedTracks -> mark current track as worked if sections were on, then find next
            if (skipMode == SkipMode.IgnoreWorkedTracks)
            {
                // Mark the current track as worked only if sections were actually on
                if (mf.trk.idx >= 0 && mf.trk.idx < mf.trk.gArr.Count)
                {
                    if (mf.autoBtnState == btnStates.Auto || mf.manualBtnState == btnStates.On)
                    {
                        mf.trk.gArr[mf.trk.idx].workedTracks.Add(mf.curve.howManyPathsAway);
                    }
                }

                rowSkipsWidth = GetNextNotWorkedTrack(isTurnLeft, Properties.ToolSettings.Default.set_youSkipWidth, false);
            }

            // the fallback's extra skip for this turn goes on top of the skip worked out above
            ApplyFitCandidate(isTurnLeft ? -mf.tool.offset * 2.0 : mf.tool.offset * 2.0, false);

            //TODO: is calculated many taimes after the priveous turn is complete
            //grab the vehicle widths and offsets
            double turnOffset = (mf.tool.width - mf.tool.overlap) * rowSkipsWidth + (isTurnLeft ? -mf.tool.offset * 2.0 : mf.tool.offset * 2.0);
            pointSpacing = youTurnRadius * 0.1;

            if (!IsKTurnNow)
            {
                //Albin turn
                if (FitWide(CTurnShape.UseWideTurn(turnOffset, youTurnRadius, TurnSigma(), isSmoothTurn)))
                {
                    return CreateCurveWideTurn();
                }

                //Ohmega turn
                else
                {
                    return CreateCurveOmegaTurn();
                }
            }
            return KStyleTurnCurve();
        }

        public bool BuildABLineDubinsYouTurn()
        {
            TurnToWorkSide();

            //if mode is skip workedTracks -> mark current track as worked if sections were on, then find next
            if (skipMode == SkipMode.IgnoreWorkedTracks)
            {
                // Mark the current track as worked only if sections were actually on
                if (mf.trk.idx >= 0 && mf.trk.idx < mf.trk.gArr.Count)
                {
                    if (mf.autoBtnState == btnStates.Auto || mf.manualBtnState == btnStates.On)
                    {
                        mf.trk.gArr[mf.trk.idx].workedTracks.Add(mf.ABLine.howManyPathsAway);
                    }
                }

                rowSkipsWidth = GetNextNotWorkedTrack(isTurnLeft, Properties.ToolSettings.Default.set_youSkipWidth, true);
            }

            // the fallback's extra skip for this turn goes on top of the skip worked out above
            ApplyFitCandidate(isTurnLeft ? -mf.tool.offset * 2.0 : mf.tool.offset * 2.0, true);

            double turnOffset = (mf.tool.width - mf.tool.overlap) * rowSkipsWidth
                + (isTurnLeft ? -mf.tool.offset * 2.0 : mf.tool.offset * 2.0);

            pointSpacing = youTurnRadius * 0.1;

            if (!IsKTurnNow)
            {

                //Wide turn
                if (FitWide(CTurnShape.UseWideTurn(turnOffset, youTurnRadius, TurnSigma(), isSmoothTurn)))
                {
                    return CreateABWideTurn();
                }
                //Small turn
                else
                {
                    return CreateABOmegaTurn();
                }
            }
            return KStyleTurnAB();
        }

        #region CreateTurn

        // the line phase 0 found its turn point on: the indexes it kept belong to this list
        private List<vec3> phaseCurveList;

        // the line was rebuilt between the phases (another pass, a nudge): start the turn again on the new one
        private bool RestartIfLineRebuilt()
        {
            if (ReferenceEquals(phaseCurveList, mf.curve.curList)) return false;
            youTurnPhase = 0;
            return true;
        }

        private bool CreateCurveOmegaTurn()
        {
            //keep from making turns constantly - wait 1.5 seconds
            if (mf.makeUTurnCounter < 4)
            {
                youTurnPhase = 0;
                return true;
            }

            if (mf.trk.idx < 0 || mf.trk.gArr.Count <= mf.trk.idx) return true;
            CTrk track = mf.trk.gArr[mf.trk.idx];

            //grab the vehicle widths and offsets
            double turnOffset = (mf.tool.width - mf.tool.overlap) * rowSkipsWidth + (isTurnLeft ? -mf.tool.offset * 2.0 : mf.tool.offset * 2.0);

            switch (youTurnPhase)
            {
                case 0: //find the crossing points
                    if (!FindCurveTurnPoint(mf.curve, false))
                    {
                        if (track.mode == TrackMode.waterPivot || track.mode == TrackMode.bndCurve)
                        {
                            // a speed rebuild keeps the slower turn, the fallback the last built candidate, rather than none
                            if (!RestoreSpeedBackup("the turn point was not found", true)
                                && !RestoreFitBackup("the turn point was not found")) youTurnPhase = 11;//ignore
                        }
                        else
                            FailCreate();
                        return false;
                    }

                    //save a copy
                    inClosestTurnPt = new CClose(closestTurnPt);
                    SetTurnPush(CurveTravelHeading(inClosestTurnPt.curveIndex), inClosestTurnPt.turnLineHeading);

                    ytList?.Clear();

                    int count = mf.curve.isHeadingSameWay ? -1 : 1;
                    int curveIndex = inClosestTurnPt.curveIndex;

                    isOutOfBounds = true;
                    int stopIfWayOut = 0;

                    double head = 0; //gives error since isnt updated

                    //the smooth omega once for this turn, placed at each try below; null: the Dubins path
                    List<vec3> smoothShape = SmoothOmegaShape(turnOffset);
                    if (smoothShape == null && OneSidedNow)
                    {
                        // the gap is too wide for the one-sided omega: the next candidate
                        FailCreate();
                        return false;
                    }

                    while (isOutOfBounds)
                    {
                        stopIfWayOut++;
                        isOutOfBounds = false;

                        //creates half a circle starting at the crossing point
                        ytList.Clear();

                        curveIndex += count;
                        // the crossing at an end of the line: no point before it to start from
                        if (curveIndex < 1 || curveIndex > mf.curve.curList.Count - 1)
                        {
                            FailCreate();
                            return false;
                        }

                        vec3 currentPos = new vec3(mf.curve.curList[curveIndex]);

                        if (!mf.curve.isHeadingSameWay) currentPos.heading += Math.PI;
                        if (currentPos.heading >= glm.twoPI) currentPos.heading -= glm.twoPI;
                        head = currentPos.heading;

                        CDubins dubYouTurnPath = new CDubins();
                        CDubins.turningRadius = youTurnRadius;

                        //now we go the other way to turn round
                        double invertHead = currentPos.heading - Math.PI;
                        if (invertHead <= -Math.PI) invertHead += glm.twoPI;
                        if (invertHead >= Math.PI) invertHead -= glm.twoPI;

                        vec3 goal = new vec3();

                        //neat trick to not have to add pi/2
                        if (isTurnLeft)
                        {
                            goal.easting = mf.curve.curList[curveIndex - count].easting + (Math.Cos(-invertHead) * turnOffset);
                            goal.northing = mf.curve.curList[curveIndex - count].northing + (Math.Sin(-invertHead) * turnOffset);
                        }
                        else
                        {
                            goal.easting = mf.curve.curList[curveIndex - count].easting - (Math.Cos(-invertHead) * turnOffset);
                            goal.northing = mf.curve.curList[curveIndex - count].northing - (Math.Sin(-invertHead) * turnOffset);
                        }

                        goal.heading = invertHead;

                        //generate the turn points
                        ytList = smoothShape != null ? CTurnShape.Place(smoothShape, currentPos) : dubYouTurnPath.GenerateDubins(currentPos, goal);
                        if (ytList.Count == 0)
                        {
                            FailCreate();
                            return false;
                        }

                        if (stopIfWayOut == 300 || curveIndex < 1 || curveIndex > (mf.curve.curList.Count - 2))
                        {
                            //for some reason it doesn't go inside boundary
                            FailCreate();
                            return false;
                        }

                        for (int i = 0; i < ytList.Count; i++)
                        {
                            if (TurnPointOut(ytList[i]))
                            {
                                isOutOfBounds = true;
                                break;
                            }
                        }
                    }
                    inClosestTurnPt.curveIndex = curveIndex;

                    //too many points from Dubins - so cut (the smooth shape is already spaced pointSpacing apart)
                    double distance;
                    int cnt = smoothShape != null ? 0 : ytList.Count;
                    for (int i = 1; i < cnt - 2; i++)
                    {
                        distance = glm.DistanceSquared(ytList[i], ytList[i + 1]);
                        if (distance < pointSpacing)
                        {
                            ytList.RemoveAt(i + 1);
                            i--;
                            cnt = ytList.Count;
                        }
                    }

                    //move the turn to exact at the turnline
                    ytList = MoveTurnInsideTurnLine(ytList, head, false, false);
                    if (ytList.Count == 0)
                    {
                        FailCreate();
                        return false;
                    }

                    phaseCurveList = mf.curve.curList;
                    youTurnPhase = 1;
                    break;

                case 1:
                    //build the next line to add sequencelines
                    if (RestartIfLineRebuilt()) return false;
                    double widthMinusOverlap = mf.tool.SwathWidth;

                    double distAway = widthMinusOverlap * (mf.curve.howManyPathsAway + ((isTurnLeft ^ mf.curve.isHeadingSameWay) ? rowSkipsWidth : -rowSkipsWidth)) + (mf.curve.isHeadingSameWay ? mf.tool.offset : -mf.tool.offset) + track.nudgeDistance;

                    distAway += (0.5 * widthMinusOverlap);

                    //create the next line
                    nextCurve = mf.curve.BuildNewOffsetList(distAway, track);

                    //get the index of the last yt point
                    double dis = double.MaxValue;
                    if (nextCurve.Count > 1)
                    {
                        for (int i = 1; i < nextCurve.Count; i++)
                        {
                            double newdis = glm.Distance(nextCurve[i], ytList[ytList.Count - 1]);
                            if (newdis < dis)
                            {
                                dis = newdis;
                                if (mf.curve.isHeadingSameWay) outClosestTurnPt.curveIndex = i - 1;
                                else outClosestTurnPt.curveIndex = i;
                            }
                        }

                        if (outClosestTurnPt.curveIndex >= 0)
                        {
                            outClosestTurnPt.closePt = new vec3(nextCurve[outClosestTurnPt.curveIndex]);
                            inClosestTurnPt.closePt = new vec3(mf.curve.curList[inClosestTurnPt.curveIndex]);

                            if (!AddCurveSequenceLines()) return false;
                        }
                    }

                    //fill in the gaps
                    double distanc;

                    int cnt4 = ytList.Count;
                    for (int i = 1; i < cnt4 - 2; i++)
                    {
                        int j = i + 1;
                        if (j == cnt4 - 1) continue;
                        distanc = glm.DistanceSquared(ytList[i], ytList[j]);
                        if (distanc > 1)
                        {
                            vec3 pointB = new vec3((ytList[i].easting + ytList[j].easting) / 2.0,
                                (ytList[i].northing + ytList[j].northing) / 2.0, ytList[i].heading);

                            ytList.Insert(j, pointB);
                            cnt4 = ytList.Count;
                            i--;
                        }
                    }

                    //calculate the new points headings based on fore and aft of point - smoother turns
                    cnt4 = ytList.Count;
                    vec3[] arr = new vec3[cnt4];
                    cnt4 -= 2;
                    ytList.CopyTo(arr);
                    ytList.Clear();

                    for (int i = 2; i < cnt4; i++)
                    {
                        vec3 pt3 = new vec3(arr[i]);
                        pt3.heading = Math.Atan2(arr[i + 1].easting - arr[i - 1].easting,
                            arr[i + 1].northing - arr[i - 1].northing);
                        if (pt3.heading < 0) pt3.heading += glm.twoPI;
                        ytList.Add(pt3);
                    }

                    //check to close (and a path too short to steer on: nothing to build)
                    if (ytList.Count < 3) { FailCreate(); return false; }
                    if (glm.Distance(ytList[0], mf.pivotAxlePos) < 3)
                    {
                        FailCreate();
                        return false;
                    }

                    isOutOfBounds = false;
                    youTurnPhase = 10;
                    turnTooCloseTrigger = false;
                    isTurnCreationTooClose = false;
                    return true;
            }
            return true;
        }

        private bool CreateCurveWideTurn()
        {
            //keep from making turns constantly - wait 1.5 seconds
            if (mf.makeUTurnCounter < 4)
            {
                youTurnPhase = 0;
                return true;
            }

            if (mf.trk.idx < 0 || mf.trk.gArr.Count <= mf.trk.idx) return true;
            CTrk track = mf.trk.gArr[mf.trk.idx];

            //we are doing a wide turn
            double head = 0;
            int count = mf.curve.isHeadingSameWay ? -1 : 1;
            switch (youTurnPhase)
            {
                case 0:
                    //Create first semicircle
                    if (!FindCurveTurnPoint(mf.curve, false))
                    {
                        if (track.mode == TrackMode.waterPivot || track.mode == TrackMode.bndCurve)
                        {
                            // a speed rebuild keeps the slower turn, the fallback the last built candidate, rather than none
                            if (!RestoreSpeedBackup("the turn point was not found", true)
                                && !RestoreFitBackup("the turn point was not found")) youTurnPhase = 11;//ignore
                        }
                        else
                            FailCreate();
                        return false;
                    }
                    inClosestTurnPt = new CClose(closestTurnPt);
                    startOfTurnPt = new CClose(inClosestTurnPt);
                    SetTurnPush(CurveTravelHeading(inClosestTurnPt.curveIndex), inClosestTurnPt.turnLineHeading);

                    int stopIfWayOut = 0;
                    isOutOfBounds = true;

                    while (isOutOfBounds)
                    {
                        isOutOfBounds = false;
                        stopIfWayOut++;

                        vec3 currentPos = new vec3(mf.curve.curList[inClosestTurnPt.curveIndex]);

                        head = currentPos.heading;
                        if (!mf.curve.isHeadingSameWay) head += Math.PI;
                        if (head > glm.twoPI) head -= glm.twoPI;
                        currentPos.heading = head;

                        // the entry piece (smooth, or half a circle) starting at the crossing point
                        vec3 entryStart = currentPos;
                        ytList = PieceShape(entryStart, isTurnLeft, inClosestTurnPt.turnLineHeading, out _);

                        int cnt4 = ytList.Count;
                        if (cnt4 == 0)
                        {
                            FailCreate();
                            return false;
                        }

                        //Are we out of bounds?
                        for (int j = 0; j < cnt4; j += 2)
                        {
                            if (TurnPointOut(ytList[j]))
                            {
                                isOutOfBounds = true;
                                break;
                            }
                        }

                        //first check if not out of bounds, add a bit more to clear turn line, set to phase 2
                        if (!isOutOfBounds)
                        {
                            double entryHead = head;
                            ytList = PlacePiece(entryStart, isTurnLeft, inClosestTurnPt.turnLineHeading, (l, sm) => PlaceFromInside(l, entryHead, false, sm), out widePiecesSmooth);
                            if (ytList.Count == 0)
                            {
                                FailCreate();
                                return false;
                            }
                            phaseCurveList = mf.curve.curList;
                            youTurnPhase = 1;
                            return true;
                        }

                        if (stopIfWayOut == 300 || inClosestTurnPt.curveIndex < 1 || inClosestTurnPt.curveIndex > (mf.curve.curList.Count - 2))
                        {
                            //for some reason it doesn't go inside boundary
                            FailCreate();
                            return false;
                        }

                        //keep moving infield till pattern is all inside
                        inClosestTurnPt.curveIndex = inClosestTurnPt.curveIndex + count;
                        inClosestTurnPt.closePt = new vec3(mf.curve.curList[inClosestTurnPt.curveIndex]);


                        //set the flag to Critical stop machine
                        if (glm.Distance(ytList[0], mf.pivotAxlePos) < 3)
                        {
                            FailCreate();
                            return false;
                        }
                    }

                    return false;

                case 1:
                    //build the next line to add sequencelines
                    if (RestartIfLineRebuilt()) return false;
                    double widthMinusOverlap = mf.tool.SwathWidth;

                    double distAway = widthMinusOverlap * (mf.curve.howManyPathsAway + ((isTurnLeft ^ mf.curve.isHeadingSameWay) ? rowSkipsWidth : -rowSkipsWidth)) + (mf.curve.isHeadingSameWay ? mf.tool.offset : -mf.tool.offset) + track.nudgeDistance;

                    distAway += (0.5 * widthMinusOverlap);

                    //create the next line
                    nextCurve = mf.curve.BuildNewOffsetList(distAway, track);

                    //going with or against boundary?
                    bool isTurnLineSameWay = true;
                    double headingDifference = Math.Abs(inClosestTurnPt.turnLineHeading - ytList[ytList.Count - 1].heading);
                    if (headingDifference > glm.PIBy2 && headingDifference < 3 * glm.PIBy2) isTurnLineSameWay = false;

                    if (!FindCurveOutTurnPoint(mf.curve, ref nextCurve, startOfTurnPt, isTurnLineSameWay))
                    {
                        //error
                        FailCreate();
                        return false;
                    }
                    outClosestTurnPt = new CClose(closestTurnPt);
                    if (CToolSweep.HoldBackFails(PushOn, isOutSameCurve, true, true))
                    {
                        RetryWithoutPush("round an obstacle onto the same line");
                        return false;
                    }

                    //move the turn inside of turnline with help from the crossingCurvePoints
                    isOutOfBounds = true;
                    while (isOutOfBounds)
                    {
                        isOutOfBounds = false;
                        vec3 currentPos = new vec3(nextCurve[outClosestTurnPt.curveIndex]);

                        head = currentPos.heading;
                        if ((!mf.curve.isHeadingSameWay && !isOutSameCurve) || (mf.curve.isHeadingSameWay && isOutSameCurve)) head += Math.PI;
                        if (head > glm.twoPI) head -= glm.twoPI;
                        currentPos.heading = head;

                        // the exit piece (smooth, or half a circle) starting at the crossing point of the next line
                        vec3 exitStart = currentPos;
                        ytList2 = PieceShape(exitStart, !isTurnLeft, outClosestTurnPt.turnLineHeading, out _);

                        int cnt3 = ytList2.Count;
                        if (cnt3 == 0)
                        {
                            FailCreate();
                            return false;
                        }

                        //Are we out of bounds?
                        for (int j = 0; j < cnt3; j += 2)
                        {
                            if (TurnPointOut(ytList2[j]))
                            {
                                isOutOfBounds = true;
                                break;
                            }
                        }

                        //first check if not out of bounds, add a bit more to clear turn line, set to phase 2
                        if (!isOutOfBounds)
                        {
                            double exitHead = head;
                            ytList2 = PlacePiece(exitStart, !isTurnLeft, outClosestTurnPt.turnLineHeading, (l, sm) => PlaceFromInside(l, exitHead, true, sm), out bool exitSmooth);
                            widePiecesSmooth &= exitSmooth;
                            if (ytList2.Count == 0)
                            {
                                FailCreate();
                                return false;
                            }
                            youTurnPhase = 2;
                            return true;
                        }

                        if (outClosestTurnPt.curveIndex < 1 || outClosestTurnPt.curveIndex > (nextCurve.Count - 2))
                        {
                            //for some reason it doesn't go inside boundary
                            FailCreate();
                            return false;
                        }

                        //keep moving infield till pattern is all inside
                        if (!isOutSameCurve) outClosestTurnPt.curveIndex = outClosestTurnPt.curveIndex + count;
                        else outClosestTurnPt.curveIndex = outClosestTurnPt.curveIndex - count;
                        outClosestTurnPt.closePt = new vec3(nextCurve[outClosestTurnPt.curveIndex]);

                    }
                    return false;

                case 2:
                    //Bind the two turns together
                    int cnt1 = ytList.Count;
                    int cnt2 = ytList2.Count;

                    //Validate that both lists have elements to prevent crashes
                    if (cnt1 == 0 || cnt2 == 0)
                    {
                        FailCreate();
                        return false;
                    }

                    //smooth pieces that overlap along the turn line: build this turn again with the old shapes
                    if (widePiecesSmooth && PiecesOverlap(ytList[cnt1 - 1], ytList2[cnt2 - 1]))
                    {
                        forceOldShapes = true;
                        pushE = pushN = 0;   // set again in phase 0; a failure before that is a real one
                        youTurnPhase = 0;
                        return true;
                    }

                    //Find if the turn goes same way as turnline heading
                    bool isFirstTurnLineSameWay = true;
                    double firstHeadingDifference = Math.Abs(inClosestTurnPt.turnLineHeading - ytList[ytList.Count - 1].heading);
                    if (firstHeadingDifference > glm.PIBy2 && firstHeadingDifference < 3 * glm.PIBy2) isFirstTurnLineSameWay = false;

                    //finds out start and goal point along the tunline
                    bool startFound = FindInnerTurnPoints(Pushed(ytList[cnt1 - 1]), ytList[0].heading, inClosestTurnPt, isFirstTurnLineSameWay);
                    CClose startClosestTurnPt = new CClose(closestTurnPt);

                    bool goalFound = FindInnerTurnPoints(Pushed(ytList2[cnt2 - 1]), ytList2[0].heading + Math.PI, outClosestTurnPt, !isFirstTurnLineSameWay);
                    CClose goalClosestTurnPt = new CClose(closestTurnPt);

                    // a held-back run whose ends were not found on the turn line: build it the old way
                    if (CToolSweep.HoldBackFails(PushOn, false, startFound, goalFound))
                    {
                        RetryWithoutPush("the held-back run along the turn line was not found");
                        return false;
                    }

                    //we have 2 different turnLine crossings
                    if (startClosestTurnPt.turnLineNum != goalClosestTurnPt.turnLineNum)
                    {
                        FailCreate();
                        return false;
                    }

                    //segment index is the "A" of the segment. segmentIndex+1 would be the "B"
                    //is in and out on same segment? so only 1 segment
                    if (startClosestTurnPt.turnLineIndex == goalClosestTurnPt.turnLineIndex)
                    {
                        for (int a = 0; a < cnt2; a++)
                        {
                            ytList.Add(new vec3(ytList2[cnt2 - 1 - a]));
                        }
                    }
                    else
                    {
                        //mulitple segments
                        vec3 tPoint = new vec3();
                        int turnCount = mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine.Count;

                        //how many points from turnline do we add
                        int loops = Math.Abs(startClosestTurnPt.turnLineIndex - goalClosestTurnPt.turnLineIndex);

                        //are we crossing a border?
                        if (loops > (mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine.Count / 2))
                        {
                            if (startClosestTurnPt.turnLineIndex < goalClosestTurnPt.turnLineIndex)
                            {
                                loops = (turnCount - goalClosestTurnPt.turnLineIndex) + startClosestTurnPt.turnLineIndex;
                            }
                            else
                            {
                                loops = (turnCount - startClosestTurnPt.turnLineIndex) + goalClosestTurnPt.turnLineIndex;
                            }
                        }

                        //countExit up - start with B which is next A
                        if (isFirstTurnLineSameWay)
                        {
                            for (int i = 0; i < loops; i++)
                            {
                                if ((startClosestTurnPt.turnLineIndex + 1) >= turnCount) startClosestTurnPt.turnLineIndex = -1;

                                tPoint = mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine[startClosestTurnPt.turnLineIndex + 1];
                                startClosestTurnPt.turnLineIndex++;
                                if (startClosestTurnPt.turnLineIndex >= turnCount)
                                    startClosestTurnPt.turnLineIndex = 0;
                                ytList.Add(new vec3(tPoint.easting - pushE, tPoint.northing - pushN, tPoint.heading));   // the turn line, held back like the pieces
                            }
                        }
                        else //countExit down = start with A
                        {
                            for (int i = 0; i < loops; i++)
                            {
                                tPoint = mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine[startClosestTurnPt.turnLineIndex];
                                startClosestTurnPt.turnLineIndex--;
                                if (startClosestTurnPt.turnLineIndex == -1)
                                    startClosestTurnPt.turnLineIndex = turnCount - 1;
                                ytList.Add(new vec3(tPoint.easting - pushE, tPoint.northing - pushN, tPoint.heading));   // the turn line, held back like the pieces
                            }
                        }

                        //add the out from ytList2
                        for (int a = 0; a < cnt2; a++)
                        {
                            ytList.Add(new vec3(ytList2[cnt2 - 1 - a]));
                        }
                    }

                    if (!AddCurveSequenceLines()) return false;

                    //fill in the gaps
                    double distance;

                    int cnt = ytList.Count;
                    for (int i = 1; i < cnt - 2; i++)
                    {
                        int j = i + 1;
                        if (j == cnt - 1) continue;
                        distance = glm.DistanceSquared(ytList[i], ytList[j]);
                        if (distance > 1)
                        {
                            vec3 pointB = new vec3((ytList[i].easting + ytList[j].easting) / 2.0,
                                (ytList[i].northing + ytList[j].northing) / 2.0, ytList[i].heading);

                            ytList.Insert(j, pointB);
                            cnt = ytList.Count;
                            i--;
                        }
                    }

                    //calculate the new points headings based on fore and aft of point - smoother turns
                    cnt = ytList.Count;
                    vec3[] arr = new vec3[cnt];
                    cnt -= 2;
                    ytList.CopyTo(arr);
                    ytList.Clear();

                    for (int i = 2; i < cnt; i++)
                    {
                        vec3 pt3 = new vec3(arr[i]);
                        pt3.heading = Math.Atan2(arr[i + 1].easting - arr[i - 1].easting,
                            arr[i + 1].northing - arr[i - 1].northing);
                        if (pt3.heading < 0) pt3.heading += glm.twoPI;
                        ytList.Add(pt3);
                    }

                    //check to close (and a path too short to steer on: nothing to build)
                    if (ytList.Count < 3) { FailCreate(); return false; }
                    if (glm.Distance(ytList[0], mf.pivotAxlePos) < 3)
                    {
                        FailCreate();
                        return false;
                    }

                    //are we continuing the same way?
                    isGoingStraightThrough = Math.PI - Math.Abs(Math.Abs(ytList[ytList.Count - 2].heading - ytList[1].heading) - Math.PI) < glm.PIBy2;
                    ytList2?.Clear();
                    isOutOfBounds = false;
                    youTurnPhase = 10;
                    turnTooCloseTrigger = false;
                    isTurnCreationTooClose = false;
                    return true;
            }

            // just in case
            return false;
        }

        private bool CreateABOmegaTurn()
        {
            //keep from making turns constantly - wait 1.5 seconds
            if (mf.makeUTurnCounter < 4)
            {
                youTurnPhase = 0;
                return true;
            }

            double head = mf.ABLine.abHeading;
            if (!mf.ABLine.isHeadingSameWay) head += Math.PI;
            if (head >= glm.twoPI) head -= glm.twoPI;

            //we are doing an omega turn
            switch (youTurnPhase)
            {
                case 0:
                    //how far are we from any turn boundary
                    FindABTurnPoint(new vec3(mf.ABLine.rEastAB, mf.ABLine.rNorthAB, head));

                    //or did we lose the turnLine - we are on the highway cuz we left the outer/inner turn boundary
                    if (closestTurnPt.turnLineIndex != -1)
                    {
                        //calculate the distance to the turnline
                        mf.distancePivotToTurnLine = glm.Distance(mf.pivotAxlePos, closestTurnPt.closePt);
                    }
                    else
                    {
                        //Full emergency stop code goes here, it thinks its auto turn, but its not!
                        FailCreate();
                        return false;
                    }
                    inClosestTurnPt = new CClose(closestTurnPt);
                    SetTurnPush(head, inClosestTurnPt.turnLineHeading);

                    CDubins dubYouTurnPath = new CDubins();
                    CDubins.turningRadius = youTurnRadius;

                    //grab the vehicle widths and offsets
                    double turnOffset = (mf.tool.width - mf.tool.overlap) * rowSkipsWidth + (isTurnLeft ? -mf.tool.offset * 2.0 : mf.tool.offset * 2.0);

                    vec3 start = new vec3(inClosestTurnPt.closePt);
                    start.heading = head;

                    vec3 goal = new vec3(start);

                    //now we go the other way to turn round
                    double invertedHead = head - Math.PI;
                    if (invertedHead < 0) invertedHead += glm.twoPI;
                    if (invertedHead > glm.twoPI) invertedHead -= glm.twoPI;

                    if (isTurnLeft)
                    {
                        goal.easting = goal.easting + (Math.Cos(-invertedHead) * turnOffset);
                        goal.northing = goal.northing + (Math.Sin(-invertedHead) * turnOffset);
                    }
                    else
                    {
                        goal.easting = goal.easting - (Math.Cos(-invertedHead) * turnOffset);
                        goal.northing = goal.northing - (Math.Sin(-invertedHead) * turnOffset);
                    }

                    goal.heading = invertedHead;

                    //generate the turn points: the smooth omega when it can be built, else the Dubins path
                    List<vec3> smoothShape = SmoothOmegaShape(turnOffset);
                    if (smoothShape == null && OneSidedNow)
                    {
                        // the gap is too wide for the one-sided omega: the next candidate
                        FailCreate();
                        return false;
                    }
                    ytList = smoothShape != null ? CTurnShape.Place(smoothShape, start) : dubYouTurnPath.GenerateDubins(start, goal);
                    isOutOfBounds = true;

                    if (ytList.Count == 0)
                    {
                        FailCreate();
                        return false;
                    }

                    youTurnPhase = 1;

                    double distance;

                    //thin the dense Dubins output; the smooth shape is already spaced pointSpacing apart
                    int cnt = smoothShape != null ? 0 : ytList.Count;
                    for (int i = 1; i < cnt - 2; i++)
                    {
                        distance = glm.DistanceSquared(ytList[i], ytList[i + 1]);
                        if (distance < pointSpacing)
                        {
                            ytList.RemoveAt(i + 1);
                            i--;
                            cnt = ytList.Count;
                        }
                    }

                    return true;

                case 1:
                    //move out
                    ytList = MoveTurnInsideTurnLine(ytList, head, false, false);

                    if (ytList.Count == 0)
                    {
                        FailCreate();
                        return false;
                    }

                    isOutOfBounds = false;
                    youTurnPhase = 10;
                    turnTooCloseTrigger = false;
                    isTurnCreationTooClose = false;

                    if (!AddABSequenceLines()) return false;

                    return true;
            }

            return true;

        }

        private bool CreateABWideTurn()
        {
            //keep from making turns constantly - wait 1.5 seconds
            if (mf.makeUTurnCounter < 4)
            {
                youTurnPhase = 0;
                return true;
            }

            double head = mf.ABLine.abHeading;
            if (!mf.ABLine.isHeadingSameWay) head += Math.PI;
            if (head >= glm.twoPI) head -= glm.twoPI;


            //step 1 turn in to the turnline
            switch (youTurnPhase)
            {
                case 0:
                    //grab the pure pursuit point right on ABLine
                    vec3 onPurePoint = new vec3(mf.ABLine.rEastAB, mf.ABLine.rNorthAB, 0);

                    //how far are we from any turn boundary
                    FindABTurnPoint(onPurePoint);

                    //save a copy for first point
                    inClosestTurnPt = new CClose(closestTurnPt);
                    startOfTurnPt = new CClose(closestTurnPt);

                    //already no turnline (a real failure, not one of the hold-back: no retry without it)
                    if (inClosestTurnPt.turnLineIndex == -1)
                    {
                        pushE = pushN = 0;
                        FailCreate();
                        return false;
                    }
                    SetTurnPush(head, inClosestTurnPt.turnLineHeading);

                    //the entry piece (smooth, or half a circle) from the crossing point, moved to tangent the turnline
                    vec3 currentPos = new vec3(inClosestTurnPt.closePt.easting, inClosestTurnPt.closePt.northing, head);
                    ytList = PlacePiece(currentPos, isTurnLeft, inClosestTurnPt.turnLineHeading,
                        (l, sm) => { isOutOfBounds = true; return MoveTurnInsideTurnLine(l, head, true, false, sm); }, out widePiecesSmooth);

                    //if it couldn't be done this will trigger
                    if (ytList.Count == 0)
                    {
                        FailCreate();
                        return false;
                    }

                    mf.distancePivotToTurnLine = glm.Distance(ytList[0], mf.pivotAxlePos);

                    youTurnPhase = 1;
                    return true;

                case 1:
                    //build the next line to add sequencelines
                    double widthMinusOverlap = mf.tool.SwathWidth;

                    CTrk track = mf.trk.gArr[mf.trk.idx];

                    double distAway = widthMinusOverlap * (mf.ABLine.howManyPathsAway + ((isTurnLeft ^ mf.ABLine.isHeadingSameWay) ? rowSkipsWidth : -rowSkipsWidth)) + (mf.ABLine.isHeadingSameWay ? mf.tool.offset : -mf.tool.offset) + track.nudgeDistance;

                    distAway += (0.5 * widthMinusOverlap);

                    nextCurve = mf.curve.BuildNewOffsetList(distAway, track);

                    //going with or against boundary?
                    bool isTurnLineSameWay = true;
                    double headingDifference = Math.Abs(startOfTurnPt.closePt.heading - ytList[ytList.Count - 1].heading);
                    if (headingDifference > glm.PIBy2 && headingDifference < 3 * glm.PIBy2) isTurnLineSameWay = false;

                    if (!FindABOutTurnPoint(mf.ABLine, ref nextCurve, inClosestTurnPt, isTurnLineSameWay))
                    {
                        //error
                        FailCreate();
                        return false;
                    }
                    outClosestTurnPt = new CClose(closestTurnPt);
                    if (CToolSweep.HoldBackFails(PushOn, isOutSameCurve, true, true))
                    {
                        RetryWithoutPush("round an obstacle onto the same line");
                        return false;
                    }

                    vec3 pointPos = new vec3(outClosestTurnPt.closePt.easting, outClosestTurnPt.closePt.northing, 0);
                    double headie;
                    if (!isOutSameCurve)
                    {
                        headie = head;
                    }
                    else
                    {
                        headie = head + Math.PI;
                        if (headie >= glm.twoPI) headie -= glm.twoPI;
                    }
                    pointPos.heading = headie;

                    //step 3 the exit piece (smooth, or half a circle) from the next line, moved to tangent the turnline
                    ytList2 = PlacePiece(pointPos, !isTurnLeft, outClosestTurnPt.turnLineHeading,
                        (l, sm) => { isOutOfBounds = true; return MoveTurnInsideTurnLine(l, headie, true, true, sm); }, out bool exitSmooth);
                    widePiecesSmooth &= exitSmooth;

                    if (ytList2.Count == 0)
                    {
                        FailCreate();
                        return false;
                    }

                    youTurnPhase = 2;
                    return true;

                case 2:
                    int cnt1 = ytList.Count;
                    int cnt2 = ytList2.Count;

                    //Validate that both lists have elements to prevent crashes
                    if (cnt1 == 0 || cnt2 == 0)
                    {
                        FailCreate();
                        return false;
                    }

                    //smooth pieces that overlap along the turn line: build this turn again with the old shapes
                    if (widePiecesSmooth && PiecesOverlap(ytList[cnt1 - 1], ytList2[cnt2 - 1]))
                    {
                        forceOldShapes = true;
                        pushE = pushN = 0;   // set again in phase 0; a failure before that is a real one
                        youTurnPhase = 0;
                        return true;
                    }

                    //Find if the turn goes same way as turnline heading
                    bool isFirstTurnLineSameWay = true;
                    double firstHeadingDifference = Math.Abs(inClosestTurnPt.turnLineHeading - ytList[ytList.Count - 1].heading);

                    if (firstHeadingDifference > glm.PIBy2 && firstHeadingDifference < 3 * glm.PIBy2) isFirstTurnLineSameWay = false;

                    //finds out start and goal point along the tunline
                    bool startFound = FindInnerTurnPoints(Pushed(ytList[cnt1 - 1]), ytList[0].heading, inClosestTurnPt, isFirstTurnLineSameWay);
                    CClose startClosestTurnPt = new CClose(closestTurnPt);

                    bool goalFound = FindInnerTurnPoints(Pushed(ytList2[cnt2 - 1]), ytList2[0].heading + Math.PI, outClosestTurnPt, !isFirstTurnLineSameWay);
                    CClose goalClosestTurnPt = new CClose(closestTurnPt);

                    // a held-back run whose ends were not found on the turn line: build it the old way
                    if (CToolSweep.HoldBackFails(PushOn, false, startFound, goalFound))
                    {
                        RetryWithoutPush("the held-back run along the turn line was not found");
                        return false;
                    }

                    //we have 2 different turnLine crossings
                    if (startClosestTurnPt.turnLineNum != goalClosestTurnPt.turnLineNum)
                    {
                        FailCreate();
                        return false;
                    }

                    //segment index is the "A" of the segment. segmentIndex+1 would be the "B"
                    //is in and out on same segment? so only 1 segment
                    if (startClosestTurnPt.turnLineIndex == goalClosestTurnPt.turnLineIndex)
                    {
                        for (int a = 0; a < cnt2; a++)
                        {
                            ytList.Add(new vec3(ytList2[cnt2 - 1 - a]));
                        }

                    }
                    else
                    {
                        //multiple segments
                        vec3 tPoint = new vec3();
                        int turnCount = mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine.Count;

                        //how many points from turnline do we add
                        int loops = Math.Abs(startClosestTurnPt.turnLineIndex - goalClosestTurnPt.turnLineIndex);

                        //TODO: Generates error if trying to go around more than half of something...... Do we ever?
                        //are we crossing a border?
                        if (loops > (mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine.Count / 2))
                        {
                            if (startClosestTurnPt.turnLineIndex < goalClosestTurnPt.turnLineIndex)
                            {
                                loops = (turnCount - goalClosestTurnPt.turnLineIndex) + startClosestTurnPt.turnLineIndex;
                            }
                            else
                            {
                                loops = (turnCount - startClosestTurnPt.turnLineIndex) + goalClosestTurnPt.turnLineIndex;
                            }
                        }

                        //countExit up - start with B which is next A
                        if (isFirstTurnLineSameWay)
                        {
                            for (int i = 0; i < loops; i++)
                            {
                                if ((startClosestTurnPt.turnLineIndex + 1) >= turnCount) startClosestTurnPt.turnLineIndex = -1;

                                tPoint = mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine[startClosestTurnPt.turnLineIndex + 1];
                                startClosestTurnPt.turnLineIndex++;
                                if (startClosestTurnPt.turnLineIndex >= turnCount)
                                    startClosestTurnPt.turnLineIndex = 0;
                                ytList.Add(new vec3(tPoint.easting - pushE, tPoint.northing - pushN, tPoint.heading));   // the turn line, held back like the pieces
                            }
                        }
                        else //countExit down = start with A
                        {
                            for (int i = 0; i < loops; i++)
                            {
                                tPoint = mf.bnd.bndList[startClosestTurnPt.turnLineNum].turnLine[startClosestTurnPt.turnLineIndex];
                                startClosestTurnPt.turnLineIndex--;
                                if (startClosestTurnPt.turnLineIndex == -1)
                                    startClosestTurnPt.turnLineIndex = turnCount - 1;
                                ytList.Add(new vec3(tPoint.easting - pushE, tPoint.northing - pushN, tPoint.heading));   // the turn line, held back like the pieces
                            }
                        }

                        //add the out from ytList2
                        for (int a = 0; a < cnt2; a++)
                        {
                            ytList.Add(new vec3(ytList2[cnt2 - 1 - a]));
                        }
                    }

                    //fill in the gaps
                    double distance;

                    int cnt = ytList.Count;
                    for (int i = 1; i < cnt - 2; i++)
                    {
                        int j = i + 1;
                        if (j == cnt - 1) continue;
                        distance = glm.DistanceSquared(ytList[i], ytList[j]);
                        if (distance > 1)
                        {
                            vec3 pointB = new vec3((ytList[i].easting + ytList[j].easting) / 2.0,
                                (ytList[i].northing + ytList[j].northing) / 2.0, ytList[i].heading);

                            ytList.Insert(j, pointB);
                            cnt = ytList.Count;
                            i--;
                        }
                    }

                    //calculate the new points headings based on fore and aft of point - smoother turns
                    //keep the first and last points, they are the only ones exactly on the AB lines and the
                    //in and out legs are extended from them. Dropping them put the legs about 1% of the turn
                    //radius beside the lines, so the XTE jumped toward the turn side at the trigger.
                    cnt = ytList.Count;
                    vec3[] arr = new vec3[cnt];
                    ytList.CopyTo(arr);
                    ytList.Clear();

                    for (int i = 0; i < cnt; i++)
                    {
                        int prev = Math.Max(i - 1, 0);
                        int next = Math.Min(i + 1, cnt - 1);

                        vec3 pt3 = new vec3(arr[i]);
                        pt3.heading = Math.Atan2(arr[next].easting - arr[prev].easting,
                            arr[next].northing - arr[prev].northing);
                        if (pt3.heading < 0) pt3.heading += glm.twoPI;
                        ytList.Add(pt3);
                    }

                    //AddABSequenceLines
                    //check to close (and a path too short to steer on: nothing to build)
                    if (ytList.Count < 3) { FailCreate(); return false; }
                    if (glm.Distance(ytList[0], mf.pivotAxlePos) < 3)
                    {
                        FailCreate();
                        return false;
                    }

                    //are we continuing the same way?
                    isGoingStraightThrough = Math.PI - Math.Abs(Math.Abs(ytList[ytList.Count - 2].heading - ytList[1].heading) - Math.PI) < glm.PIBy2;

                    isOutOfBounds = false;
                    youTurnPhase = 10;
                    turnTooCloseTrigger = false;
                    isTurnCreationTooClose = false;
                    ytList2?.Clear();

                    if (!AddABSequenceLines()) return false;

                    return true;
            }

            //just in case
            return false;
        }

        #endregion


        #region KStyle turns
        public bool KStyleTurnCurve()
        {
            //grab the vehicle widths and offsets
            double turnOffset = (mf.tool.width - mf.tool.overlap) * rowSkipsWidth + (isTurnLeft ? -mf.tool.offset * 2.0 : mf.tool.offset * 2.0);
            double pointSpacing = youTurnRadius * 0.1;

            isHeadingSameWay = mf.curve.isHeadingSameWay;

            int turnIndex = mf.bnd.IsPointInsideTurnArea(mf.pivotAxlePos);
            if (mf.makeUTurnCounter < 4 || turnIndex != 0)
            {
                youTurnPhase = 0;
                return true;
            }

            mf.makeUTurnCounter = 0;

            if (!FindCurveTurnPoint(mf.curve, true))
            {
                FailCreate();
                return false;
            }

            //save a copy 
            inClosestTurnPt = new CClose(closestTurnPt);

            ytList?.Clear();

            int count = isHeadingSameWay ? -1 : 1;
            int curveIndex = inClosestTurnPt.curveIndex + count;

            bool pointOutOfBnd = true;
            int stopIfWayOut = 0;

            double head = 0;

            while (pointOutOfBnd)
            {
                stopIfWayOut++;
                pointOutOfBnd = false;

                //creates half a circle starting at the crossing point
                ytList.Clear();
                if (curveIndex >= mf.curve.curList.Count || curveIndex < 0)
                {
                    FailCreate();
                    return false;
                }
                vec3 currentPos = new vec3(mf.curve.curList[curveIndex]);

                curveIndex += count;

                if (!isHeadingSameWay) currentPos.heading += Math.PI;
                if (currentPos.heading >= glm.twoPI) currentPos.heading -= glm.twoPI;

                ytList.Add(currentPos);

                while (Math.Abs(ytList[0].heading - currentPos.heading) < 2.2)
                {
                    //Update the position of the car
                    currentPos.easting += pointSpacing * Math.Sin(currentPos.heading);
                    currentPos.northing += pointSpacing * Math.Cos(currentPos.heading);

                    //Which way are we turning?
                    double turnParameter = isTurnLeft ? -1.0 : 1.0;

                    //Update the heading
                    currentPos.heading += (pointSpacing / youTurnRadius) * turnParameter;

                    //Add the new coordinate to the path
                    ytList.Add(currentPos);
                }

                for (int i = 0; i < ytList.Count; i++)
                {
                    if (mf.bnd.IsPointInsideTurnArea(ytList[i]) != 0)
                    {
                        pointOutOfBnd = true;
                        break;
                    }
                }
            }

            //move out
            head = ytList[0].heading;
            double cosHead = Math.Cos(head) * 0.1;
            double sinHead = Math.Sin(head) * 0.1;
            vec3[] arr2 = new vec3[ytList.Count];
            ytList.CopyTo(arr2);
            ytList.Clear();

            //step 2 move the turn inside with steps of 0.1 meter
            int j = 0;
            pointOutOfBnd = false;

            while (!pointOutOfBnd)
            {
                stopIfWayOut++;
                pointOutOfBnd = false;
                mf.distancePivotToTurnLine = glm.DistanceSquared(arr2[0], mf.pivotAxlePos);

                for (int i = 0; i < arr2.Length; i++)
                {
                    arr2[i].easting += (sinHead);
                    arr2[i].northing += (cosHead);
                }

                for (j = 0; j < arr2.Length; j++)
                {
                    int bob = mf.bnd.IsPointInsideTurnArea(arr2[j]);
                    if (bob != 0)
                    {
                        pointOutOfBnd = true;
                        break;
                    }
                }

                if (stopIfWayOut == 300 || (mf.distancePivotToTurnLine < 6))
                {
                    //for some reason it doesn't go inside boundary, return empty list
                    return false;
                }
            }

            ytList.AddRange(arr2);

            //add start extension from curve points
            curveIndex -= count;

            //point used to set next guidance line

            //now we go the other way to turn round
            head = ytList[0].heading;
            head -= Math.PI;
            if (head < -Math.PI) head += glm.twoPI;
            if (head > Math.PI) head -= glm.twoPI;

            if (head >= glm.twoPI) head -= glm.twoPI;
            else if (head < 0) head += glm.twoPI;

            //add the tail to first turn
            head = ytList[ytList.Count - 1].heading;

            vec3 pt;
            for (int i = 1; i <= (int)(3 * turnOffset); i++)
            {
                pt.easting = ytList[ytList.Count - 1].easting + (Math.Sin(head) * 0.5);
                pt.northing = ytList[ytList.Count - 1].northing + (Math.Cos(head) * 0.5);
                pt.heading = 0;
                ytList.Add(pt);
            }

            //leading in line of turn
            for (int i = 0; i < 4; i++)
            {
                ytList.Insert(0, new vec3(mf.curve.curList[curveIndex + i * count]));
            }

            //fill in the gaps
            double distance;

            int cnt = ytList.Count;
            for (int i = 1; i < cnt - 2; i++)
            {
                j = i + 1;
                if (j == cnt - 1) continue;
                distance = glm.DistanceSquared(ytList[i], ytList[j]);
                if (distance > 1)
                {
                    vec3 pointB = new vec3((ytList[i].easting + ytList[j].easting) / 2.0,
                        (ytList[i].northing + ytList[j].northing) / 2.0, ytList[i].heading);

                    ytList.Insert(j, pointB);
                    cnt = ytList.Count;
                    i--;
                }
            }

            //calculate line headings
            vec3[] arr = new vec3[ytList.Count];
            ytList.CopyTo(arr);
            ytList.Clear();

            for (int i = 0; i < arr.Length - 1; i++)
            {
                arr[i].heading = Math.Atan2(arr[i + 1].easting - arr[i].easting, arr[i + 1].northing - arr[i].northing);
                if (arr[i].heading < 0) arr[i].heading += glm.twoPI;
                ytList.Add(arr[i]);
            }

            mf.distancePivotToTurnLine = glm.Distance(ytList[0], mf.pivotAxlePos);

            isOutOfBounds = false;
            youTurnPhase = 10;
            turnTooCloseTrigger = false;
            isTurnCreationTooClose = false;

            return true;
        }

        public bool KStyleTurnAB()
        {
            double pointSpacing = youTurnRadius * 0.1;

            int turnIndex = mf.bnd.IsPointInsideTurnArea(mf.pivotAxlePos);
            if (mf.makeUTurnCounter < 4 || turnIndex != 0)
            {
                youTurnPhase = 0;
                return true;
            }

            mf.makeUTurnCounter = 0;

            //step 1 turn in to the turnline
            if (youTurnPhase == 0)
            {
                isOutOfBounds = true;


                //timer.Start();
                //grab the pure pursuit point right on ABLine
                vec3 onPurePoint = new vec3(mf.ABLine.rEastAB, mf.ABLine.rNorthAB, 0);

                //how far are we from any turn boundary
                FindClosestTurnPoint(onPurePoint);

                //save a copy for first point
                inClosestTurnPt = new CClose(closestTurnPt);

                //already no turnline
                if (inClosestTurnPt.turnLineIndex == -1) return false;

                //calculate the distance to the turnline
                mf.distancePivotToTurnLine = glm.Distance(mf.pivotAxlePos, closestTurnPt.closePt);

                //point on AB line closest to pivot axle point from ABLine PurePursuit aka where we are
                rEastYT = mf.ABLine.rEastAB;
                rNorthYT = mf.ABLine.rNorthAB;
                isHeadingSameWay = mf.ABLine.isHeadingSameWay;
                double head = mf.ABLine.abHeading;

                if (!isHeadingSameWay) head += Math.PI;
                if (head >= glm.twoPI) head -= glm.twoPI;

                //thistance to turnline from where we are
                double turnDiagDistance = mf.distancePivotToTurnLine;

                //moves the point to the crossing with the turnline
                rEastYT += (Math.Sin(head) * turnDiagDistance);
                rNorthYT += (Math.Cos(head) * turnDiagDistance);

                //creates half a circle starting at the crossing point
                ytList.Clear();
                vec3 currentPos = new vec3(rEastYT, rNorthYT, head);
                ytList.Add(currentPos);

                //make semi circle - not quite
                while (Math.Abs(head - currentPos.heading) < 2.2)
                {
                    //Update the position of the car
                    currentPos.easting += pointSpacing * Math.Sin(currentPos.heading);
                    currentPos.northing += pointSpacing * Math.Cos(currentPos.heading);

                    //Which way are we turning?
                    double turnParameter = 1.0;

                    if (isTurnLeft) turnParameter = -1.0;

                    //Update the heading
                    currentPos.heading += (pointSpacing / youTurnRadius) * turnParameter;

                    //Add the new coordinate to the path
                    ytList.Add(currentPos);
                }

                //move the half circle to tangent the turnline
                ytList = MoveABTurnInsideTurnLine(ytList, head);

                //if it couldn't be done this will trigger
                if (ytList.Count < 5 || semiCircleIndex == -1)
                {
                    FailCreate();
                    return false;
                }

                //grab the vehicle widths and offsets
                double turnOffset = (mf.tool.width - mf.tool.overlap) * rowSkipsWidth + (isTurnLeft ? mf.tool.offset : -mf.tool.offset);

                //add the tail to first turn
                int count = ytList.Count;
                head = ytList[count - 1].heading;

                vec3 pt;
                for (int i = 1; i <= (int)(3 * turnOffset); i++)
                {
                    pt.easting = ytList[count - 1].easting + (Math.Sin(head) * i * 0.5);
                    pt.northing = ytList[count - 1].northing + (Math.Cos(head) * i * 0.5);
                    pt.heading = 0;
                    ytList.Add(pt);
                }

                //leading in line of turn
                head = mf.ABLine.abHeading;
                if (isHeadingSameWay) head += Math.PI;
                if (head >= glm.twoPI) head -= glm.twoPI;

                for (int a = 0; a < 8; a++)
                {
                    pt.easting = ytList[0].easting + (Math.Sin(head) * 0.511);
                    pt.northing = ytList[0].northing + (Math.Cos(head) * 0.511);
                    pt.heading = ytList[0].heading;
                    ytList.Insert(0, pt);
                }

                //calculate line headings
                vec3[] arr = new vec3[ytList.Count];
                ytList.CopyTo(arr);
                ytList.Clear();

                //headings of line one
                for (int i = 0; i < arr.Length - 1; i++)
                {
                    arr[i].heading = Math.Atan2(arr[i + 1].easting - arr[i].easting, arr[i + 1].northing - arr[i].northing);
                    if (arr[i].heading < 0) arr[i].heading += glm.twoPI;
                    ytList.Add(arr[i]);
                }

                mf.distancePivotToTurnLine = glm.Distance(ytList[0], mf.pivotAxlePos);

                isOutOfBounds = false;
                youTurnPhase = 10;
                turnTooCloseTrigger = false;
                isTurnCreationTooClose = false;
                return true;
            }

            return true;
        }

        private List<vec3> MoveABTurnInsideTurnLine(List<vec3> uTurnList, double head)
        {
            //step 1 make array out of the list so that we can modify the position
            double cosHead = Math.Cos(head);
            double sinHead = Math.Sin(head);
            int cnt = uTurnList.Count;
            vec3[] arr2 = new vec3[cnt];
            uTurnList.CopyTo(arr2);
            uTurnList.Clear();

            semiCircleIndex = -1;
            //step 2 move the turn inside with steps of 1 meter
            bool pointOutOfBnd = true;
            int j = 0;
            int stopIfWayOut = 0;
            while (pointOutOfBnd)
            {
                stopIfWayOut++;
                pointOutOfBnd = false;
                mf.distancePivotToTurnLine = glm.DistanceSquared(arr2[0], mf.pivotAxlePos);

                for (int i = 0; i < cnt; i++)
                {
                    arr2[i].easting -= (sinHead);
                    arr2[i].northing -= (cosHead);
                }

                for (; j < cnt; j += 1)
                {
                    if (mf.bnd.IsPointInsideTurnArea(arr2[j]) != 0)
                    {
                        pointOutOfBnd = true;
                        if (j > 0) j--;
                        break;
                    }
                }

                if (stopIfWayOut == 1000 || (mf.distancePivotToTurnLine < 6))
                {
                    //for some reason it doesn't go inside boundary, return empty list
                    return uTurnList;
                }
            }

            //step 5, we ar now inside turnfence by 0-0.1 meters, move the turn forward until it hits the turnfence in steps of 0.05 meters
            while (!pointOutOfBnd)
            {

                for (int i = 0; i < cnt; i++)
                {
                    arr2[i].easting += (sinHead * 0.1);
                    arr2[i].northing += (cosHead * 0.1);
                }

                for (int a = 0; a < cnt; a++)
                {
                    if (mf.bnd.IsPointInsideTurnArea(arr2[a]) != 0)
                    {
                        semiCircleIndex = a;
                        uTurnList.AddRange(arr2);
                        return uTurnList;
                    }
                }
            }

            //if empty - no creation.
            return uTurnList;

            //step 6, we have now placed the turn, so send it back in a list

        }

        public void FindClosestTurnPoint(vec3 fromPt)
        {
            double eP = fromPt.easting;
            double nP = fromPt.northing;
            double eAB, nAB;
            turnClosestList?.Clear();

            CClose cClose;

            if (mf.ABLine.isHeadingSameWay)
            {
                eAB = mf.ABLine.currentLinePtB.easting;
                nAB = mf.ABLine.currentLinePtB.northing;
            }
            else
            {
                eAB = mf.ABLine.currentLinePtA.easting;
                nAB = mf.ABLine.currentLinePtA.northing;
            }

            turnClosestList.Clear();

            for (int j = 0; j < mf.bnd.bndList.Count; j++)
            {
                for (int i = 0; i < mf.bnd.bndList[j].turnLine.Count - 1; i++)
                {
                    int res = GetLineIntersection(
                        mf.bnd.bndList[j].turnLine[i].easting,
                        mf.bnd.bndList[j].turnLine[i].northing,
                        mf.bnd.bndList[j].turnLine[i + 1].easting,
                        mf.bnd.bndList[j].turnLine[i + 1].northing,
                        eP, nP, eAB, nAB, ref iE, ref iN
                    );

                    if (res == 1)
                    {
                        cClose = new CClose();
                        cClose.closePt.easting = iE;
                        cClose.closePt.northing = iN;

                        double hed = Math.Atan2(mf.bnd.bndList[j].turnLine[i + 1].easting - mf.bnd.bndList[j].turnLine[i].easting,
                            mf.bnd.bndList[j].turnLine[i + 1].northing - mf.bnd.bndList[j].turnLine[i].northing);
                        if (hed < 0) hed += glm.twoPI;
                        cClose.closePt.heading = hed;
                        cClose.turnLineNum = j;
                        cClose.turnLineIndex = i;

                        turnClosestList.Add(new CClose(cClose));
                    }
                }
            }

            //determine closest point
            double minDistance = double.MaxValue;

            if (turnClosestList.Count > 0)
            {
                for (int i = 0; i < turnClosestList.Count; i++)
                {
                    double dist = (((fromPt.easting - turnClosestList[i].closePt.easting) * (fromPt.easting - turnClosestList[i].closePt.easting))
                                    + ((fromPt.northing - turnClosestList[i].closePt.northing) * (fromPt.northing - turnClosestList[i].closePt.northing)));

                    if (minDistance >= dist)
                    {

                        minDistance = dist;
                        closestTurnPt = new CClose(turnClosestList[i]);
                    }
                }
            }
        }
        #endregion

        #region FindTurnPoint

        public bool FindCurveOutTurnPoint(CABCurve thisCurve, ref List<vec3> nextCurve, CClose inPt, bool isTurnLineSameWay)
        {
            int a = isTurnLineSameWay ? 1 : -1;

            int turnLineIndex = inPt.turnLineIndex;
            int turnLineNum = inPt.turnLineNum;
            int stopTurnLineIndex = inPt.turnLineIndex - a;
            if (stopTurnLineIndex < 0) stopTurnLineIndex = Math.Max(0, mf.bnd.bndList[turnLineNum].turnLine.Count - 3);
            // the loop below wraps its index into 0 .. Count-2: a stop past that is never reached (an endless loop
            // when nothing crosses) - on the closed line Count-1 is segment 0
            if (stopTurnLineIndex > mf.bnd.bndList[turnLineNum].turnLine.Count - 2) stopTurnLineIndex = 0;


            for (; turnLineIndex != stopTurnLineIndex; turnLineIndex += a)
            {
                if (turnLineIndex < 0) turnLineIndex = mf.bnd.bndList[turnLineNum].turnLine.Count - 2; //AAA could be less than 0???
                if (turnLineIndex > mf.bnd.bndList[turnLineNum].turnLine.Count - 2) turnLineIndex = 0;

                for (int i = 0; i < nextCurve.Count - 2; i++)
                {
                    int res = GetLineIntersection(
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].easting,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].northing,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].easting,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].northing,

                                    nextCurve[i].easting,
                                    nextCurve[i].northing,
                                    nextCurve[i + 1].easting,
                                    nextCurve[i + 1].northing,
                                     ref iE, ref iN);
                    if (res == 1)
                    {
                        closestTurnPt = new CClose();
                        closestTurnPt.closePt.easting = iE;
                        closestTurnPt.closePt.northing = iN;
                        closestTurnPt.closePt.heading = nextCurve[i].heading;
                        closestTurnPt.turnLineIndex = turnLineIndex;
                        closestTurnPt.curveIndex = i;
                        closestTurnPt.turnLineHeading = mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].heading;
                        closestTurnPt.turnLineNum = turnLineNum;
                        return true;
                    }
                }

                for (int i = 0; i < thisCurve.curList.Count - 2; i++)
                {
                    int res = GetLineIntersection(
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].easting,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].northing,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].easting,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].northing,

                                    thisCurve.curList[i].easting,
                                    thisCurve.curList[i].northing,
                                    thisCurve.curList[i + 1].easting,
                                    thisCurve.curList[i + 1].northing,

                                     ref iE, ref iN);
                    if (res == 1)
                    {
                        if ((i < inPt.curveIndex && thisCurve.isHeadingSameWay) || (i > inPt.curveIndex && !thisCurve.isHeadingSameWay))
                        {
                            return false; //hitting the curve behind us
                        }
                        else if (i == inPt.curveIndex)
                        {
                            //do nothing hitting the curve at the same place as in
                        }
                        else
                        {
                            closestTurnPt = new CClose();
                            closestTurnPt.closePt.easting = iE;
                            closestTurnPt.closePt.northing = iN;
                            closestTurnPt.closePt.heading = thisCurve.curList[i].heading; //ändrad nyss till this curve
                            closestTurnPt.turnLineIndex = turnLineIndex;
                            closestTurnPt.curveIndex = i;
                            closestTurnPt.turnLineHeading = mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].heading;
                            closestTurnPt.turnLineNum = turnLineNum;
                            isOutSameCurve = true;
                            nextCurve = thisCurve.curList;//???? already created the line so why change it
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        public bool FindABOutTurnPoint(CABLine thisCurve, ref List<vec3> nextCurve, CClose inPt, bool isTurnLineSameWay)
        {
            int a = isTurnLineSameWay ? 1 : -1;

            int turnLineIndex = inPt.turnLineIndex;
            int turnLineNum = inPt.turnLineNum;
            int stopTurnLineIndex = inPt.turnLineIndex - a;
            if (stopTurnLineIndex < 0) stopTurnLineIndex = Math.Max(0, mf.bnd.bndList[turnLineNum].turnLine.Count - 3);
            // the loop below wraps its index into 0 .. Count-2: a stop past that is never reached (an endless loop
            // when nothing crosses) - on the closed line Count-1 is segment 0
            if (stopTurnLineIndex > mf.bnd.bndList[turnLineNum].turnLine.Count - 2) stopTurnLineIndex = 0;


            for (; turnLineIndex != stopTurnLineIndex; turnLineIndex += a)
            {
                if (turnLineIndex < 0) turnLineIndex = mf.bnd.bndList[turnLineNum].turnLine.Count - 2;
                if (turnLineIndex > mf.bnd.bndList[turnLineNum].turnLine.Count - 2) turnLineIndex = 0;

                if (nextCurve.Count > 1)
                {
                    int res = GetLineIntersection(
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].easting,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].northing,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].easting,
                                    mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].northing,

                                    nextCurve[0].easting,
                                    nextCurve[0].northing,
                                    nextCurve[1].easting,
                                    nextCurve[1].northing,
                                     ref iE, ref iN);
                    if (res == 1)
                    {
                        closestTurnPt = new CClose();
                        closestTurnPt.closePt.easting = iE;
                        closestTurnPt.closePt.northing = iN;
                        closestTurnPt.closePt.heading = thisCurve.abHeading;
                        closestTurnPt.turnLineIndex = turnLineIndex;
                        closestTurnPt.curveIndex = -1;
                        closestTurnPt.turnLineHeading = mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].heading;
                        closestTurnPt.turnLineNum = turnLineNum;
                        return true;
                    }
                }



                int res2 = GetLineIntersection(
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].easting,
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].northing,
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].easting,
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].northing,

                                thisCurve.currentLinePtA.easting,
                                thisCurve.currentLinePtA.northing,
                                thisCurve.currentLinePtB.easting,
                                thisCurve.currentLinePtB.northing,

                                 ref iE, ref iN);
                if (res2 == 1)
                {
                    double hed;
                    if (mf.ABLine.isHeadingSameWay) hed = Math.Atan2(mf.ABLine.rEastAB - iE, mf.ABLine.rNorthAB - iN);
                    else hed = Math.Atan2(iE - mf.ABLine.rEastAB, iN - mf.ABLine.rNorthAB);
                    if (hed < 0) hed += glm.twoPI;
                    hed = Math.Round(hed, 3);
                    double hedAB = Math.Round(thisCurve.abHeading, 3);

                    if (hed == hedAB)
                    {
                        return false; //hitting the curve behind us
                    }
                    else if (turnLineIndex == inPt.turnLineIndex)
                    {
                        //do nothing hitting the curve at the same place as in
                    }
                    else
                    {
                        closestTurnPt = new CClose();
                        closestTurnPt.closePt.easting = iE;
                        closestTurnPt.closePt.northing = iN;
                        closestTurnPt.closePt.heading = thisCurve.abHeading;
                        closestTurnPt.turnLineIndex = turnLineIndex;
                        closestTurnPt.curveIndex = -1;
                        closestTurnPt.turnLineHeading = mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].heading;
                        closestTurnPt.turnLineNum = turnLineNum;
                        isOutSameCurve = true;
                        return true;
                    }
                }

            }
            return false;
        }

        private bool FindInnerTurnPoints(vec3 fromPt, double inDirection, CClose refClosePt, bool isTurnLineSameWay)
        {
            double eP, nP;

            eP = fromPt.easting + Math.Sin(inDirection);
            nP = fromPt.northing + Math.Cos(inDirection);

            int a = isTurnLineSameWay ? 1 : -1;

            int turnLineIndex = refClosePt.turnLineIndex;
            int turnLineNum = refClosePt.turnLineNum;
            int stopTurnLineIndex = refClosePt.turnLineIndex - a;
            if (stopTurnLineIndex < 0) stopTurnLineIndex = Math.Max(0, mf.bnd.bndList[turnLineNum].turnLine.Count - 3);
            // the loop below wraps its index into 0 .. Count-2: a stop past that is never reached (an endless loop
            // when nothing crosses) - on the closed line Count-1 is segment 0
            if (stopTurnLineIndex > mf.bnd.bndList[turnLineNum].turnLine.Count - 2) stopTurnLineIndex = 0;


            for (; turnLineIndex != stopTurnLineIndex; turnLineIndex += a)
            {
                if (turnLineIndex < 0) turnLineIndex = mf.bnd.bndList[turnLineNum].turnLine.Count - 2;
                if (turnLineIndex > mf.bnd.bndList[turnLineNum].turnLine.Count - 2) turnLineIndex = 0;


                int res = GetLineIntersection(
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].easting,
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].northing,
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].easting,
                                mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex + 1].northing,

                                fromPt.easting,
                                fromPt.northing, eP, nP, ref iE, ref iN);
                if (res == 1)
                {
                    closestTurnPt = new CClose();
                    closestTurnPt.closePt.easting = iE;
                    closestTurnPt.closePt.northing = iN;
                    closestTurnPt.closePt.heading = -1; //isnt needed but could be calculated
                    closestTurnPt.turnLineIndex = turnLineIndex;
                    closestTurnPt.curveIndex = -1;
                    closestTurnPt.turnLineHeading = mf.bnd.bndList[turnLineNum].turnLine[turnLineIndex].heading;
                    closestTurnPt.turnLineNum = turnLineNum;
                    return true;
                }

            }
            return false;
        }

        private bool FindCurveTurnPoint(CABCurve thisCurve, bool noIdea)
        {
            //AAA Is updated but not tested....
            //find closet AB Curve point that will cross and go out of bounds
            int Count = mf.curve.isHeadingSameWay ? 1 : -1;
            int turnNum = 99;
            int j;

            closestTurnPt = new CClose();

            if (mf.trk.idx < 0 || mf.trk.gArr.Count <= mf.trk.idx) return true;
            CTrk track = mf.trk.gArr[mf.trk.idx];

            bool loop = track.mode == TrackMode.bndCurve || track.mode == TrackMode.waterPivot;

            for (j = thisCurve.currentLocationIndex; j > 0 && j < thisCurve.curList.Count; j += Count)
            {
                if (j < 0)
                {
                    if (loop)
                    {
                        loop = false;
                        j = thisCurve.curList.Count;
                        continue;
                    }
                    break;
                }
                else if (j >= thisCurve.curList.Count)
                {
                    if (loop)
                    {
                        loop = false;
                        j = -1;
                        continue;
                    }
                    break;
                }

                int turnIndex = mf.bnd.IsPointInsideTurnArea(thisCurve.curList[j]);
                if (turnIndex != 0)
                {
                    closestTurnPt.curveIndex = j - Count;
                    closestTurnPt.turnLineNum = turnIndex;
                    turnNum = turnIndex;
                    break;
                }
            }

            if (turnNum < 0) //uturn will be on outer boundary turn
            {
                closestTurnPt.turnLineNum = 0;
                turnNum = 0;
            }
            else if (turnNum == 99)
            {
                //curve does not cross a boundary - oops
                isTurnCreationNotCrossingError = true;
                return false;
            }

            // both the point and the next one (a step along the heading) must be on the line: at an end of it the
            // point before the crossing is past the end
            if (closestTurnPt.curveIndex < 0 || closestTurnPt.curveIndex >= thisCurve.curList.Count
                || closestTurnPt.curveIndex + Count < 0 || closestTurnPt.curveIndex + Count >= thisCurve.curList.Count)
            {
                isTurnCreationNotCrossingError = true;
                return false;
            }


            for (int i = 0; i < mf.bnd.bndList[turnNum].turnLine.Count - 1; i++)
            {
                int res = GetLineIntersection(
                        mf.bnd.bndList[turnNum].turnLine[i].easting,
                        mf.bnd.bndList[turnNum].turnLine[i].northing,
                        mf.bnd.bndList[turnNum].turnLine[i + 1].easting,
                        mf.bnd.bndList[turnNum].turnLine[i + 1].northing,

                        thisCurve.curList[closestTurnPt.curveIndex].easting,
                        thisCurve.curList[closestTurnPt.curveIndex].northing,
                        thisCurve.curList[closestTurnPt.curveIndex + Count].easting,
                        thisCurve.curList[closestTurnPt.curveIndex + Count].northing,

                         ref iE, ref iN);

                if (res == 1)
                {
                    closestTurnPt.closePt.easting = iE;
                    closestTurnPt.closePt.northing = iN;
                    if (noIdea)
                    {
                        double hed = Math.Atan2(mf.bnd.bndList[turnNum].turnLine[i + 1].easting - mf.bnd.bndList[turnNum].turnLine[i].easting,
                            mf.bnd.bndList[turnNum].turnLine[i + 1].northing - mf.bnd.bndList[turnNum].turnLine[i].northing);
                        if (hed < 0) hed += glm.twoPI;
                        closestTurnPt.closePt.heading = hed;
                        closestTurnPt.turnLineIndex = i;
                    }
                    else
                    {
                        closestTurnPt.closePt.heading = thisCurve.curList[closestTurnPt.curveIndex].heading;
                        closestTurnPt.turnLineIndex = i;
                        closestTurnPt.turnLineNum = turnNum;
                        closestTurnPt.turnLineHeading = mf.bnd.bndList[turnNum].turnLine[i].heading;
                        if (!thisCurve.isHeadingSameWay && closestTurnPt.curveIndex > 0) closestTurnPt.curveIndex--;
                    }
                    break;
                }
            }

            return closestTurnPt.turnLineIndex != -1 && closestTurnPt.curveIndex != -1;
        }

        private void FindABTurnPoint(vec3 fromPt)
        {
            double eP = fromPt.easting;
            double nP = fromPt.northing;
            double eAB, nAB;
            turnClosestList?.Clear();

            CClose cClose;

            if (mf.ABLine.isHeadingSameWay)
            {
                eAB = mf.ABLine.currentLinePtB.easting;
                nAB = mf.ABLine.currentLinePtB.northing;
            }
            else
            {
                eAB = mf.ABLine.currentLinePtA.easting;
                nAB = mf.ABLine.currentLinePtA.northing;
            }

            turnClosestList.Clear();

            for (int j = 0; j < mf.bnd.bndList.Count; j++)
            {
                for (int i = 0; i < mf.bnd.bndList[j].turnLine.Count - 1; i++)
                {
                    int res = GetLineIntersection(
                        mf.bnd.bndList[j].turnLine[i].easting,
                        mf.bnd.bndList[j].turnLine[i].northing,
                        mf.bnd.bndList[j].turnLine[i + 1].easting,
                        mf.bnd.bndList[j].turnLine[i + 1].northing,
                        eP, nP, eAB, nAB, ref iE, ref iN
                    );

                    if (res == 1)
                    {
                        cClose = new CClose();
                        cClose.closePt.easting = iE;
                        cClose.closePt.northing = iN;

                        double hed = Math.Atan2(mf.bnd.bndList[j].turnLine[i + 1].easting - mf.bnd.bndList[j].turnLine[i].easting,
                            mf.bnd.bndList[j].turnLine[i + 1].northing - mf.bnd.bndList[j].turnLine[i].northing);
                        if (hed < 0) hed += glm.twoPI;
                        cClose.closePt.heading = hed;
                        cClose.turnLineHeading = mf.bnd.bndList[j].turnLine[i].heading;
                        cClose.turnLineNum = j;
                        cClose.turnLineIndex = i;

                        turnClosestList.Add(new CClose(cClose));
                    }
                }
            }

            //determine closest point
            double minDistance = double.MaxValue;

            if (turnClosestList.Count > 0)
            {
                for (int i = 0; i < turnClosestList.Count; i++)
                {
                    double dist = (((fromPt.easting - turnClosestList[i].closePt.easting) * (fromPt.easting - turnClosestList[i].closePt.easting))
                                    + ((fromPt.northing - turnClosestList[i].closePt.northing) * (fromPt.northing - turnClosestList[i].closePt.northing)));

                    if (minDistance >= dist)
                    {

                        minDistance = dist;
                        closestTurnPt = new CClose(turnClosestList[i]);
                    }
                }
            }
        }

        #endregion

        #region SequenceLines

        private bool AddABSequenceLines()
        {
            double inhead = mf.ABLine.abHeading;
            if (!mf.ABLine.isHeadingSameWay) inhead += Math.PI;
            if (inhead > glm.twoPI) inhead -= glm.twoPI;

            double outhead = inhead;
            if (isOutSameCurve) outhead += Math.PI;
            if (outhead > glm.twoPI) outhead -= glm.twoPI;

            //how many points straight out - use youTurnStartOffset setting (value needs to be doubled for actual length)
            double lenny = youTurnStartOffset * 2.0;

            vec3 pt;
            for (int a = 0; a < lenny; a++)
            {
                pt.easting = ytList[0].easting - (Math.Sin(inhead) * pointSpacing);
                pt.northing = ytList[0].northing - (Math.Cos(inhead) * pointSpacing);
                pt.heading = inhead;
                ytList.Insert(0, pt);
            }

            int count = ytList.Count;

            for (int i = 0; i <= lenny; i++)
            {
                pt.easting = ytList[count - 1].easting - (Math.Sin(outhead) * i * pointSpacing);
                pt.northing = ytList[count - 1].northing - (Math.Cos(outhead) * i * pointSpacing);
                pt.heading = outhead;
                ytList.Add(pt);
            }

            double distancePivotToTurnLine;
            count = ytList.Count;
            for (int i = 0; i < count; i += 2)
            {
                distancePivotToTurnLine = glm.DistanceSquared(ytList[i], mf.pivotAxlePos);
                if (distancePivotToTurnLine > 3)
                {
                    isTurnCreationTooClose = false;
                }
                else
                {
                    //set the flag to Critical stop machine
                    FailCreate();
                    return false;
                }
            }

            return true;
        }

        //TODO: is for some reason making longer for omegaturn....
        private bool AddCurveSequenceLines()
        {
            //how many points striaght out - use youTurnStartOffset setting (value needs to be doubled for actual length)
            double lenny = youTurnStartOffset * 2.0;
            bool sameWay = mf.curve.isHeadingSameWay;
            int a = sameWay ? -1 : 1;

            for (int i = 0; i < lenny && i > -lenny; i += a)
            {
                // the point found on an earlier fix: the line may have been rebuilt (another pass, a nudge) since
                if (inClosestTurnPt.curveIndex < 0 || inClosestTurnPt.curveIndex >= mf.curve.curList.Count)
                {
                    FailCreate();
                    return false;
                }
                ytList.Insert(0, new vec3(mf.curve.curList[inClosestTurnPt.curveIndex]));
                inClosestTurnPt.curveIndex += a;
                if (inClosestTurnPt.curveIndex < 2 || inClosestTurnPt.curveIndex > mf.curve.curList.Count - 3)
                {
                    FailCreate();
                    return false;
                }
            }
            if (isOutSameCurve) sameWay = !sameWay;
            a = sameWay ? -1 : 1;

            for (int i = 0; i < lenny && i > -lenny; i += a)
            {
                if (outClosestTurnPt.curveIndex < 0 || outClosestTurnPt.curveIndex >= nextCurve.Count)
                {
                    FailCreate();
                    return false;
                }
                ytList.Add(new vec3(nextCurve[outClosestTurnPt.curveIndex]));
                outClosestTurnPt.curveIndex += a;
                if (outClosestTurnPt.curveIndex < 2 || outClosestTurnPt.curveIndex > nextCurve.Count - 3)   // the next line's own length (an inner offset on a bend is shorter)
                {
                    FailCreate();
                    return false;
                }
            }

            return true;
        }

        #endregion

        /// <summary>/// Calculates the crosing point between the two lines and returns the easting and northing in the reference vaiables
        /// returns 0 for no collision and 1 for collision /// </summary>
        public int GetLineIntersection(double p0x, double p0y, double p1x, double p1y,
                double p2x, double p2y, double p3x, double p3y, ref double iEast, ref double iNorth)
        {
            double s1x, s1y, s2x, s2y;
            s1x = p1x - p0x;
            s1y = p1y - p0y;

            s2x = p3x - p2x;
            s2y = p3y - p2y;

            double s, t;
            s = (-s1y * (p0x - p2x) + s1x * (p0y - p2y)) / (-s2x * s1y + s1x * s2y);

            if (s >= 0 && s <= 1)
            {
                //check oher side
                t = (s2x * (p0y - p2y) - s2y * (p0x - p2x)) / (-s2x * s1y + s1x * s2y);
                if (t >= 0 && t <= 1)
                {
                    // Collision detected
                    iEast = p0x + (t * s1x);
                    iNorth = p0y + (t * s1y);
                    return 1;
                }
            }

            return 0; // No collision
        }

        private List<vec3> MoveTurnInsideTurnLine(List<vec3> uTurnList, double head, bool deleteSecondHalf, bool invertHeading, bool smoothPiece = false)
        {
            //step 1 make array out of the list so that we can modify the position
            double cosHead = Math.Cos(head);
            double sinHead = Math.Sin(head);
            int cnt = uTurnList.Count;
            vec3[] arr2 = new vec3[cnt];
            uTurnList.CopyTo(arr2);
            uTurnList.Clear();

            semiCircleIndex = -1;
            //step 2 move the turn inside with steps of 1 meter
            bool pointOutOfBnd = isOutOfBounds;
            int j = 0;
            int stopIfWayOut = 0;
            while (pointOutOfBnd)
            {
                stopIfWayOut++;
                pointOutOfBnd = false;
                mf.distancePivotToTurnLine = glm.Distance(arr2[0], mf.pivotAxlePos);

                for (int i = 0; i < cnt; i++)
                {
                    arr2[i].easting -= (sinHead);
                    arr2[i].northing -= (cosHead);
                }

                for (; j < cnt; j += 1)
                {
                    if (TurnPointOut(arr2[j]))
                    {
                        pointOutOfBnd = true;
                        if (j > 0) j--;
                        break;
                    }
                }

                if (stopIfWayOut == 1000 || (mf.distancePivotToTurnLine < 3))
                {
                    //for some reason it doesn't go inside boundary, return empty list
                    return uTurnList;
                }
            }

            //step 3, we ar now inside turnline, move the turn forward until it hits the turnfence in steps of 0.1 meters
            //step 4, delete the points from the one that is outside (deleteSecondHalf), turn the headings round if asked
            //a smooth wide piece keeps its whole curve instead: cutting at the first crossing point would cut inside it
            Func<vec3, bool> isOut = TurnPointOut;
            if (smoothPiece)
            {
                uTurnList.AddRange(CTurnShape.PushWidePiece(new List<vec3>(arr2), head, isOut, invertHeading));
                semiCircleIndex = uTurnList.Count - 1;
            }
            else
            {
                uTurnList.AddRange(CTurnShape.PushToTouch(arr2, head, isOut, deleteSecondHalf, invertHeading, out semiCircleIndex));
            }

            //we have succesfully moved the turn inside
            isOutOfBounds = false;

            //if empty - no creation.
            return uTurnList;

        }

        public void SmoothYouTurn(int smPts)
        {
            // the slower turn put back by a speed rebuild is already smoothed
            if (speedRestored) return;

            //countExit the reference list of original curve
            int cnt = ytList.Count;

            //the temp array
            vec3[] arr = new vec3[cnt];

            //read the points before and after the setpoint
            for (int s = 0; s < smPts / 2; s++)
            {
                arr[s].easting = ytList[s].easting;
                arr[s].northing = ytList[s].northing;
                arr[s].heading = ytList[s].heading;
            }

            for (int s = cnt - (smPts / 2); s < cnt; s++)
            {
                arr[s].easting = ytList[s].easting;
                arr[s].northing = ytList[s].northing;
                arr[s].heading = ytList[s].heading;
            }

            //average them - center weighted average
            for (int i = smPts / 2; i < cnt - (smPts / 2); i++)
            {
                for (int j = -smPts / 2; j < smPts / 2; j++)
                {
                    arr[i].easting += ytList[j + i].easting;
                    arr[i].northing += ytList[j + i].northing;
                }
                arr[i].easting /= smPts;
                arr[i].northing /= smPts;
                arr[i].heading = ytList[i].heading;
            }

            ytList?.Clear();

            //calculate new headings on smoothed line
            for (int i = 1; i < cnt - 1; i++)
            {
                arr[i].heading = Math.Atan2(arr[i + 1].easting - arr[i].easting, arr[i + 1].northing - arr[i].northing);
                if (arr[i].heading < 0) arr[i].heading += glm.twoPI;
                ytList.Add(arr[i]);
            }
        }

        //called to initiate turn
        public void YouTurnTrigger()
        {
            //trigger pulled
            isYouTurnTriggered = true;
            lastTriggerSpeedKmh = mf.avgSpeed;

            if (!isGoingStraightThrough)
            {
                // Save state so we can restore if user cancels mid-turn
                savedCurvePathsAway = mf.curve.howManyPathsAway;
                savedABLinePathsAway = mf.ABLine.howManyPathsAway;
                savedCurveHeadingSameWay = mf.curve.isHeadingSameWay;
                savedABLineHeadingSameWay = mf.ABLine.isHeadingSameWay;
                savedIsTurnLeft = isTurnLeft;
                savedWorkSide = workSide;
                savedRowSkipsWidth = rowSkipsWidth;
                savedFitSkipBase = FitSkipToRestore;
                savedTurnSkips = turnSkips;
                savedPreviousBigSkip = previousBigSkip;
                isPathAdvancedForTurn = true;

                mf.curve.howManyPathsAway += (isTurnLeft ^ mf.curve.isHeadingSameWay) ? rowSkipsWidth : -rowSkipsWidth;
                mf.curve.isHeadingSameWay = !mf.curve.isHeadingSameWay;

                mf.ABLine.howManyPathsAway += (isTurnLeft ^ mf.ABLine.isHeadingSameWay) ? rowSkipsWidth : -rowSkipsWidth;
                mf.ABLine.isHeadingSameWay = !mf.ABLine.isHeadingSameWay;

                if (skipMode == SkipMode.Alternative && rowSkipsWidth2 > 1)
                {
                    if (--turnSkips == 0)
                    {
                        isTurnLeft = !isTurnLeft;
                        turnSkips = rowSkipsWidth2 * 2 - 1;
                    }
                    else if (previousBigSkip = !previousBigSkip)
                        rowSkipsWidth = rowSkipsWidth2 - 1;
                    else
                        rowSkipsWidth = rowSkipsWidth2;
                }
                else isTurnLeft = !isTurnLeft;

                // the lines are already flipped to the new pass: the side stays (alternating skips may move it)
                RememberTurnSide();
            }
        }

        // Restores path state to before the trigger when user cancels a turn in progress
        public void RestorePreTriggerState()
        {
            if (!isYouTurnTriggered || isGoingStraightThrough) return;

            mf.curve.howManyPathsAway = savedCurvePathsAway;
            mf.curve.isHeadingSameWay = savedCurveHeadingSameWay;
            mf.ABLine.howManyPathsAway = savedABLinePathsAway;
            mf.ABLine.isHeadingSameWay = savedABLineHeadingSameWay;
            isTurnLeft = savedIsTurnLeft;
            workSide = savedWorkSide;
            // without this turn's extra skip from the fallback (if any): the pattern continues as set
            rowSkipsWidth = CTurnFallback.RestoredSkip(savedRowSkipsWidth, savedFitSkipBase);
            turnSkips = savedTurnSkips;
            previousBigSkip = savedPreviousBigSkip;
            isPathAdvancedForTurn = false;
        }

        //Normal copmpletion of youturn
        public void CompleteYouTurn()
        {
            isYouTurnTriggered = false;
            isPathAdvancedForTurn = false;
            ResetCreatedYouTurn();
            mf.sounds.isBoundAlarming = false;
        }

        public void Set_Alternate_skips()
        {
            // the skip was just set (settings, skip box, skip mode): the fallback's saved skip is no longer the one to restore
            fitSkipBase = -1;
            rowSkipsWidth2 = rowSkipsWidth;
            turnSkips = rowSkipsWidth2 * 2 - 1;
            previousBigSkip = false;
        }

        //something went seriously wrong so reset everything
        public void ResetYouTurn()
        {
            //fix you turn
            isYouTurnTriggered = false;
            isPathAdvancedForTurn = false;
            mf.makeUTurnCounter = 0;
            ytList?.Clear();
            ResetCreatedYouTurn();
            mf.sounds.isBoundAlarming = false;
            isTurnCreationTooClose = false;
            isTurnCreationNotCrossingError = false;
            mf.p_239.pgn[mf.p_239.uturn] = 0;
        }

        /// <summary>
        /// The curve wide turn's placement: its piece starts inside the turn area, so MoveTurnInsideTurnLine only has to
        /// move it out to the turn line - unless a rebuilt smooth piece pokes out, then it is moved back in first.
        /// </summary>
        private List<vec3> PlaceFromInside(List<vec3> piece, double head, bool invertHeading, bool smoothPiece)
        {
            isOutOfBounds = false;
            for (int j = 0; j < piece.Count; j += 2)
            {
                if (TurnPointOut(piece[j])) { isOutOfBounds = true; break; }
            }
            return MoveTurnInsideTurnLine(piece, head, true, invertHeading, smoothPiece);
        }

        public void ResetCreatedYouTurn()
        {
            // the fallback: back to the skip before this turn's extra skip, a new candidate order for the next turn
            rowSkipsWidth = CTurnFallback.RestoredSkip(rowSkipsWidth, FitSkipToRestore);
            fitSkipBase = -1;
            fitChain = null;
            fitIndex = 0;
            fitMessageShown = false;
            fitSkipLogged = false;
            fitBuiltWide = false;
            // the speed check starts again with the next turn's plan
            plannedSpeedMs = double.NaN;
            speedRebuild = false;
            speedRebuildBlocked = false;
            speedWarned = false;
            stripSpeedCapMs = double.NaN;
            stripWarned = false;
            speedRestored = false;
            speedBackup = null;
            fitBackup = null;
            // no preview until the next turn is built and checked
            previewCorners = new List<vec2>();
            previewColour = PreviewColour.Green;
            lastCorners = null;
            lastShortfall = 0;
            lastDoesNotFit = false;
            lastChecked = false;
            previewRestored = false;
            forceOldShapes = false;
            forceNoPush = false;
            pushE = pushN = 0;
            pushTravel = double.NaN;
            holdExtra = 0;
            holdRounds = 0;
            fitWarned = false;
            lastBuiltExtra = 0;
            holdRestored = false;
            youTurnPhase = 0;
            ytList?.Clear();
            mf.makeUTurnCounter = 0;
            mf.p_239.pgn[mf.p_239.uturn] = 0;
            isOutSameCurve = false;
            isGoingStraightThrough = false;
            maxProgressIndexReached = 0;
        }

        public void FailCreate()
        {
            // a speed rebuild that cannot be built: the slower turn is kept (no other candidate, no less hold-back)
            if (RestoreSpeedBackup("the turn could not be built", true)) return;

            // a turn held back for the implement that does not fit: build this one the old way, never lose a turn
            if (PushOn)
            {
                RetryWithoutPush("no room to keep the implement inside");
                return;
            }

            // another shape or one more skipped row first (the fallback); the last one is today's turn
            if (TryNextCandidate("turn could not be built")) return;

            // no next candidate (no room left, or the last resort failed): the last one that was built is kept
            if (RestoreFitBackup("the turn could not be built")) return;

            //fail
            isOutOfBounds = true;
            isTurnCreationTooClose = true;
            mf.mc.isOutOfBounds = true;
            youTurnPhase = 11;
        }

        public void BuildManualYouLateral(bool isTurnLeft)
        {
            //point on AB line closest to pivot axle point from ABLine PurePursuit
            if (mf.trk.idx > -1 && mf.trk.gArr.Count > 0)
            {
                if (mf.trk.gArr[mf.trk.idx].mode == TrackMode.AB)
                {
                    isHeadingSameWay = mf.ABLine.isHeadingSameWay;
                }
                else
                {
                    isHeadingSameWay = mf.curve.isHeadingSameWay;
                }
                if (isHeadingSameWay == isTurnLeft)
                {
                    mf.curve.howManyPathsAway += 1;
                    mf.ABLine.howManyPathsAway += 1;
                }
                else
                {
                    mf.curve.howManyPathsAway -= 1;
                    mf.ABLine.howManyPathsAway -= 1;
                }
                return;
            }
            else return;
        }

        //build the points and path of youturn to be scaled and transformed
        public void BuildManualYouTurn(bool isTurnRight, bool isTurnButtonTriggered)
        {
            // a manual turn is built as before: with the set skip, not the auto turn's extra fallback row, and
            // without the auto turn's preview (DrawPreview draws nothing, the countdown sees no unfit turn)
            rowSkipsWidth = CTurnFallback.RestoredSkip(rowSkipsWidth, FitSkipToRestore);
            fitSkipBase = -1;
            previewCorners = new List<vec2>();
            previewColour = PreviewColour.Green;
            lastDoesNotFit = false;

            double head;
            //point on AB line closest to pivot axle point from ABLine PurePursuit
            if (mf.trk.idx > -1 && mf.trk.gArr.Count > 0)
            {
                if (mf.trk.gArr[mf.trk.idx].mode == TrackMode.AB)
                {
                    rEastYT = mf.ABLine.rEastAB;
                    rNorthYT = mf.ABLine.rNorthAB;
                    isHeadingSameWay = mf.ABLine.isHeadingSameWay;
                    head = mf.ABLine.abHeading;
                }

                else
                {
                    rEastYT = mf.curve.rEastCu;
                    rNorthYT = mf.curve.rNorthCu;
                    isHeadingSameWay = mf.curve.isHeadingSameWay;
                    head = mf.curve.manualUturnHeading;
                }
            }
            else return;

            //grab the vehicle widths and offsets
            double turnOffset = (mf.tool.width - mf.tool.overlap) * rowSkipsWidth + (isTurnRight ? mf.tool.offset * 2.0 : -mf.tool.offset * 2.0);

            CDubins dubYouTurnPath = new CDubins();
            CDubins.turningRadius = youTurnRadius;

            //if its straight across it makes 2 loops instead so goal is a little lower then start
            if (!isHeadingSameWay) head += 3.14;
            else head -= 0.01;

            //move the start forward 2 meters, this point is critical to formation of uturn
            rEastYT += (Math.Sin(head) * 4);
            rNorthYT += (Math.Cos(head) * 4);

            //now we have our start point
            vec3 start = new vec3(rEastYT, rNorthYT, head);
            vec3 goal = new vec3();

            //now we go the other way to turn round
            head -= Math.PI;
            if (head < 0) head += glm.twoPI;

            //set up the goal point for Dubins
            goal.heading = head;
            if (isTurnButtonTriggered)
            {
                if (isTurnRight)
                {
                    goal.easting = rEastYT - (Math.Cos(-head) * turnOffset);
                    goal.northing = rNorthYT - (Math.Sin(-head) * turnOffset);
                }
                else
                {
                    goal.easting = rEastYT + (Math.Cos(-head) * turnOffset);
                    goal.northing = rNorthYT + (Math.Sin(-head) * turnOffset);
                }
            }

            //generate the turn points
            maxProgressIndexReached = 0;   // a new path from where the vehicle is: nothing of it driven yet
            ytList = dubYouTurnPath.GenerateDubins(start, goal);

            isTurnLeft = !isTurnRight;
            YouTurnTrigger();
        }

        /// <summary>
        /// The segment followed, both ends on the path: in order, one apart at least, the last point the furthest. (A point
        /// a kilometre off, or a path rebuilt shorter since the last fix, must not index past the list.)
        /// </summary>
        public static void KeepSegmentOnPath(ref int a, ref int b, int count)
        {
            if (a > b) (a, b) = (b, a);
            if (a < 0) a = 0;
            if (b <= a) b = a + 1;
            if (b > count - 1)
            {
                b = count - 1;
                a = Math.Max(0, b - 1);
            }
        }

        public int onA;

        /// <summary>The point of the turn path the vehicle is at, while the turn is driven (either steering method).</summary>
        public int TurnPathIndex => A;
        private int maxProgressIndexReached = 0;

        //determine distance from youTurn guidance line
        public bool DistanceFromYouTurnLine()
        {
            //grab a copy from main - the steer position
            double minDistA = 1000000, minDistB = 1000000;
            int ptCount = ytList.Count;

            // a path of one point has no segment to follow
            if (ptCount == 1)
            {
                CompleteYouTurn();
                return false;
            }
            // the path was rebuilt shorter during the turn: the progress made on the old one is past its end
            if (maxProgressIndexReached > ptCount - 1) maxProgressIndexReached = ptCount - 1;

            if (ptCount > 0)
            {
                if (mf.isStanleyUsed)
                {
                    vec3 pivot = mf.steerAxlePos;

                    //find the closest 2 points to current fix
                    //Start search from max progress minus small lookback to prevent jumping back to start
                    //when start and end positions overlap
                    int searchStartIndex = Math.Min(Math.Max(0, maxProgressIndexReached - 5), ptCount - 2);
                    A = B = -1;   // found afresh: the indexes of the last fix may belong to a path since rebuilt
                    for (int t = searchStartIndex; t < ptCount; t++)
                    {
                        double dist = ((pivot.easting - ytList[t].easting) * (pivot.easting - ytList[t].easting))
                                        + ((pivot.northing - ytList[t].northing) * (pivot.northing - ytList[t].northing));
                        if (dist < minDistA)
                        {
                            minDistB = minDistA;
                            B = A;
                            minDistA = dist;
                            A = t;
                        }
                        else if (dist < minDistB)
                        {
                            minDistB = dist;
                            B = t;
                        }
                    }

                    if (minDistA > 16)
                    {
                        CompleteYouTurn();
                        return false;
                    }

                    //just need to make sure the points continue ascending or heading switches all over the place
                    if (A > B)
                    {
                        (B, A) = (A, B);
                    }

                    //minDistA = 100;
                    //int closestPt = 0;
                    //for (int i = 0; i < ptCount; i++)
                    //{
                    //    double distancePiv = glm.DistanceSquared(ytList[i], pivot);
                    //    if (distancePiv < minDistA)
                    //    {
                    //        minDistA = distancePiv;
                    //    }
                    //}

                    //feed backward to turn slower to keep pivot on
                    if (A < 0)
                    {
                        A = 0;
                    }
                    B = A + 1;

                    // Track maximum progress through the path
                    if (A > maxProgressIndexReached)
                        maxProgressIndexReached = A;

                    // Only complete if we've progressed through at least 50% of the path
                    // This prevents premature completion when start and end positions are the same
                    bool hasProgressedEnough = maxProgressIndexReached > (ptCount / 2);

                    //return and reset if too far away or end of the line
                    if (B >= ptCount - 1 && hasProgressedEnough)
                    {
                        CompleteYouTurn();
                        return false;
                    }

                    if (IsKTurnNow && mf.isReverse)
                    {
                        CompleteYouTurn();
                        return true;
                    }

                    KeepSegmentOnPath(ref A, ref B, ptCount);

                    //get the distance from currently active AB line, precalc the norm of line
                    double dx = ytList[B].easting - ytList[A].easting;
                    double dz = ytList[B].northing - ytList[A].northing;
                    if (Math.Abs(dx) < Double.Epsilon && Math.Abs(dz) < Double.Epsilon) return false;

                    double abHeading = ytList[A].heading;

                    //how far from current AB Line is steer point 90 degrees from steer position
                    distanceFromCurrentLine = ((dz * pivot.easting) - (dx * pivot.northing) + (ytList[B].easting
                                * ytList[A].northing) - (ytList[B].northing * ytList[A].easting))
                                    / Math.Sqrt((dz * dz) + (dx * dx));

                    //Calc point on ABLine closest to current position and 90 degrees to segment heading
                    double U = (((pivot.easting - ytList[A].easting) * dx)
                                + ((pivot.northing - ytList[A].northing) * dz))
                                / ((dx * dx) + (dz * dz));

                    //critical point used as start for the uturn path - critical
                    rEastYT = ytList[A].easting + (U * dx);
                    rNorthYT = ytList[A].northing + (U * dz);

                    //the first part of stanley is to extract heading error
                    double abFixHeadingDelta = (pivot.heading - abHeading);

                    //Fix the circular error - get it from -Pi/2 to Pi/2
                    if (abFixHeadingDelta > Math.PI) abFixHeadingDelta -= Math.PI;
                    else if (abFixHeadingDelta < Math.PI) abFixHeadingDelta += Math.PI;
                    if (abFixHeadingDelta > glm.PIBy2) abFixHeadingDelta -= Math.PI;
                    else if (abFixHeadingDelta < -glm.PIBy2) abFixHeadingDelta += Math.PI;

                    if (mf.isReverse) abFixHeadingDelta *= -1;
                    //normally set to 1, less then unity gives less heading error.
                    abFixHeadingDelta *= mf.vehicle.stanleyHeadingErrorGain;
                    if (abFixHeadingDelta > 0.74) abFixHeadingDelta = 0.74;
                    if (abFixHeadingDelta < -0.74) abFixHeadingDelta = -0.74;

                    //the non linear distance error part of stanley
                    steerAngleYT = Math.Atan((distanceFromCurrentLine * mf.vehicle.stanleyDistanceErrorGain) / ((mf.avgSpeed * 0.277777) + 1));

                    //clamp it to max 42 degrees
                    if (steerAngleYT > 0.74) steerAngleYT = 0.74;
                    if (steerAngleYT < -0.74) steerAngleYT = -0.74;

                    //add them up and clamp to max in vehicle settings
                    steerAngleYT = glm.toDegrees((steerAngleYT + abFixHeadingDelta * mf.vehicle.uturnCompensation) * -1.0);
                    if (steerAngleYT < -mf.vehicle.maxSteerAngle) steerAngleYT = -mf.vehicle.maxSteerAngle;
                    if (steerAngleYT > mf.vehicle.maxSteerAngle) steerAngleYT = mf.vehicle.maxSteerAngle;
                }
                else
                {
                    vec3 pivot = mf.pivotAxlePos;

                    //find the closest 2 points to current fix
                    //Start search from max progress minus small lookback to prevent jumping back to start
                    //when start and end positions overlap
                    int searchStartIndex = Math.Min(Math.Max(0, maxProgressIndexReached - 5), ptCount - 2);
                    A = B = -1;   // found afresh: the indexes of the last fix may belong to a path since rebuilt
                    for (int t = searchStartIndex; t < ptCount; t++)
                    {
                        double dist = ((pivot.easting - ytList[t].easting) * (pivot.easting - ytList[t].easting))
                                        + ((pivot.northing - ytList[t].northing) * (pivot.northing - ytList[t].northing));
                        if (dist < minDistA)
                        {
                            minDistB = minDistA;
                            B = A;
                            minDistA = dist;
                            A = t;
                        }
                        else if (dist < minDistB)
                        {
                            minDistB = dist;
                            B = t;
                        }
                    }

                    //just need to make sure the points continue ascending or heading switches all over the place
                    if (A > B)
                    {
                        (B, A) = (A, B);
                    }

                    KeepSegmentOnPath(ref A, ref B, ptCount);
                    onA = A;

                    // Track maximum progress through the path
                    if (A > maxProgressIndexReached)
                        maxProgressIndexReached = A;

                    double distancePiv = glm.Distance(ytList[A], pivot);

                    // Only complete if we've progressed through at least 50% of the path
                    // This prevents premature completion when start and end positions are the same
                    bool hasProgressedEnough = maxProgressIndexReached > (ptCount / 2);

                    if (((A > 0 && distancePiv > 2) || (B >= ptCount - 1)) && hasProgressedEnough)
                    {
                        CompleteYouTurn();
                        return false;
                    }

                    //get the distance from currently active AB line
                    double dx = ytList[B].easting - ytList[A].easting;
                    double dz = ytList[B].northing - ytList[A].northing;

                    if (Math.Abs(dx) < double.Epsilon && Math.Abs(dz) < double.Epsilon) return false;

                    //how far from current AB Line is fix
                    distanceFromCurrentLine = ((dz * pivot.easting) - (dx * pivot.northing) + (ytList[B].easting
                                * ytList[A].northing) - (ytList[B].northing * ytList[A].easting))
                                    / Math.Sqrt((dz * dz) + (dx * dx));

                    // ** Pure pursuit ** - calc point on ABLine closest to current position
                    double U = (((pivot.easting - ytList[A].easting) * dx)
                                + ((pivot.northing - ytList[A].northing) * dz))
                                / ((dx * dx) + (dz * dz));

                    rEastYT = ytList[A].easting + (U * dx);
                    rNorthYT = ytList[A].northing + (U * dz);

                    //sharp turns on you turn.
                    //update base on autosteer settings and distance from line
                    // (adaptive pure pursuit: shorter for the turn's radius, not shorter than the dead time allows)
                    double goalPointDistance = mf.AdaptLookAhead(mf.vehicle.UpdateGoalPointDistance(), 1 / Math.Max(2, youTurnRadius), true);

                    //goalPointDistance *= mf.vehicle.uturnCompensation;

                    isHeadingSameWay = true;
                    bool ReverseHeading = !mf.isReverse;

                    int count = ReverseHeading ? 1 : -1;
                    vec3 start = new vec3(rEastYT, rNorthYT, 0);
                    double distSoFar = 0;

                    for (int i = ReverseHeading ? B : A; i < ptCount && i >= 0; i += count)
                    {
                        // used for calculating the length squared of next segment.
                        double tempDist = glm.Distance(start, ytList[i]);

                        //will we go too far?
                        if ((tempDist + distSoFar) > goalPointDistance)
                        {
                            double j = (goalPointDistance - distSoFar) / tempDist; // the remainder to yet travel

                            goalPointYT.easting = (((1 - j) * start.easting) + (j * ytList[i].easting));
                            goalPointYT.northing = (((1 - j) * start.northing) + (j * ytList[i].northing));
                            break;
                        }
                        else distSoFar += tempDist;

                        start = ytList[i];

                        if (i == ptCount - 1)//goalPointDistance is longer than remaining u-turn
                        {
                            CompleteYouTurn();
                            return false;
                        }

                        if (IsKTurnNow && mf.isReverse)
                        {
                            CompleteYouTurn();
                            return true;
                        }
                    }

                    //calc "D" the distance from pivot axle to lookahead point
                    double goalPointDistanceSquared = glm.DistanceSquared(goalPointYT.northing, goalPointYT.easting, pivot.northing, pivot.easting);

                    //calculate the the delta x in local coordinates and steering angle degrees based on wheelbase
                    double localHeading = glm.twoPI - mf.fixHeading;
                    ppRadiusYT = goalPointDistanceSquared / (2 * (((goalPointYT.easting - pivot.easting) * Math.Cos(localHeading)) + ((goalPointYT.northing - pivot.northing) * Math.Sin(localHeading))));

                    steerAngleYT = glm.toDegrees(Math.Atan(2 * (((goalPointYT.easting - pivot.easting) * Math.Cos(localHeading))
                        + ((goalPointYT.northing - pivot.northing) * Math.Sin(localHeading))) * mf.vehicle.VehicleConfig.Wheelbase / goalPointDistanceSquared));

                    steerAngleYT *= mf.vehicle.uturnCompensation;

                    if (steerAngleYT < -mf.vehicle.maxSteerAngle) steerAngleYT = -mf.vehicle.maxSteerAngle;
                    if (steerAngleYT > mf.vehicle.maxSteerAngle) steerAngleYT = mf.vehicle.maxSteerAngle;

                    if (ppRadiusYT < -500) ppRadiusYT = -500;
                    if (ppRadiusYT > 500) ppRadiusYT = 500;

                    radiusPointYT.easting = pivot.easting + (ppRadiusYT * Math.Cos(localHeading));
                    radiusPointYT.northing = pivot.northing + (ppRadiusYT * Math.Sin(localHeading));

                    //distance is negative if on left, positive if on right
                    if (!isHeadingSameWay)
                        distanceFromCurrentLine *= -1.0;
                }

                //used for smooth mode
                mf.vehicle.modeActualXTE = (distanceFromCurrentLine);

                //Convert to centimeters
                mf.guidanceLineDistanceOff = FormGPS.GuidanceDistanceMm(distanceFromCurrentLine);
                mf.guidanceLineSteerAngle = (short)(steerAngleYT * 100);
                return true;
            }
            else
            {
                CompleteYouTurn();
                return false;
            }
        }

        // the implement's two corner tracks along the built turn, under the turn points; also while it is driven
        private void DrawPreview()
        {
            if (!isPreview || IsKTurnNow || youTurnPhase != 10 || previewCorners == null || previewCorners.Count < 4) return;

            float[] oldWidth = new float[1];
            GL.GetFloat(GetPName.LineWidth, oldWidth);
            GL.LineWidth(2);

            switch (previewColour)
            {
                case PreviewColour.Red: GL.Color3(0.95f, 0.30f, 0.25f); break;
                case PreviewColour.Yellow: GL.Color3(0.95f, 0.85f, 0.20f); break;
                default: GL.Color3(0.30f, 0.90f, 0.30f); break;
            }

            // even indices one corner, odd the other
            for (int side = 0; side < 2; side++)
            {
                GL.Begin(PrimitiveType.LineStrip);
                for (int i = side; i < previewCorners.Count; i += 2)
                    GL.Vertex3(previewCorners[i].easting, previewCorners[i].northing, 0);
                GL.End();
            }

            GL.LineWidth(oldWidth[0]);
        }

        //Duh.... What does this do....
        public void DrawYouTurn()
        {
            if (ytList.Count < 3) return;

            DrawPreview();

            GL.PointSize(mf.ABLine.lineWidth + 2);

            if (isYouTurnTriggered)
                GL.Color3(0.95f, 0.5f, 0.95f);
            else if (isOutOfBounds)
                GL.Color3(0.9495f, 0.395f, 0.325f);
            else
                GL.Color3(0.395f, 0.925f, 0.30f);

            GL.Begin(PrimitiveType.Points);
            for (int i = 0; i < ytList.Count; i++)
            {
                GL.Vertex3(ytList[i].easting, ytList[i].northing, 0);
            }
            GL.End();

            //GL.PointSize(12.0f);
            //GL.Begin(PrimitiveType.Points);
            //GL.Color3(0.95f, 0.73f, 1.0f);
            //GL.Vertex3(inClosestTurnPt.closePt.easting, inClosestTurnPt.closePt.northing, 0);
            //GL.Color3(0.395f, 0.925f, 0.30f);
            //GL.Vertex3(outClosestTurnPt.closePt.easting, outClosestTurnPt.closePt.northing, 0);
            //GL.End();
            //GL.PointSize(1.0f);

            //if (nextCurve != null)
            //{
            //    GL.Begin(PrimitiveType.Points);
            //    GL.Color3(0.95f, 0.41f, 0.980f);
            //    for (int i = 0; i < nextCurve.curList.Count; i++)
            //    {
            //        GL.Vertex3(nextCurve.curList[i].easting, nextCurve.curList[i].northing, 0);
            //    }
            //    GL.End();
            //}

            //if (ytList2?.Count > 0)
            //{
            //    GL.PointSize(mf.ABLine.lineWidth + 2);
            //    GL.Color3(0.3f, 0.941f, 0.980f);
            //    GL.Begin(PrimitiveType.Points);
            //    for (int i = 0; i < ytList2.Count; i++)
            //    {
            //        GL.Vertex3(ytList2[i].easting, ytList2[i].northing, 0);
            //    }
            //    GL.End();
            //}
        }

        /// <summary>
        /// Rebuilds the uturn after a nudge operation to reflect the new track position.
        /// </summary>
        public void RebuildAfterNudge()
        {
            // Only rebuild if a uturn is currently active - and not the one being driven (without its path the turn
            // was over, in the middle of it)
            if (!isYouTurnBtnOn || isYouTurnTriggered)
                return;

            // Clear existing uturn path
            ytList?.Clear();

            // Rebuild
            ResetCreatedYouTurn();
        }

        public class CClose
        {
            public vec3 closePt = new vec3();
            public int turnLineNum;
            public int turnLineIndex;
            public double turnLineHeading;
            public int curveIndex;

            public CClose()
            {
                closePt = new vec3();
                turnLineNum = -1;
                turnLineIndex = -1;
                turnLineHeading = -1;
                curveIndex = -1;
            }

            public CClose(CClose _clo)
            {
                closePt = new vec3(_clo.closePt);
                turnLineNum = _clo.turnLineNum;
                turnLineIndex = _clo.turnLineIndex;
                turnLineHeading = _clo.turnLineHeading;
                curveIndex = _clo.curveIndex;
            }
        }
    }
}