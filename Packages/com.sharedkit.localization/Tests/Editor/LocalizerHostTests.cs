using System.Collections.Generic;
using NUnit.Framework;

namespace Shared.Localization.Tests
{
    [TestFixture]
    public class LocalizerHostTests
    {
        private Localizer english;
        private Localizer other;

        [SetUp]
        public void SetUp()
        {
            english = TestTables.Create("menu.play = PLAY", "menu.play = JUGAR");
            other = TestTables.Create("menu.play = GO");
        }

        [TearDown]
        public void TearDown()
        {
            english.Dispose();
            other.Dispose();
            LocalizerHost.Attach(null);
        }

        [Test]
        public void Watch_WithNoLocalizer_WritesNothingUntilOneIsAttached()
        {
            var written = new List<string>();
            using (LocalizerHost.Watch(localizer => written.Add(localizer.Get("menu.play"))))
            {
                CollectionAssert.IsEmpty(written);

                LocalizerHost.Attach(english);
            }

            CollectionAssert.AreEqual(new[] { "PLAY" }, written);
        }

        [Test]
        public void Watch_WritesNow_OnEachLanguageChange_AndForANewLocalizer()
        {
            LocalizerHost.Attach(english);
            var written = new List<string>();
            using (LocalizerHost.Watch(localizer => written.Add(localizer.Get("menu.play"))))
            {
                english.UseCode("es");
                LocalizerHost.Attach(other);
                english.UseCode("en");
            }

            CollectionAssert.AreEqual(new[] { "PLAY", "JUGAR", "GO" }, written,
                "the first localizer's change after the second was attached writes nothing");
        }

        [Test]
        public void AWatchDisposed_WritesNoMore()
        {
            LocalizerHost.Attach(english);
            var written = new List<string>();
            LocalizerHost.Watch(localizer => written.Add(localizer.Get("menu.play"))).Dispose();

            english.UseCode("es");
            LocalizerHost.Attach(other);

            CollectionAssert.AreEqual(new[] { "PLAY" }, written);
        }

        [Test]
        public void DisposingALocalizer_DetachesIt_ButNotAnother()
        {
            LocalizerHost.Attach(english);

            other.Dispose();
            Assert.AreSame(english, LocalizerHost.Current);

            english.Dispose();
            Assert.IsNull(LocalizerHost.Current);
        }
    }
}
