using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Shared.Ads.Tests
{
    /// <summary>What each way an ad can end costs the player.</summary>
    public class AdRulesTests
    {
        [TestCase(3, 2, false)]
        [TestCase(3, 3, true)]
        [TestCase(3, 7, true)]
        [TestCase(0, 7, false)]
        public void NeedsAd_OnlyPastTheFreeUses(int freeUses, int used, bool expected)
        {
            Assert.That(AdRules.NeedsAd(freeUses, used), Is.EqualTo(expected));
        }

        [TestCase(AdResult.Watched, true)]
        [TestCase(AdResult.Unavailable, true)]
        [TestCase(AdResult.Skipped, false)]
        public void Passing_OnlyASkipCostsIt(AdResult result, bool expected)
        {
            Assert.That(Pass(new FakeAds(() => result)), Is.EqualTo(expected));
        }

        [TestCase(AdResult.Watched, true)]
        [TestCase(AdResult.Unavailable, false)]
        [TestCase(AdResult.Skipped, false)]
        public void Earning_NeedsTheAdWatched(AdResult result, bool expected)
        {
            Assert.That(Earn(new FakeAds(() => result)), Is.EqualTo(expected));
        }

        [Test]
        public void ABrokenSdk_ReadsAsNoAd()
        {
            var warn = AdLog.Warn;
            AdLog.Warn = null;
            try
            {
                var ads = new FakeAds(() => throw new InvalidOperationException("sdk"));
                Assert.That(Pass(ads), Is.True);
                Assert.That(Earn(ads), Is.False);
            }
            finally
            {
                AdLog.Warn = warn;
            }
        }

        [Test]
        public void AnAdCalledOff_PassesAndEarnsNothing()
        {
            var ads = new FakeAds(() => throw new OperationCanceledException());

            Assert.That(Pass(ads), Is.False);
            Assert.That(Earn(ads), Is.False);
        }

        [Test]
        public void AWatchedAd_WhoseScreenIsGone_PassesAndEarnsNothing()
        {
            using var cancelled = new CancellationTokenSource();
            var ads = new FakeAds(() =>
            {
                cancelled.Cancel();
                return AdResult.Watched;
            });

            Assert.That(ads.PassAsync(AdKind.Interstitial, cancelled.Token).GetAwaiter().GetResult(), Is.False);
            Assert.That(ads.EarnAsync(AdKind.Rewarded, cancelled.Token).GetAwaiter().GetResult(), Is.False);
        }

        [Test]
        public void TheStandIn_CountsEveryAdAsWatched()
        {
            Assert.That(Earn(new NoAdService()), Is.True);
        }

        private static bool Pass(IAdService ads)
        {
            return ads.PassAsync(AdKind.Interstitial, CancellationToken.None).GetAwaiter().GetResult();
        }

        private static bool Earn(IAdService ads)
        {
            return ads.EarnAsync(AdKind.Rewarded, CancellationToken.None).GetAwaiter().GetResult();
        }

        private sealed class FakeAds : IAdService
        {
            private readonly Func<AdResult> ends;

            public FakeAds(Func<AdResult> ends)
            {
                this.ends = ends;
            }

            public Task<AdResult> ShowAsync(AdKind kind, CancellationToken ct)
            {
                return Task.FromResult(ends());
            }
        }
    }
}
