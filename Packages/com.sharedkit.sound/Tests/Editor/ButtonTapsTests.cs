using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shared.Sound.Tests
{
    public class ButtonTapsTests : PlayModeTest
    {
        private VisualElement root;
        private ButtonTaps buttonTaps;
        private int taps;
        private int clicks;

        [UnitySetUp]
        public IEnumerator ShowAPanel()
        {
            var settings = Make(ScriptableObject.CreateInstance<PanelSettings>());
            settings.themeStyleSheet = Make(ScriptableObject.CreateInstance<ThemeStyleSheet>());
            var document = Make(new GameObject("Document")).AddComponent<UIDocument>();
            document.panelSettings = settings;
            root = document.rootVisualElement;
            taps = clicks = 0;
            buttonTaps = new ButtonTaps(root, () => taps++);
            yield return null;
        }

        protected override void TearDown()
        {
            buttonTaps.Dispose();
        }

        [UnityTest]
        public IEnumerator EachWayToActivateAButton_TapsOnce()
        {
            var button = Add();
            yield return null;

            Click(button);
            Assert.AreEqual(1, taps, "mouse");
            Touch(button);
            Assert.AreEqual(2, taps, "touch");
            Submit(button);
            Assert.AreEqual(3, taps, "keyboard");
            Assert.AreEqual(3, clicks, "as often as the button itself");
        }

        [UnityTest]
        public IEnumerator AButtonAddedLaterOrAgain_Taps()
        {
            var group = new VisualElement();
            var button = Add();
            button.RemoveFromHierarchy();
            group.Add(button);
            root.Add(group);
            yield return null;
            Click(button);
            Assert.AreEqual(1, taps);

            group.RemoveFromHierarchy();
            root.Add(group);
            yield return null;
            Click(button);
            Submit(button);
            Assert.AreEqual(3, taps);
        }

        [UnityTest]
        public IEnumerator APressOnAButtonsContents_TapsOnce()
        {
            var button = Add();
            var icon = new VisualElement();
            icon.style.flexGrow = 1f;
            button.Add(icon);
            yield return null;
            Click(icon);
            Assert.AreEqual(1, taps);
        }

        [UnityTest]
        public IEnumerator ADisabledButton_DoesNotTap_UntilEnabled()
        {
            var button = Add();
            button.SetEnabled(false);
            yield return null;
            Click(button);
            Touch(button);
            Submit(button);
            Assert.AreEqual(0, taps);

            button.SetEnabled(true);
            Click(button);
            Assert.AreEqual(1, taps);
        }

        [UnityTest]
        public IEnumerator AButtonThatDisablesOrRemovesItself_StillTapsOnce()
        {
            var disables = Add();
            disables.clicked += () => disables.SetEnabled(false);
            var removes = Add();
            removes.clicked += removes.RemoveFromHierarchy;
            yield return null;
            Click(disables);
            Assert.AreEqual(1, taps);
            Click(removes);
            Assert.AreEqual(2, taps);
        }

        [UnityTest]
        public IEnumerator WhatDoesNotActivateAButton_DoesNotTap()
        {
            var button = Add();
            var label = new Label();
            label.style.height = 40f;
            root.Add(label);
            yield return null;

            var center = button.worldBound.center;
            Send(PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, center)));
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, center + new Vector2(0f, 500f))));
            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, center + new Vector2(0f, 500f))));
            Assert.AreEqual(0, taps, "let go outside");
            Click(label);
            Assert.AreEqual(0, taps, "not a button");
        }

        [UnityTest]
        public IEnumerator AfterDispose_NothingTaps()
        {
            var button = Add();
            yield return null;
            Click(button);
            buttonTaps.Dispose();
            Click(button);
            Submit(button);
            Assert.AreEqual(1, taps);
            Assert.AreEqual(3, clicks);
        }

        [UnityTest]
        public IEnumerator AButtonWhoseClickableIsReplaced_StillTapsOnce_AndTheOldOneIsLetGo()
        {
            var button = Add();
            yield return null;
            Click(button);
            var old = button.clickable;
            button.clickable = new Clickable(() => clicks++);
            Click(button);
            Submit(button);
            Assert.AreEqual(3, taps);
            Assert.AreEqual(3, clicks);

            buttonTaps.Dispose();
            Click(button);
            button.clickable = old;
            Click(button);
            Assert.AreEqual(5, clicks);
            Assert.AreEqual(3, taps, "neither is listened to");
        }

        [UnityTest]
        public IEnumerator AButtonWithoutAClickable_IsLeftWithoutOne()
        {
            var button = Add();
            yield return null;
            Click(button);
            button.clickable = null;
            Click(button);
            Submit(button);
            Assert.IsNull(button.clickable);
            Assert.AreEqual(1, taps);

            button.clickable = new Clickable(() => clicks++);
            Click(button);
            Assert.AreEqual(2, taps);
        }

        [UnityTest]
        public IEnumerator AClickableHandedToAnotherButtonDuringItsClick_TapsOnceThere([Values] bool keyboard)
        {
            var from = Add();
            var to = Add();
            var handed = from.clickable;
            from.clicked += () =>
            {
                if (from.clickable == handed)
                {
                    from.clickable = new Clickable(() => clicks++);
                    to.clickable = handed;
                }
            };
            yield return null;

            Activate(from, keyboard);
            Assert.AreEqual(1, taps, "its own click");
            Assert.AreSame(handed, to.clickable);
            Activate(to, keyboard);
            Assert.AreEqual(2, taps, "where it is now");
            Activate(from, keyboard);
            Assert.AreEqual(3, taps, "where it was");
            Activate(to, keyboard);
            Assert.AreEqual(4, taps, "still listened to");
            Assert.AreEqual(4, clicks);

            buttonTaps.Dispose();
            Activate(from, keyboard);
            Activate(to, keyboard);
            Assert.AreEqual(6, clicks);
            Assert.AreEqual(4, taps, "nothing after Dispose");
        }

        [UnityTest]
        public IEnumerator DisposedByItsOwnTap_TapsNoMore([Values] bool keyboard)
        {
            buttonTaps.Dispose();
            buttonTaps = new ButtonTaps(root, () =>
            {
                taps++;
                buttonTaps.Dispose();
            });
            var button = Add();
            yield return null;
            Activate(button, keyboard);
            Activate(button, keyboard);
            Assert.AreEqual(2, clicks);
            Assert.AreEqual(1, taps);
        }

        [UnityTest]
        public IEnumerator DisposedDuringThePress_DoesNotTap([Values] bool keyboard)
        {
            // The game's own callback on the root, ahead of the one under test.
            buttonTaps.Dispose();
            root.RegisterCallback<PointerDownEvent>(_ => buttonTaps.Dispose(), TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationSubmitEvent>(_ => buttonTaps.Dispose(), TrickleDown.TrickleDown);
            buttonTaps = new ButtonTaps(root, () => taps++);
            var button = Add();
            yield return null;
            Activate(button, keyboard);
            Activate(button, keyboard);
            Assert.AreEqual(2, clicks);
            Assert.AreEqual(0, taps);
        }

        private void Activate(Button button, bool keyboard)
        {
            if (keyboard)
            {
                Submit(button);
            }
            else
            {
                Click(button);
            }
        }

        private Button Add()
        {
            var button = new Button(() => clicks++);
            button.style.width = 100f;
            button.style.height = 40f;
            root.Add(button);
            return button;
        }

        private void Click(VisualElement element)
        {
            var center = element.worldBound.center;
            Send(PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, center)));
            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, center)));
        }

        private void Touch(VisualElement element)
        {
            var touch = new Touch { fingerId = 0, position = element.worldBound.center, phase = TouchPhase.Began };
            Send(PointerDownEvent.GetPooled(touch));
            touch.phase = TouchPhase.Ended;
            Send(PointerUpEvent.GetPooled(touch));
        }

        private static void Submit(VisualElement element)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = element;
            element.SendEvent(submit);
        }

        private static Event Mouse(EventType type, Vector2 position)
        {
            return new Event { type = type, mousePosition = position, button = 0, clickCount = 1 };
        }

        private void Send(EventBase evt)
        {
            using (evt)
            {
                root.panel.visualTree.SendEvent(evt);
            }
        }
    }
}
