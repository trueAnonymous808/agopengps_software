namespace AgOpenGPS
{
    /// <summary>
    /// While the heading is protected (no good data) the reverse decision is debounced instead of frozen:
    /// a decision contrary to the current state is accepted only after Count consecutive fixes.
    /// Not held: the decision is followed at once.
    /// </summary>
    public sealed class CReverseDebounce
    {
        public const int Count = 10;
        private int contrary;

        public void Reset() { contrary = 0; }

        /// <summary>A contrary decision is being counted: the state in use may already be wrong for the course.</summary>
        public bool Pending => contrary > 0;

        /// <returns>the reverse state to use for this fix</returns>
        public bool Update(bool held, bool decided, bool current)
        {
            if (!held || decided == current)
            {
                contrary = 0;
                return held ? current : decided;
            }
            if (++contrary >= Count)
            {
                contrary = 0;
                return decided;
            }
            return current;
        }
    }
}
