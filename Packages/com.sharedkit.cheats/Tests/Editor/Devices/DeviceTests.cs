using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Shared.Cheats.Tests
{
    public sealed class DeviceTests
    {
        private Keyboard _keyboard;
        private Touchscreen _screen;
        private CheatMenu _menu;
        private InputSettings.UpdateMode _mode;
        private InputSettings.BackgroundBehavior _background;
        private InputSettings.EditorInputBehaviorInPlayMode _routing;

        [UnitySetUp]
        public IEnumerator Enter()
        {
            yield return new EnterPlayMode();
            var settings = InputSystem.settings;
            _mode = settings.updateMode;
            _background = settings.backgroundBehavior;
            _routing = settings.editorInputBehaviorInPlayMode;
            settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _screen = InputSystem.AddDevice<Touchscreen>();
            _menu = CheatMenu.Create(AssetDatabase.LoadAssetAtPath<CheatSkin>(
                "Packages/com.sharedkit.cheats/Look/Default.asset"));
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            _menu?.Dispose();
            InputSystem.RemoveDevice(_screen);
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.settings.updateMode = _mode;
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _routing;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AThirdFingerCanTapBetweenTwoMenuTicks()
        {
            Finger(1, TouchPhase.Began);
            Finger(2, TouchPhase.Began);
            Finger(3, TouchPhase.Began);
            Finger(3, TouchPhase.Ended);
            InputSystem.Update();
            _menu.Tick();
            Assert.IsTrue(_menu.IsOpen);
            Finger(1, TouchPhase.Ended);
            Finger(2, TouchPhase.Ended);
            InputSystem.Update();
            yield return null;
            Assert.IsTrue(_menu.IsOpen);
        }

        [UnityTest]
        public IEnumerator InputUpdatesBetweenFramesKeepBothEdges()
        {
            var opens = 0;
            _menu.Opened += () => opens++;
            for (var i = 0; i < 2; i++)
            {
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Backquote));
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                InputSystem.Update();
            }
            _menu.Tick();
            Assert.AreEqual(1, opens);
            Assert.IsFalse(_menu.IsOpen);
            yield return null;
            Assert.IsFalse(_menu.IsOpen);
        }

        [UnityTest]
        public IEnumerator AKeyEdgeIsConsumedOnceAcrossFramesAndEscapeNeedsNoFocus()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Backquote));
            InputSystem.Update();
            _menu.Tick();
            Assert.IsTrue(_menu.IsOpen);
            _menu.Tick();
            Assert.IsTrue(_menu.IsOpen);
            yield return null;
            Assert.IsTrue(_menu.IsOpen);
            var root = _menu.Document.rootVisualElement;
            (root.focusController.focusedElement as VisualElement)?.Blur();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Escape));
            InputSystem.Update();
            _menu.Tick();
            Assert.IsFalse(_menu.IsOpen);
        }

        private void Finger(int id, TouchPhase phase)
        {
            InputSystem.QueueStateEvent(_screen, new TouchState
            {
                touchId = id,
                phase = phase,
                position = new Vector2(30 * id, 100)
            });
        }
    }
}
