using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;

namespace Shared.Leaderboards.Tests
{
    internal class LeaderboardBrowserTests
    {
        private static readonly LeaderboardTarget World = LeaderboardTarget.World(LeaderboardBoard.Live);
        private static readonly LeaderboardTarget Brazil = LeaderboardTarget.In(LeaderboardBoard.Live, "BR");

        private readonly List<LeaderboardShown> shown = new();

        private SynchronizationContext context;
        private FakeLeaderboardService service;

        // Without Unity's context an await resumes as soon as its answer comes, inside the test.
        [SetUp]
        public void SetUp()
        {
            context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            service = new FakeLeaderboardService();
            shown.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        [Test]
        public void Open_ShowsLoading_ThenTheWorldsRows_AllTime()
        {
            using var browser = Browser("BR");
            browser.Open();

            Assert.That(shown[0].Showing, Is.EqualTo(LeaderboardShowing.Loading));
            Assert.That(service.Loaded, Is.EqualTo(new[] { (World, LeaderboardSpan.AllTime) }));
            var last = shown[shown.Count - 1];
            Assert.That(last.Showing, Is.EqualTo(LeaderboardShowing.Rows));
            Assert.That(last.Rows.Count, Is.EqualTo(20));
            Assert.That(last.Target, Is.EqualTo(World));
        }

        [Test]
        public void ThePlayerBelowTheList_IsPinned_AndAmongIt_IsFoundInIt()
        {
            using var browser = Browser(string.Empty);
            browser.Open();
            Assert.That(browser.Last.HasPinned, Is.True);
            Assert.That(browser.Last.Pinned.Name, Is.EqualTo("You"));
            Assert.That(browser.Last.PlayerIndex, Is.EqualTo(-1));

            var you = new LeaderboardRow(2, "You", 990, true);
            service.Page = _ => new LeaderboardPage(new[] { new LeaderboardRow(1, "A", 1000, false), you }, true, you);
            browser.Reload();
            Assert.That(browser.Last.PlayerIndex, Is.EqualTo(1));
            Assert.That(browser.Last.HasPinned, Is.False);
        }

        [TestCase(LeaderboardStatus.SignedOut, LeaderboardShowing.SignedOut)]
        [TestCase(LeaderboardStatus.Failed, LeaderboardShowing.Offline)]
        [TestCase(LeaderboardStatus.Unavailable, LeaderboardShowing.Unavailable)]
        public void APageThatDidntLoad_SaysWhy(LeaderboardStatus status, LeaderboardShowing expected)
        {
            service.Page = _ => LeaderboardPage.Without(status);
            using var browser = Browser(string.Empty);
            browser.Open();
            Assert.That(browser.Last.Showing, Is.EqualTo(expected));
        }

        [Test]
        public void ABoardWithNoScores_IsEmpty()
        {
            service.Page = _ => new LeaderboardPage(Array.Empty<LeaderboardRow>(), false, default);
            using var browser = Browser(string.Empty);
            browser.Open();
            Assert.That(browser.Last.Showing, Is.EqualTo(LeaderboardShowing.Empty));
        }

        [Test]
        public void ALoadThatThrows_IsOffline()
        {
            service.Page = _ => throw new InvalidOperationException("boom");
            using var browser = Browser(string.Empty);
            browser.Open();
            Assert.That(browser.Last.Showing, Is.EqualTo(LeaderboardShowing.Offline));
        }

        [Test]
        public void AShownHandlerThatThrowsOnAnAnswer_IsLogged()
        {
            var warnings = new List<string>();
            var kept = LeaderboardLog.Warn;
            LeaderboardLog.Warn = warnings.Add;
            try
            {
                service.HoldLoads = true;
                using var browser = Browser(string.Empty);
                browser.Shown += answer =>
                {
                    if (answer.Showing != LeaderboardShowing.Loading)
                    {
                        throw new InvalidOperationException("the panel broke");
                    }
                };
                browser.Open();
                service.PendingLoads.Dequeue().SetResult(SamplePages.Of(3));

                Assert.That(browser.Last.Showing, Is.EqualTo(LeaderboardShowing.Rows));
                Assert.That(warnings, Has.Some.Contains("the panel broke"));
            }
            finally
            {
                LeaderboardLog.Warn = kept;
            }
        }

        [Test]
        public void OnlyTheAnswerForThePageLastAskedFor_IsShown()
        {
            service.HoldLoads = true;
            using var browser = Browser("BR");
            browser.Open();
            browser.Choose(LeaderboardRegion.Country);
            var worlds = service.PendingLoads.Dequeue();
            var brazils = service.PendingLoads.Dequeue();

            brazils.SetResult(SamplePages.Of(3));
            worlds.SetResult(SamplePages.Of(7));

            Assert.That(browser.Last.Target, Is.EqualTo(Brazil));
            Assert.That(browser.Last.Rows.Count, Is.EqualTo(3));
        }

        [Test]
        public void Closed_ItDropsTheAnswerOnItsWay_AndIgnoresChoices()
        {
            service.HoldLoads = true;
            using var browser = Browser("BR");
            browser.Open();
            browser.Close();
            service.PendingLoads.Dequeue().SetResult(SamplePages.Of(3));
            Assert.That(browser.Last.Showing, Is.EqualTo(LeaderboardShowing.Loading));

            browser.Choose(LeaderboardSpan.Today);
            Assert.That(service.Loaded.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheCountrysBoard_OnlyWhereThePlayersCountryHasOne()
        {
            using var browser = Browser(string.Empty);
            browser.Open();
            browser.Choose(LeaderboardRegion.Country);
            Assert.That(browser.Region, Is.EqualTo(LeaderboardRegion.World));
            Assert.That(service.Loaded.Count, Is.EqualTo(1));
        }

        [Test]
        public void ASpanChosen_LoadsThatSpanOfTheBoardShown()
        {
            using var browser = Browser("BR");
            browser.Open();
            browser.Choose(LeaderboardRegion.Country);
            browser.Choose(LeaderboardSpan.Week);
            Assert.That(service.Loaded[service.Loaded.Count - 1], Is.EqualTo((Brazil, LeaderboardSpan.Week)));
            Assert.That(browser.Last.Span, Is.EqualTo(LeaderboardSpan.Week));
        }

        [Test]
        public void SigningIn_LoadsThePageAgain_WhileOpen()
        {
            service.SignInSucceeds = true;
            using var browser = Browser(string.Empty);
            browser.Open();
            browser.SignIn();
            Assert.That(service.SignIns, Is.EqualTo(1));
            Assert.That(service.Loaded.Count, Is.EqualTo(2));

            browser.Close();
            service.SetSignedIn(true);
            Assert.That(service.Loaded.Count, Is.EqualTo(2));
        }

        [Test]
        public void AScoreReachingTheBoardShown_LoadsItAgain()
        {
            service.SetSignedIn(true);
            var targets = new LeaderboardTargets(LeaderboardBoard.Live, "BR");
            using var submitter = new LeaderboardSubmitter(service, new MemoryUnsentScoreStore(), targets);
            using var browser = new LeaderboardBrowser(service, targets, 20, submitter);
            browser.Open();
            var before = service.Loaded.Count;

            submitter.Submit(500);

            Assert.That(service.Loaded.Count, Is.EqualTo(before + 1), "the world's board, shown, loads again; Brazil's isn't shown");
        }

        [Test]
        public void Disposed_ItShowsNothingMore()
        {
            service.HoldLoads = true;
            var browser = Browser(string.Empty);
            browser.Open();
            browser.Dispose();
            service.PendingLoads.Dequeue().SetResult(SamplePages.Of(3));
            Assert.That(shown.Count, Is.EqualTo(1));
        }

        private LeaderboardBrowser Browser(string country)
        {
            var browser = new LeaderboardBrowser(service, new LeaderboardTargets(LeaderboardBoard.Live, country), 20);
            browser.Shown += shown.Add;
            return browser;
        }
    }
}
