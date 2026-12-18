using AgLibrary.Logging;
using System;

namespace AgOpenGPS
{
    // Works the position step of an RTK fix-quality change off smoothly (CFixStepSmoother) and keeps the
    // "good data" flag that heading fusion, reverse decisions and the tuners read.
    public partial class FormGPS
    {
        private readonly CFixStepSmoother fixSmoother = new CFixStepSmoother();

        // used only while the smoother is off: the fix-quality changes tracked here so the 3 s settle rule still holds
        private bool fixTrackHasPrev;
        private int fixTrackPrevQuality;
        private double fixTrackLastChangeT = double.NaN;

        /// <summary>True when the fix is an RTK fix, settled, and not being smoothed (valid for the rest of this fix).</summary>
        public bool FixDataGood { get; private set; }

        private bool rtkSeenThisSession;
        private readonly CReverseDebounce reverseDebounce = new CReverseDebounce();

        /// <summary>Heading protection applies only once an RTK fix was seen: users who never get RTK keep the old behaviour.</summary>
        private bool HeadingHeld => rtkSeenThisSession && !FixDataGood;

        public double FixSmoothOffsetM => SmootherRunsNow ? fixSmoother.OffsetM : 0;

        /// <summary>The smoothing offset's east and north parts (m; the output is raw minus it), for the recorder.</summary>
        public double FixSmoothOffsetEastM => SmootherRunsNow ? fixSmoother.OffsetE : 0;
        public double FixSmoothOffsetNorthM => SmootherRunsNow ? fixSmoother.OffsetN : 0;

        private bool SmootherRunsNow => !timerSim.Enabled && CFixDataGate.SmootherRuns(FixSmoothOn, rtkSeenThisSession);

        // the heading hold's time limit (CHeadingHold): after a minute held the IMU offset fusion comes back at a quarter
        private readonly CHeadingHold headingHold = new CHeadingHold();
        private double headingHoldScale = 1;   // this fix's share of the IMU offset fusion weight

        public bool FixSmoothOn => Properties.Settings.Default.setFixSmooth_On;

        /// <summary>Forget the smoother's state (new field, GPS re-initialised, simulator): its offset belongs to one coordinate frame.</summary>
        public void ResetFixSmoothing()
        {
            fixSmoother.Reset();
            fixTrackHasPrev = false;
            fixTrackLastChangeT = double.NaN;
            FixDataGood = false;
            rtkSeenThisSession = false;
            reverseDebounce.Reset();
            headingHold.Reset();
        }

        /// <summary>A field opened or closed: the smoother starts again, but "RTK was seen" is a fact of the session, not of the field.</summary>
        public void ResetFixSmoothingForField()
        {
            bool seen = rtkSeenThisSession;
            ResetFixSmoothing();
            rtkSeenThisSession = seen;
        }

        private void ApplyFixSmoothing()
        {
            bool sim = timerSim.Enabled;
            bool rtkFix = pn.fixQuality == 4 && pn.age <= CGpsGuard.OldCorrectionS;
            double t = secondsSinceStart;

            if (sim)
            {
                ResetFixSmoothing();
                FixDataGood = CFixDataGate.Good(rtkFix, t, double.NaN, 0, true);
                headingHoldScale = 1;
                return;
            }

            if (rtkFix) rtkSeenThisSession = true;

            // the fix-quality changes, tracked always: the 3 s settle rule holds also across the smoother starting
            if (fixTrackHasPrev && pn.fixQuality != fixTrackPrevQuality) fixTrackLastChangeT = t;
            fixTrackHasPrev = true;
            fixTrackPrevQuality = pn.fixQuality;

            double lastChangeT = fixTrackLastChangeT;
            double offset;
            // the smoother only once RTK was seen this session; before that (and for receivers that never get RTK)
            // the raw position goes through as before, only the quality changes are tracked
            if (CFixDataGate.SmootherRuns(FixSmoothOn, rtkSeenThisSession))
            {
                // same speed source as the RTK bridge (VTG when valid), signed by the reverse state
                double kmh = pn.vtgSpeed != float.MaxValue && pn.vtgSpeed < 100 ? pn.vtgSpeed : avgSpeed;
                double speed = kmh / 3.6 * (isReverse ? -1 : 1);
                double e = pn.fix.easting, n = pn.fix.northing;
                if (IsFinite(speed) && IsFinite(gpsHeading) && IsFinite(e) && IsFinite(n))
                {
                    // (the bridge carrying the position counts as a quality of its own: its end is a step the smoother works off;
                    // after a bridge that ran out the offset goes slowly, at the bridge's own blend time, to the raw position)
                    double slowTau = rtkBridge.Now != CRtkBridge.Phase.Expired ? 0
                        : pn.fixQuality == 5 ? CRtkBridge.FloatBlendS : CRtkBridge.OtherBlendS;
                    fixSmoother.Step(t, CFixStepSmoother.QualityKey(pn.fixQuality, rtkBridge.Active), rtkFix, e, n, speed, gpsHeading, out double oe, out double on, slowTau);
                    pn.fix.easting = oe;
                    pn.fix.northing = on;
                    if (fixSmoother.TookJumpAtOnce) Log.EventWriter("Fix smoothing: step over 1 m taken at once");
                }
                offset = fixSmoother.OffsetM;
            }
            else
            {
                // smoother off (or no RTK yet): no offset, but the quality changes are still tracked
                if (fixSmoother.OffsetM != 0 || !double.IsNaN(fixSmoother.LastQualityChangeT)) fixSmoother.Reset();
                offset = 0;
            }

            FixDataGood = CFixDataGate.Good(rtkFix, t, lastChangeT, offset, false);
            headingHoldScale = headingHold.FusionScale(t, HeadingHeld);
        }

        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
