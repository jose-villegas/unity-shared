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
            _menu = CreateMenu();
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            _menu?.Dispose();
            if (_screen.added)
            {
                InputSystem.RemoveDevice(_screen);
            }
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.settings.updateMode = _mode;
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _routing;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator IdleUpdatesOtherDevicesAndMovementSkipTouchScans()
        {
            var input = _menu.Input;
            var before = input.TouchScans;
            for (var i = 0; i < 10; i++)
            {
                InputSystem.Update();
            }
            Assert.AreEqual(before, input.TouchScans, "idle");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A));
            InputSystem.Update();
            Assert.AreEqual(before, input.TouchScans, "keyboard");
            Finger(1, TouchPhase.Began);
            InputSystem.Update();
            Assert.AreEqual(before + 1, input.TouchScans, "initial contact");
            for (var i = 1; i <= 32; i++)
            {
                Finger(1, TouchPhase.Moved, i);
                InputSystem.Update();
            }
            Assert.AreEqual(before + 1, input.TouchScans, "movement");
            Finger(1, TouchPhase.Ended);
            InputSystem.Update();
            yield return null;
            Assert.IsFalse(_menu.IsOpen);
        }

        [UnityTest]
        public IEnumerator RemovingTheScreenDuringACloseReleasesTheHoldWithoutAScan()
        {
            var releases = 0;
            _menu.Closed += () => releases++;
            _menu.Open();
            for (var id = 1; id <= 3; id++)
            {
                Finger(id, TouchPhase.Began);
            }
            InputSystem.Update();
            _menu.Tick();
            Assert.IsFalse(_menu.IsOpen);
            Assert.IsTrue(_menu.Input.SuppressTouches);
            var scans = _menu.Input.TouchScans;
            InputSystem.RemoveDevice(_screen);
            _menu.Tick();
            Assert.IsFalse(_menu.Input.SuppressTouches);
            yield return null;
            Assert.AreEqual(0, releases);
            yield return null;
            yield return null;
            Assert.AreEqual(1, releases);
            Assert.AreEqual(scans, _menu.Input.TouchScans);
        }

        [UnityTest]
        public IEnumerator OnlyTheReplacementMenuReceivesTheKey()
        {
            var old = _menu.Input;
            _menu.Dispose();
            _menu = CreateMenu();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Backquote));
            InputSystem.Update();
            _menu.Tick();
            Assert.IsTrue(_menu.IsOpen);
            Assert.AreEqual(0, old.Consume().Toggles);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReplacingTheMenuDuringKeyboardAdditionLeavesOnlyTheNewListener()
        {
            _menu.Dispose();
            InputSystem.onDeviceChange += Replace;
            Keyboard added = null;
            try
            {
                _menu = CreateMenu();
                var old = _menu.Input;
                added = InputSystem.AddDevice<Keyboard>();
                Assert.AreNotSame(old, _menu.Input);
                InputSystem.QueueStateEvent(added, new KeyboardState(Key.Backquote));
                InputSystem.Update();
                Assert.AreEqual(0, old.Consume().Toggles);
                Assert.AreEqual(1, _menu.Input.Consume().Toggles);
            }
            finally
            {
                InputSystem.onDeviceChange -= Replace;
                if (added != null)
                {
                    InputSystem.RemoveDevice(added);
                }
            }
            yield return null;

            void Replace(InputDevice device, InputDeviceChange change)
            {
                if (device is Keyboard && change == InputDeviceChange.Added)
                {
                    _menu.Dispose();
                    _menu = CreateMenu();
                }
            }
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

        private static CheatMenu CreateMenu() => CheatMenu.Create(AssetDatabase.LoadAssetAtPath<CheatSkin>(
            "Packages/com.sharedkit.cheats/Look/Default.asset"));

        private void Finger(int id, TouchPhase phase, int offset = 0)
        {
            InputSystem.QueueStateEvent(_screen, new TouchState
            {
                touchId = id,
                phase = phase,
                position = new Vector2(30 * id + offset, 100)
            });
        }
    }
}
