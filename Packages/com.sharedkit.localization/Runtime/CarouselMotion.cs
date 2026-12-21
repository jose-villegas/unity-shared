using UnityEngine;

namespace Shared.Localization
{
    /// <summary>
    /// When a carousel list settles and where it is on the way: held while a finger drags it, released when the
    /// finger lets go, then once it slows enough it eases from where it is to its nearest row. Both carousels drive
    /// one with their own list's speed and offsets.
    /// </summary>
    internal sealed class CarouselMotion
    {
        private float from;
        private float to;
        private float seconds;
        private float elapsed;

        /// <summary>Let go and not yet slow enough to settle.</summary>
        internal bool Released { get; private set; }

        /// <summary>Easing to a row.</summary>
        internal bool Settling { get; private set; }

        /// <summary>A drag starts, or the list is placed: nothing moves it on its own.</summary>
        internal void Stop()
        {
            Released = false;
            Settling = false;
        }

        internal void Release()
        {
            Released = true;
            Settling = false;
        }

        /// <summary>True once, as a released list's speed falls to <paramref name="settleSpeed"/>; then call Begin.</summary>
        internal bool Slowed(float speed, float settleSpeed)
        {
            if (!Released || Mathf.Abs(speed) > settleSpeed)
            {
                return false;
            }

            Released = false;
            return true;
        }

        internal void Begin(float fromOffset, float toOffset, float settleSeconds)
        {
            from = fromOffset;
            to = toOffset;
            seconds = settleSeconds;
            elapsed = 0f;
            Released = false;
            Settling = true;
        }

        /// <summary>The offset after this many more seconds of the settle; the settle ends on its row.</summary>
        internal float Advance(float deltaSeconds)
        {
            elapsed += deltaSeconds;
            var progress = seconds > 0f ? elapsed / seconds : 1f;
            if (progress >= 1f)
            {
                Settling = false;
            }

            return Mathf.LerpUnclamped(from, to, CarouselMath.Ease(progress));
        }
    }
}
