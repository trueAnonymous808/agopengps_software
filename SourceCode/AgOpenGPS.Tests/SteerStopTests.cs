using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [Apartment(ApartmentState.STA)]
    public class SteerStopTests
    {
        private static string Root()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!Directory.Exists(Path.Combine(dir, "GPS", "Classes"))) dir = Path.GetDirectoryName(dir);
            return dir;
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void SteeringCanBeSwitchedOffButNotOnWhileItsPanelIsHidden(bool steering, int toggles)
        {
            int n = 0;
            using (var panel = new Panel { Visible = false })
            using (var button = new Button())
            {
                panel.Controls.Add(button);
                button.Click += (s, e) => n++;
                button.PerformClick();
                Assert.That(n, Is.EqualTo(0), "a hidden button does not click: why this exists");
                CSteerStop.Press(button, steering, () => n++);
            }
            Assert.That(n, Is.EqualTo(toggles));
        }

        [Test]
        public void NothingPressesTheSteerButtonDirectly()
        {
            string[] direct = Directory.GetFiles(Path.Combine(Root(), "GPS"), "*.cs", SearchOption.AllDirectories)
                .Where(f => File.ReadAllText(f).Contains("btnAutoSteer.PerformClick()")).Select(Path.GetFileName).ToArray();
            Assert.That(direct, Is.Empty);
        }

        [Test]
        public void TheProgramCanAlwaysSwitchTheUTurnOff()
        {
            // (pressed on a hidden panel the button does nothing, and the turn made for the old line stayed)
            string[] direct = Directory.GetFiles(Path.Combine(Root(), "GPS"), "*.cs", SearchOption.AllDirectories)
                .Where(f => File.ReadAllLines(f).Any(l => l.Contains("btnAutoYouTurn.PerformClick()") && l.Contains("isYouTurnBtnOn") && !l.TrimStart().StartsWith("//")))
                .Select(Path.GetFileName).ToArray();
            Assert.That(direct, Is.Empty);
            string swap = File.ReadAllText(Path.Combine(Root(), "GPS", "Forms", "GUI.Designer.cs")).Replace("\r\n", "\n");
            Assert.That(swap, Does.Contain("else if (yt.isYouTurnBtnOn)\n                PressAutoYouTurn();"));
            // with the boundary gone it can be switched off too, only not on
            string click = File.ReadAllText(Path.Combine(Root(), "GPS", "Forms", "Controls.Designer.cs"));
            Assert.That(click, Does.Contain("if (bnd.bndList.Count == 0 && !yt.isYouTurnBtnOn)"));
        }

        [Test]
        public void SteeringWithoutALineEndsAfterAMoment()
        {
            var w = new CNoLineWatch();
            Assert.That(w.ShouldStop(true, false, 10), Is.False);
            Assert.That(w.ShouldStop(true, false, 10.9), Is.False, "a curve being built");
            Assert.That(w.ShouldStop(true, true, 11), Is.False);
            Assert.That(w.ShouldStop(true, false, 11.1), Is.False, "counted from the new loss");
            Assert.That(w.ShouldStop(true, false, 12.1), Is.True);
            Assert.That(w.ShouldStop(false, false, 13), Is.False, "nothing to stop");
        }

        [Test]
        public void TheGuardsAreWiredIn()
        {
            string position = File.ReadAllText(Path.Combine(Root(), "GPS", "Forms", "Position.designer.cs"));
            string guard = File.ReadAllText(Path.Combine(Root(), "GPS", "Forms", "FormGPS.SteerExtras.cs"));
            string gl = File.ReadAllText(Path.Combine(Root(), "GPS", "Forms", "OpenGL.Designer.cs"));
            int watch = position.IndexOf("noLineWatch.ShouldStop(isBtnAutoSteerOn, guidanceLineDistanceOff != 32000,", StringComparison.Ordinal);
            int status = position.IndexOf("p_254.pgn[p_254.status] = 1;", StringComparison.Ordinal);
            Assert.That(watch, Is.GreaterThan(0));
            Assert.That(watch, Is.LessThan(status), "before the module is told to steer");
            // a recorded path being driven steers too, without the steer button
            Assert.That(position, Does.Contain("recPath.isDrivingRecordedPath && avgSpeed > vehicle.maxSteerSpeed"));
            Assert.That(guard, Does.Contain("(isBtnAutoSteerOn || RouteSteerArmed || recPath.isDrivingRecordedPath)"));
            Assert.That(gl, Does.Contain("isRTK_KillAutosteer && (isBtnAutoSteerOn || recPath.isDrivingRecordedPath)"));
        }
    }
}
