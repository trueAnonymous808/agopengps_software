namespace AgOpenGPS
{
    /// <summary>
    /// When the steer module needs its steering values again: with its first answer, and when it answers after it had been
    /// silent. It stores a Kp changed while it steers only once steering is off: switched off or restarted before that, it
    /// comes back with the old one, while the program shows and tunes the new one.
    /// </summary>
    public sealed class CModuleReturn
    {
        public const int SilentTicks = 30;   // the program's own "module lost" (about 3 s)

        private bool due = true;

        /// <summary>
        /// Every answer of the module: ticksSilent since the one before; maySend: not in the simulator, a profile that is
        /// the tractor's. Whether to send the values now; one that may not be sent yet stays due.
        /// </summary>
        public bool Answered(int ticksSilent, bool maySend)
        {
            if (ticksSilent > SilentTicks) due = true;
            if (!due || !maySend) return false;
            due = false;
            return true;
        }
    }
}
