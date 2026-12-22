using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Scripting;

// Only the startup callback reaches this optional assembly. Let the linker discover it.
[assembly: AlwaysLinkAssembly]

namespace Shared.Cheats
{
    internal sealed class MenuDevices
    {
        private readonly MenuInput _input;
        private bool _toggle;
        private bool _escape;

        private MenuDevices(MenuInput input)
        {
            _input = input;
            InputState.onChange += Changed;
            InputSystem.onAfterUpdate += Flush;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Connect()
        {
            MenuInput.Listen = input => new MenuDevices(input).Disconnect;
        }

        private void Disconnect()
        {
            InputState.onChange -= Changed;
            InputSystem.onAfterUpdate -= Flush;
        }

        private void Changed(InputDevice device, InputEventPtr evt)
        {
            // A whole tap can fit inside a single input update.
            if (InputState.currentUpdateType is InputUpdateType.Editor or InputUpdateType.BeforeRender)
            {
                return;
            }
            if (device is Touchscreen screen)
            {
                _toggle |= _input.Triggered(false, Count(screen));
            }
            else if (device is Keyboard keyboard)
            {
                _toggle |= keyboard.backquoteKey.wasPressedThisFrame;
                _escape |= keyboard.escapeKey.wasPressedThisFrame;
            }
        }

        private void Flush()
        {
            if (InputState.currentUpdateType is InputUpdateType.Editor or InputUpdateType.BeforeRender)
            {
                return;
            }
            // Also handle a held device disappearing without a final state event.
            _toggle |= _input.Triggered(false, Count(Touchscreen.current));
            _input.Record(_toggle, _escape);
            _toggle = _escape = false;
        }

        private static int Count(Touchscreen screen)
        {
            var count = 0;
            if (screen != null)
            {
                var slots = screen.touches;
                for (var i = 0; i < slots.Count && count < 3; i++)
                {
                    if (slots[i].isInProgress)
                    {
                        count++;
                    }
                }
            }
            return count;
        }
    }
}
