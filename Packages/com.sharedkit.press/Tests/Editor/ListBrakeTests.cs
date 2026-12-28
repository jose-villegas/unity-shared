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
        public IEnumerator ATapAfterTheFingerRested_Clicks_AndTheListDoesNotJumpOn([Values] bool braked)
        {
            yield return Show(40, braked);
            yield return Slide(10f, 6);
            yield return Pass(0.4f);
            var offset = list.scrollOffset.y;
            Assert.Greater(offset, 10f, "it slid");
            Touch(TouchPhase.Ended, 60f);
            yield return Pass(0.1f);
            if (braked)
            {
                Assert.AreEqual(offset, list.scrollOffset.y, 0.01f, "it stays where the finger left it");
            }

            yield return Tap();
            // Without the brake this is Unity's own. Once it fails there, Unity has mended it and the brake can go.
            Assert.AreEqual(braked ? 1 : 0, clicks);
        }

        [UnityTest]
        public IEnumerator ATapAfterAFlingToTheEnd_Clicks([Values] bool braked)
        {
            yield return Show(9, braked);
            yield return Slide(30f, 5);
            Touch(TouchPhase.Ended, 150f);
            var most = list.verticalScroller.highValue;
            for (var until = Time.unscaledTime + 2f; list.scrollOffset.y < most && Time.unscaledTime < until;)
            {
                yield return null;
            }

            Assert.AreEqual(most, list.scrollOffset.y, 0.01f, "it is at its end");
            yield return Pass(0.15f);
            yield return Tap();
            Assert.AreEqual(braked ? 1 : 0, clicks);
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

        [UnityTest]
        public IEnumerator TheListKeepsItsOwnRunOut()
        {
            yield return Show(40, true);
            list.scrollDecelerationRate = 0.3f;
            yield return Slide(10f, 6);
            yield return Pass(0.4f);
            Touch(TouchPhase.Ended, 60f);
            yield return Pass(0.1f);
            Assert.AreEqual(0f, list.scrollDecelerationRate, "stopped");
            Touch(TouchPhase.Began, 0f);
            Assert.AreEqual(0.3f, list.scrollDecelerationRate, "back with the next finger");
            Touch(TouchPhase.Ended, 0f);

            yield return Slide(10f, 6);
            yield return Pass(0.4f);
            Touch(TouchPhase.Ended, 60f);
            brake.Dispose();
            Assert.AreEqual(0.3f, list.scrollDecelerationRate, "back when the game lets go of it");
            brake = new ListBrake(root);

            list.scrollDecelerationRate = 0f;
            yield return Slide(10f, 6);
            Touch(TouchPhase.Ended, 60f);
            yield return Pass(0.15f);
            Touch(TouchPhase.Began, 0f);
            Assert.AreEqual(0f, list.scrollDecelerationRate, "one without run-out is left alone");
            Touch(TouchPhase.Ended, 0f);
        }

        private IEnumerator Show(int rows, bool braked)
        {
            list = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.Hidden };
            list.style.width = 200f;
            list.style.height = 200f;
            root.Add(list);
            for (var i = 0; i < rows; i++)
            {
                var button = new Button(() => clicks++);
                button.style.height = 40f;
                button.style.marginTop = button.style.marginBottom = 0f;
                button.style.flexShrink = 0f;
                list.Add(button);
            }

            brake = braked ? new ListBrake(root) : null;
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
        private void Touch(TouchPhase phase, float up)
        {
            var at = list.contentViewport.worldBound;
            var touch = new Touch { position = new Vector2(at.center.x, at.yMax - 10f - up), phase = phase, pressure = 1f };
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
