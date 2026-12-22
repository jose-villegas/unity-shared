using System;
using UnityEngine;

namespace Shared.Cheats
{
    internal sealed class MenuInput
    {
        private const int Fingers = 3;
        internal static Func<MenuInput, Action> Listen;
        private Action _disconnect;
        private int _toggles;
        private bool _escape;
        private bool _waitForLegacyLift;
        private int? _releaseAt;

        internal event Action Opened;
        internal event Action Closed;
        internal bool IsOpen { get; private set; }
        internal bool Held { get; private set; }
        internal bool SuppressTouches { get; private set; }
#if UNITY_EDITOR
        internal int TouchScans { get; set; }
#endif

        internal void Connect() => _disconnect = Listen?.Invoke(this);

        internal void Record(bool toggle, bool escape)
        {
            if (toggle)
            {
                _toggles++;
            }
            _escape |= escape;
        }

        internal (int Toggles, bool Escape) Consume()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (_disconnect == null)
            {
                var count = 0;
                for (var i = 0; i < Input.touchCount && count < Fingers; i++)
                {
                    if (Input.GetTouch(i).phase is not (TouchPhase.Ended or TouchPhase.Canceled))
                    {
                        count++;
                    }
                }
                Record(Triggered(Input.GetKeyDown(KeyCode.BackQuote), count), Input.GetKeyDown(KeyCode.Escape));
            }
#endif
            var pending = (_toggles, _escape);
            _toggles = 0;
            _escape = false;
            return pending;
        }

        internal bool Triggered(bool key, int touches)
        {
            if (_waitForLegacyLift)
            {
                _waitForLegacyLift = touches > 0;
                return key;
            }
            var pressed = touches >= Fingers;
            var trigger = key || (pressed && !SuppressTouches);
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
                _releaseAt = SuppressTouches ? null : frame + 2;
            }
        }

        internal void Advance(int frame)
        {
            if (!Held || IsOpen || SuppressTouches)
            {
                return;
            }
            _releaseAt ??= frame + 2;
            if (frame >= _releaseAt)
            {
                EndHold();
            }
        }

        internal void Interrupt()
        {
            _toggles = 0;
            _escape = false;
            // Legacy polling can report the same fingers after resume, even after the hold ends.
            _waitForLegacyLift = _disconnect == null;
            SuppressTouches = false;
            if (!IsOpen)
            {
                EndHold();
            }
        }

        internal void Release()
        {
            _disconnect?.Invoke();
            _disconnect = null;
            IsOpen = false;
            Interrupt();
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
