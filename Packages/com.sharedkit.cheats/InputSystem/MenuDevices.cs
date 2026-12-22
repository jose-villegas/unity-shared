using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Scripting;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

// Only the startup callback reaches this optional assembly. Let the linker discover it.
[assembly: AlwaysLinkAssembly]

namespace Shared.Cheats
{
    internal sealed class MenuDevices : IInputStateChangeMonitor
    {
        private readonly MenuInput _input;
        private Touchscreen _chord;
        private uint? _lastToggle;
        private bool _disconnected;

        private MenuDevices(MenuInput input)
        {
            _input = input;
            foreach (var device in InputSystem.devices)
            {
                Watch(device, true);
            }
            InputSystem.onDeviceChange += DeviceChanged;
        }

        void IInputStateChangeMonitor.NotifyControlStateChanged(InputControl control, double time,
            InputEventPtr evt, long index)
        {
            if (InputState.currentUpdateType is InputUpdateType.Editor or InputUpdateType.BeforeRender)
            {
                return;
            }
            if (control is KeyControl key && key.isPressed)
            {
                Record(key.keyCode == Key.Backquote, key.keyCode == Key.Escape);
            }
            else if (control is TouchPhaseControl phase)
            {
                TouchChanged((Touchscreen)control.device, phase.ReadValue());
            }
        }

        void IInputStateChangeMonitor.NotifyTimerExpired(InputControl control, double time, long index, int timer)
        {
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Connect()
        {
            MenuInput.Listen = input => new MenuDevices(input).Disconnect;
        }

        private void Disconnect()
        {
            _disconnected = true;
            InputSystem.onDeviceChange -= DeviceChanged;
            foreach (var device in InputSystem.devices)
            {
                Watch(device, false);
            }
        }

        private void DeviceChanged(InputDevice device, InputDeviceChange change)
        {
            // An earlier listener can dispose the menu during this same notification.
            if (_disconnected)
            {
                return;
            }
            if (change == InputDeviceChange.Added)
            {
                Watch(device, true);
            }
            // Removing a device drops its monitors and may omit the final lift.
            else if (device == _chord && change is InputDeviceChange.Removed or InputDeviceChange.Disabled)
            {
                _input.Triggered(false, 0);
                _chord = null;
            }
        }

        private void Watch(InputDevice device, bool add)
        {
            if (device is Touchscreen screen)
            {
                foreach (var touch in screen.touches)
                {
                    Monitor(touch.phase);
                }
            }
            else if (device is Keyboard keyboard)
            {
                Monitor(keyboard.backquoteKey);
                Monitor(keyboard.escapeKey);
            }

            void Monitor(InputControl control)
            {
                if (add)
                {
                    InputState.AddChangeMonitor(control, this);
                }
                else
                {
                    InputState.RemoveChangeMonitor(control, this);
                }
            }
        }

        private void TouchChanged(Touchscreen screen, TouchPhase phase)
        {
            if (phase == TouchPhase.Began && !_input.SuppressTouches)
            {
                if (_input.Triggered(false, Count(screen)))
                {
                    _chord = screen;
                    Record(true, false);
                }
            }
            else if (screen == _chord && phase is TouchPhase.Ended or TouchPhase.Canceled or TouchPhase.None)
            {
                if (!_input.SuppressTouches || Count(screen) == 0)
                {
                    _input.Triggered(false, 0);
                    _chord = null;
                }
            }
        }

        private void Record(bool toggle, bool escape)
        {
            // A chord and backquote in one update count as a single toggle.
            if (toggle && _lastToggle != InputState.updateCount)
            {
                _lastToggle = InputState.updateCount;
                _input.Record(true, false);
            }
            if (escape)
            {
                _input.Record(false, true);
            }
        }

        private int Count(Touchscreen screen)
        {
#if UNITY_EDITOR
            _input.TouchScans++;
#endif
            var count = 0;
            var slots = screen.touches;
            for (var i = 0; i < slots.Count && count < 3; i++)
            {
                if (slots[i].isInProgress)
                {
                    count++;
                }
            }
            return count;
        }
    }
}
