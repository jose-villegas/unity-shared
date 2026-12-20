using UnityEngine;

namespace Shared.Sound
{
    /// <summary>A value on its way to another at an even rate.</summary>
    internal struct Ramp
    {
        private float target;

        internal Ramp(float value)
        {
            Value = target = value;
            Left = 0f;
        }

        internal float Value { get; private set; }

        /// <summary>Seconds until it is there.</summary>
        internal float Left { get; private set; }

        internal void To(float value, float seconds)
        {
            target = value;
            Left = Mathf.Max(0f, seconds);
            if (Left <= 0f)
            {
                Value = value;
            }
        }

        internal void Tick(float seconds)
        {
            if (Left <= 0f)
            {
                return;
            }

            Value = seconds >= Left ? target : Mathf.Lerp(Value, target, seconds / Left);
            Left = Mathf.Max(0f, Left - seconds);
        }
    }
}
