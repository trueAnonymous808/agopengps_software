using AgLibrary.Logging;
using System;

namespace AgOpenGPS
{
    // LQR steering, the fourth method: a linear state feedback (distance and heading off the line, the angles still on
    // their way through the dead time) with gains from the Riccati equation, the path's curvature fed forward. Calmer
    // than MPC, cheaper to work out; it shares MPC's steering style and the learnt offset.
    public partial class FormGPS
    {
        /// <summary>LQR steering chosen (kept with the implement, as the others).</summary>
        public bool isLqrUsed;

        public bool LqrActive => isLqrUsed && !isStanleyUsed && !isMpcUsed;

        /// <summary>Hybrid steering chosen: LQR holds the line, MPC takes the curves and coming onto the line.</summary>
        public bool isHybridUsed;

        public bool HybridActive => isHybridUsed && !isStanleyUsed && !isMpcUsed && !isLqrUsed;

        /// <summary>A model based method steers (MPC, LQR or the hybrid of the two): it knows the dead time itself, no lead on top.</summary>
        public bool ModelSteers => MpcActive || LqrActive || HybridActive;

        // where the tractor really goes against the line's first stretch, worked out once per fix: LQR, MPC and the hybrid
        // all steer by it (CSwayFilter: rough ground's swing is not steered after, a steady slide is)
        private struct AgainstLine
        {
            public bool Known;
            public double OffM, CourseOffRad;      // off the line (+ right) and the course against it (+ to the right)
            public double East, North, CourseRad;  // the same as a place and a course
        }

        private readonly CSwayFilter sway = new CSwayFilter();
        private AgainstLine againstLine;
        private double againstLineS = double.NaN;
        public const double SlideLearnCurvature = 0.02;   // learnt on straights and wide bends only

        /// <summary>The slide sideways the model based steering has learnt (m/s, + to the right of the line).</summary>
        public double SlideMs => sway.SlideMs;

        private AgainstLine AgainstTheLine()
        {
            if (againstLineS == secondsSinceStart) return againstLine;
            againstLineS = secondsSinceStart;
            againstLine = new AgainstLine { East = pivotAxlePos.easting, North = pivotAxlePos.northing, CourseRad = fixHeading };
            double pe = pathAhead[1].easting - pathAhead[0].easting, pn = pathAhead[1].northing - pathAhead[0].northing;
            double len = Math.Sqrt(pe * pe + pn * pn);
            if (!(len >= 0.01)) return againstLine;
            pe /= len;
            pn /= len;
            double v = avgSpeed / 3.6;
            double seen = (pivotAxlePos.easting - pathAhead[0].easting) * pn - (pivotAxlePos.northing - pathAhead[0].northing) * pe;
            double way = CPathAhead.StartHeading(pathAhead), heading = CPathAhead.Wrap(fixHeading - way);
            bool learn = FixDataGood && Math.Abs(CAdaptiveLookAhead.TightestCurvature(pathAhead, v + 3)) < SlideLearnCurvature;
            // (the guidance may see the tractor moved aside on purpose - the learnt middle, learning on the field, the implement:
            // that is no movement of the tractor, and goes on top of what the filter makes of the real place)
            double aside = (pivotAxlePos.easting - rawPivotE) * pn - (pivotAxlePos.northing - rawPivotN) * pe;
            double off = sway.Apply(secondsSinceStart, seen - aside, heading, v, learn, way) + aside;
            againstLine.OffM = off;
            againstLine.CourseOffRad = sway.Course(heading, v);
            againstLine.East += (off - seen) * pn;
            againstLine.North -= (off - seen) * pe;
            againstLine.CourseRad = fixHeading + againstLine.CourseOffRad - heading;
            againstLine.Known = true;
            if (poseAge.LateS > 0.02 && !timerSim.Enabled)
            {
                // the receiver is late: from where the tractor was then to where it is now, by the wheels
                double course = againstLine.CourseOffRad, bend = curveMemory.At(pathAhead, v * poseAge.LateS / 2), heading0 = againstLine.CourseRad;
                poseAge.CarryOn(ref off, ref course, TurningWheelsDeg(), v, ModelWheelbaseM, bend);
                double aside2 = off - againstLine.OffM, along = v * poseAge.LateS;
                againstLine.East += aside2 * pn + along * pe;
                againstLine.North += -aside2 * pe + along * pn;
                againstLine.CourseRad = heading0 + course - againstLine.CourseOffRad + v * poseAge.LateS * bend;
                againstLine.OffM = off;
                againstLine.CourseOffRad = course;
            }
            return againstLine;
        }

        private readonly CHybridBlend hybridBlend = new CHybridBlend();

        /// <summary>MPC's share of the hybrid's angle now (0: LQR alone, 1: MPC alone).</summary>
        public double HybridMpcShare => hybridBlend.MpcShare;

        private readonly CSteerLqr lqr = new CSteerLqr();
        private readonly CCurveMemory curveMemory = new CCurveMemory();
        // (the simulator's wheels do not lag)
        private double WheelLagS => timerSim.Enabled ? 0 : CCurveMemory.LagS(GearKnown ? gearMemory.AnswerPerS : steerDynamics.AnswerPerS);
        private const double LqrStepS = 0.1;

        /// <summary>The angle the model based method steers with (degrees, without the side-hill part); NaN: keep pure pursuit's.</summary>
        public double ModelSteerDeg() => MpcActive ? MpcSteerDeg() : LqrActive ? LqrSteerDeg() : HybridActive ? HybridSteerDeg() : double.NaN;

        /// <summary>
        /// The hybrid's angle: LQR's and MPC's blended by MPC's share - up quickly before a tight curve, far off the line
        /// or turned away from it, down slowly once on the line again. MPC is worked out only while it has a share.
        /// </summary>
        public double HybridSteerDeg()
        {
            if (!HybridActive)
            {
                hybridBlend.Reset();
                return double.NaN;
            }
            if (isReverse || pathAhead.Count < 2 || avgSpeed < 1)
            {
                hybridBlend.Suspend();
                return double.NaN;
            }
            AgainstLine at = AgainstTheLine();
            if (!at.Known) return double.NaN;
            double v = avgSpeed / 3.6;
            double share = hybridBlend.Update(secondsSinceStart, CAdaptiveLookAhead.TightestCurvature(pathAhead, v * 3 + 5), at.OffM, glm.toDegrees(at.CourseOffRad));

            double lqrDeg = LqrSteerDeg();
            double mpcDeg = share > 0.001 ? MpcSteerDeg() : double.NaN;
            double u = CHybridBlend.Blend(lqrDeg, mpcDeg, share);
            if (!double.IsNaN(u)) mpcLastDeg = u;   // MPC goes on from the angle really asked for
            return u;
        }

        /// <summary>The LQR's angle on the path ahead (degrees, without the side-hill compensation the guidance adds); NaN: not now.</summary>
        public double LqrSteerDeg()
        {
            if (!(LqrActive || HybridActive) || isReverse || pathAhead.Count < 2 || avgSpeed < 1)
            {
                mpcLastS = -1e9;
                mpcTurnGate.Reset();
                return double.NaN;
            }
            try
            {
                double t = secondsSinceStart;
                double v = avgSpeed / 3.6;
                double L = ModelWheelbaseM;
                double sideHill = ahrs.imuRoll != 88888 ? ahrs.imuRoll * -gyd.sideHillCompFactor : 0;
                var vs = Properties.VehicleSettings.Default;
                double reading = mc.actualSteerAngleDegrees;
                double wheels = reading * CWasLinearity.Factor(reading, vs.setAS_WasLinMiddle, vs.setAS_WasLinBig) - sideHill;
                LearnMpcBias(t, v, L, wheels);   // the same simple offset learning as MPC's
                double bias = mpcBiasDeg;
                StepBend(t, v, L, wheels);

                // off the line and the course off it, from the path's first stretch
                AgainstLine at = AgainstTheLine();
                if (!at.Known) return double.NaN;

                // the angles sent in the dead time, as the wheels will take them (offset in, side-hill part out)
                // (once the motor is measured: its own dead time, and how it eases onto the angle, in place of one longer dead time)
                bool eases = GearKnown && motorMemory.Eases;
                int n = eases ? motorMemory.LqrSteps : lqr.DelaySteps(SteerDeadTimeS);
                lqr.AnswerPerS = eases ? motorMemory.LqrAnswerPerS : 0;
                var chain = new double[n];
                for (int i = 0; i < n; i++)
                    chain[i] = glm.toRadians(WheelsToModel(AskedAt(t - (i + 1) * LqrStepS + 1e-6, wheels + sideHill) * ModelWheelShare - sideHill, bias) + bias);

                // the driver's style (shared with MPC): calmer is a heavier weight on the angle
                var ts = Properties.ToolSettings.Default;
                lqr.WeightSteer = CSteerLqr.StyleWeight(ts.setMpc_Calm, HybridActive, Math.Round(SteerDeadTimeS, 1));

                // (the path's angle where each one acts)
                double lag = eases ? 1 / lqr.AnswerPerS : WheelLagS;
                double FfAt(int i) => Math.Atan(L * curveMemory.At(pathAhead, v * ((n - i) * LqrStepS + lag)));
                // (alone it comes onto the line too; in the hybrid MPC does that)
                lqr.EntryRateRadS = LqrActive ? glm.toRadians(RateToModel(PlanRateDegS(double.NaN))) : 0;
                double u = lqr.Steer(at.OffM, at.CourseOffRad, chain, v, L, FfAt, glm.toRadians(vehicle.maxSteerAngle),
                    glm.toRadians(WheelsToModel(wheels, bias) + bias), eases ? Math.Atan(L * curveMemory.At(pathAhead, 0)) : 0);
                mpcLastS = t;
                // what to send so the wheels really take u: the learnt offset taken off
                // (and asked so much more that the wheels take it: the simulator's take only 90 %)
                return ModelToWheels(glm.toDegrees(u) - bias, bias) / ModelWheelShare;
            }
            catch (Exception ex)
            {
                Log.EventWriter("LQR steering error, pure pursuit used: " + ex.Message);
                return double.NaN;
            }
        }
    }
}
