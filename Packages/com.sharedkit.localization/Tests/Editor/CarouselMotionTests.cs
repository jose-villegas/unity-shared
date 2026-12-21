using NUnit.Framework;

namespace Shared.Localization.Tests
{
    [TestFixture]
    public class CarouselMotionTests
    {
        private const float SettleSpeed = 120f;

        [Test]
        public void AReleasedList_SettlesOnce_WhenSlowEnough()
        {
            var motion = new CarouselMotion();
            motion.Release();

            Assert.That(motion.Slowed(-200f, SettleSpeed), Is.False, "still flying");
            Assert.That(motion.Slowed(-100f, SettleSpeed), Is.True, "slow enough, either way");
            Assert.That(motion.Slowed(0f, SettleSpeed), Is.False, "only once");
        }

        [Test]
        public void AHeldOrStoppedList_NeverSettlesOnItsOwn()
        {
            var motion = new CarouselMotion();
            Assert.That(motion.Slowed(0f, SettleSpeed), Is.False, "never let go");

            motion.Release();
            motion.Stop();
            Assert.That(motion.Slowed(0f, SettleSpeed), Is.False, "caught again");
        }

        [Test]
        public void ASettle_EasesFromWhereItIs_ToTheRow_InItsTime()
        {
            var motion = new CarouselMotion();
            motion.Begin(0f, 100f, 0.2f);

            Assert.That(motion.Advance(0.1f), Is.EqualTo(87.5f).Within(1e-3f), "half the time, most of the way");
            Assert.That(motion.Settling, Is.True);
            Assert.That(motion.Advance(0.15f), Is.EqualTo(100f), "lands on the row, not past it");
            Assert.That(motion.Settling, Is.False);
        }

        [Test]
        public void ASettleOfNoTime_LandsAtOnce()
        {
            var motion = new CarouselMotion();
            motion.Begin(40f, 10f, 0f);

            Assert.That(motion.Advance(0f), Is.EqualTo(10f));
            Assert.That(motion.Settling, Is.False);
        }

        [Test]
        public void ADrag_CancelsASettle()
        {
            var motion = new CarouselMotion();
            motion.Begin(0f, 100f, 0.2f);
            motion.Stop();

            Assert.That(motion.Settling, Is.False);
            Assert.That(motion.Released, Is.False);
        }
    }
}
