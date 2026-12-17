using AgLibrary.Gnss;
using NUnit.Framework;
using System.Collections.Generic;
using System.Text;

namespace AgLibrary.Tests.Gnss
{
    /// <summary>
    /// A stray 0xD3 or 0xB5 0x62 (a broken frame) with a believable length must not hold back the NMEA behind it
    /// until a kilobyte or more has come.
    /// </summary>
    public class StraySyncByteTests
    {
        private const string Gga = "$GPGGA,123519,4807.038,N,01131.000,E,4,08,0.9,545.4,M,46.9,M,1.0,0000*47\r\n";

        [Test]
        public void AStrayRtcmPreambleDoesNotHoldTheNmea()
        {
            var f = new Rtcm3Frames();
            var frames = new List<byte[]>();
            var text = new List<byte>();
            var data = new List<byte> { 0xD3, 0x03, 0xF0 };   // claims 1008 bytes
            data.AddRange(Encoding.ASCII.GetBytes(Gga));
            f.Feed(data.ToArray(), data.Count, frames, text);
            Assert.That(Encoding.ASCII.GetString(text.ToArray()), Does.Contain("$GPGGA"));
            Assert.That(frames, Is.Empty);
        }

        [Test]
        public void AStrayUbxSyncDoesNotHoldTheNmea()
        {
            var f = new Rtcm3Frames();
            var frames = new List<byte[]>();
            var text = new List<byte>();
            var data = new List<byte> { 0xB5, 0x62, 0x02, 0x15, 0x00, 0x10 };   // claims 4096 bytes
            data.AddRange(Encoding.ASCII.GetBytes(Gga));
            f.Feed(data.ToArray(), data.Count, frames, text);
            Assert.That(Encoding.ASCII.GetString(text.ToArray()), Does.Contain("$GPGGA"));
        }

        [Test]
        public void ARealFrameInPiecesStillComesWhole()
        {
            var f = new Rtcm3Frames();
            var frames = new List<byte[]>();
            var text = new List<byte>();
            byte[] payload = new byte[300];
            for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i * 7);
            byte[] frame = Rtcm3Frames.WrapUbx(0x02, 0x15, payload);
            f.Feed(frame, 100, frames, text);
            Assert.That(frames, Is.Empty);
            byte[] rest = new byte[frame.Length - 100];
            System.Array.Copy(frame, 100, rest, 0, rest.Length);
            var data = new List<byte>(rest);
            data.AddRange(Encoding.ASCII.GetBytes(Gga));
            f.Feed(data.ToArray(), data.Count, frames, text);
            Assert.That(frames.Count, Is.EqualTo(1));
            Assert.That(Encoding.ASCII.GetString(text.ToArray()), Is.EqualTo(Gga));
        }
    }
}
