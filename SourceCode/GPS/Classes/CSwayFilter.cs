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
        public const double SlideStepM = 0.02;   // one fix teaches no more than this: a stone's jolt is no slide
        public const double MaxSlideMs = 0.25;
        public const double MaxHeadingRad = 0.15; // learnt only while going along the line
        public const double JumpM = 0.25;        // further from the measured one than this: another line, start again

        private double x = double.NaN, lastT;

        /// <summary>The slide sideways (m/s, + to the right of the line).</summary>
        public double SlideMs { get; private set; }

        /// <summary>The course against the line: the heading with the slide in it.</summary>
        public double Course(double headingRad, double speedMs) => speedMs > 0.3 ? headingRad + Math.Atan(SlideMs / speedMs) : headingRad;

        public void Reset()
        {
            x = double.NaN;
            SlideMs = 0;
        }

        /// <param name="offM">The measured distance from the line (m, + to the right of it).</param>
        /// <param name="headingRad">The heading against the line's (+ to the right).</param>
        /// <param name="learnSlide">On a straight stretch: in a bend the tractor runs beside the line for other reasons.</param>
        public double Apply(double t, double offM, double headingRad, double speedMs, bool learnSlide)
        {
            double dt = t - lastT;
            lastT = t;
            if (double.IsNaN(offM) || double.IsNaN(headingRad) || double.IsNaN(speedMs)) { Reset(); return offM; }
            if (double.IsNaN(x) || dt <= 0 || dt > 0.5) { Reset(); return x = offM; }
            x += (speedMs * Math.Sin(headingRad) + SlideMs) * dt;
            double miss = offM - x;
            if (Math.Abs(miss) > JumpM) { Reset(); return x = offM; }
            x += miss * dt / (TauS + dt);
            if (learnSlide && Math.Abs(headingRad) < MaxHeadingRad)
                SlideMs = Math.Max(-MaxSlideMs, Math.Min(MaxSlideMs,
                    SlideMs + Math.Max(-SlideStepM, Math.Min(SlideStepM, miss)) * dt / (TauS * SlideTauS)));
            return x;
        }
    }
}
