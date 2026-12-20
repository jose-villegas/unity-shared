using System;
using UnityEngine;

namespace Shared.Sound
{
    /// <summary>Holds a player's sources over scene loads and ticks it.</summary>
    internal sealed class SoundHost : MonoBehaviour
    {
        // A scene load can freeze the game for seconds: a fade goes on after it rather than jumping to its end.
        private const float LongestTick = 0.1f;

        private Action<float> tick;
        private Action lost;

        /// <summary>The app is closing, or the Editor is leaving Play Mode: nothing new may be made.</summary>
        internal static bool Quitting { get; private set; }

        /// <summary>Counts the app's runs in this domain, as the clock starts over with each.</summary>
        internal static int Session { get; private set; }

        private void Update()
        {
            tick?.Invoke(Mathf.Min(Time.unscaledDeltaTime, LongestTick));
        }

        private void OnDestroy()
        {
            lost?.Invoke();
        }

        internal static SoundHost Create(Action<float> tick, Action lost)
        {
            var gameObject = new GameObject("Sound");
            DontDestroyOnLoad(gameObject);
            var host = gameObject.AddComponent<SoundHost>();
            host.tick = tick;
            host.lost = lost;
            return host;
        }

        // Also where the Editor doesn't reload the domain, so statics outlive Play Mode.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Begin()
        {
            Session++;
            Quitting = false;
            Application.quitting -= Quit;
            Application.quitting += Quit;
        }

        private static void Quit()
        {
            Quitting = true;
        }
    }
}
