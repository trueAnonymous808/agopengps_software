using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    // The field remembers the RTK base it was worked with, and another one is told once.
    public class BaseWatchTests
    {
        private const double Lat = 10.5, Lon = 20.5, Cm = 0.01 / 111195;   // one centimetre to the north (degrees)

        private static CBaseWatch.Result Settle(CBaseWatch w, double lat, string field, string kept)
        {
            CBaseWatch.Result r = CBaseWatch.Result.Nothing;
            for (int i = 0; i < CBaseWatch.SettledReports; i++)
            {
                Assert.That(r, Is.EqualTo(CBaseWatch.Result.Nothing), "too early");
                r = w.Report(lat, Lon, true, field, () => kept);
            }
            return r;
        }

        [Test]
        public void AFieldWithNoBaseKept_TakesTheOneInUse_WithoutAWord()
        {
            var w = new CBaseWatch();
            Assert.That(Settle(w, Lat, "A", null), Is.EqualTo(CBaseWatch.Result.Keep));
            Assert.That(w.Report(Lat, Lon, true, "A", () => null), Is.EqualTo(CBaseWatch.Result.Nothing));

            var next = new CBaseWatch();   // the next day
            Assert.That(Settle(next, Lat, "A", w.Line), Is.EqualTo(CBaseWatch.Result.Nothing));
        }

        [TestCase(0.01, false)]
        [TestCase(0.08, true)]
        [TestCase(1.5, true)]
        [TestCase(25000, true)]
        public void AnotherBase_OrTheSameOneSurveyedAgain_IsToldOnce(double metres, bool told)
        {
            var before = new CBaseWatch();
            Settle(before, Lat, "A", null);

            var w = new CBaseWatch();
            CBaseWatch.Result r = Settle(w, Lat + metres * 100 * Cm, "A", before.Line);
            Assert.That(r, Is.EqualTo(told ? CBaseWatch.Result.Changed : CBaseWatch.Result.Nothing));
            if (told) Assert.That(w.MovedM, Is.EqualTo(metres).Within(metres * 0.01 + 0.001));
            Assert.That(w.Report(Lat + metres * 100 * Cm, Lon, true, "A", () => null), Is.EqualTo(CBaseWatch.Result.Nothing));
        }

        [Test]
        public void ChangedWhileWorking_IsToldToo_ButOnlyOnceTheFixIsBack()
        {
            var w = new CBaseWatch();
            Settle(w, Lat, "A", null);
            for (int i = 0; i < 10; i++) Assert.That(w.Report(Lat + 1, Lon, false, "A", () => null), Is.EqualTo(CBaseWatch.Result.Nothing));
            Assert.That(Settle(w, Lat + 1, "A", null), Is.EqualTo(CBaseWatch.Result.Changed));
        }

        [Test]
        public void EachFieldHasItsOwn_AndNoFieldOrABrokenFileIsNoFault()
        {
            var w = new CBaseWatch();
            Assert.That(w.Report(Lat, Lon, true, null, () => null), Is.EqualTo(CBaseWatch.Result.Nothing));
            Assert.That(Settle(w, Lat, "A", "\0\0\0"), Is.EqualTo(CBaseWatch.Result.Keep));
            Assert.That(w.Report(Lat, Lon, true, "B", () => (Lat + 1) + ";x"), Is.EqualTo(CBaseWatch.Result.Keep));
            Assert.That(w.Report(double.NaN, Lon, true, "B", () => null), Is.EqualTo(CBaseWatch.Result.Nothing));
        }
    }
}
