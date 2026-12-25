#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>
    /// The browser's vibrate, which has one strength: a weaker pulse is a shorter one. Supported on a touch screen
    /// whose browser has it.
    /// </summary>
    internal sealed class WebHapticsOutput : IHapticsOutput
    {
        internal WebHapticsOutput()
        {
            Supported = SharedKitHaptics_Supported() != 0;
        }

        public bool Supported { get; }

        public void Play(HapticPrimitive primitive, float scale, int milliseconds)
        {
            var length = Mathf.RoundToInt(milliseconds * scale);
            if (length > 0)
            {
                SharedKitHaptics_Vibrate(length);
            }
        }

        public void Play(HapticPattern pattern, float scale)
        {
            SharedKitHaptics_Vibrate(pattern.ShortenedMilliseconds(scale));
        }

        [DllImport("__Internal")]
        private static extern int SharedKitHaptics_Supported();

        [DllImport("__Internal")]
        private static extern void SharedKitHaptics_Vibrate(int milliseconds);
    }
}
#endif
