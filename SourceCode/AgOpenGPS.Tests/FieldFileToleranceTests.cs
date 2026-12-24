using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgOpenGPS.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    /// <summary>
    /// Field files on a tractor: a power cut in the middle of a save, or a track saved without a name, must not lose the
    /// rest of the field on the next open.
    /// </summary>
    public class FieldFileToleranceTests
    {
        private string dir;

        [SetUp]
        public void MakeFolder()
        {
            dir = Path.Combine(Path.GetTempPath(), "aog-field-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }

        [TearDown]
        public void RemoveFolder()
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        [Test]
        public void ATrackWithNoName_IsReadBackWithTheOthers()
        {
            var first = new CTrk { name = "", heading = 1.0, ptA = new vec2(1, 2), ptB = new vec2(3, 4), mode = TrackMode.AB };
            var second = new CTrk { name = "Second", heading = 2.0, ptA = new vec2(5, 6), ptB = new vec2(7, 8), mode = TrackMode.AB };

            TrackFiles.Save(dir, new List<CTrk> { first, second });
            List<CTrk> back = TrackFiles.Load(dir);

            Assert.That(back.Count, Is.EqualTo(2));
            Assert.That(back[0].name, Is.EqualTo("No Name"));
            Assert.That(back[1].name, Is.EqualTo("Second"));
            Assert.That(back[1].ptB.northing, Is.EqualTo(8));
        }

        [Test]
        public void ASaveThatFailsHalfway_LeavesTheOldFileAndNoRest()
        {
            string path = Path.Combine(dir, "Boundary.txt");
            File.WriteAllText(path, "the good one");

            Assert.Throws<InvalidOperationException>(() => AtomicStreamWriter.Write(path, w =>
            {
                w.WriteLine("half");
                w.Flush();
                throw new InvalidOperationException("disk full");
            }));

            Assert.That(File.ReadAllText(path), Is.EqualTo("the good one"));
            Assert.That(Directory.GetFiles(dir).Length, Is.EqualTo(1));

            AtomicStreamWriter.Write(path, w => w.Write("new"));
            Assert.That(File.ReadAllText(path), Is.EqualTo("new"));
            Assert.That(Directory.GetFiles(dir).Length, Is.EqualTo(1));
        }

        [TestCase("abc")]
        [TestCase("")]
        public void ADamagedTrack_KeepsTheTracksBeforeItAndTheFile(string damage)
        {
            var good = new CTrk { name = "Good", heading = 1.0, ptA = new vec2(1, 2), ptB = new vec2(3, 4), mode = TrackMode.AB };
            TrackFiles.Save(dir, new List<CTrk> { good });
            File.AppendAllText(Path.Combine(dir, "TrackLines.txt"), "Second\r\n1.5\r\n" + damage);

            List<CTrk> back = TrackFiles.Load(dir);
            TrackFiles.Load(dir);

            Assert.That(back.Select(t => t.name), Is.EqualTo(new[] { "Good" }));
            Assert.That(Directory.GetFiles(dir, "TrackLines.txt.bad-*").Length, Is.EqualTo(1));
        }

        [Test]
        public void Headlines_BlankNameAndDamagedTail_KeepTheWholeOnes()
        {
            var one = new CHeadPath { name = "  ", moveDistance = 3, trackPts = Strip(10) };
            HeadlinesFiles.Save(dir, new List<CHeadPath> { one, new CHeadPath { name = "B", trackPts = Strip(20) } });
            File.AppendAllText(Path.Combine(dir, "Headlines.txt"), "C\r\nnot a number\r\n");

            List<CHeadPath> back = HeadlinesFiles.Load(dir);

            Assert.That(back.Select(h => h.name), Is.EqualTo(new[] { "No Name", "B" }));
            Assert.That(Directory.GetFiles(dir, "Headlines.txt.bad-*").Length, Is.EqualTo(1));
        }

        [Test]
        public void ABoundaryCutOffAfterItsCount_IsNoBoundary()
        {
            File.WriteAllText(Path.Combine(dir, "Boundary.txt"), "$Boundary\r\nFalse\r\n120\r\n1,1,0\r\n");
            Assert.That(BoundaryFiles.Load(dir), Is.Empty);
        }

        [Test]
        public void ADamagedNumberList_GivesZerosNotACrash()
        {
            Assert.That(FileIoUtils.ParseIntList("2, 10,x", 5), Is.EqualTo(new[] { 2, 10, 0, 0, 0 }));
            Assert.That(FileIoUtils.ParseIntList(null, 2), Is.EqualTo(new[] { 0, 0 }));
            Assert.That(FileIoUtils.ParseIntList("1,2,3", 2), Is.EqualTo(new[] { 1, 2 }));
        }

        // the hotkey came with no field open, and saving wrote empty lists over the last field's boundary and tracks
        [Test]
        public void SavingAndClosing_WithNoFieldOpen_WritesNothing()
        {
            string controls = Source(Path.Combine("GPS", "Forms", "Controls.Designer.cs"));
            int at = controls.IndexOf("public Task FileSaveEverythingBeforeClosingField()", StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThan(0));
            string body = controls.Substring(at, controls.IndexOf("private async Task SaveAndCloseField()", StringComparison.Ordinal) - at);
            Assert.That(body.IndexOf("if (!isJobStarted) return", StringComparison.Ordinal),
                Is.GreaterThan(0).And.LessThan(body.IndexOf("SaveAndCloseField();", StringComparison.Ordinal)));
        }

        [Test]
        public void Contour_ABrokenTail_KeepsTheWholePassesBeforeIt()
        {
            File.WriteAllText(Path.Combine(dir, "Contour.txt"),
                "$Contour\r\n3\r\n1,1,0\r\n2,2,0\r\n3,3,0\r\n\0\0\0garbage\r\n");

            var passes = ContourFiles.Load(dir);

            Assert.That(passes.Count, Is.EqualTo(1));
            Assert.That(passes[0].Count, Is.EqualTo(3));
        }

        private static string Source(string relative)
        {
            string folder = AppContext.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "GPS", "Forms", "FormGPS.cs"))) folder = Path.GetDirectoryName(folder);
            Assert.That(folder, Is.Not.Null, "the source folder was not found above the test assembly");
            return File.ReadAllText(Path.Combine(folder, relative));
        }

        private static List<vec3> Strip(double at) => new List<vec3>
        {
            new vec3(27, 151, 160), new vec3(at, 1, 0), new vec3(at, 2, 0), new vec3(at + 1, 1, 0), new vec3(at + 1, 2, 0)
        };

        // cut at every possible byte: only the strip being written may be missing, never the ones saved after the restart
        [Test]
        public void WorkedArea_APowerCutInTheMiddleOfASave_LosesOnlyTheStripBeingWritten()
        {
            string path = Path.Combine(dir, "Sections.txt");
            SectionsFiles.Append(dir, new[] { Strip(100) });
            long whole = new FileInfo(path).Length;
            SectionsFiles.Append(dir, new[] { Strip(200) });
            byte[] all = File.ReadAllBytes(path);

            for (int cut = (int)whole; cut < all.Length; cut++)
            {
                File.WriteAllBytes(path, new ArraySegment<byte>(all, 0, cut).ToArray());
                SectionsFiles.Append(dir, new[] { Strip(300), Strip(400) });
                List<List<vec3>> back = SectionsFiles.Load(dir);
                Assert.That(back[0][1].easting, Is.EqualTo(100), "cut at " + cut);
                Assert.That(back[back.Count - 2][1].easting, Is.EqualTo(300), "cut at " + cut);
                Assert.That(back[back.Count - 1][4].easting, Is.EqualTo(401), "cut at " + cut);
                foreach (List<vec3> strip in back) Assert.That(strip.Count, Is.EqualTo(5), "cut at " + cut);
            }
        }

        [Test]
        public void Contour_APassAfterABrokenOne_IsWhole()
        {
            File.WriteAllText(Path.Combine(dir, "Contour.txt"), "$Contour\r\n3\r\n1,1,0\r\n2,2");
            ContourFiles.Append(dir, new[] { new List<vec3> { new vec3(7, 7, 0), new vec3(8, 8, 0) } });

            List<List<vec3>> passes = ContourFiles.Load(dir);

            Assert.That(passes[passes.Count - 1].Count, Is.EqualTo(2));
            Assert.That(passes[passes.Count - 1][0].easting, Is.EqualTo(7));
        }

        [Test]
        public void TheMinuteSave_AlsoWritesAMovedLineAndTheStripBeingPainted()
        {
            string gl = Source("GPS/Forms/OpenGL.Designer.cs");
            int cut = gl.IndexOf("CutForSaving(j)", StringComparison.Ordinal);
            Assert.That(cut, Is.GreaterThan(0));
            Assert.That(gl.IndexOf("FileSaveSections();", cut, StringComparison.Ordinal), Is.GreaterThan(cut));
            Assert.That(gl, Does.Contain("if (trk.HasUnsavedNudge) FileSaveTracks();"));
        }

        [Test]
        public void ABoundaryCutOffWhileDriven_IsThereAgain_UntilItIsFinished()
        {
            Assert.That(BoundaryDraftFiles.Load(dir), Is.Empty);
            BoundaryDraftFiles.Save(dir, new List<vec3> { new vec3(1.5, 2.25, 0.5), new vec3(-3, 4, 0) });

            List<vec3> back = BoundaryDraftFiles.Load(dir);
            Assert.That(back.Count, Is.EqualTo(2));
            Assert.That(back[0].northing, Is.EqualTo(2.25));
            Assert.That(back[1].easting, Is.EqualTo(-3));

            BoundaryDraftFiles.Save(dir, new List<vec3>());
            Assert.That(BoundaryDraftFiles.Load(dir), Is.Empty);
        }

        [Test]
        public void AFieldClosedWhileItsBoundaryIsRecorded_KeepsThePointsAndTakesNoneIntoTheNext()
        {
            Assert.That(Source("GPS/Forms/Controls.Designer.cs"), Does.Match(@"field data before closing\s+SaveBoundaryDraft\(\);"));
            string main = Source("GPS/Forms/FormGPS.cs");
            Assert.That(main.Substring(main.IndexOf("public void JobClose()", StringComparison.Ordinal)), Does.Contain("EndBoundaryRecording();"));
        }

        [Test]
        public void Contour_NoHeader_IsReadNotThrown()
        {
            File.WriteAllText(Path.Combine(dir, "Contour.txt"), "2\r\n1,1,0\r\n2,2,0\r\n");

            Assert.That(ContourFiles.Load(dir).Count, Is.EqualTo(1));
        }

        [Test]
        public void Sections_APatchCutShort_IsLeftOut_NotDrawnToTheOrigin()
        {
            // a whole patch (colour + 4 points), then one cut short by the power: 5 lines said, 2 written
            File.WriteAllText(Path.Combine(dir, "Sections.txt"),
                "5\r\n27,151,160\r\n100,100,0\r\n101,100,0\r\n100,101,0\r\n101,101,0\r\n"
                + "5\r\n27,151,160\r\n200,200,0\r\n");

            var patches = SectionsFiles.Load(dir);

            Assert.That(patches.Count, Is.EqualTo(1));
            Assert.That(patches[0].Count, Is.EqualTo(5));
        }
    }
}
