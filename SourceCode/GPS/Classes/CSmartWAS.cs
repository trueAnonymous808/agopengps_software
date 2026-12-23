//Please, if you use this, share the improvements

using AgLibrary.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS
{
    /// <summary>
    /// Smart WAS Calibration - Collects and analyzes steering angle data during guidance
    /// to determine the optimal WAS zero point using statistical analysis
    /// </summary>
    public class CSmartWAS
    {
        private readonly FormGPS mf;

        // Data collection settings
        private const int MAX_SAMPLES = 2000;
        private const int MIN_SAMPLES = 200;
        private double[] sortBuffer = new double[0];
        private int samplesSinceAnalysis;
        private const double MIN_SPEED_KMH = 2.0;
        private const double MAX_ANGLE_DEG = 15.0;
        private const double MAX_DIST_OFF_MM = 500.0;

        // Collected data
        private readonly List<double> steerAngleHistory = new List<double>();
        private readonly object dataLock = new object();

        // Analysis results
        private double meanAngle;
        private double medianAngle;
        private double stdDeviation;
        private double recommendedOffset;
        private double confidenceLevel;
        private bool hasValidCalibration;

        #region Properties

        public bool IsCollecting { get; private set; }
        public int SampleCount => steerAngleHistory.Count;
        public double RecommendedOffset => recommendedOffset;
        public double Confidence => confidenceLevel;
        public bool HasValidCalibration => hasValidCalibration;
        public double Mean => meanAngle;
        public double Median => medianAngle;
        public double StdDev => stdDeviation;

        #endregion

        public CSmartWAS(FormGPS callingForm)
        {
            mf = callingForm;
            Reset();
        }

        /// <summary>
        /// Start collecting steering angle samples during autosteer operation
        /// </summary>
        public void Start()
        {
            lock (dataLock)
            {
                IsCollecting = true;
                Log.EventWriter("Smart WAS: Data collection started");
            }
        }

        /// <summary>
        /// Stop collecting samples and analyze the data
        /// </summary>
        public void Stop()
        {
            lock (dataLock)
            {
                IsCollecting = false;
                Log.EventWriter($"Smart WAS: Collection stopped, {SampleCount} samples collected");
            }
        }

        /// <summary>
        /// Clear all collected data and reset analysis
        /// </summary>
        public void Reset()
        {
            lock (dataLock)
            {
                steerAngleHistory.Clear();
                meanAngle = 0;
                medianAngle = 0;
                stdDeviation = 0;
                recommendedOffset = 0;
                confidenceLevel = 0;
                hasValidCalibration = false;
            }
        }

        /// <summary>
        /// Adjust collected data after applying WAS offset to prevent double-correction
        /// </summary>
        public void ApplyOffsetCorrection(double offsetDegrees)
        {
            lock (dataLock)
            {
                if (steerAngleHistory.Count == 0) return;

                for (int i = 0; i < steerAngleHistory.Count; i++)
                {
                    steerAngleHistory[i] += offsetDegrees;
                }

                AnalyzeData();
                Log.EventWriter($"Smart WAS: Applied {offsetDegrees:F2}° correction to {steerAngleHistory.Count} samples");
            }
        }

        /// <summary>
        /// Add a steering angle sample during autosteer operation
        /// Called from main GPS loop
        /// </summary>
        public void AddSample(double steerAngleDegrees)
        {
            // Check collection conditions
            if (!IsCollecting) return;
            if (!mf.isBtnAutoSteerOn) return;
            if (mf.avgSpeed < MIN_SPEED_KMH) return;
            if (Math.Abs(mf.guidanceLineDistanceOff) > MAX_DIST_OFF_MM) return;
            if (Math.Abs(steerAngleDegrees) > MAX_ANGLE_DEG) return;

            // changed: no flip for Invert WAS. The module inverts the reading before it leaves it and adds the offset
            // the same way in both mountings (a step of n counts moves the reading by +n/cpd), so the flip made the
            // zero step go the wrong way with Invert WAS on: the error doubled with every apply.
            Record(steerAngleDegrees);
        }

        /// <summary>A sample that passed the collection conditions (the steer angle the module reports straight ahead).</summary>
        public void Record(double steerAngleDegrees)
        {
            lock (dataLock)
            {
                steerAngleHistory.Add(steerAngleDegrees);

                // Keep buffer size limited
                if (steerAngleHistory.Count > MAX_SAMPLES)
                {
                    steerAngleHistory.RemoveAt(0);
                }

                // Run analysis periodically (every tenth sample: once a second is plenty for a median of 2000, and
                // sorting them on every fix only kept the garbage collector busy)
                if (steerAngleHistory.Count >= MIN_SAMPLES && ++samplesSinceAnalysis >= 10)
                {
                    samplesSinceAnalysis = 0;
                    AnalyzeData();
                }
            }
        }

        /// <summary>
        /// Get recommended WAS offset in counts based on current CPD setting
        /// </summary>
        public int GetOffsetCounts(int countsPerDegree)
        {
            if (!hasValidCalibration) return 0;
            return (int)Math.Round(recommendedOffset * countsPerDegree);
        }

        /// <summary>
        /// Perform statistical analysis on collected data
        /// </summary>
        private void AnalyzeData()
        {
            if (steerAngleHistory.Count < MIN_SAMPLES)
            {
                hasValidCalibration = false;
                return;
            }

            try
            {
                // Calculate statistics
                CalculateStatistics();

                // Recommended offset is negative of median
                // (if median is -2.3°, we need +2.3° correction)
                recommendedOffset = -medianAngle;

                // Calculate confidence score
                confidenceLevel = CalculateConfidence();

                // Valid if confidence is reasonable and offset is within safe range
                hasValidCalibration = confidenceLevel > 40 &&
                                    Math.Abs(recommendedOffset) < 10.0;
            }
            catch (Exception ex)
            {
                Log.EventWriter($"Smart WAS Analysis Error: {ex.Message}");
                hasValidCalibration = false;
            }
        }

        /// <summary>
        /// Whether the older and the newer half of the samples both ask for a step to this side, at least half as big:
        /// else it is the last minutes' noise, and the next ones would take it back.
        /// </summary>
        public bool HalvesAgree()
        {
            lock (dataLock)
            {
                int half = steerAngleHistory.Count / 2;
                if (half < 2) return false;
                double least = Math.Abs(recommendedOffset) / 2;
                return Agrees(steerAngleHistory.Take(half)) && Agrees(steerAngleHistory.Skip(half));

                bool Agrees(IEnumerable<double> part)
                {
                    double[] sorted = part.OrderBy(a => a).ToArray();
                    return -sorted[sorted.Length / 2] * Math.Sign(recommendedOffset) >= least;
                }
            }
        }

        /// <summary>
        /// Calculate mean, median, and standard deviation
        /// </summary>
        private void CalculateStatistics()
        {
            int count = steerAngleHistory.Count;

            // Mean
            meanAngle = steerAngleHistory.Average();

            // Median (sorted in a buffer that is kept, not in a new list every time)
            if (sortBuffer.Length < count) sortBuffer = new double[MAX_SAMPLES + 1];
            steerAngleHistory.CopyTo(sortBuffer, 0);
            Array.Sort(sortBuffer, 0, count);
            if (count % 2 == 0)
            {
                medianAngle = (sortBuffer[count / 2 - 1] + sortBuffer[count / 2]) * 0.5;
            }
            else
            {
                medianAngle = sortBuffer[count / 2];
            }

            // Standard Deviation (sample)
            if (count > 1)
            {
                double sumSquares = steerAngleHistory.Sum(x => (x - meanAngle) * (x - meanAngle));
                stdDeviation = Math.Sqrt(sumSquares / (count - 1));
            }
            else
            {
                stdDeviation = 0;
            }
        }

        /// <summary>
        /// Calculate confidence level based on data quality
        /// </summary>
        private double CalculateConfidence()
        {
            if (steerAngleHistory.Count < MIN_SAMPLES) return 0;

            // Count samples within standard deviations
            int within1Std = 0;
            int within2Std = 0;

            foreach (double angle in steerAngleHistory)
            {
                double deviation = Math.Abs(angle - medianAngle);
                if (deviation <= stdDeviation) within1Std++;
                if (deviation <= 2 * stdDeviation) within2Std++;
            }

            double pct1Std = (double)within1Std / steerAngleHistory.Count;
            double pct2Std = (double)within2Std / steerAngleHistory.Count;

            // Normal distribution expectations
            double expected1Std = 0.68;
            double expected2Std = 0.95;

            // Score based on normal distribution fit
            double score1 = 1 - Math.Abs(pct1Std - expected1Std) / expected1Std;
            double score2 = 1 - Math.Abs(pct2Std - expected2Std) / expected2Std;

            // Penalize large recommended offsets
            double magnitudeScore = Math.Max(0, 1 - Math.Abs(recommendedOffset) / 10.0);

            // Sample size factor
            double sizeFactor = Math.Min(1.0, (double)steerAngleHistory.Count / (MIN_SAMPLES * 3));

            // Combine scores
            double confidence = ((score1 * 0.3 + score2 * 0.3 + magnitudeScore * 0.2 + sizeFactor * 0.2) * 100);
            return Math.Max(0, Math.Min(100, confidence));
        }

        /// <summary>
        /// Get statistics string for UI display
        /// </summary>
        public string GetStatsString()
        {
            if (SampleCount == 0) return "No data";

            return $"Samples: {SampleCount}\n" +
                   $"Mean: {meanAngle:F2}°\n" +
                   $"Median: {medianAngle:F2}°\n" +
                   $"StdDev: {stdDeviation:F2}°\n" +
                   $"Offset: {recommendedOffset:F2}°\n" +
                   $"Confidence: {confidenceLevel:F0}%";
        }
    }

    /// <summary>
    /// Whether the tractor has just driven straight: its heading changed less than MaxTurnDeg over the last LengthM.
    /// Smart WAS takes the median wanted angle for the sensor's zero error - on a curve (an AB curve, a pivot circle)
    /// that median is the curve's own angle, not an error.
    /// </summary>
    public sealed class CStraightPath
    {
        public const double LengthM = 20;
        public const double MaxTurnDeg = 0.6;      // a 3 m wheelbase over 20 m: under 0.1° of steering for the curve
        private const double StepM = 0.5;

        private readonly List<double[]> points = new List<double[]>();   // run (m), heading (rad, unwrapped)
        private double lastE = double.NaN, lastN, run, lastHeading;

        public bool Straight { get; private set; }

        public void Reset()
        {
            points.Clear();
            lastE = double.NaN;
            run = 0;
            Straight = false;
        }

        /// <summary>One fix; heading in radians. usable false (reversing, in a U-turn, autosteer off...) starts again.</summary>
        public void Add(double east, double north, double headingRad, bool usable)
        {
            if (!usable || double.IsNaN(east) || double.IsNaN(headingRad)) { Reset(); return; }
            if (double.IsNaN(lastE))
            {
                lastE = east;
                lastN = north;
                lastHeading = headingRad;
                points.Add(new[] { run, headingRad });
                return;
            }
            double step = Math.Sqrt((east - lastE) * (east - lastE) + (north - lastN) * (north - lastN));
            if (step < StepM) return;
            run += step;
            lastE = east;
            lastN = north;
            // unwrapped: across north the heading goes on, it does not jump by a full turn
            lastHeading += Math.IEEERemainder(headingRad - lastHeading, 2 * Math.PI);
            points.Add(new[] { run, lastHeading });
            while (points.Count > 2 && run - points[1][0] >= LengthM) points.RemoveAt(0);

            Straight = false;
            if (run - points[0][0] < LengthM) return;
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (double[] p in points)
            {
                lo = Math.Min(lo, p[1]);
                hi = Math.Max(hi, p[1]);
            }
            Straight = (hi - lo) * 180 / Math.PI < MaxTurnDeg;
        }
    }
}
