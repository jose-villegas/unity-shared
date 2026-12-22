using System;
using UnityEngine;

namespace Shared.Cheats
{
    internal sealed class MenuInput
    {
        private const int Fingers = 3;
        internal static Func<(bool Key, int Touches)> ReadDevice;
        private bool _chord;
        private int _releaseAt;

        internal event Action Opened;
        internal event Action Closed;
        internal bool IsOpen { get; private set; }
        internal bool Held { get; private set; }
        internal bool SuppressTouches { get; private set; }

        internal bool Triggered()
        {
            if (ReadDevice != null)
            {
                var (key, touches) = ReadDevice();
                return Triggered(key, touches);
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            var count = 0;
            for (var i = 0; i < Input.touchCount && count < Fingers; i++)
            {
                if (Input.GetTouch(i).phase is not (TouchPhase.Ended or TouchPhase.Canceled))
                {
                    count++;
                }
            }
            return Triggered(Input.GetKeyDown(KeyCode.BackQuote), count);
#else
            return false;
#endif
        }

        internal bool Triggered(bool key, int touches)
        {
            var pressed = touches >= Fingers;
            var trigger = key || (pressed && !_chord);
            _chord = pressed;
            // The finger that opens the menu can land on a newly mounted action.
            SuppressTouches = pressed || SuppressTouches && touches > 0;
            return trigger;
        }

        internal void Open()
        {
            IsOpen = true;
            if (!Held)
            {
                Held = true;
                Opened?.Invoke();
            }
        }

        internal void Close(int frame)
        {
            if (IsOpen)
            {
                IsOpen = false;
                _releaseAt = frame + 2;
            }
        }

        internal void Advance(int frame)
        {
            if (Held && !IsOpen && frame >= _releaseAt)
            {
                EndHold();
            }
        }

        internal void Release()
        {
            IsOpen = false;
            EndHold();
            Opened = null;
            Closed = null;
        }

        private void EndHold()
        {
            if (Held)
            {
                Held = false;
                Closed?.Invoke();
            }
        }
    }
}
