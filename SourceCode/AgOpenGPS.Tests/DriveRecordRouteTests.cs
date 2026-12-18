using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    // the drive recording with the field plan's route columns (a simulated job looked at afterwards)
    public class DriveRecordRouteTests
    {
        [Test]
        public void TheRouteColumnsAreWrittenAndReadBack()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aog_rec_" + Guid.NewGuid().ToString("N"));
            var rec = new CDriveRecorder();
            try
            {
                rec.Start(folder, "sim_");
                Assert.That(Path.GetFileName(rec.FilePath), Does.StartWith("sim_"));
                Assert.That(rec.Folder, Is.EqualTo(folder));
                rec.Write(new DriveRecord
                {
                    T = 1,
                    East = 10,
                    North = 20,
                    FixQuality = 4,
                    SpeedKmh = 9,
                    Method = "Route",
                    WheelbaseM = 3,
                    WheelDeg = 2,
                    AimDeg = 2,
                    SentDeg = 2,
                    OffLineCm = 5,
                    GpsHeadingDeg = 90,
                    RouteOffCm = -12.3,
                    RouteIndex = 42,
                    RouteWork = "work",
                    RouteToChangeM = 17.25,
                    ToolEast = 11.5,
                    ToolNorth = 19.5,
                    Sections = "1101"
                });
                // not on a route: the route columns empty
                rec.Write(new DriveRecord
                {
                    T = 2,
                    Method = "Route"
                });
                rec.Stop();
                Assert.That(rec.Folder, Is.Null);

                List<DriveRecord> back = CDriveRecorder.Read(rec.FilePath);
                Assert.That(back.Count, Is.EqualTo(2));
                Assert.That(back[0].RouteOffCm, Is.EqualTo(-12.3).Within(1e-9));
                Assert.That(back[0].RouteIndex, Is.EqualTo(42));
                Assert.That(back[0].RouteWork, Is.EqualTo("work"));
                Assert.That(back[0].RouteToChangeM, Is.EqualTo(17.25).Within(1e-9));
                Assert.That(back[0].ToolEast, Is.EqualTo(11.5).Within(1e-9));
                Assert.That(back[0].ToolNorth, Is.EqualTo(19.5).Within(1e-9));
                Assert.That(back[0].Sections, Is.EqualTo("1101"));
                Assert.That(back[1].RouteIndex, Is.EqualTo(-1));
                Assert.That(double.IsNaN(back[1].RouteOffCm));
                Assert.That(back[1].RouteWork, Is.EqualTo(""));
            }
            finally
            {
                rec.Stop();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void AnOlderRecordingWithoutTheRouteStillReads()
        {
            DriveRecord r = DriveRecord.Parse("1.000;10.000;20.000;4;0.0;9.00;0;90.000;;;;2.00;2.00;2.00;5.0;1;Hybrid;3.00;");
            Assert.That(r, Is.Not.Null);
            Assert.That(r.RouteIndex, Is.EqualTo(-1));
            Assert.That(double.IsNaN(r.RouteOffCm));
            Assert.That(r.Sections, Is.EqualTo(""));
            Assert.That(double.IsNaN(r.SmoothEastCm));
            Assert.That(r.Good, Is.EqualTo(-1));
            Assert.That(r.Held, Is.EqualTo(-1));
        }

        [Test]
        public void TheSmoothingAndGoodDataColumnsAreWrittenAndReadBack()
        {
            Assert.That(DriveRecord.Header, Does.EndWith(";smoothCm;smoothEastCm;smoothNorthCm;good;held"));
            var r = new DriveRecord { T = 1, Method = "Hybrid", SmoothCm = 5, SmoothEastCm = 3, SmoothNorthCm = -4, Good = 0, Held = 1 };
            DriveRecord back = DriveRecord.Parse(r.ToLine());
            Assert.That(back.SmoothCm, Is.EqualTo(5).Within(1e-9));
            Assert.That(back.SmoothEastCm, Is.EqualTo(3).Within(1e-9));
            Assert.That(back.SmoothNorthCm, Is.EqualTo(-4).Within(1e-9));
            Assert.That(back.Good, Is.EqualTo(0));
            Assert.That(back.Held, Is.EqualTo(1));
            Assert.That(r.ToLine().Split(';').Length, Is.EqualTo(DriveRecord.Header.Split(';').Length));
            // a recording from before these columns (up to smoothCm) still reads
            string older = string.Join(";", r.ToLine().Split(';'), 0, 27);
            DriveRecord old = DriveRecord.Parse(older);
            Assert.That(old.SmoothCm, Is.EqualTo(5).Within(1e-9));
            Assert.That(double.IsNaN(old.SmoothNorthCm));
            Assert.That(old.Good, Is.EqualTo(-1));
        }
    }
}
