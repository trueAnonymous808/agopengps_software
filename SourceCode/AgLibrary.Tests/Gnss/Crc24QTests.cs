using AgLibrary.Gnss;
using NUnit.Framework;
using System;

namespace AgLibrary.Tests.Gnss
{
    public class Crc24QTests
    {
        // the CRC-24Q as it was worked out before: bit by bit
        private static uint BitByBit(byte[] data, int length)
        {
            uint crc = 0;
            for (int i = 0; i < length; i++)
            {
                crc ^= (uint)data[i] << 16;
                for (int b = 0; b < 8; b++)
                {
                    crc <<= 1;
                    if ((crc & 0x1000000) != 0) crc ^= 0x1864CFB;
                }
            }
            return crc & 0xFFFFFF;
        }

        [Test]
        public void TheStandardCheckValue()
        {
            byte[] data = System.Text.Encoding.ASCII.GetBytes("123456789");
            Assert.That(Rtcm3Frames.Crc24Q(data, data.Length), Is.EqualTo(0xCDE703u));
        }

        [Test]
        public void TheTableGivesTheSameAsBitByBit()
        {
            var rnd = new Random(7);
            for (int n = 0; n < 2000; n++)
            {
                var data = new byte[rnd.Next(0, 1100)];
                rnd.NextBytes(data);
                int length = data.Length == 0 ? 0 : rnd.Next(0, data.Length + 1);
                Assert.That(Rtcm3Frames.Crc24Q(data, length), Is.EqualTo(BitByBit(data, length)));
            }
        }
    }
}
