using System;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>
    /// Plays a game's pulses at the player's intensity. A pulse's strength is scaled by <see cref="Intensity"/>, so 0
    /// turns haptics off. A pulse weaker than one still running is dropped, so a stream of light ticks never cuts a
    /// heavy knock short; a stronger one replaces it.
    /// </summary>
    public sealed class Haptics
    {
        private readonly IHapticsOutput output;
        private readonly Func<double> clock;
        private float intensity = 1f;
        private double busyUntil = double.NegativeInfinity;
        private float busyScale;

        /// <summary>Haptics on this device, timed by the real time since startup.</summary>
        public Haptics()
            : this(HapticsOutputs.ForThisPlatform, () => Time.realtimeSinceStartupAsDouble)
        {
        }

        /// <param name="clock">Seconds, for how long a pulse runs.</param>
        public Haptics(IHapticsOutput output, Func<double> clock)
        {
            this.output = output;
            this.clock = clock;
        }

        /// <summary>The device can vibrate here: a game hides its intensity setting where it can't.</summary>
        public bool Supported => output.Supported;

        /// <summary>The player's setting, 0 (off) to 1 (each pulse at its full strength).</summary>
        public float Intensity
        {
            get => intensity;
            set => intensity = Mathf.Clamp01(value);
        }

        /// <returns>Whether the pulse played.</returns>
        public bool Play(in HapticPulse pulse)
        {
            var scale = Mathf.Clamp01(pulse.Strength) * intensity;
            if (scale <= 0f || pulse.Milliseconds <= 0 || !output.Supported)
            {
                return false;
            }

            var now = clock();
            if (now < busyUntil && scale < busyScale)
            {
                return false;
            }

            busyUntil = now + pulse.Milliseconds / 1000.0;
            busyScale = scale;
            output.Play(pulse.Primitive, scale, pulse.Milliseconds);
            return true;
        }
    }
}
