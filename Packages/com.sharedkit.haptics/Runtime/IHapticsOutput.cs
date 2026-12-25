namespace Shared.Haptics
{
    /// <summary>What makes the device vibrate: the platform's own, or a test's.</summary>
    public interface IHapticsOutput
    {
        /// <summary>The device can vibrate here.</summary>
        bool Supported { get; }

        /// <summary>How long a pulse really runs here, where the motor has its own length for its primitive.</summary>
        int MillisecondsOf(in HapticPulse pulse) => pulse.Milliseconds;

        /// <summary>How long a pattern really runs here.</summary>
        int MillisecondsOf(HapticPattern pattern) => pattern.Milliseconds;

        /// <param name="scale">How strong, above 0 and at most 1.</param>
        void Play(HapticPrimitive primitive, float scale, int milliseconds);

        /// <summary>
        /// Plays a pattern's pulses as one vibration. An output that doesn't say how plays one pulse: the pattern's
        /// strongest, for the length of them all.
        /// </summary>
        /// <param name="scale">How strong the whole pattern is, above 0 and at most 1.</param>
        void Play(HapticPattern pattern, float scale)
        {
            Play(pattern.Strongest, pattern.Strength * scale, pattern.Milliseconds);
        }
    }
}
