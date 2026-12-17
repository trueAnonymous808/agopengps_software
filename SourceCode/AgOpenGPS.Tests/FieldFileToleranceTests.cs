using System;
using System.Collections.Generic;
using System.IO;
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
        public void Contour_ABrokenTail_KeepsTheWholePassesBeforeIt()
        {
            File.WriteAllText(Path.Combine(dir, "Contour.txt"),
                "$Contour\r\n3\r\n1,1,0\r\n2,2,0\r\n3,3,0\r\n\0\0\0garbage\r\n");

            var passes = ContourFiles.Load(dir);

            Assert.That(passes.Count, Is.EqualTo(1));
            Assert.That(passes[0].Count, Is.EqualTo(3));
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
