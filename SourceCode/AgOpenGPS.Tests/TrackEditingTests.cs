using System;
using System.Collections.Generic;
using System.Xml;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    /// <summary>The list of guidance lines and what the windows do to it.</summary>
    [TestFixture]
    public class TrackEditingTests
    {
        [Test]
        public void ACurveTurnedRound_KeepsEveryPointAndItsPasses()
        {
            var line = new CTrk { mode = TrackMode.Curve, heading = 0.5, nudgeDistance = 0.12, ptA = new vec2(1, 2), ptB = new vec2(3, 4) };
            for (int i = 0; i < 10; i++) line.curvePts.Add(new vec3(i, 2 * i, 0.5 + 0.01 * i));
            var before = new List<vec3>(line.curvePts);

            line.Reverse();
            Assert.That(line.curvePts.Count, Is.EqualTo(10));
            Assert.That(line.curvePts[0].easting, Is.EqualTo(9));
            Assert.That(line.curvePts[0].heading, Is.EqualTo(0.59 + Math.PI).Within(1e-9));
            Assert.That(line.nudgeDistance, Is.EqualTo(-0.12));
            Assert.That(line.ptA.easting, Is.EqualTo(3));

            line.Reverse();
            Assert.That(line.heading, Is.EqualTo(0.5).Within(1e-9));
            for (int i = 0; i < 10; i++)
            {
                Assert.That(line.curvePts[i].northing, Is.EqualTo(before[i].northing));
                Assert.That(line.curvePts[i].heading, Is.EqualTo(before[i].heading).Within(1e-9));
            }
        }

        [Test]
        public void AnABLineTurnedRound_NudgesTheOtherWay()
        {
            var line = new CTrk { mode = TrackMode.AB, heading = 6, nudgeDistance = -0.3, ptA = new vec2(1, 2), ptB = new vec2(3, 4) };
            line.Reverse();
            Assert.That(line.heading, Is.EqualTo(6 - Math.PI).Within(1e-9));
            Assert.That(line.nudgeDistance, Is.EqualTo(0.3));
            Assert.That(line.ptB.northing, Is.EqualTo(2));
        }

        [Test]
        public void ACopyKnowsThePassesDone()
        {
            var line = new CTrk();
            line.workedTracks.Add(4);
            var copy = new CTrk(line);
            line.workedTracks.Add(5);
            Assert.That(copy.workedTracks, Is.EquivalentTo(new[] { 4 }));
        }

        [Test]
        public void ANewLineMadeStandingStill_GoesTheWayTheTractorPoints()
        {
            var ab = new CABLine(null);
            ab.DesignFrom(new vec3(100, 200, 1.2));
            Assert.That(ab.DesignTo(new vec3(100, 200, 1.2)), Is.False);
            Assert.That(ab.DesignTo(new vec3(99.98, 200.01, 1.2)), Is.False);
            Assert.That(ab.desHeading, Is.EqualTo(1.2));
            Assert.That(ab.desPtB.easting, Is.EqualTo(100 + Math.Sin(1.2)).Within(1e-9));

            Assert.That(ab.DesignTo(new vec3(150, 200, 1.2)), Is.True);
            Assert.That(ab.desHeading, Is.EqualTo(Math.PI / 2).Within(1e-9));
            Assert.That(ab.desLineEndB.easting, Is.EqualTo(1100).Within(1e-6));
        }

        [Test]
        public void ALineFromKml_GetsItsOwnName()
        {
            var doc = new XmlDocument();
            doc.LoadXml("<kml xmlns='http://www.opengis.net/kml/2.2'><Placemark><name>North</name><LineString><coordinates>1,2</coordinates></LineString></Placemark>"
                + "<Placemark><LineString><coordinates>1,2</coordinates></LineString></Placemark></kml>");
            var list = doc.GetElementsByTagName("coordinates");
            Assert.That(FormBuildTracks.PlacemarkName(list[0]), Is.EqualTo("North"));
            Assert.That(FormBuildTracks.PlacemarkName(list[1]), Is.Null);
        }
    }
}
