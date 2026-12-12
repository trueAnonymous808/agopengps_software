using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    public enum TurnShapePick { Auto, Wide, Omega, KTurn, OneSided }

    /// <summary>One attempt in the U-turn fallback order.</summary>
    // KTurn: forward into the turn line, reverse, then onto the next line (mounted implements only)
    public struct TurnCandidate
    {
        public TurnShapePick Shape;
        public int ExtraSkip;       // rows skipped on top of the configured skip
        public bool LastResort;     // today's turn, used when nothing else fits
    }

    public enum PreviewColour { Green, Yellow, Red }

    /// <summary>Pure decisions for the turn fallback order and the preview colour.</summary>
    public static class CTurnFallback
    {
        public static List<TurnCandidate> Chain(bool defaultIsWide, bool uOnly, bool skipAllowed, Func<int, bool> wideForExtraSkip, bool kTurnAllowed = false, bool oneSidedAllowed = false)
        {
            var list = new List<TurnCandidate>();
            if (uOnly)
            {
                for (int k = 0; k <= 2; k++)
                {
                    if (k > 0 && !skipAllowed) break;
                    if (wideForExtraSkip(k))
                        list.Add(new TurnCandidate { Shape = TurnShapePick.Wide, ExtraSkip = k });
                }
            }
            else
            {
                list.Add(new TurnCandidate { Shape = TurnShapePick.Auto, ExtraSkip = 0 });
                if (defaultIsWide)
                    list.Add(new TurnCandidate { Shape = TurnShapePick.Omega, ExtraSkip = 0 });
                // into the same line without a bulge to the boundary side (no reversing): tried before the K-turn
                if (oneSidedAllowed)
                    list.Add(new TurnCandidate { Shape = TurnShapePick.OneSided, ExtraSkip = 0 });
                // into the same line with a reversing K-turn: it needs the least room and turns towards the field,
                // so it is tried before a row is skipped
                if (kTurnAllowed)
                    list.Add(new TurnCandidate { Shape = TurnShapePick.KTurn, ExtraSkip = 0 });
                if (skipAllowed)
                    list.Add(new TurnCandidate { Shape = TurnShapePick.Auto, ExtraSkip = 1 });
            }
            list.Add(new TurnCandidate { Shape = TurnShapePick.Auto, ExtraSkip = 0, LastResort = true });
            return list;
        }

        public static bool IsWide(TurnShapePick shape, bool geometryWide)
        {
            if (shape == TurnShapePick.Wide) return true;
            if (shape == TurnShapePick.Omega || shape == TurnShapePick.OneSided) return false;
            return geometryWide;
        }

        /// <summary>Skip used for this turn: the configured skip plus the candidate's extra rows (never negative).</summary>
        public static int SkipFor(int baseSkip, int extraSkip) => baseSkip + Math.Max(0, extraSkip);

        /// <summary>Skip after the turn: the saved base when an extra skip was applied (savedBase >= 0), else unchanged.</summary>
        public static int RestoredSkip(int current, int savedBase) => savedBase >= 0 ? savedBase : current;

        /// <summary>
        /// The implement crosses the boundary itself: the shortfall is measured to the turn line, so only what is
        /// beyond the set distance from the boundary (and the check's tolerance) is past it. Red preview, warning.
        /// </summary>
        public static bool CrossesBoundary(double shortfall, double distanceFromBoundary) =>
            shortfall - distanceFromBoundary > CToolSweep.FitTolerance;

        public static PreviewColour Preview(bool doesNotFit, bool changed)
        {
            if (doesNotFit) return PreviewColour.Red;
            return changed ? PreviewColour.Yellow : PreviewColour.Green;
        }
    }

    public enum CountdownState { None, Far, Near, Alert }

    public static class CTurnCountdown
    {
        public const double NearM = 20;

        /// <summary>The distance is shown only for a ready turn with a state; otherwise "----" (red when it failed).</summary>
        public static bool ShowsDistance(bool ready, CountdownState state) => ready && state != CountdownState.None;

        /// <summary>
        /// The countdown's state. notPossible: the ready turn does not fit (out of bounds, crosses the boundary).
        /// failed: no turn could be built (phase 11 / too close) - red although no turn is ready.
        /// </summary>
        public static CountdownState State(bool ready, double distM, bool tooFast, bool notPossible, bool failed = false)
        {
            if (!ready) return failed ? CountdownState.Alert : CountdownState.None;
            if (double.IsNaN(distM) || distM < 0) return CountdownState.None;
            if (tooFast || notPossible || failed) return CountdownState.Alert;
            return distM <= NearM ? CountdownState.Near : CountdownState.Far;
        }
    }

    public static class CTurnSpeed
    {
        public const double MarginMs = 0.5;

        public static bool TooFast(double speedMs, double plannedMs) => speedMs > plannedMs + MarginMs;

        public static bool ShouldRebuild(bool tooFast, bool smooth, bool triggered, double distM, double newPlannedMs, double plannedMs) =>
            tooFast && smooth && !triggered && distM > CTurnCountdown.NearM && newPlannedMs > plannedMs + 0.01;

        /// <summary>
        /// What to do about the speed for a built turn that waits for its trigger: rebuild it for the real speed while
        /// that can be done (never again once a rebuild was refused for this turn), else warn once when too fast.
        /// </summary>
        public static TurnSpeedAction Action(bool tooFast, bool shouldRebuild, bool rebuildBlocked, bool warned)
        {
            if (!tooFast) return TurnSpeedAction.None;
            if (shouldRebuild && !rebuildBlocked) return TurnSpeedAction.Rebuild;
            return warned ? TurnSpeedAction.None : TurnSpeedAction.SlowDown;
        }
    }

    public enum TurnSpeedAction { None, Rebuild, SlowDown }
}
