namespace Shared.Haptics
{
    /// <summary>Plays nothing: a platform without vibration, or the Editor.</summary>
    public sealed class SilentHapticsOutput : IHapticsOutput
    {
        public SilentHapticsOutput(bool supported)
        {
            Supported = supported;
        }

        public bool Supported { get; }

        public void Play(HapticPrimitive primitive, float scale, int milliseconds)
        {
        }

        public void Play(HapticPattern pattern, float scale)
        {
        }
    }
}
