using System;

namespace Shared.Sound
{
    /// <summary>
    /// One play of a sound. Once that play has ended the handle does nothing, even if another sound has its voice.
    /// </summary>
    public readonly struct SoundHandle : IEquatable<SoundHandle>
    {
        internal readonly int Voice;
        internal readonly long Play;

        internal SoundHandle(int voice, long play)
        {
            Voice = voice;
            Play = play;
        }

        /// <summary>What a sound that didn't play returns.</summary>
        public static SoundHandle None => default;

        /// <summary>A sound played, whether or not it still does.</summary>
        public bool IsValid => Play != 0;

        public static bool operator ==(SoundHandle left, SoundHandle right) => left.Equals(right);

        public static bool operator !=(SoundHandle left, SoundHandle right) => !left.Equals(right);

        public bool Equals(SoundHandle other) => Voice == other.Voice && Play == other.Play;

        public override bool Equals(object obj) => obj is SoundHandle other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Voice, Play);
    }
}
