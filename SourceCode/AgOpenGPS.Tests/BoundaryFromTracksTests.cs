using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgOpenGPS.Classes;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class BoundaryFromTracksTests
    {
        private static CTrk Line(double e1, double n1, double e2, double n2)
        {
            return new CTrk { mode = TrackMode.AB, ptA = new vec2(e1, n1), ptB = new vec2(e2, n2) };
        }

        private static double AreaHa(IList<vec3> ring)
        {
            double sum = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                vec3 a = ring[i], b = ring[(i + 1) % ring.Count];
                sum += a.easting * b.northing - b.easting * a.northing;
            }
            return Math.Abs(sum) / 2 / 10000;
        }

        private static List<vec3> Build(params CTrk[] tracks)
        {
            var builder = new BoundaryBuilder();
            builder.SetTracks(tracks.ToList());
            return builder.BuildTrimmedBoundary();
        }

        [Test]
        public void FourCrossingLinesMakeTheField()
        {
            List<vec3> ring = Build(Line(-10, 0, 210, 0), Line(200, -10, 200, 110), Line(210, 100, -10, 100), Line(0, 110, 0, -10));
            Assert.That(AreaHa(ring), Is.EqualTo(2.0).Within(0.02));
        }

        [Test]
        public void ACurveRoundThreeSidesIsCutWhereItIsCrossed()
        {
            // down the left side, along the bottom, up the right side; one line closes the top. The crossing on the
            // right side lies level with a piece of the left side too.
            var curve = new CTrk { mode = TrackMode.Curve };
            for (int n = 100; n > 0; n--) curve.curvePts.Add(new vec3(0, n, 0));
            for (int e = 0; e < 200; e++) curve.curvePts.Add(new vec3(e, 0, 0));
            for (int n = 0; n <= 100; n++) curve.curvePts.Add(new vec3(200, n, 0));
            List<vec3> ring = Build(curve, Line(-10, 90, 210, 90));
            Assert.That(AreaHa(ring), Is.EqualTo(1.8).Within(0.02));
        }

        [Test]
        public void AFieldWithAGapIsNotCalledReady()
        {
            // the fourth side is missing: what is left does not go round
            var builder = new BoundaryBuilder();
            builder.SetTracks(new List<CTrk> { Line(-10, 0, 210, 0), Line(200, -10, 200, 110), Line(210, 100, -10, 100) });
            Assert.That(builder.BuildTrimmedBoundary(), Is.Empty);
            Assert.That(builder.FinalizedBoundary, Is.Null);
        }

        [Test]
        public void AFailedBuildForgetsTheOneBefore()
        {
            var builder = new BoundaryBuilder();
            builder.SetTracks(new List<CTrk> { Line(-10, 0, 210, 0), Line(200, -10, 200, 110), Line(210, 100, -10, 100), Line(0, 110, 0, -10) });
            Assert.That(builder.BuildTrimmedBoundary(), Is.Not.Empty);
            builder.SetTracks(new List<CTrk> { Line(-10, 0, 210, 0) });
            builder.BuildTrimmedBoundary();
            Assert.That(builder.FinalBoundary, Is.Empty);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void SmoothingAShortCurveKeepsIt(int count)
        {
            var points = new List<vec3>();
            for (int i = 0; i < count; i++) points.Add(new vec3(i, 2 * i, 0));
            Assert.DoesNotThrow(() => points.SmoothSegments(4));
            Assert.That(points.Count, Is.EqualTo(count));
        }
    }

    [TestFixture]
    public class AgShareLocalFieldTests
    {
        private string dir;

        [SetUp]
        public void MakeFolder()
        {
            dir = Path.Combine(Path.GetTempPath(), "aogtest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }

        [TearDown]
        public void RemoveFolder() => Directory.Delete(dir, true);

        [Test]
        public void AFieldMadeHereIsNotOverwrittenByOneOfTheSameName()
        {
            Assert.That(AgShareDownloader.HasLocalField(dir, Guid.NewGuid()), Is.False);
            File.WriteAllText(Path.Combine(dir, "Field.txt"), "made here, never shared");
            Assert.That(AgShareDownloader.HasLocalField(dir, Guid.NewGuid()), Is.True);
        }

        [Test]
        public void AFieldDownloadedBeforeIsThere()
        {
            Guid id = Guid.NewGuid();
            File.WriteAllText(Path.Combine(dir, "agshare.txt"), id.ToString());
            Assert.That(AgShareDownloader.HasLocalField(dir, id), Is.True);
            Assert.That(AgShareDownloader.HasLocalField(dir, Guid.NewGuid()), Is.False);
        }
    }
}
