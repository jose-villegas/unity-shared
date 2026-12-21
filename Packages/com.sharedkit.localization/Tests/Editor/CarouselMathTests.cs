using NUnit.Framework;

namespace Shared.Localization.Tests
{
    /// <summary>
    ///     The sums both carousels share, on the list of <see cref="CarouselSnapTests"/> measured down from the
    ///     content's top: rows centred 20, 45 and 70 down, a viewport 60 tall and content 90 tall.
    /// </summary>
    [TestFixture]
    public class CarouselMathTests
    {
        private const float Viewport = 60f;
        private const float Content = 90f;
        private static readonly float[] Centres = { 20f, 45f, 70f };

        [Test]
        public void OffsetFor_PutsARowAcrossTheMiddle_WithinTheEnds()
        {
            Assert.That(CarouselMath.OffsetFor(Centres[1], Viewport, Content), Is.EqualTo(15f));
            Assert.That(CarouselMath.OffsetFor(Centres[0], Viewport, Content), Is.EqualTo(0f), "first row: the top");
            Assert.That(CarouselMath.OffsetFor(Centres[2], Viewport, Content), Is.EqualTo(30f), "last row: the bottom");
            Assert.That(CarouselMath.OffsetFor(20f, Viewport, 40f), Is.EqualTo(0f), "short content stays at the top");
        }

        [TestCase(0f)]
        [TestCase(14f)]
        [TestCase(30f)]
        public void CarouselSnap_IsTheSameSumsMirrored(float offset)
        {
            var mirrored = new[] { -20f, -45f, -70f };
            Assert.That(CarouselSnap.Nearest(mirrored, offset, Viewport),
                Is.EqualTo(CarouselMath.Nearest(Centres, offset + Viewport * 0.5f)));
            Assert.That(CarouselSnap.OffsetFor(mirrored[1], Viewport, Content),
                Is.EqualTo(CarouselMath.OffsetFor(Centres[1], Viewport, Content)));
        }

        [Test]
        public void CarouselSnap_Nearest_RoundsAsIn010()
        {
            // 0.1.0 summed centre + offset + half the viewport in that order; near a tie the order decides.
            Assert.That(CarouselSnap.Nearest(new[] { -510.85f, -570.95f }, 465.9f, 150f), Is.EqualTo(0));
        }

        [Test]
        public void Nearest_IsTheRowClosestToTheMiddle_OrNone()
        {
            Assert.That(CarouselMath.Nearest(Centres, 30f), Is.EqualTo(0));
            Assert.That(CarouselMath.Nearest(Centres, 44f), Is.EqualTo(1));
            Assert.That(CarouselMath.Nearest(Centres, 60f), Is.EqualTo(2));
            Assert.That(CarouselMath.Nearest(Centres, 32.5f), Is.EqualTo(0), "a tie goes to the first");
            Assert.That(CarouselMath.Nearest(new float[0], 0f), Is.EqualTo(-1));
        }

        [TestCase(0f, 0f)]
        [TestCase(0.5f, 0.875f)]
        [TestCase(1f, 1f)]
        [TestCase(-1f, 0f)]
        [TestCase(2f, 1f)]
        public void Ease_StartsFast_AndEndsOnTheRow(float progress, float expected)
        {
            Assert.That(CarouselMath.Ease(progress), Is.EqualTo(expected).Within(1e-5f));
            Assert.That(CarouselSnap.Ease(progress), Is.EqualTo(expected).Within(1e-5f));
        }

        [TestCase(400f, 100f, int.MaxValue, 4)]
        [TestCase(399f, 100f, int.MaxValue, 3)]
        [TestCase(400f, 100f, 3, 3)]
        [TestCase(80f, 100f, int.MaxValue, 1)]
        [TestCase(400f, 0f, int.MaxValue, 1)]
        [TestCase(400f, 100f, 0, 1)]
        [TestCase(600f, 200f, int.MaxValue, 3)]
        public void Columns_AreAsManyOfTheWidestAsFit(float available, float widest, int most, int expected)
        {
            Assert.That(CarouselMath.Columns(available, widest, most), Is.EqualTo(expected));
        }

        [Test]
        public void Coast_SlowsByTheRatePerSecond()
        {
            Assert.That(CarouselMath.Coast(100f, 0.25f, 0.5f), Is.EqualTo(50f).Within(1e-4f));
            Assert.That(CarouselMath.Coast(-100f, 0.25f, 1f), Is.EqualTo(-25f).Within(1e-4f));
            Assert.That(CarouselMath.Coast(100f, 0.135f, 0f), Is.EqualTo(100f));
            Assert.That(CarouselMath.Coast(100f, 0f, 0.1f), Is.EqualTo(0f));
        }
    }
}
