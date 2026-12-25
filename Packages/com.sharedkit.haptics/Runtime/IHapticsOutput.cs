namespace Shared.Haptics
{
    /// <summary>What makes the device vibrate: the platform's own, or a test's.</summary>
    public interface IHapticsOutput
    {
        /// <summary>The device can vibrate here.</summary>
        bool Supported { get; }

        /// <param name="scale">How strong, above 0 and at most 1.</param>
        void Play(HapticPrimitive primitive, float scale, int milliseconds);

        /// <summary>
        /// Plays a pattern's pulses as one vibration. An output that doesn't say how gets them one by one, at once: enough
        /// for a test's.
        /// </summary>
        /// <param name="scale">How strong the whole pattern is, above 0 and at most 1.</param>
        void Play(HapticPattern pattern, float scale)
        {
            foreach (var pulse in pattern.Pulses)
            {
                if (pulse.Plays)
                {
                    Play(pulse.Primitive, UnityEngine.Mathf.Clamp01(pulse.Strength) * scale, pulse.Milliseconds);
                }
            }
        }
    }
}
