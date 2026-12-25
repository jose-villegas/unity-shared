using System;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>
    /// Several pulses one directly after the other, felt as one, such as a low tick that ends in a click. A game makes
    /// each of its patterns once and keeps it: a device keeps the effects it made for a pattern.
    /// </summary>
    [Serializable]
    public sealed class HapticPattern
    {
        [SerializeField] private HapticPulse[] pulses;

        /// <param name="pulses">In the order they play. One with no strength or no length is left out.</param>
        public HapticPattern(params HapticPulse[] pulses)
        {
            this.pulses = (HapticPulse[])pulses.Clone();
        }

        /// <summary>The pulses in the order they play.</summary>
        public ReadOnlySpan<HapticPulse> Pulses => pulses;

        /// <summary>The strength of its strongest pulse, 0 to 1.</summary>
        public float Strength
        {
            get
            {
                var strength = 0f;
                foreach (var pulse in Pulses)
                {
                    if (pulse.Plays)
                    {
                        strength = Mathf.Max(strength, Mathf.Clamp01(pulse.Strength));
                    }
                }

                return strength;
            }
        }

        /// <summary>The primitive of its strongest pulse, the first of them if several are.</summary>
        internal HapticPrimitive Strongest
        {
            get
            {
                var primitive = HapticPrimitive.Click;
                var strength = 0f;
                foreach (var pulse in Pulses)
                {
                    if (pulse.Plays && Mathf.Clamp01(pulse.Strength) > strength)
                    {
                        strength = Mathf.Clamp01(pulse.Strength);
                        primitive = pulse.Primitive;
                    }
                }

                return primitive;
            }
        }

        /// <summary>The length of all its pulses together.</summary>
        public int Milliseconds
        {
            get
            {
                var milliseconds = 0;
                foreach (var pulse in Pulses)
                {
                    if (pulse.Plays)
                    {
                        milliseconds += pulse.Milliseconds;
                    }
                }

                return milliseconds;
            }
        }

        /// <summary>The length on a motor with one strength, where a weaker pulse is a shorter one.</summary>
        /// <param name="scale">How strong the whole pattern is, above 0 and at most 1.</param>
        internal int ShortenedMilliseconds(float scale)
        {
            var milliseconds = 0f;
            foreach (var pulse in Pulses)
            {
                if (pulse.Plays)
                {
                    milliseconds += pulse.Milliseconds * Mathf.Clamp01(pulse.Strength) * scale;
                }
            }

            return Mathf.Max(1, Mathf.RoundToInt(milliseconds));
        }
    }
}
