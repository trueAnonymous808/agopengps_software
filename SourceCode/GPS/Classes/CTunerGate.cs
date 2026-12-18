namespace AgOpenGPS
{
    /// <summary>
    /// When the automatic tuner may change a value: only at a pass change (just after a U-turn), never on the line.
    /// With autosteer off nothing is steered, so a change is harmless there.
    /// </summary>
    public static class CTunerGate
    {
        /// <summary>How long after the end of a U-turn a change may still be made, s.</summary>
        public const double AfterTurnS = 3;

        public static bool MayApply(bool autosteerOn, bool inUTurn, double secondsSinceUTurnEnded)
        {
            if (inUTurn) return false;
            if (!autosteerOn) return true;
            return secondsSinceUTurnEnded >= 0 && secondsSinceUTurnEnded <= AfterTurnS;
        }

        /// <summary>
        /// When an undo may be made: an undo of a sensor zero (Smart WAS, roll zero) moves the line under the tractor
        /// as much as the change did, so it waits for the pass change as a change does; any other undo goes at once.
        /// </summary>
        public static bool UndoMayApply(bool sensorZero, bool autosteerOn, bool inUTurn, double secondsSinceUTurnEnded)
        {
            return !sensorZero || MayApply(autosteerOn, inUTurn, secondsSinceUTurnEnded);
        }
    }
}
