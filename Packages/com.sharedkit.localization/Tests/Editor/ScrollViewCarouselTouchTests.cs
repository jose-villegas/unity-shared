using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static Shared.Localization.Tests.CarouselStage;

namespace Shared.Localization.Tests
{
    /// <summary>
    ///     Touches on button entries, dispatched by the panel at a position so that the buttons and the scroll take
    ///     and pass the pointer capture as they do under a finger, and the scroll drags itself (see
    ///     <see cref="CarouselStage"/>).
    /// </summary>
    public class ScrollViewCarouselTouchTests
    {
        [UnityTest]
        public IEnumerator ATapOnAnEntry_ClicksItOnce_AndLeavesTheList()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;

            stage.Touch<PointerDownEvent>(at);
            yield return null;
            stage.Touch<PointerUpEvent>(at, pressed: false);
            yield return Frames();

            Assert.That(stage.Clicks[5], Is.EqualTo(1));
            Assert.That(stage.Carousel.Moving, Is.False, "the carousel stopped following the finger");
            Assert.That(stage.Offset, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ADragFromAnEntry_DoesNotClick_AndSettles()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;

            yield return Swipe(stage, at, 100f);
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near), "the scroll followed the finger");
            stage.Touch<PointerUpEvent>(at - new Vector2(0f, 100f), pressed: false);
            yield return stage.Rest();

            Assert.That(stage.Clicks[5], Is.Zero);
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));
        }

        [UnityTest]
        public IEnumerator LiftingOutsideTheList_Settles()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;

            yield return Swipe(stage, at, 100f);
            // Beside the list, at the height the finger held it.
            var outside = new Vector2(600f, at.y - 100f);
            stage.Touch<PointerMoveEvent>(outside);
            yield return null;
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near));
            stage.Touch<PointerUpEvent>(outside, pressed: false);
            yield return stage.Rest();

            Assert.That(stage.Clicks[5], Is.Zero);
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));
        }

        [UnityTest]
        public IEnumerator AnotherFingersCancel_LeavesTheFirstDragging()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;
            var elsewhere = new Vector2(600f, 500f);

            yield return Swipe(stage, at, 100f);
            stage.Touch<PointerDownEvent>(elsewhere, finger: 1);
            yield return null;
            stage.Touch<PointerCancelEvent>(elsewhere, finger: 1, pressed: false);
            yield return new WaitForSecondsRealtime(0.3f);

            Assert.That(stage.Carousel.Moving, Is.True, "the first finger still holds the list");
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near), "and nothing settled under it");

            stage.Touch<PointerUpEvent>(at - new Vector2(0f, 100f), pressed: false);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));
        }

        // A finger down on a point that moves up by the distance in 10-unit steps, one a frame, then holds still.
        private static IEnumerator Swipe(CarouselStage stage, Vector2 at, float distance)
        {
            stage.Touch<PointerDownEvent>(at);
            yield return null;
            for (var moved = 10f; moved <= distance; moved += 10f)
            {
                stage.Touch<PointerMoveEvent>(at - new Vector2(0f, moved));
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.4f);
        }
    }
}
