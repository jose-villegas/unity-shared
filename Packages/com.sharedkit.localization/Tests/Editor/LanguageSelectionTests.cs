using Shared.Localization;
using NUnit.Framework;
using UnityEngine;

namespace Shared.Localization.Tests
{
    [TestFixture]
    public class LanguageSelectionTests
    {
        private Localizer localizer;
        private FakeStore store;

        [SetUp]
        public void SetUp()
        {
            localizer = TestTables.Create("a = a");
            store = new FakeStore();
        }

        [TearDown]
        public void TearDown()
        {
            localizer.Dispose();
        }

        [TestCase("es-ES", SystemLanguage.Spanish, "es-ES")]
        [TestCase("pt-BR", SystemLanguage.Portuguese, "pt-BR")]
        [TestCase("en-US", SystemLanguage.Spanish, "es")]
        [TestCase("", SystemLanguage.ChineseTraditional, "zh-Hant")]
        [TestCase("", SystemLanguage.Chinese, "zh")]
        [TestCase("fi-FI", SystemLanguage.Unknown, "fi-FI")]
        public void DeviceLocale_TakesTheCulture_WhenItsLanguageIsTheSystems(string culture, SystemLanguage system,
            string expected)
        {
            Assert.AreEqual(expected, DeviceLocale.Choose(culture, system));
        }

        [Test]
        public void NothingKept_FollowsTheDevice()
        {
            var selection = new LanguageSelection(localizer, store, "es-ES");

            Assert.IsNull(selection.Choice);
            Assert.AreEqual("es", selection.Detected.Code);
            Assert.AreEqual("es", localizer.Language.Code);
        }

        [Test]
        public void ADeviceLanguageNoTableHas_ReadsTheSource()
        {
            var selection = new LanguageSelection(localizer, store, "ko-KR");

            Assert.AreEqual("en", selection.Detected.Code);
            Assert.AreEqual("en", localizer.Language.Code);
        }

        [Test]
        public void AKeptChoice_IsLaidOnTheLocalizerAtOnce()
        {
            store.Kept = "zh-Hans";

            var selection = new LanguageSelection(localizer, store, "es-ES");

            Assert.AreEqual("zh-Hans", selection.Choice.Code);
            Assert.AreEqual("zh-Hans", localizer.Language.Code);
        }

        [Test]
        public void AKeptCodeNoTableHasAnyMore_ReadsAsAuto()
        {
            store.Kept = "xx";

            var selection = new LanguageSelection(localizer, store, "es-ES");

            Assert.IsNull(selection.Choice);
            Assert.AreEqual("es", localizer.Language.Code);
        }

        [Test]
        public void Choose_SwitchesTheLanguageAndKeepsItsCode()
        {
            var selection = new LanguageSelection(localizer, store, "en-US");

            selection.Choose(localizer.Set.Find("es"));

            Assert.AreEqual("es", localizer.Language.Code);
            Assert.AreEqual("es", store.Kept);
        }

        [Test]
        public void ChooseAuto_GoesBackToTheDevicesLanguage_AndKeepsNoCode()
        {
            store.Kept = "en";
            var selection = new LanguageSelection(localizer, store, "zh-CN");

            selection.Choose(null);

            Assert.AreEqual("zh-Hans", localizer.Language.Code);
            Assert.AreEqual(string.Empty, store.Kept);
        }

        [Test]
        public void Save_FlushesTheStore()
        {
            var selection = new LanguageSelection(localizer, store, "en-US");

            selection.Save();

            Assert.AreEqual(1, store.Flushes);
        }

        private sealed class FakeStore : ILanguageStore
        {
            public string Kept { get; set; } = string.Empty;
            public int Flushes { get; private set; }

            public string Read()
            {
                return Kept;
            }

            public void Write(string code)
            {
                Kept = code;
            }

            public void Flush()
            {
                Flushes++;
            }
        }
    }
}
