namespace Shared.Haptics
{
    /// <summary>What makes the device vibrate: the platform's own, or a test's.</summary>
    public interface IHapticsOutput
    {
        /// <summary>The device can vibrate here.</summary>
        bool Supported { get; }

        /// <param name="scale">How strong, above 0 and at most 1.</param>
        void Play(HapticPrimitive primitive, float scale, int milliseconds);
    }
}
