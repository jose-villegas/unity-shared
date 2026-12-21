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
        // Beside the list, on nothing.
        private static readonly Vector2 Elsewhere = new(600f, 500f);

        [UnityTest]
        public IEnumerator ATapOnAnEntry_EvenOneThatWobblesLessThanADrag_ClicksItOnce_AndLeavesTheList(
            [Values(0f, 5f)] float wobble)
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;
            var lift = at - new Vector2(0f, wobble);

            stage.Touch<PointerDownEvent>(at);
            yield return null;
            stage.Touch<PointerMoveEvent>(lift);
            yield return null;
            stage.Touch<PointerUpEvent>(lift, pressed: false);
            yield return Frames();

            Assert.That(stage.Clicks[5], Is.EqualTo(1));
            Assert.That(stage.Carousel.Moving, Is.False, "the carousel stopped following the finger");
            Assert.That(stage.Offset, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ADragFromAnEntry_DoesNotClick_AndSettles_WhereverItLifts([Values(false, true)] bool outside)
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;

            yield return Swipe(stage, at, 100f);
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near), "the scroll followed the finger");
            // Outside: beside the list, at the height the finger held it.
            var lift = outside ? new Vector2(600f, at.y - 100f) : at - new Vector2(0f, 100f);
            stage.Touch<PointerMoveEvent>(lift);
            yield return null;
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near));
            yield return LiftToRest(stage, lift);
            Assert.That(stage.Clicks[5], Is.Zero);
        }

        [UnityTest]
        public IEnumerator ADragLiftedOverTheEntryItPressed_DoesNotClickIt(
            [Values(20f, 60f)] float distance, [Values(1f, 2f)] float scale)
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true, scale: scale);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;

            yield return Swipe(stage, at, distance);
            Assert.That(stage.Offset, Is.EqualTo(distance).Within(Near), "the scroll followed the finger");
            Assert.That(stage.Items[5].HasPointerCapture(Finger), Is.False, "and took it from the entry");
            yield return LiftOverEntry(stage, at, distance);
            Assert.That(stage.Offset, Is.EqualTo(distance < 30f ? 15f : 75f).Within(Near), "the nearest row");
        }

        [UnityTest]
        public IEnumerator AnotherFingerLiftingBeforeTheDragBegins_LeavesTheCarouselToFollow()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;

            stage.Touch<PointerDownEvent>(at);
            yield return null;
            stage.Touch<PointerMoveEvent>(at - new Vector2(0f, 5f));
            yield return null;
            // The scroll ends its drag on this lift, before it began.
            stage.Touch<PointerDownEvent>(Elsewhere, finger: 1);
            yield return null;
            stage.Touch<PointerUpEvent>(Elsewhere, finger: 1, pressed: false);
            yield return null;
            yield return Swipe(stage, at, 60f, press: false);

            Assert.That(stage.Offset, Is.EqualTo(60f).Within(Near), "the carousel followed the finger");
            Assert.That(stage.Items[5].HasPointerCapture(Finger), Is.False, "and took it from the entry");
            yield return LiftOverEntry(stage, at, 60f);
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));
        }

        [UnityTest]
        public IEnumerator DraggingAScrollInAnEntry_MovesItAndNotTheList()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            var inner = InnerScroll(stage.Items[0], 200f);
            yield return Frames();
            var at = inner.contentViewport.worldBound.center;

            stage.Touch<PointerDownEvent>(at);
            yield return null;
            for (var moved = 10f; moved <= 30f; moved += 10f)
            {
                stage.Touch<PointerMoveEvent>(at - new Vector2(0f, moved));
                yield return null;
                Assert.That(stage.Offset, Is.Zero, $"the list stays put, {moved} up");
            }

            Assert.That(inner.scrollOffset.y, Is.GreaterThan(0f), "the entry's scroll moved");
            stage.Touch<PointerUpEvent>(at - new Vector2(0f, 30f), pressed: false);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.Zero);
        }

        [UnityTest]
        public IEnumerator AnotherFingersCancelOutsideTheList_LeavesTheFirstDragging()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[6].worldBound.center;

            yield return Swipe(stage, at, 100f);
            stage.Touch<PointerDownEvent>(Elsewhere, finger: 1);
            yield return null;
            stage.Touch<PointerCancelEvent>(Elsewhere, finger: 1, pressed: false);
            yield return new WaitForSecondsRealtime(0.3f);

            Assert.That(stage.Carousel.Moving, Is.True, "the first finger still holds the list");
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near), "and nothing settled under it");

            yield return LiftToRest(stage, at - new Vector2(0f, 100f));
        }

        [UnityTest]
        public IEnumerator AnotherFingerOnAnEntry_NeitherPressesIt_NorEndsTheDrag([Values(false, true)] bool cancel)
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage(buttons: true);
            yield return Frames();
            var at = stage.Items[5].worldBound.center;

            yield return Swipe(stage, at, 60f);
            var other = stage.Items[9].worldBound.center;
            Assert.That(stage.Scroll.contentViewport.worldBound.Contains(other), "entry 9 shows");
            stage.Touch<PointerDownEvent>(other, finger: 1);
            yield return null;
            if (cancel)
            {
                stage.Touch<PointerCancelEvent>(other, finger: 1, pressed: false);
            }
            else
            {
                stage.Touch<PointerUpEvent>(other, finger: 1, pressed: false);
            }

            yield return null;
            for (var moved = 70f; moved <= 100f; moved += 10f)
            {
                stage.Touch<PointerMoveEvent>(at - new Vector2(0f, moved));
                yield return null;
            }

            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near), "the list still follows the first finger");
            Assert.That(stage.Carousel.Moving, Is.True, "and hasn't settled under it");
            Assert.That(stage.Clicks, Is.All.Zero, "no entry was pressed");

            yield return new WaitForSecondsRealtime(0.4f);
            yield return LiftToRest(stage, at - new Vector2(0f, 100f));
            Assert.That(stage.Clicks, Is.All.Zero);
        }

        // Lifts the finger that held the list at 100: it settles row 2 across the middle.
        private static IEnumerator LiftToRest(CarouselStage stage, Vector2 lift)
        {
            stage.Touch<PointerUpEvent>(lift, pressed: false);
            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));
        }

        // Lifts the finger over the pressed entry, which moved up with it inside the list: no click, and it settles.
        private static IEnumerator LiftOverEntry(CarouselStage stage, Vector2 pressedAt, float distance)
        {
            var lift = stage.Items[5].worldBound.center;
            Assert.That(lift.y, Is.EqualTo(pressedAt.y - distance).Within(Near), "the entry moved with the finger");
            Assert.That(stage.Scroll.contentViewport.worldBound.Contains(lift), "and still shows");
            stage.Touch<PointerUpEvent>(lift, pressed: false);
            yield return stage.Rest();
            Assert.That(stage.Clicks[5], Is.Zero, "lifting over it didn't click it");
        }

        // A finger down on a point (unless already down there) that moves up by the distance in 10-unit steps, one
        // a frame, then holds still.
        private static IEnumerator Swipe(CarouselStage stage, Vector2 at, float distance, bool press = true)
        {
            if (press)
            {
                stage.Touch<PointerDownEvent>(at);
                yield return null;
            }

            for (var moved = 10f; moved <= distance; moved += 10f)
            {
                stage.Touch<PointerMoveEvent>(at - new Vector2(0f, moved));
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.4f);
        }
    }
}
