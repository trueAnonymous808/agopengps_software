using System;

namespace AgOpenGPS
{
    /// <summary>
    /// Where the tractor really goes against the line, for the model based steering. Its speed and heading carry the
    /// distance on, the measured one draws it in. So two things of the field are told apart from driving:
    /// - rough ground: the tractor rocks on its tyres once or twice a second, and what the roll compensation leaves of the
    ///   antenna's swing is no movement of the tractor; steered after, it only shakes the wheels;
    /// - sliding: on a slope or with an implement pulling to a side it goes another way than it points. The models thought
    ///   it went where it points, and ran 30 cm beside the line at a slide of 0.15 m/s (simulated, with a dual antenna).
    ///   The steady part of what the heading does not explain is learnt as the slide, and they steer by the real course.
    /// </summary>
    public sealed class CSwayFilter
    {
        // (simulated on bumpy ground, clods and slopes, four tractors, 5 to 12 km/h: a longer time moves the motor less but
        // holds the line worse; a quicker slide takes the stones for one)
        public const double TauS = 0.15;         // how fast the measured distance draws it in
        public const double SlideTauS = 8;       // how slowly the slide is learnt
        // one fix teaches no more than this, or than the ground rocks it anyway: a stone's jolt is no slide, and where every
        // fix is rocked further than this the slide would hardly be learnt
        public const double SlideStepM = 0.02;
        public const double RockTauS = 5;
        public const double MaxSlideMs = 0.25;
        // learnt only while going about along the line (slowly on a steep slope it must point 9 degrees and more uphill)
        public const double MaxHeadingRad = 0.35;
        public const double JumpM = 0.25;        // further from the measured one than this: another line or a hard jolt, taken as measured
        public const double ForgetS = 5;         // a longer break than this: the slide may be another one

        private double x = double.NaN, lastT, rock;

        /// <summary>The slide sideways (m/s, + to the right of the line).</summary>
        public double SlideMs { get; private set; }

        /// <summary>The course against the line: the heading with the slide in it.</summary>
        public double Course(double headingRad, double speedMs) => speedMs > 0.3 ? headingRad + Math.Atan(SlideMs / speedMs) : headingRad;

        public void Reset()
        {
            x = double.NaN;
            SlideMs = rock = 0;
        }

        /// <param name="offM">The measured distance from the line (m, + to the right of it).</param>
        /// <param name="headingRad">The heading against the line's (+ to the right).</param>
        /// <param name="learnSlide">On a straight stretch: in a bend the tractor runs beside the line for other reasons.</param>
        public double Apply(double t, double offM, double headingRad, double speedMs, bool learnSlide)
        {
            double dt = t - lastT;
            lastT = t;
            if (double.IsNaN(offM) || double.IsNaN(headingRad) || double.IsNaN(speedMs)) { x = double.NaN; return offM; }
            // (what puts the place right again is no reason to forget the slide: a line beside this one lies on the same slope,
            // and on rough ground a single jolt would throw away a minute's learning)
            if (!(dt >= 0 && dt < ForgetS)) SlideMs = 0;
            if (double.IsNaN(x) || dt <= 0 || dt > 0.5) return x = offM;
            x += (speedMs * Math.Sin(headingRad) + SlideMs) * dt;
            double miss = offM - x;
            if (Math.Abs(miss) > JumpM) return x = offM;
            x += miss * dt / (TauS + dt);
            rock += (Math.Abs(miss) - rock) * dt / RockTauS;
            double step = Math.Max(SlideStepM, rock);
            if (learnSlide && Math.Abs(headingRad) < MaxHeadingRad)
                SlideMs = Math.Max(-MaxSlideMs, Math.Min(MaxSlideMs,
                    SlideMs + Math.Max(-step, Math.Min(step, miss)) * dt / (TauS * SlideTauS)));
            return x;
        }
    }
}
