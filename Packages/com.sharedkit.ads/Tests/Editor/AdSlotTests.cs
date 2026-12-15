using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Shared.Ads.Tests
{
    /// <summary>One ad is kept loaded, whatever happened to the last.</summary>
    public class AdSlotTests
    {
        private List<Action<FakeAd, string>> requests;
        private List<FakeAd> destroyed;
        private List<(float Seconds, Action Call)> waits;
        private Func<FakeAd, Task<AdResult>> play;
        private AdSlot<FakeAd> slot;
        private Action<string> warn;

        [SetUp]
        public void SetUp()
        {
            warn = AdLog.Warn;
            AdLog.Warn = null;
            requests = new List<Action<FakeAd, string>>();
            destroyed = new List<FakeAd>();
            waits = new List<(float Seconds, Action Call)>();
            play = _ => Task.FromResult(AdResult.Watched);
            slot = new AdSlot<FakeAd>(
                AdKind.Rewarded, requests.Add, ad => ad.CanShow, ad => play(ad), destroyed.Add,
                (seconds, call) => waits.Add((seconds, call)));
        }

        [TearDown]
        public void TearDown()
        {
            slot.Dispose();
            AdLog.Warn = warn;
        }

        [Test]
        public void NothingLoads_UntilTheSdkIsReady()
        {
            Assert.That(Show(), Is.EqualTo(AdResult.Unavailable));
            Assert.That(requests, Is.Empty);

            slot.Open();

            Assert.That(requests, Has.Count.EqualTo(1));
        }

        [Test]
        public void ALoadedAd_IsShownOnce_AndTheNextIsLoading()
        {
            slot.Open();
            var ad = Loaded();

            Assert.That(Show(), Is.EqualTo(AdResult.Watched));
            Assert.That(destroyed, Is.EqualTo(new[] { ad }));
            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That(Show(), Is.EqualTo(AdResult.Unavailable), "the next hasn't loaded");
            Assert.That(requests, Has.Count.EqualTo(2), "one is already on its way");
        }

        [Test]
        public void AFailedLoad_IsTriedAgain_WhenAnAdIsNextAskedFor()
        {
            slot.Open();
            requests[0](null, "no fill");

            Assert.That(Show(), Is.EqualTo(AdResult.Unavailable));
            Assert.That(requests, Has.Count.EqualTo(2));

            Loaded();

            Assert.That(Show(), Is.EqualTo(AdResult.Watched));
        }

        [Test]
        public void AFailedLoad_IsTriedAgainByItself_LaterEachTime()
        {
            slot.Open();
            requests[0](null, "offline");
            waits[0].Call();
            requests[1](null, "offline");
            waits[1].Call();

            Assert.That(requests, Has.Count.EqualTo(3));
            Assert.That(waits[1].Seconds, Is.GreaterThan(waits[0].Seconds));

            Loaded();

            Assert.That(Show(), Is.EqualTo(AdResult.Watched));
            requests[^1](null, "offline");
            Assert.That(waits[2].Seconds, Is.EqualTo(waits[0].Seconds), "a load in between starts the count again");
        }

        [Test]
        public void AWaitThatEndsAfterDisposal_LoadsNothing()
        {
            slot.Open();
            requests[0](null, "offline");
            slot.Dispose();

            waits[0].Call();

            Assert.That(requests, Has.Count.EqualTo(1));
        }

        [Test]
        public void AnAdThatThrowsAsItShows_IsDestroyed_AndTheNextIsLoading()
        {
            slot.Open();
            var ad = Loaded();
            play = _ => throw new InvalidOperationException("sdk");

            Assert.Throws<InvalidOperationException>(() => Show());

            Assert.That(destroyed, Is.EqualTo(new[] { ad }));
            Assert.That(requests, Has.Count.EqualTo(2));
        }

        [Test]
        public void AnExpiredAd_IsReplaced()
        {
            slot.Open();
            var expired = Loaded();
            expired.CanShow = false;

            Assert.That(Show(), Is.EqualTo(AdResult.Unavailable));
            Loaded();

            Assert.That(destroyed, Is.EqualTo(new[] { expired }));
            Assert.That(Show(), Is.EqualTo(AdResult.Watched));
        }

        [Test]
        public void ACancelledAsk_KeepsTheLoadedAdForTheNext()
        {
            slot.Open();
            Loaded();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            Assert.Throws<OperationCanceledException>(
                () => slot.ShowAsync(0f, cancelled.Token).GetAwaiter().GetResult());

            Assert.That(destroyed, Is.Empty);
            Assert.That(Show(), Is.EqualTo(AdResult.Watched));
        }

        [Test]
        public void AnAdThatLoadsAfterDisposal_IsDestroyed()
        {
            slot.Open();
            slot.Dispose();

            var late = Loaded();

            Assert.That(destroyed, Is.EqualTo(new[] { late }));
        }

        private FakeAd Loaded()
        {
            var ad = new FakeAd();
            requests[^1](ad, null);
            return ad;
        }

        // No time to wait, so the answer is there at once.
        private AdResult Show()
        {
            return slot.ShowAsync(0f, CancellationToken.None).GetAwaiter().GetResult();
        }

        private sealed class FakeAd
        {
            public bool CanShow = true;
        }
    }
}
