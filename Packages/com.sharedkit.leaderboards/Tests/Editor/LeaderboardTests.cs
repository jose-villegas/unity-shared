using System.Collections.Generic;
using Shared.Leaderboards;
using NUnit.Framework;

namespace Shared.Leaderboards.Tests
{
    internal class LeaderboardTests
    {
        [TestCase("br", "ar", "en-US", "BR")]
        [TestCase("", "ar", "en-US", "AR")]
        [TestCase(null, null, "pt-BR", "BR")]
        [TestCase(null, null, "zh-Hant-TW", "TW")]
        [TestCase(null, null, "en_GB", "GB")]
        [TestCase(null, null, "en", "")]
        [TestCase("x", "123", "", "")]
        public void TheCountry_IsTheSimsElseTheNetworksElseTheLocalesRegion(string sim, string network, string locale, string country)
        {
            Assert.That(DeviceCountry.CountryOf(sim, network, locale), Is.EqualTo(country));
        }

        [Test]
        public void ACountryListedWithAnId_HasABoard_AndSendsToIt()
        {
            var settings = new Settings { Countries = { ["BR"] = "board-br" } };

            Assert.That(LeaderboardBoards.HasCountryBoard(settings, LeaderboardBoard.Live, "BR"), Is.True);
            Assert.That(LeaderboardBoards.IdIn(settings, LeaderboardTarget.In(LeaderboardBoard.Live, "BR")), Is.EqualTo("board-br"));
        }

        [Test]
        public void ACountryListedWithoutAnId_HasNoLiveBoard_ButATestOne()
        {
            var settings = new Settings { Countries = { ["BR"] = string.Empty } };

            Assert.That(LeaderboardBoards.HasCountryBoard(settings, LeaderboardBoard.Live, "BR"), Is.False);
            Assert.That(LeaderboardBoards.HasCountryBoard(settings, LeaderboardBoard.Test, "BR"), Is.True);
        }

        [Test]
        public void ACountryNotListed_HasNoBoard()
        {
            var settings = new Settings { Countries = { ["BR"] = "board-br" } };

            Assert.That(LeaderboardBoards.HasCountryBoard(settings, LeaderboardBoard.Test, "FR"), Is.False);
            Assert.That(LeaderboardBoards.HasCountryBoard(null, LeaderboardBoard.Test, "BR"), Is.False);
        }

        [Test]
        public void ABuildWithChecks_SendsItsCountryScoresToTheTestBoard()
        {
            var settings = new Settings { Test = "board-test", Countries = { ["BR"] = "board-br" } };

            Assert.That(LeaderboardBoards.IdIn(settings, LeaderboardTarget.In(LeaderboardBoard.Test, "BR")), Is.EqualTo("board-test"));
        }

        [Test]
        public void TheTargets_AreTheWorldsThenTheCountrysWhenItHasABoard()
        {
            var settings = new Settings { Countries = { ["BR"] = "board-br" } };

            var withCountry = LeaderboardTargets.For(settings, LeaderboardBoard.Live, "BR");
            var without = LeaderboardTargets.For(settings, LeaderboardBoard.Live, "FR");

            Assert.That(withCountry.All, Is.EqualTo(new[] { LeaderboardTarget.World(LeaderboardBoard.Live), LeaderboardTarget.In(LeaderboardBoard.Live, "BR") }));
            Assert.That(without.HasCountry, Is.False);
            Assert.That(without.All, Is.EqualTo(new[] { LeaderboardTarget.World(LeaderboardBoard.Live) }));
        }

        [Test]
        public void KeptScores_ReadBackAsWritten_EachForItsBoard()
        {
            var kept = new Dictionary<LeaderboardTarget, long>
            {
                [LeaderboardTarget.World(LeaderboardBoard.Live)] = 41250,
                [LeaderboardTarget.In(LeaderboardBoard.Test, "BR")] = 900,
            };

            var stored = PlayerPrefsUnsentScoreStore.Format(kept);

            Assert.That(stored, Is.EqualTo("Live:41250;Test/BR:900"));
            Assert.That(PlayerPrefsUnsentScoreStore.Parse(stored), Is.EquivalentTo(kept));
        }

        [Test]
        public void AnEntryThatDoesntRead_IsSkipped()
        {
            var kept = PlayerPrefsUnsentScoreStore.Parse("Live:500;Nowhere:3;Test:abc;;Live/BR:7");

            Assert.That(kept, Has.Count.EqualTo(2));
            Assert.That(kept[LeaderboardTarget.In(LeaderboardBoard.Live, "BR")], Is.EqualTo(7));
        }

        [Test]
        public void TheStandIn_GivenASample_ShowsItInTheEditor_AndSendsNowhere()
        {
            var asked = default((LeaderboardTarget, LeaderboardSpan, int));
            var service = new NoLeaderboardService((target, span, count) =>
            {
                asked = (target, span, count);
                return SamplePages.Of(count);
            });
            var world = LeaderboardTarget.World(LeaderboardBoard.Test);

            var page = service.LoadAsync(world, LeaderboardSpan.Week, 5, default).Result;

            Assert.That(service.HasBoard, Is.True);
            Assert.That(asked, Is.EqualTo((world, LeaderboardSpan.Week, 5)));
            Assert.That(page.Rows.Count, Is.EqualTo(5));
            Assert.That(service.SubmitAsync(world, 10, default).Result, Is.True, "nothing waits to be sent again");
            Assert.That(service.SignedIn, Is.False);
        }

        [Test]
        public void TheStandIn_WithoutASample_HasNoBoard()
        {
            var service = new NoLeaderboardService();

            var page = service.LoadAsync(LeaderboardTarget.World(LeaderboardBoard.Live), LeaderboardSpan.AllTime, 5, default).Result;

            Assert.That(service.HasBoard, Is.False);
            Assert.That(page.Status, Is.EqualTo(LeaderboardStatus.Unavailable));
        }

        [Test]
        public void TheStore_NeedsAKey()
        {
            Assert.That(() => new PlayerPrefsUnsentScoreStore(""), Throws.ArgumentException);
        }

        private sealed class Settings : ILeaderboardSettings
        {
            public string Live = "board-live";
            public string Test = "board-test";

            public Dictionary<string, string> Countries { get; } = new();

            public string LiveBoardId => Live;

            public string TestBoardId => Test;

            public bool TryGetCountryBoard(string country, out string boardId)
            {
                return Countries.TryGetValue(country, out boardId);
            }
        }
    }
}
