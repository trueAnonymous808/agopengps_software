using System.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class NudgeInTurnTests
    {
        private static string Source(string relative)
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!Directory.Exists(Path.Combine(dir, "GPS", "Classes"))) dir = Path.GetDirectoryName(dir);
            return File.ReadAllText(Path.Combine(dir, relative)).Replace("\r\n", "\n");
        }

        // the line snapped to the tractor: by a real distance off it only
        [TestCase(0.35, false, true)]
        [TestCase(-2.5, false, true)]
        [TestCase(32000, false, false)]        // no line was built: it would be moved 32 km
        [TestCase(double.NaN, false, false)]
        [TestCase(0.35, true, false)]          // in a U-turn the distance is off the turn's path, not off the line
        public void TheLineIsSnappedOnlyByADistanceOffIt(double offM, bool turning, bool snaps)
        {
            Assert.That(CTrack.MaySnap(offM, turning), Is.EqualTo(snaps));
        }

        [Test]
        public void ATurnBeingDrivenIsNotDropped()
        {
            string track = Source("GPS/Classes/CTrack.cs"), turn = Source("GPS/Classes/CYouTurn.cs");
            // a line moved in the turn keeps the pass the turn goes to: the pass is not looked for again from mid-turn
            Assert.That(track.Split(new[] { "LineMoved();" }, System.StringSplitOptions.None).Length - 1, Is.EqualTo(3), "nudge, reset, reference nudge");
            Assert.That(track, Does.Contain("if (mf.yt.isYouTurnTriggered)"));
            Assert.That(turn, Does.Contain("if (!isYouTurnBtnOn || isYouTurnTriggered)\n                return;"));
            // the skip mode, the turn style, the turn settings and a reloaded profile
            Assert.That(Source("GPS/Forms/Controls.Designer.cs"), Does.Contain("            }\n\n            if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();"));
            Assert.That(Source("GPS/Forms/GUI.Designer.cs"), Does.Contain("if (yt.isYouTurnTriggered) return;   // not the shape of the turn being driven"));
            Assert.That(Source("GPS/Forms/GUI.Designer.cs"), Does.Contain("bnd.BuildTurnLines();\n                if (!yt.isYouTurnTriggered) yt.ResetCreatedYouTurn();"));
            Assert.That(Source("GPS/Forms/Settings/ConfigModule.Designer.cs"), Does.Contain("if (!mf.yt.isYouTurnTriggered) mf.yt.ResetCreatedYouTurn();"));
        }
    }
}
