using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shared.Press.Tests
{
    // In real time, as the list runs out in it.
    public class ListBrakeTests
    {
        private readonly List<Object> made = new();
        private bool optionsEnabled;
        private EnterPlayModeOptions options;
        private VisualElement root;
        private VisualElement screen;
        private ScrollView list;
        private ListBrake brake;
        private int clicks;

        [UnitySetUp]
        public IEnumerator ShowAPanel()
        {
            optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            yield return new EnterPlayMode(false);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            made.Add(settings);
            settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            made.Add(settings.themeStyleSheet);
            var holder = new GameObject("Document");
            made.Add(holder);
            var document = holder.AddComponent<UIDocument>();
            document.panelSettings = settings;
            root = document.rootVisualElement;
            clicks = 0;
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            brake?.Dispose();
            brake = null;
            foreach (var item in made)
            {
                Object.DestroyImmediate(item);
            }

            made.Clear();
            yield return new ExitPlayMode();
            EditorSettings.enterPlayModeOptions = options;
            EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
        }

        [UnityTest]
        public IEnumerator ATapAfterTheFingerRested_Clicks_AndTheListDoesNotJumpOn([Values] bool braked, [Values] bool atOnce)
        {
            yield return Show(40, braked);
            var own = list.scrollDecelerationRate;
            yield return Slide(10f, 6);
            yield return Pass(0.4f);
            var offset = list.scrollOffset.y;
            Assert.Greater(offset, 10f, "it slid");
            Touch(TouchPhase.Ended, 60f);
            // At once is before the next step of Unity's own run-out.
            if (!atOnce)
            {
                yield return Pass(0.1f);
            }

            if (braked)
            {
                Assert.AreEqual(offset, list.scrollOffset.y, 0.01f, "it stays where the finger left it");
            }

            yield return Tap();
            // Without the brake this is Unity's own. Once it fails there, Unity has mended it and the brake can go.
            Assert.AreEqual(braked ? 1 : 0, clicks);
            Assert.AreEqual(own, list.scrollDecelerationRate);
        }

        [UnityTest]
        public IEnumerator ATapAfterAFlingToTheEnd_Clicks([Values] bool braked, [Values] bool atOnce)
        {
            yield return Show(9, braked);
            yield return Slide(30f, 5);
            Touch(TouchPhase.Ended, 150f);
            yield return ToTheEnd();
            if (!atOnce)
            {
                yield return Pass(0.15f);
            }

            var most = list.scrollOffset.y;
            yield return Tap();
            Assert.AreEqual(braked ? 1 : 0, clicks);
            Assert.AreEqual(most, list.scrollOffset.y, 0.01f, "it stays there");
        }

        [UnityTest]
        public IEnumerator AMoveThatDoesNotMoveTheList_IsStillARest([Values("across", "finger", "mouse")] string what)
        {
            yield return Show(40, true);
            yield return Slide(10f, 6);
            var way = 0f;
            for (var until = Time.unscaledTime + 0.4f; Time.unscaledTime < until;)
            {
                yield return null;
                way = 5f - way;
                if (what == "across")
                {
                    Touch(TouchPhase.Moved, 60f, 0, way / 5f);
                }
                else if (what == "mouse")
                {
                    using var evt = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = At(100f + way) });
                    root.panel.visualTree.SendEvent(evt);
                }
                else
                {
                    Touch(TouchPhase.Moved, 100f + way, 1);
                }
            }

            var offset = list.scrollOffset.y;
            Touch(TouchPhase.Ended, 60f);
            yield return Pass(0.1f);
            Assert.AreEqual(offset, list.scrollOffset.y, 0.01f, "it stays where the finger left it");
            yield return Tap();
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator AListMovedToAnotherScreenWhileItRunsOut_RunsOnThere_AndTheTapAtItsEndClicks([Values] bool disposed)
        {
            yield return Show(12, true);
            yield return Slide(30f, 5);
            Touch(TouchPhase.Ended, 150f);
            var other = new VisualElement();
            root.Add(other);
            using var there = new ListBrake(other);
            var own = list.scrollDecelerationRate;
            other.Add(list);
            if (disposed)
            {
                brake.Dispose();
            }

            var offset = list.scrollOffset.y;
            yield return ToTheEnd();
            Assert.Greater(list.scrollOffset.y, offset, "it ran on");
            Assert.AreEqual(own, list.scrollDecelerationRate);
            yield return Tap();
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator AListTakenAwayWhileItRunsOut_AndPutBack_RunsOn_AndTheTapAtItsEndClicks()
        {
            yield return Show(12, true);
            yield return Slide(30f, 5);
            Touch(TouchPhase.Ended, 150f);
            var own = list.scrollDecelerationRate;
            var offset = list.scrollOffset.y;
            list.RemoveFromHierarchy();
            yield return Pass(0.1f);
            Assert.AreEqual(offset, list.scrollOffset.y, 0.01f, "it waits");
            Assert.AreEqual(own, list.scrollDecelerationRate);
            screen.Add(list);
            yield return ToTheEnd();
            Assert.Greater(list.scrollOffset.y, offset, "it ran on");
            yield return Tap();
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator AListInAList_ATapAfterTheFingerRested_Clicks_WhicheverSlid([Values] bool inner)
        {
            yield return Show(20, true);
            var within = list;
            within.style.height = 300f;
            within.style.flexShrink = 0f;
            list = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.Hidden };
            list.style.width = 200f;
            list.style.height = 200f;
            screen.Add(list);
            list.Add(within);
            var filler = new VisualElement();
            filler.style.height = 600f;
            filler.style.flexShrink = 0f;
            list.Add(filler);
            yield return null;
            yield return null;
            if (!inner)
            {
                // Nothing left to slide there, so Unity hands the finger on to the outer one.
                within.scrollOffset = new Vector2(0f, within.verticalScroller.highValue);
                yield return null;
            }

            var (slid, other) = inner ? (within, list) : (list, within);
            var (before, still) = (slid.scrollOffset.y, other.scrollOffset.y);
            yield return Slide(10f, 6);
            yield return Pass(0.4f);
            var offset = slid.scrollOffset.y;
            Assert.Greater(offset, before + 10f, "it slid");
            Touch(TouchPhase.Ended, 60f);
            yield return Tap();
            Assert.AreEqual(1, clicks);
            Assert.AreEqual(offset, slid.scrollOffset.y, 0.01f, "it stays where the finger left it");
            Assert.AreEqual(still, other.scrollOffset.y, 0.01f, "and the other one where it was");
        }

        [UnityTest]
        public IEnumerator AListTakenAwayUnderAFinger_ChangesNothingWhileItLeaves_AndTheNextTapClicks()
        {
            yield return Show(40, true);
            yield return Slide(10f, 6);
            var offset = list.scrollOffset.y;
            var shift = list.contentContainer.style.translate;
            list.RemoveFromHierarchy();
            Assert.AreEqual(shift, list.contentContainer.style.translate);
            using (var up = PointerUpEvent.GetPooled(new Touch { phase = TouchPhase.Ended, position = new Vector2(5f, 5f) }))
            {
                root.panel.visualTree.SendEvent(up);
            }

            yield return null;
            screen.Add(list);
            yield return null;
            yield return null;
            Assert.AreEqual(offset, list.scrollOffset.y, 0.01f);
            yield return Tap();
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator AFling_StillRunsOut_AndATapOnlyStopsIt()
        {
            yield return Show(80, true);
            var own = list.scrollDecelerationRate;
            yield return Slide(30f, 5);
            var offset = list.scrollOffset.y;
            Touch(TouchPhase.Ended, 150f);
            yield return Pass(0.25f);
            var later = list.scrollOffset.y;
            Assert.Greater(later, offset + 20f, "it runs on");
            Assert.AreEqual(own, list.scrollDecelerationRate, "with its own run-out");
            yield return null;
            yield return Pass(0.05f);
            Assert.Greater(list.scrollOffset.y, later, "and is still moving");
            yield return Tap();
            Assert.AreEqual(0, clicks, "the tap only stops it");
            var stopped = list.scrollOffset.y;
            yield return Pass(0.15f);
            Assert.AreEqual(stopped, list.scrollOffset.y, 0.01f);
            yield return Tap();
            Assert.AreEqual(1, clicks, "and the next one counts");
        }

        private IEnumerator Show(int rows, bool braked)
        {
            list = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.Hidden };
            list.style.width = 200f;
            list.style.height = 200f;
            screen = new VisualElement();
            root.Add(screen);
            screen.Add(list);
            for (var i = 0; i < rows; i++)
            {
                var button = new Button(() => clicks++);
                button.style.height = 40f;
                button.style.marginTop = button.style.marginBottom = 0f;
                button.style.flexShrink = 0f;
                list.Add(button);
            }

            brake = braked ? new ListBrake(screen) : null;
            yield return null;
            yield return null;
        }

        // Up from the middle, one move in each frame, and the finger stays down.
        private IEnumerator Slide(float step, int steps)
        {
            Touch(TouchPhase.Began, 0f);
            for (var i = 1; i <= steps; i++)
            {
                yield return null;
                Touch(TouchPhase.Moved, i * step);
            }
        }

        private IEnumerator ToTheEnd()
        {
            for (var until = Time.unscaledTime + 3f; list.scrollOffset.y < list.verticalScroller.highValue && Time.unscaledTime < until;)
            {
                yield return null;
            }

            Assert.AreEqual(list.verticalScroller.highValue, list.scrollOffset.y, 0.01f, "it is at its end");
        }

        private IEnumerator Tap()
        {
            Touch(TouchPhase.Began, 90f);
            yield return null;
            Touch(TouchPhase.Ended, 90f);
            yield return null;
        }

        private static IEnumerator Pass(float seconds)
        {
            for (var until = Time.unscaledTime + seconds; Time.unscaledTime < until;)
            {
                yield return null;
            }
        }

        // So far above the lower end of the list.
        private Vector2 At(float up)
        {
            var view = list.contentViewport.worldBound;
            return new Vector2(view.center.x, view.yMax - 10f - up);
        }

        private void Touch(TouchPhase phase, float up, int finger = 0, float across = 0f)
        {
            var touch = new Touch { fingerId = finger, position = At(up) + across * Vector2.right, phase = phase, pressure = 1f };
            using EventBase evt = phase switch
            {
                TouchPhase.Began => PointerDownEvent.GetPooled(touch),
                TouchPhase.Moved => PointerMoveEvent.GetPooled(touch),
                _ => PointerUpEvent.GetPooled(touch)
            };
            root.panel.visualTree.SendEvent(evt);
        }
    }
}
