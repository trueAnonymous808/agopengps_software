using AgLibrary.Gnss;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AgLibrary.Tests.Gnss
{
    /// <summary>
    /// The GPS module's UDP stream in AgIO: a large raw frame comes in several datagrams (the module's Ethernet sends at
    /// most 2048 bytes in one), the parts in between are not PGNs or NMEA; the bytes of a broken frame must not reach
    /// the NMEA parser, where a '$' in them joined the next PANDA into one sentence with a bad checksum.
    /// </summary>
    public class UdpGnssStreamTests
    {
        private const string Panda = "$PANDA,123519.00,4807.0381,N,01131.0001,E,4,12,0.9,545.4,1.0,0.0,271.5,0.2,1.3,0.0,0.0*5A\r\n";

        private static byte[] Rawx(int signals)
        {
            var payload = new byte[16 + 32 * signals];
            for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i * 37 + 11);
            payload[100 % payload.Length] = (byte)'$';   // a '$' inside the binary data
            return Rtcm3Frames.WrapUbx(0x02, 0x15, payload);
        }

        [Test]
        public void LineFilter_PassesWholeLines()
        {
            var filter = new NmeaLineFilter();
            string got = filter.Take(Encoding.ASCII.GetBytes(Panda + Panda).ToList());
            Assert.That(got, Is.EqualTo(Panda + Panda));
        }

        [Test]
        public void LineFilter_DropsBinaryAndKeepsTheLineAfterIt()
        {
            var filter = new NmeaLineFilter();
            var text = new List<byte> { 0x01, 0x24, 0x41, 0x42, 0x90, 0x10, (byte)'$', (byte)'X', 0xFF };   // "$AB" then binary, "$X" then binary
            text.AddRange(Encoding.ASCII.GetBytes(Panda));
            Assert.That(filter.Take(text), Is.EqualTo(Panda));
        }

        [Test]
        public void LineFilter_LineAcrossTwoCalls()
        {
            var filter = new NmeaLineFilter();
            byte[] p = Encoding.ASCII.GetBytes(Panda);
            Assert.That(filter.Take(p.Take(30).ToList()), Is.EqualTo(""));
            Assert.That(filter.Take(p.Skip(30).ToList()), Is.EqualTo(Panda));
        }

        [Test]
        public void LineFilter_UnicoreLogsAndCrOnly()
        {
            var filter = new NmeaLineFilter();
            string got = filter.Take(Encoding.ASCII.GetBytes("#VERSIONA,97,GPS;\r$GNGGA,1*00\r").ToList());
            Assert.That(got, Is.EqualTo("#VERSIONA,97,GPS;\r\n$GNGGA,1*00\r\n"));
        }

        [Test]
        public void LineFilter_ARunawayLineIsDropped()
        {
            var filter = new NmeaLineFilter();
            string got = filter.Take(Encoding.ASCII.GetBytes("$" + new string('A', 3000) + "\r\n" + Panda).ToList());
            Assert.That(got, Is.EqualTo(Panda));
        }

        [Test]
        public void ABigFrameInTwoDatagrams_IsJoinedAndTheNmeaStaysClean()
        {
            byte[] frame = Rawx(100);   // 3224 bytes
            var frames = new List<byte[]>();
            var text = new List<byte>();
            var parser = new Rtcm3Frames();
            var filter = new NmeaLineFilter();

            parser.Feed(frame, 2048, frames, text);
            Assert.That(parser.Waiting, Is.True, "the rest of the frame is waited for");
            byte[] rest = frame.Skip(2048).ToArray();
            Assert.That(Rtcm3Frames.IsWholePgn(rest), Is.False);
            parser.Feed(rest, rest.Length, frames, text);
            Assert.That(parser.Waiting, Is.False);
            Assert.That(frames.Count, Is.EqualTo(1));
            Assert.That(frames[0], Is.EqualTo(frame));
            Assert.That(filter.Take(text), Is.EqualTo(""));
        }

        [Test]
        public void ACutFrame_ItsBytesNeverReachTheNmea()
        {
            // an old firmware cut the frame at 2048 bytes; the next binary datagram completes it with the wrong bytes
            byte[] cut = Rawx(66).Take(2048).ToArray();
            byte[] next = Rawx(20);
            var frames = new List<byte[]>();
            var text = new List<byte>();
            var parser = new Rtcm3Frames();
            var filter = new NmeaLineFilter();
            parser.Feed(cut, cut.Length, frames, text);
            parser.Feed(next, next.Length, frames, text);
            byte[] panda = Encoding.ASCII.GetBytes(Panda);
            parser.Feed(panda, panda.Length, frames, text);
            string nmea = filter.Take(text);
            Assert.That(nmea.Replace(Panda, ""), Does.Not.Contain("$"), "garbage with a '$' went on to the NMEA parser");
            Assert.That(nmea, Does.Contain(Panda));
        }

        [Test]
        public void IsWholePgn_HeaderAndLength()
        {
            byte[] pgn = { 0x80, 0x81, 0x7F, 0xFE, 2, 1, 2, 0 };
            Assert.That(Rtcm3Frames.IsWholePgn(pgn), Is.True);
            Assert.That(Rtcm3Frames.IsWholePgn(new byte[] { 0x80, 0x81, 0x7F, 0xFE, 9, 1, 2, 0 }), Is.False);
            Assert.That(Rtcm3Frames.IsWholePgn(new byte[] { 0x80, 0x81, 0x7F }), Is.False);
        }
    }
}
