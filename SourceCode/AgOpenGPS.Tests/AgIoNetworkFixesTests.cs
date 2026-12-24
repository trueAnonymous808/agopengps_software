using NUnit.Framework;
using System;
using System.IO;

namespace AgOpenGPS.Tests
{
    // Firmware interface review (network, update, GNSS transport), AgIO wiring: the parts of a large raw frame and the
    // NMEA cleaning on the module's UDP stream, the radio / serial pass-through through a paced queue, receiver commands
    // never inside a correction frame, and the network update checking what runs afterwards. The logic itself is
    // tested in AgLibrary.Tests / AgLibrary.Ntrip.Tests.
    public class AgIoNetworkFixesTests
    {
        private static string Src(string relative)
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "GPS", "Forms", "FormGPS.cs"))) dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "the source folder was not found above the test assembly");
            return File.ReadAllText(Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar)));
        }

        private static string Body(string source, string signature)
        {
            int at = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), signature + " not found");
            int open = source.IndexOf('{', at);
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}' && --depth == 0) return source.Substring(at, i - at + 1);
            }
            throw new AssertionException("no end of " + signature);
        }

        // a pulled plug: every port that was in use is opened again, on a new port object (the old one keeps the port taken)
        [Test]
        public void SerialPorts_AfterAPulledPlug_AreAllOpenedAgain_TheCorrectionsPortToo()
        {
            string body = Body(Src("AgIO/Source/Forms/FormLoop.cs"), "private void ReconnectSerialPorts()");
            foreach (string port in new[] { "spGPS", "spIMU", "spSteerModule", "spMachineModule", "spRtcm" })
                Assert.That(body, Does.Contain(port + " = LetGo(" + port + ");"), port);
            Assert.That(body, Does.Contain("OpenRtcmPort();"));
            Assert.That(body.IndexOf("LetGo(", StringComparison.Ordinal), Is.LessThan(body.IndexOf("OpenGPSPort", StringComparison.Ordinal)));
        }

        [Test]
        public void UdpStream_TheRestOfAFrameGoesToTheFrameParser_BeforeAnythingElse()
        {
            string body = Body(Src("AgIO/Source/Forms/UDP.designer.cs"), "private void ReceiveFromUDP(byte[] data)");
            int waiting = body.IndexOf("udpGpsFrames.Waiting && !AgLibrary.Gnss.Rtcm3Frames.IsWholePgn(data)", StringComparison.Ordinal);
            Assert.That(waiting, Is.GreaterThan(0));
            Assert.That(waiting, Is.LessThan(body.IndexOf("data[0] == 0x80 && data[1] == 0x81", StringComparison.Ordinal)));
        }

        [Test]
        public void UdpStream_OnlyWholeLinesGoToTheNmeaParser()
        {
            string body = Body(Src("AgIO/Source/Forms/SerialComm.Designer.cs"), "private void ReceiveGpsBinaryUdp(byte[] data)");
            Assert.That(body, Does.Contain("udpGpsText.Take(text)"));
            Assert.That(body, Does.Not.Contain("Encoding.ASCII.GetString(text.ToArray())"));
        }

        [Test]
        public void RadioPassThrough_PacedQueueNoHeldTail()
        {
            string src = Src("AgIO/Source/Forms/NTRIPComm.Designer.cs");
            Assert.That(Body(src, "private void NtripPort_DataReceived("), Does.Not.Contain("< 32"));
            string add = Body(src, "public void OnAddMessage(byte[] data)");
            Assert.That(add, Does.Contain("radioQueue.Enqueue(RtcmQueue.Opaque, data)"));
            Assert.That(add, Does.Not.Contain("SendNTRIP(data)"));
            Assert.That(Body(src, "private void RadioPumpTimer_Tick("), Does.Contain("radioQueue.TryDequeue(out byte[] chunk)"));
            Assert.That(Body(src, "public void SendNTRIP(byte[] data)"), Does.Contain("SendNtripDatagram(data)"));
        }

        [Test]
        public void ReceiverCommands_WaitForTheEndOfACorrectionFrame()
        {
            Assert.That(Body(Src("AgIO/Source/Forms/UDP.designer.cs"), "public void SendNtripDatagram(byte[] data)"),
                Does.Contain("gps1CommandGate.Corrections(data, SendNtripDatagramNow)"));
            Assert.That(Body(Src("AgIO/Source/Forms/FormLoop.Configurator.cs"), "public bool SendToReceiver(int port, byte[] data)"),
                Does.Contain("gps1CommandGate.Command("));
            Assert.That(Src("AgIO/Source/Forms/FormLoop.cs"), Does.Contain("commandGateTimer.Tick += (s, ev) => gps1CommandGate.Poll();"));   // a 100 ms tick (recheck A4)
        }

        [Test]
        public void NetworkUpdate_TheSameModuleIsAskedAndTheFirmwareCompared()
        {
            string body = Body(Src("AgIO/Source/Forms/FormConfigurator.cs"), "private async Task NetFlash()");
            Assert.That(body, Does.Contain("NetFirmwareUpdater.EmbeddedName(hex)"));
            Assert.That(body, Does.Contain("netUpdater.Query(1000, module)"));
            Assert.That(body, Does.Contain("NetFirmwareUpdater.RunsSentFirmware(after, sentName)"));
        }
        [Test]
        public void CommandGate_PolledOften_AndResetWhenACorrectionQueueIsCleared()
        {
            // a command held for a frame that never ends goes within MaxHoldMs (300) + one 100 ms tick, not 1-2 s later
            string loop = Src("AgIO/Source/Forms/FormLoop.cs");
            Assert.That(loop, Does.Contain("commandGateTimer = new Timer { Interval = 100 };"));
            Assert.That(loop, Does.Contain("commandGateTimer.Tick += (s, ev) => gps1CommandGate.Poll();"));
            Assert.That(loop, Does.Contain("commandGateTimer?.Stop();"));
            Assert.That(Src("AgIO/Source/Forms/FormLoop.Configurator.cs"), Does.Contain("public void CorrectionStreamCut() => gps1CommandGate.Reset();"));
            // every clear of a correction queue (the rest of a frame may be in it)
            string legacy = Src("AgIO/Source/Classes/LegacyNtripClient.cs");
            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(legacy, @"rawTrip\.Clear\(\);\s*mf\.CorrectionStreamCut\(\);\s*Log\.EventWriter"), "Stop");
            Assert.That(legacy, Does.Contain("{ rawTrip.Clear(); mf.CorrectionStreamCut(); }"));
            string host = Src("AgIO/Source/Forms/NtripHost.cs");
            Assert.That(System.Text.RegularExpressions.Regex.Matches(host, @"mf\.CorrectionStreamCut\(\);").Count, Is.EqualTo(2));
            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(Src("AgIO/Source/Forms/NTRIPComm.Designer.cs"), @"radioQueue\.Clear\(\);\s*CorrectionStreamCut\(\);"));
        }
    }
}
