using System;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>
    /// Plays a game's pulses at the player's intensity. A pulse's strength is scaled by <see cref="Intensity"/>, so 0
    /// turns haptics off. A pulse weaker than one still running is dropped, so a stream of light ticks never cuts a
    /// heavy knock short; a stronger one replaces it. An urgent one, such as a refusal, replaces whatever runs, and only
    /// another urgent one cuts it short. A pulse runs for its length, or for as long as the motor takes if that is more. For
    /// the main thread only.
    /// </summary>
    public sealed class Haptics
    {
        private readonly IHapticsOutput output;
        private readonly Func<double> clock;
        private float intensity = 1f;
        private double busyUntil = double.NegativeInfinity;
        private float busyScale;
        private bool busyUrgent;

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

        /// <param name="urgent">It plays whatever is running, however strong, and no other pulse cuts it short.</param>
        /// <returns>Whether the pulse played.</returns>
        public bool Play(in HapticPulse pulse, bool urgent = false)
        {
            var scale = Mathf.Clamp01(pulse.Strength) * intensity;
            if (!Begin(scale, pulse.Milliseconds, output.MillisecondsOf(pulse), urgent))
            {
                return false;
            }

            output.Play(pulse.Primitive, scale, pulse.Milliseconds);
            return true;
        }

        /// <summary>Plays the pattern's pulses as one, as strong as its strongest when others run.</summary>
        /// <param name="urgent">It plays whatever is running, however strong, and no other pulse cuts it short.</param>
        /// <returns>Whether the pattern played.</returns>
        public bool Play(HapticPattern pattern, bool urgent = false)
        {
            if (!Begin(pattern.Strength * intensity, pattern.Milliseconds, output.MillisecondsOf(pattern), urgent))
            {
                return false;
            }

            output.Play(pattern, intensity);
            return true;
        }

        private bool Begin(float scale, int milliseconds, int real, bool urgent)
        {
            if (scale <= 0f || milliseconds <= 0 || !output.Supported)
            {
                return false;
            }

            var now = clock();
            if (now < busyUntil && !urgent && (busyUrgent || scale < busyScale))
            {
                return false;
            }

            busyUntil = now + Math.Max(milliseconds, real) / 1000.0;
            busyScale = scale;
            busyUrgent = urgent;
            return true;
        }
    }
}
