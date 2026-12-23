using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgOpenGPS.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    [TestFixture]
    public class FlagAndPathFileTests
    {
        private string dir;

        [SetUp]
        public void MakeFolder()
        {
            dir = Path.Combine(Path.GetTempPath(), "aog-flag-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }

        [TearDown]
        public void RemoveFolder()
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        [Test]
        public void AFlagsNoteWithCommas_IsReadBackWhole()
        {
            FlagsFiles.Save(dir, new List<CFlag> { new CFlag(47, 19, 1, 2, 0.5, 1, 1, "stone, big, left side") });
            Assert.That(FlagsFiles.Load(dir).Single().notes, Is.EqualTo("stone, big, left side"));
        }

        [Test]
        public void ANoteWithLineBreaks_DoesNotLoseTheFlagsAfterIt()
        {
            FlagsFiles.Save(dir, new List<CFlag>
            {
                new CFlag(47, 19, 1, 2, 0, 0, 1, "well\r\ndeep"),
                new CFlag(47.1, 19, 3, 4, 0, 0, 2, "post")
            });
            Assert.That(FlagsFiles.Load(dir).Select(f => f.notes), Is.EqualTo(new[] { "well deep", "post" }));
        }

        [Test]
        public void OneBrokenFlag_DoesNotLoseTheOthers()
        {
            File.WriteAllLines(Path.Combine(dir, "Flags.txt"), new[]
                { "$Flags", "2", "47,x,1,2,0,0,1,bad", "47.1,19,3,4,0,1,2,good" });
            Assert.That(FlagsFiles.Load(dir).Select(f => f.notes), Is.EqualTo(new[] { "good" }));
        }

        [Test]
        public void OneBrokenPointOfARecordedPath_DoesNotLoseThePath()
        {
            File.WriteAllLines(Path.Combine(dir, "RecPath.txt"), new[]
                { "$RecPath", "3", "1,1,0,5,True", "2,,0,5,Tr", "3,3,0,5,False" });
            Assert.That(RecPathFiles.Load(dir).Select(p => p.easting), Is.EqualTo(new[] { 1.0, 3.0 }));
        }
    }
}
