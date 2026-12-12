namespace AgOpenGPS
{
    /// <summary>
    /// The side of the field the work moves to. In back-and-forth work it stays the same from turn to turn, while the
    /// turn direction alternates with the way the line is driven. Keeping the side and working the direction out
    /// from the way the tractor drives now means a turn finished by hand (U-turn switched off mid-turn, or driven
    /// without it) does not leave the next automatic turn pointing back onto the worked pass.
    /// </summary>
    public static class CTurnSide
    {
        /// <summary>The side (as one bit) for a turn direction and the way the line is being driven.</summary>
        public static bool Side(bool isTurnLeft, bool headingSameWay) => isTurnLeft ^ headingSameWay;

        /// <summary>The turn direction that goes to side when driving the line headingSameWay.</summary>
        public static bool TurnLeft(bool side, bool headingSameWay) => side ^ headingSameWay;
    }
}
