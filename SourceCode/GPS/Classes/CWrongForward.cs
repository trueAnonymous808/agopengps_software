namespace AgOpenGPS
{
    /// <summary>
    /// The front taken the wrong way round (single antenna): the first move after the start was backwards and not seen as
    /// such. From then on every drive forwards looks like reversing. Nobody reverses a tractor that fast for that long
    /// (of 301 measured reversings none held 8 km/h for 5 s), so a "reverse" held above the limit proves it. Pure logic.
    /// </summary>
    public sealed class CWrongForward
    {
        public const double LimitKmh = 12;
        public const double HeldS = 4;
        public const double FieldKmh = 9;      // at work: slower, but far longer than anyone reverses so
        public const double FieldHeldS = 15;

        private double fastS, fieldS, lastT = double.NaN;

        public void Reset()
        {
            fastS = fieldS = 0;
            lastT = double.NaN;
        }

        /// <summary>One fix. True once: the front is the other way.</summary>
        public bool Step(double t, bool reverse, double speedKmh)
        {
            // a gap in the fixes says nothing about what happened in it
            double dt = t - lastT;
            lastT = t;
            bool goesOn = dt >= 0 && dt <= 1;   // (false on the first fix too)
            fastS = reverse && speedKmh >= LimitKmh && goesOn ? fastS + dt : 0;
            fieldS = reverse && speedKmh >= FieldKmh && goesOn ? fieldS + dt : 0;
            if (fastS < HeldS && fieldS < FieldHeldS) return false;
            Reset();
            return true;
        }
    }
}
