using System;
using System.Linq;
using System.Threading;
using Shared.Leaderboards;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Shared.Leaderboards.Tests
{
    internal class LeaderboardSubmitterTests
    {
        private static readonly LeaderboardTarget World = LeaderboardTarget.World(LeaderboardBoard.Live);
        private static readonly LeaderboardTarget Brazil = LeaderboardTarget.In(LeaderboardBoard.Live, "BR");

        private SynchronizationContext context;
        private FakeLeaderboardService service;
        private MemoryUnsentScoreStore unsent;

        // Without Unity's context an await resumes as soon as its answer comes, inside the test.
        [SetUp]
        public void SetUp()
        {
            context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            service = new FakeLeaderboardService();
            unsent = new MemoryUnsentScoreStore();
        }

        [TearDown]
        public void TearDown()
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        [Test]
        public void AScore_GoesToTheWorldsBoard_AndIsLetGoOnceSent()
        {
            using var submitter = Submitter(string.Empty);

            submitter.Submit(1200);

            Assert.That(service.Submitted, Is.EqualTo(new[] { (World, 1200L) }));
            Assert.That(unsent.Kept, Is.Empty);
        }

        [Test]
        public void ANothingScore_SendsNothing()
        {
            using var submitter = Submitter(string.Empty);

            submitter.Submit(0);

            Assert.That(service.Submitted, Is.Empty);
        }

        [Test]
        public void AScoreThatCantBeSent_IsKept_AndTheBetterOfTwoStays()
        {
            service.SubmitSucceeds = false;
            using var submitter = Submitter(string.Empty);

            submitter.Submit(900);
            submitter.Submit(1500);
            submitter.Submit(700);

            Assert.That(unsent.Kept[World], Is.EqualTo(1500));
            Assert.That(service.Submitted.Last().Score, Is.EqualTo(1500), "a worse score sends the kept better one instead");
        }

        [Test]
        public void ABetterScore_ArrivingWhileOneIsSending_StaysKeptWhenTheFirstLands()
        {
            service.HoldSubmits = true;
            using var submitter = Submitter(string.Empty);

            submitter.Submit(900);
            submitter.Submit(1500);
            service.PendingSubmits.Dequeue().SetResult(true);

            Assert.That(unsent.Kept[World], Is.EqualTo(1500));
        }

        [Test]
        public void AKeptScore_WaitsWhileSignedOut_AndGoesAtSignIn()
        {
            unsent.Write(World, 800);
            using var submitter = Submitter(string.Empty);
            Assert.That(service.Submitted, Is.Empty);

            service.SetSignedIn(true);

            Assert.That(service.Submitted, Is.EqualTo(new[] { (World, 800L) }));
            Assert.That(unsent.Kept, Is.Empty);
        }

        [Test]
        public void AScoreKeptWhileOffline_GoesWhenTheGameAsks()
        {
            service.SetSignedIn(true);
            service.SubmitSucceeds = false;
            using var submitter = Submitter(string.Empty);
            submitter.Submit(800);
            service.SubmitSucceeds = true;

            submitter.SendKept();

            Assert.That(service.Submitted, Is.EqualTo(new[] { (World, 800L), (World, 800L) }));
            Assert.That(unsent.Kept, Is.Empty);
        }

        [Test]
        public void AskingToSendKeptScores_WhileSignedOut_SendsNothing()
        {
            unsent.Write(World, 800);
            using var submitter = Submitter(string.Empty);

            submitter.SendKept();

            Assert.That(service.Submitted, Is.Empty);
            Assert.That(unsent.Kept, Has.Count.EqualTo(1));
        }

        [Test]
        public void TheNextLaunch_SignedIn_SendsTheKeptScore()
        {
            unsent.Write(World, 800);
            service.SetSignedIn(true);

            using var submitter = Submitter(string.Empty);

            Assert.That(service.Submitted, Is.EqualTo(new[] { (World, 800L) }));
        }

        [Test]
        public void ASendThatThrows_KeepsTheScore()
        {
            service.SubmitThrows = new InvalidOperationException("boom");
            using var submitter = Submitter(string.Empty);
            LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("kept for later"));

            submitter.Submit(600);

            Assert.That(unsent.Kept[World], Is.EqualTo(600));
        }

        [Test]
        public void APlayerInACountryWithABoard_SendsToTheWorldsAndTheCountrys()
        {
            using var submitter = Submitter("BR");

            submitter.Submit(400);

            Assert.That(service.Submitted, Is.EqualTo(new[] { (World, 400L), (Brazil, 400L) }));
        }

        [Test]
        public void EachSentBoard_IsAnnounced()
        {
            using var submitter = Submitter("BR");
            var sent = new System.Collections.Generic.List<LeaderboardTarget>();
            submitter.Sent += sent.Add;

            submitter.Submit(400);

            Assert.That(sent, Is.EqualTo(new[] { World, Brazil }));
        }

        private LeaderboardSubmitter Submitter(string country)
        {
            return new LeaderboardSubmitter(service, unsent, new LeaderboardTargets(LeaderboardBoard.Live, country));
        }
    }
}
