using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Tests
{
    public class TurnAssistTests
    {
        private static TurnCandidate C(TurnShapePick s, int k, bool last = false) =>
            new TurnCandidate { Shape = s, ExtraSkip = k, LastResort = last };

        private static void AssertChain(List<TurnCandidate> actual, params TurnCandidate[] expected)
        {
            Assert.That(actual.Count, Is.EqualTo(expected.Length));
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(actual[i].Shape, Is.EqualTo(expected[i].Shape), "shape " + i);
                Assert.That(actual[i].ExtraSkip, Is.EqualTo(expected[i].ExtraSkip), "skip " + i);
                Assert.That(actual[i].LastResort, Is.EqualTo(expected[i].LastResort), "last " + i);
            }
        }

        [Test]
        public void Chain_WideDefaultTriesOmegaThenSkip() =>
            AssertChain(CTurnFallback.Chain(true, false, true, k => false),
                C(TurnShapePick.Auto, 0), C(TurnShapePick.Omega, 0), C(TurnShapePick.Auto, 1), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_OmegaDefaultHasNoWideSwap() =>
            AssertChain(CTurnFallback.Chain(false, false, true, k => false),
                C(TurnShapePick.Auto, 0), C(TurnShapePick.Auto, 1), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_NoSkipWhenNotAllowed() =>
            AssertChain(CTurnFallback.Chain(true, false, false, k => false),
                C(TurnShapePick.Auto, 0), C(TurnShapePick.Omega, 0), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_UOnlySkipsUntilAWideFits() =>
            AssertChain(CTurnFallback.Chain(false, true, true, k => k >= 2),
                C(TurnShapePick.Wide, 2), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_UOnlyNoWideFitsEndsInTodaysTurn() =>
            AssertChain(CTurnFallback.Chain(false, true, true, k => false),
                C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_UOnlyNoSkipOffersOnlyWide0() =>
            AssertChain(CTurnFallback.Chain(false, true, false, k => true),
                C(TurnShapePick.Wide, 0), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_KTurnBeforeTheSkippedRow() =>
            AssertChain(CTurnFallback.Chain(false, false, true, k => false, true),
                C(TurnShapePick.Auto, 0), C(TurnShapePick.KTurn, 0), C(TurnShapePick.Auto, 1), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_KTurnAfterBothShapes() =>
            AssertChain(CTurnFallback.Chain(true, false, false, k => false, true),
                C(TurnShapePick.Auto, 0), C(TurnShapePick.Omega, 0), C(TurnShapePick.KTurn, 0), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_OneSidedAfterTheOmegaBeforeK() =>
            AssertChain(CTurnFallback.Chain(true, false, true, k => false, true, true),
                C(TurnShapePick.Auto, 0), C(TurnShapePick.Omega, 0), C(TurnShapePick.OneSided, 0), C(TurnShapePick.KTurn, 0),
                C(TurnShapePick.Auto, 1), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void Chain_OneSidedBeforeTheSkippedRow() =>
            AssertChain(CTurnFallback.Chain(false, false, true, k => false, false, true),
                C(TurnShapePick.Auto, 0), C(TurnShapePick.OneSided, 0), C(TurnShapePick.Auto, 1), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void IsWide_OneSidedIsNeverWide() => Assert.That(CTurnFallback.IsWide(TurnShapePick.OneSided, true), Is.False);

        [Test]
        public void Chain_NoKTurnWithUOnly() =>
            AssertChain(CTurnFallback.Chain(false, true, false, k => true, true),
                C(TurnShapePick.Wide, 0), C(TurnShapePick.Auto, 0, true));

        [Test]
        public void IsWide_KTurnKeepsTheGeometry()
        {
            Assert.That(CTurnFallback.IsWide(TurnShapePick.KTurn, true), Is.True);
            Assert.That(CTurnFallback.IsWide(TurnShapePick.KTurn, false), Is.False);
        }

        [Test]
        public void CrossesBoundary_OnlyBeyondTheSetDistance()
        {
            // the shortfall is to the turn line: within the set distance it only eats into the margin
            Assert.That(CTurnFallback.CrossesBoundary(0.5, 1.0), Is.False);
            Assert.That(CTurnFallback.CrossesBoundary(1.05, 1.0), Is.False);
            Assert.That(CTurnFallback.CrossesBoundary(1.2, 1.0), Is.True);
            Assert.That(CTurnFallback.CrossesBoundary(0.2, 0), Is.True);
            Assert.That(CTurnFallback.CrossesBoundary(double.NaN, 1.0), Is.False);
        }

        [Test]
        public void IsWide_ForcedShapesWin()
        {
            Assert.That(CTurnFallback.IsWide(TurnShapePick.Wide, false), Is.True);
            Assert.That(CTurnFallback.IsWide(TurnShapePick.Omega, true), Is.False);
            Assert.That(CTurnFallback.IsWide(TurnShapePick.Auto, true), Is.True);
            Assert.That(CTurnFallback.IsWide(TurnShapePick.Auto, false), Is.False);
        }

        [Test]
        public void Preview_Colours()
        {
            Assert.That(CTurnFallback.Preview(true, false), Is.EqualTo(PreviewColour.Red));
            Assert.That(CTurnFallback.Preview(false, true), Is.EqualTo(PreviewColour.Yellow));
            Assert.That(CTurnFallback.Preview(false, false), Is.EqualTo(PreviewColour.Green));
        }

        [Test]
        public void FitSkip_AddsTheExtra()
        {
            Assert.That(CTurnFallback.SkipFor(1, 1), Is.EqualTo(2));
            Assert.That(CTurnFallback.SkipFor(2, 0), Is.EqualTo(2));
            Assert.That(CTurnFallback.SkipFor(1, -3), Is.EqualTo(1));
        }

        [Test]
        public void FitSkip_RestoresTheBase()
        {
            Assert.That(CTurnFallback.RestoredSkip(2, 1), Is.EqualTo(1));
            Assert.That(CTurnFallback.RestoredSkip(2, -1), Is.EqualTo(2));
        }

        [Test]
        public void Countdown_NotReadyIsNone()
        {
            Assert.That(CTurnCountdown.State(false, 30, false, false), Is.EqualTo(CountdownState.None));
            Assert.That(CTurnCountdown.State(true, double.NaN, false, false), Is.EqualTo(CountdownState.None));
        }

        [Test]
        public void Countdown_States()
        {
            Assert.That(CTurnCountdown.State(true, 50, false, false), Is.EqualTo(CountdownState.Far));
            Assert.That(CTurnCountdown.State(true, 20, false, false), Is.EqualTo(CountdownState.Near));
            Assert.That(CTurnCountdown.State(true, 50, true, false), Is.EqualTo(CountdownState.Alert));
            Assert.That(CTurnCountdown.State(true, 50, false, true), Is.EqualTo(CountdownState.Alert));
        }

        [Test]
        public void Countdown_FailedTurnIsAlert()
        {
            // no turn ready because it could not be built: red "----"
            Assert.That(CTurnCountdown.State(false, double.NaN, false, false, true), Is.EqualTo(CountdownState.Alert));
            Assert.That(CTurnCountdown.State(false, 30, false, false, true), Is.EqualTo(CountdownState.Alert));
            // still being built (a turn point out of bounds on the way is no failure): plain "----"
            Assert.That(CTurnCountdown.State(false, double.NaN, false, true, false), Is.EqualTo(CountdownState.None));
        }

        [Test]
        public void Countdown_DistanceOnlyForAReadyTurn()
        {
            Assert.That(CTurnCountdown.ShowsDistance(true, CountdownState.Far), Is.True);
            Assert.That(CTurnCountdown.ShowsDistance(true, CountdownState.Alert), Is.True);
            Assert.That(CTurnCountdown.ShowsDistance(true, CountdownState.None), Is.False);
            Assert.That(CTurnCountdown.ShowsDistance(false, CountdownState.Alert), Is.False);
        }

        [Test]
        public void Speed_TooFastIsHalfAMetrePerSecondOver()
        {
            Assert.That(CTurnSpeed.TooFast(3.6, 3.0), Is.True);
            Assert.That(CTurnSpeed.TooFast(3.4, 3.0), Is.False);
            Assert.That(CTurnSpeed.TooFast(double.NaN, 3), Is.False);
        }

        [Test]
        public void ShouldRebuild_OnlyFarSmoothAndHigher()
        {
            Assert.That(CTurnSpeed.ShouldRebuild(true, true, false, 30, 3.6, 3.0), Is.True);
            Assert.That(CTurnSpeed.ShouldRebuild(true, false, false, 30, 3.6, 3.0), Is.False);
            Assert.That(CTurnSpeed.ShouldRebuild(true, true, true, 30, 3.6, 3.0), Is.False);
            Assert.That(CTurnSpeed.ShouldRebuild(true, true, false, 20, 3.6, 3.0), Is.False);
            Assert.That(CTurnSpeed.ShouldRebuild(true, true, false, 30, 3.0, 3.0), Is.False);
        }

        [Test]
        public void SpeedAction_NothingWhenNotTooFast()
        {
            Assert.That(CTurnSpeed.Action(false, false, false, false), Is.EqualTo(TurnSpeedAction.None));
            Assert.That(CTurnSpeed.Action(false, true, false, false), Is.EqualTo(TurnSpeedAction.None));
        }

        [Test]
        public void SpeedAction_RebuildWhenPossibleElseWarnOnce()
        {
            Assert.That(CTurnSpeed.Action(true, true, false, false), Is.EqualTo(TurnSpeedAction.Rebuild));
            Assert.That(CTurnSpeed.Action(true, false, false, false), Is.EqualTo(TurnSpeedAction.SlowDown));
            Assert.That(CTurnSpeed.Action(true, false, false, true), Is.EqualTo(TurnSpeedAction.None));
        }

        [Test]
        public void SpeedAction_NoRebuildAfterARefusedOne()
        {
            // the faster turn did not fit: the slower one is kept, only the warning comes
            Assert.That(CTurnSpeed.Action(true, true, true, false), Is.EqualTo(TurnSpeedAction.SlowDown));
            Assert.That(CTurnSpeed.Action(true, true, true, true), Is.EqualTo(TurnSpeedAction.None));
        }
    }
}
