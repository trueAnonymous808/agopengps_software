using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using AgOpenGPS.Core;
using AgOpenGPS.Core.Models;
using AgOpenGPS.IO;
using AgOpenGPS.Protocols.ISOBUS;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    // Findings of the review of the whole program: imports, AgShare, field copying, windows.
    public class WholeProgramTests
    {
        private static string Src(string relative)
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "GPS", "Forms", "FormGPS.cs"))) dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "the source folder was not found above the test assembly");
            return File.ReadAllText(Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar)));
        }

        private string dir;

        [SetUp]
        public void MakeFolder()
        {
            dir = Path.Combine(Path.GetTempPath(), "aog-whole-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }

        [TearDown]
        public void RemoveFolder() => Directory.Delete(dir, true);

        // ---- KML ----

        [Test]
        public void Kml_OnOneLine_WithAPrefix_AndTwoOutlines_IsRead()
        {
            const string kml = "<kml:kml><kml:Point><kml:coordinates>19.0,47.0,0</kml:coordinates></kml:Point>"
                + "<kml:coordinates>19.0,47.0,0 19.01,47.0,0 19.01,47.01,0 19.0,47.0,0</kml:coordinates>"
                + "<kml:coordinates>\n\t19.001,47.001\n\t19.002,47.001 rubbish 19.002,47.002 19.001,47.002\n</kml:coordinates></kml:kml>";
            List<List<Wgs84>> rings = KmlFiles.ParseRings(kml);
            Assert.That(rings.Select(r => r.Count), Is.EqualTo(new[] { 3, 4 }), "the point is no outline, the closing point is left out");
            Assert.That(rings[0][1].Longitude, Is.EqualTo(19.01).Within(1e-9));
            Assert.That(rings[0][1].Latitude, Is.EqualTo(47.0).Within(1e-9));
        }

        [Test]
        public void Kml_WithoutAnOutline_GivesNone()
        {
            Assert.That(KmlFiles.ParseRings(""), Is.Empty);
            Assert.That(KmlFiles.ParseRings("<coordinates>19,47 19.1,47</coordinates>"), Is.Empty);
            Assert.That(KmlFiles.ParseRings("<coordinates>500,47 19.1,470 19,47.1</coordinates>"), Is.Empty);
        }

        // ---- ISOXML ----

        private ApplicationModel Model()
        {
            var model = new ApplicationModel(new DirectoryInfo(dir));
            model.LocalPlane = new LocalPlane(new Wgs84(47, 19), new SharedFieldProperties());
            return model;
        }

        private static XmlNodeList Parts(string inner)
        {
            var doc = new XmlDocument();
            doc.LoadXml("<PFD>" + inner + "</PFD>");
            return doc.DocumentElement.ChildNodes;
        }

        private static string Pnt(string lat, string lon) => "<PNT A=\"2\" C=\"" + lat + "\" D=\"" + lon + "\"/>";
        private static readonly string Square = Pnt("47", "19") + Pnt("47", "19.01") + Pnt("47.01", "19.01") + Pnt("47.01", "19");
        private static readonly string Small = Pnt("47.004", "19.004") + Pnt("47.004", "19.005") + Pnt("47.005", "19.005");

        [Test]
        public void IsoXml_AHoleInTheField_IsAnInnerBoundary()
        {
            List<CBoundaryList> b = IsoXmlParserHelpers.ParseBoundaries(
                Parts("<PLN A=\"1\"><LSG A=\"1\">" + Square + "</LSG><LSG A=\"2\">" + Small + "</LSG></PLN>"), Model());
            Assert.That(b.Select(x => x.fenceLine.Count), Is.EqualTo(new[] { 4, 3 }));
        }

        [Test]
        public void IsoXml_AnOutlineWithoutPoints_IsNoField()
        {
            List<CBoundaryList> b = IsoXmlParserHelpers.ParseBoundaries(
                Parts("<PLN A=\"1\"><LSG A=\"1\">" + Pnt("47", "19") + "</LSG></PLN><PLN A=\"1\"><LSG A=\"1\">" + Square + "</LSG></PLN>"), Model());
            Assert.That(b.Single().fenceLine.Count, Is.EqualTo(4));
        }

        [Test]
        public void IsoXml_APlusLine_TakesItsHeading_AndAnUnreadablePointGivesNoLine()
        {
            List<CTrk> t = IsoXmlParserHelpers.ParseAllGuidanceLines(Parts(
                "<GGP><GPN B=\"plus\" C=\"2\" G=\"90\"><LSG A=\"5\">" + Pnt("47.001", "19.001") + "</LSG></GPN></GGP>"
                + "<GGP><GPN B=\"bad\" C=\"1\"><LSG A=\"5\">" + Pnt("47.001", "19.001") + Pnt("x", "19.002") + "</LSG></GPN></GGP>"), Model());
            Assert.That(t.Single().name, Is.EqualTo("plus"));
            Assert.That(t[0].heading, Is.EqualTo(Math.PI / 2).Within(1e-9));
            Assert.That(t[0].ptB.easting - t[0].ptA.easting, Is.EqualTo(100).Within(1e-6));
            Assert.That(t[0].ptB.northing, Is.EqualTo(t[0].ptA.northing).Within(1e-6));
        }

        // ---- heading ----

        [Test]
        public void HeadingStep_NeverLooksBackAtAnEmptyPosition()
        {
            var steps = new vecFix2Fix[10];
            for (int i = 0; i < 3; i++) steps[i] = new vecFix2Fix(500, 300 - 0.05 * i, 0, 1);
            int step = FormGPS.HeadingStep(steps, new vec2(500, 300.05), 0.25, out double d2);
            Assert.That(step, Is.EqualTo(2));
            Assert.That(d2, Is.LessThan(0.125), "not far enough yet: no heading is made");

            step = FormGPS.HeadingStep(steps, new vec2(500, 300.6), 0.25, out d2);
            Assert.That(step, Is.EqualTo(0));
            Assert.That(d2, Is.EqualTo(0.36).Within(1e-9));
        }

        // ---- support bundle ----

        [Test]
        public void SupportBundle_HasNoAgShareKey()
        {
            const string before = "<setting name=\"AgShareApiKey\" serializeAs=\"String\">\n  <value>", after = "</value></setting><setting name=\"other\"><value>kept</value></setting>";
            Assert.That(FormGPS.WithoutKeys(before + "secret-1" + after), Is.EqualTo(before + after));
        }

        [TestCase("FileSaveTracks()")]
        [TestCase("FileSaveFlags()")]
        [TestCase("FileSaveTram()")]
        [TestCase("FileSaveHeadland()")]
        [TestCase("FileSaveHeadLines()")]
        [TestCase("FileSaveBoundary()")]
        public void AWindowClosedAfterTheField_DoesNotWriteItsFilesOver(string method)
        {
            string source = Src("GPS/Forms/SaveOpen.Designer.cs").Replace("\r\n", "\n");
            Assert.That(source, Does.Contain("public void " + method + "\n        {\n            if (NoFieldFiles) return;"));
        }

        [Test]
        public void CloseFieldHotkey_WaitsForTheOpenWindows()
        {
            string source = Src("GPS/Forms/UDPComm.Designer.cs");
            int key = source.IndexOf("hotkeys[2]", StringComparison.Ordinal);
            int check = source.IndexOf("gsCloseAllWindowsFirst", key, StringComparison.Ordinal);
            Assert.That(check, Is.GreaterThan(key));
            Assert.That(check, Is.LessThan(source.IndexOf("FileSaveEverythingBeforeClosingField()", key, StringComparison.Ordinal)));
        }

        [Test]
        public void ClosingAField_LeavesNothingOfItForTheNextOne()
        {
            string source = Src("GPS/Forms/FormGPS.cs");
            int from = source.IndexOf("public void JobClose()", StringComparison.Ordinal);
            string body = source.Substring(from, source.IndexOf("public void FieldMenuButtonEnableDisable", from, StringComparison.Ordinal) - from);
            Assert.That(body, Does.Contain("recPath.isRecordOn = false;"));
            Assert.That(body, Does.Contain("btnPathRecordStop.Enabled = true;"));
            Assert.That(body, Does.Contain("flagNumberPicked = 0;"));
            Assert.That(body, Does.Contain("worldGrid.gridRotation = 0;"));
        }

        [TestCase("3,1,0", "3,1,0")]
        [TestCase("", "0,1,2,3,4,5,6,7")]
        [TestCase(null, "0,1,2,3,4,5,6,7")]
        [TestCase("2,x,9,2,5", "2,5")]
        public void ButtonOrder_DamagedSetting_StillGivesButtons(string setting, string expected)
        {
            Assert.That(string.Join(",", AgOpenGPS.IO.FileIoUtils.ParseButtonOrder(setting)), Is.EqualTo(expected));
        }

        // ---- turns ----

        [TestCase(0, 0, 50)]
        [TestCase(Math.PI / 2, 50, 0)]
        public void Dubins_StraightAheadAlongAnAxis_IsTheStraightWay(double heading, double east, double north)
        {
            double radius = CDubins.turningRadius;
            try
            {
                CDubins.turningRadius = 8;
                List<vec3> path = new CDubins().GenerateDubins(new vec3(0, 0, heading), new vec3(east, north, heading));
                Assert.That(path.Count, Is.GreaterThan(10));
                double length = 0;
                for (int i = 1; i < path.Count; i++) length += glm.Distance(path[i - 1], path[i]);
                Assert.That(length, Is.EqualTo(50).Within(1));
            }
            finally
            {
                CDubins.turningRadius = radius;
            }
        }

        // ---- implement profiles ----

        [Test]
        public void ToolTunes_FollowARenamedProfile()
        {
            var map = new Dictionary<string, string> { ["seeder"] = "a", ["plough"] = "b" };
            ToolTunes.SetOwnTool(map, "seeder");
            ToolTunes.Rename(map, "seeder", "drill");
            Assert.That(map.ContainsKey("seeder"), Is.False);
            Assert.That(map["drill"], Is.EqualTo("a"));
            Assert.That(map["plough"], Is.EqualTo("b"));
            Assert.That(ToolTunes.OwnTool(map), Is.EqualTo("drill"));
        }

        // ---- AgShare ----

        [Test]
        public void AgShare_ChangesMadeHereSinceTheLastSync_AreSeen()
        {
            Guid id = Guid.NewGuid();
            var fence = new CBoundaryList();
            foreach (var p in new[] { (0, 0), (0, 100), (100, 100), (100, 0) }) fence.fenceLine.Add(new vec3(p.Item1, p.Item2, 0));
            BoundaryFiles.Save(dir, new List<CBoundaryList> { fence });
            var line = new CTrk { name = "AB 1", mode = TrackMode.AB, ptA = new vec2(0, 0), ptB = new vec2(0, 100), isVisible = true };
            TrackFiles.Save(dir, new List<CTrk> { line });

            Assert.That(AgShareUploader.HasLocalChanges(dir, id), Is.False, "never the same as in the cloud: nothing to compare with");
            AgShareSyncStore.Save(dir, AgShareUploader.LocalState(dir, id));
            Assert.That(AgShareUploader.HasLocalChanges(dir, id), Is.False);
            Assert.That(AgShareUploader.HasLocalChanges(dir, Guid.NewGuid()), Is.False, "another field's state");

            var second = new CTrk { name = "AB 2", mode = TrackMode.AB, ptA = new vec2(5, 0), ptB = new vec2(5, 100), isVisible = true };
            TrackFiles.Save(dir, new List<CTrk> { line, second });
            Assert.That(AgShareUploader.HasLocalChanges(dir, id), Is.True, "a new line");
            TrackFiles.Save(dir, new List<CTrk> { second });
            Assert.That(AgShareUploader.HasLocalChanges(dir, id), Is.True, "one line in the place of another");
        }

        [Test]
        public void AgShare_AFieldNameThatCannotBeAFolder_GetsOneThatCan()
        {
            Assert.That(AgShareDownloader.FolderName("North 1/2: wheat? "), Is.EqualTo("North 12 wheat"));
            Assert.That(AgShareDownloader.FolderName(".."), Is.EqualTo("AgShare"), "never outside the fields folder");
            Assert.That(AgShareDownloader.FolderName("Home"), Is.EqualTo("Home"));
        }

        [Test]
        public void AgShare_TheOpenFieldIsClosedBeforeTheDownload_AndCancelNeverUploads()
        {
            string open = Src("GPS/Forms/Field/FormAgShareDownloader.cs");
            Assert.That(open.IndexOf("FileSaveEverythingBeforeClosingField", StringComparison.Ordinal),
                Is.LessThan(open.IndexOf("DownloadAndSaveAsync(selected.Id", StringComparison.Ordinal)));
            string up = Src("GPS/Forms/Field/FormAgShareUploader.cs");
            Assert.That(up, Does.Not.Contain("// Invalid agshare.txt, use cloud ID"));
        }

        // ---- a line build that was cancelled ----

        [Test]
        public void ALineBuildCancelledBeforeItBegan_DoesNotEndTheNextOne()
        {
            var cancelled = System.Threading.Tasks.Task.FromCanceled<int>(new System.Threading.CancellationToken(true));
            var failed = System.Threading.Tasks.Task.FromException(new InvalidOperationException());
            Assert.That(async () => await cancelled, Throws.InstanceOf<OperationCanceledException>());
            Assert.That(async () => await CABCurve.Ended(cancelled), Throws.Nothing);
            Assert.That(async () => await CABCurve.Ended(failed), Throws.Nothing);
            Assert.That(async () => await CABCurve.Ended(null), Throws.Nothing);

            string source = Src("GPS/Classes/CABCurve.cs");
            Assert.That(source, Does.Contain("await Ended(build);"));
            Assert.That(source, Does.Not.Contain("if (build != null) await build;"));
            Assert.That(source, Does.Not.Contain("if (buildList != null)"));
        }

        // ---- wiring ----

        [Test]
        public void SteerWizard_KeepsTheRollAxis_AndPutsTheUsersGainBack()
        {
            string wiz = Src("GPS/Forms/Settings/FormSteerWiz.cs");
            Assert.That(wiz, Does.Contain("sett |= Properties.VehicleSettings.Default.setArdSteer_setting1 & ~7;"));
            Assert.That(wiz, Does.Contain("RestoreGain();   // closed on the minimum gain page"));
        }

        [Test]
        public void SmoothedCurve_IsDrivenAtOnce_AndTheNewestUpdateOnTheStickIsTaken()
        {
            Assert.That(Src("GPS/Classes/CABCurve.cs"), Does.Contain("isCurveValid = false;   // the line driven is made again from the smoothed one"));
            Assert.That(Src("Updater/Services/UsbUpdateService.cs"), Does.Contain("!parsed.IsNewerThan(bestParsed)"));
        }

        [Test]
        public void CopyingAField_ReadsTheOldOneBeforeMakingTheNew()
        {
            string s = Src("GPS/Forms/Field/FormFieldExisting.cs");
            Assert.That(s.IndexOf("startFix = reader.ReadLine();", StringComparison.Ordinal),
                Is.LessThan(s.IndexOf("Directory.CreateDirectory(directoryName)", StringComparison.Ordinal)));
        }
    }
}
