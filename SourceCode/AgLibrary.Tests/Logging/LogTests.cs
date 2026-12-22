using AgLibrary.Logging;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace AgLibrary.Tests.Logging
{
    [NonParallelizable]
    public class LogTests
    {
        private string file;

        [SetUp]
        public void Start()
        {
            file = Path.Combine(Path.GetTempPath(), "aog-log-" + Guid.NewGuid().ToString("N") + ".txt");
            Log.sbEvents.Clear();
        }

        [TearDown]
        public void Clean()
        {
            Log.CheckLogSize("");   // nothing more is written
            Log.sbEvents.Clear();
            if (File.Exists(file)) File.Delete(file);
        }

        [Test]
        public void ALockedLogFile_LosesNoLine_AndKeepsTheirOrder()
        {
            Log.CheckLogSize(file);
            Log.EventWriter("first");
            using (new FileStream(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) Log.FileSaveSystemEvents();
            Log.EventWriter("second");
            Log.FileSaveSystemEvents();

            string[] lines = File.ReadAllLines(file);
            Assert.That(lines.Length, Is.EqualTo(2));
            Assert.That(lines[0], Does.EndWith("first"));
            Assert.That(lines[1], Does.EndWith("second"));
        }

        [Test]
        public void SeveralDaysOfWorkStayInTheLog_AndTheNewestLinesAreKept()
        {
            File.WriteAllLines(file, Enumerable.Range(1, 5000).Select(i => "line " + i));
            Log.CheckLogSize(file);

            string[] lines = File.ReadAllLines(file);
            Assert.That(lines.Length, Is.EqualTo(3000));
            Assert.That(lines.Last(), Is.EqualTo("line 5000"));
        }
    }
}
