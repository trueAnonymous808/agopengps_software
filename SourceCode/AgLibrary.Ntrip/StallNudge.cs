using System;

namespace AgLibrary.Ntrip
{
    /// <summary>
    /// Some mobile connections hand over what the caster sent only when something goes out: corrections that came every
    /// second then come once per position report. When a stream that was quick goes quiet, the position is sent again
    /// at once instead of after the whole interval. A slow stream (a base sending every few seconds) is left alone.
    /// Pure logic; times in seconds on any steady clock.
    /// </summary>
    public sealed class StallNudge
    {
        public const double QuietS = 2.5;      // quiet so long: stalled
        public const double QuickS = 1.6;      // a gap up to this is a quick stream's
        public const int QuickGaps = 5;        // so many of them in a row show that the stream is quick
        public const int MaxInARow = 5;        // unanswered: the link is down, the usual interval goes on

        private double _lastFrame = double.NaN, _lastNudge = double.NaN;
        private int _quickGaps, _unanswered;
        private bool _quick;

        /// <summary>Corrections arrived.</summary>
        public void Data(double now)
        {
            if (!double.IsNaN(_lastFrame))
            {
                double gap = now - _lastFrame;
                if (gap > QuickS) _quickGaps = 0;
                else if (gap > 0.5 && ++_quickGaps >= QuickGaps) _quick = true;   // (parts of one second's data do not count)
            }
            _lastFrame = now;
            _unanswered = 0;
        }

        /// <summary>Seconds until a nudge is due; infinite when none is.</summary>
        public double Until(double now)
        {
            if (!_quick || _unanswered >= MaxInARow) return double.PositiveInfinity;
            double from = double.IsNaN(_lastNudge) ? _lastFrame : Math.Max(_lastFrame, _lastNudge);
            return Math.Max(0, from + QuietS - now);
        }

        /// <summary>The position was sent because of <see cref="Until"/>.</summary>
        public void Nudged(double now)
        {
            _lastNudge = now;
            _unanswered++;
        }
    }
}
