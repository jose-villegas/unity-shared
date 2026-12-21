using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static Shared.Localization.Tests.CarouselStage;

namespace Shared.Localization.Tests
{
    /// <summary>
    ///     How the carousel settles after a drag, fling, wheel or focus (see <see cref="CarouselStage"/>). The drags
    ///     here press and lift with mouse events and move the scroll by setting its offset, as a finger's drag does.
    /// </summary>
    public class ScrollViewCarouselMotionTests
    {
        [UnityTest]
        public IEnumerator ADragLetGoSlowly_SettlesTheNearestRow()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            yield return Drag(stage, 100f);
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near), "the middle 175 down is nearest row 2");
        }

        [UnityTest]
        public IEnumerator AShortDragBetweenFrames_StillSettles()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            Mouse<PointerDownEvent>(stage.Items[0], EventType.MouseDown);
            stage.Offset = 100f;
            Mouse<PointerUpEvent>(stage.Items[0], EventType.MouseUp);
            yield return null;
            yield return stage.Rest();

            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));
        }

        [UnityTest]
        public IEnumerator ATap_LeavesTheListWhereItIs()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();
            stage.Offset = 100f;

            Mouse<PointerDownEvent>(stage.Scroll.contentViewport, EventType.MouseDown);
            Mouse<PointerUpEvent>(stage.Scroll.contentViewport, EventType.MouseUp);
            yield return Frames();

            Assert.That(stage.Carousel.Moving, Is.False);
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near));
        }

        [UnityTest]
        public IEnumerator AFling_CoastsPastTheRowItWasLetGoNear()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            yield return Fling(stage, 0f, 60f);
            Assert.That(stage.Offset, Is.GreaterThanOrEqualTo(135f - Near),
                "let go at 60 moving down, it would rest at 75 without coasting");
        }

        [UnityTest]
        public IEnumerator DraggingToEitherEnd_RestsThere()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            yield return Drag(stage, 150f);
            Assert.That(stage.Offset, Is.EqualTo(150f).Within(Near), "the bottom shows the half-full last row");

            yield return Drag(stage, 0f);
            Assert.That(stage.Offset, Is.EqualTo(0f).Within(Near), "the top shows the first row whole");
        }

        [UnityTest]
        public IEnumerator FlingingIntoEitherEnd_RestsThere()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            yield return Fling(stage, 80f, 140f);
            Assert.That(stage.Offset, Is.EqualTo(150f).Within(Near), "the bottom");

            yield return Fling(stage, 70f, 10f);
            Assert.That(stage.Offset, Is.EqualTo(0f).Within(Near), "the top");
        }

        [UnityTest]
        public IEnumerator AWheelTick_MovesOneRow_HoweverFarTheScrollWouldWheel(
            [Values(18f, 70f, 75f, 200f)] float wheelSize)
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            stage.Scroll.mouseWheelScrollSize = wheelSize;
            stage.Carousel.Centre(4);
            yield return Frames();
            Assert.That(stage.Offset, Is.EqualTo(15f).Within(Near));

            stage.Wheel(stage.Scroll.contentViewport, 1f);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near), "row 1 to row 2");

            stage.Wheel(stage.Scroll.contentViewport, 1f);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "then row 3");

            stage.Wheel(stage.Scroll.contentViewport, -1f);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near), "and back to row 2");
        }

        [UnityTest]
        public IEnumerator TwoWheelTicksBeforeAFrame_MoveTwoRows()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            stage.Carousel.Centre(4);
            yield return Frames();

            stage.Wheel(stage.Scroll.contentViewport, 1f);
            stage.Wheel(stage.Scroll.contentViewport, 1f);
            yield return stage.Rest();

            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "row 1 to row 3");
        }

        [UnityTest]
        public IEnumerator TheWheel_StopsAtEitherEnd_AndLeavesSidewaysAndZoom()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            stage.Wheel(stage.Items[0], -1f);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(0f).Within(Near), "nothing above the top");

            stage.Wheel(stage.Items[0], 1f);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(15f).Within(Near), "row 0 to row 1");

            stage.Carousel.Centre(17);
            stage.Wheel(stage.Items[17], 1f);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(150f).Within(Near), "nothing below the bottom");

            stage.Wheel(stage.Items[17], -1f);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "the last row to row 3");

            stage.Wheel(stage.Items[13], 1f, sideways: true);
            stage.Wheel(stage.Items[13], 1f, ctrl: true);
            yield return Frames();
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "sideways and zoom don't move it");
        }

        [UnityTest]
        public IEnumerator AFocusedEntry_ComesToTheMiddle()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            stage.Items[13].Focus();
            yield return null;
            yield return stage.Rest();

            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "entry 13 is in row 3");
        }

        // Presses the list where it shows, scrolls to the offset, holds still until the drag's speed has gone, and lets go.
        private static IEnumerator Drag(CarouselStage stage, float to)
        {
            Mouse<PointerDownEvent>(stage.Scroll.contentViewport, EventType.MouseDown);
            yield return null;
            stage.Offset = to;
            yield return new WaitForSecondsRealtime(0.4f);
            Mouse<PointerUpEvent>(stage.Scroll.contentViewport, EventType.MouseUp);
            yield return stage.Rest();
        }

        // Presses at an offset, scrolls quickly towards another over four frames of at least 20 ms, and lets go.
        private static IEnumerator Fling(CarouselStage stage, float from, float to)
        {
            stage.Offset = from;
            Mouse<PointerDownEvent>(stage.Scroll.contentViewport, EventType.MouseDown);
            for (var step = 1; step <= 4; step++)
            {
                yield return new WaitForSecondsRealtime(0.02f);
                stage.Offset = Mathf.Lerp(from, to, step / 4f);
            }

            yield return null;
            Mouse<PointerUpEvent>(stage.Scroll.contentViewport, EventType.MouseUp);
            yield return stage.Rest();
        }
    }
}
